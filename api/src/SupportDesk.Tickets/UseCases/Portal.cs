using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;
using SupportDesk.Tickets.Domain;

namespace SupportDesk.Tickets.UseCases;

// Customers get their own, smaller shapes. That way staff-only details can't slip through by accident.
internal record PortalTicketRow(Guid Id, long Number, string Subject, string RaisedBy, string Category, TicketStatus Status, DateTime CreatedAtUtc, DateTime UpdatedAtUtc);
internal record PortalReply(Guid Id, string Body, string AuthorName, bool FromStaff, DateTime CreatedAtUtc);
internal record PortalTicket(
    Guid Id, long Number, string Subject, string Description, string RaisedBy, string Category, TicketStatus Status,
    DateTime CreatedAtUtc, DateTime? ResolvedAtUtc, long? MergedIntoNumber, Guid? MergedIntoId, bool CanReply, IReadOnlyList<PortalReply> Replies);
internal record PortalProfile(string Name, string? Company, bool IsCompanyLead);
internal record PortalCategory(Guid Id, string Name);

internal record GetPortalProfileQuery : IRequest<Result<PortalProfile>>;

internal class GetPortalProfileHandler(TicketsDbContext db, ICurrentUser user) : IRequestHandler<GetPortalProfileQuery, Result<PortalProfile>>
{
    public async Task<Result<PortalProfile>> Handle(GetPortalProfileQuery request, CancellationToken ct)
    {
        var me = await db.Customers.Where(x => x.Id == user.CustomerId)
            .Select(x => new PortalProfile(x.Name, x.Company!.Name, x.IsCompanyLead && x.CompanyId != null)).FirstOrDefaultAsync(ct);
        return me is null ? Result.NotFound() : me;
    }
}

internal record ListPortalTicketsQuery(bool WholeCompany, bool OpenOnly, string? Q, int Page) : IRequest<Paged<PortalTicketRow>>;

internal class ListPortalTicketsHandler(TicketScope scope, ICurrentUser user) : IRequestHandler<ListPortalTicketsQuery, Paged<PortalTicketRow>>
{
    private const int PageSize = 20;

    public async Task<Paged<PortalTicketRow>> Handle(ListPortalTicketsQuery r, CancellationToken ct)
    {
        var tickets = (await scope.VisibleAsync(ct)).AsNoTracking().Matching(new TicketFilter { Q = r.Q }, null);
        if (!r.WholeCompany) tickets = tickets.Where(x => x.CustomerId == user.CustomerId);
        if (r.OpenOnly) tickets = tickets.InTab(TicketTab.Active, DateTime.UtcNow);
        var page = Math.Max(1, r.Page);
        var items = await tickets.OrderByDescending(x => x.Number).Skip((page - 1) * PageSize).Take(PageSize)
            .Select(x => new PortalTicketRow(x.Id, x.Number, x.Subject, x.Customer!.Name, x.Category!.Name, x.Status, x.CreatedAtUtc, x.UpdatedAtUtc ?? x.CreatedAtUtc))
            .ToListAsync(ct);
        return new(items, await tickets.CountAsync(ct), page, PageSize);
    }
}

internal record GetPortalTicketQuery(Guid Id) : IRequest<Result<PortalTicket>>;

internal class GetPortalTicketHandler(TicketsDbContext db, TicketScope scope) : IRequestHandler<GetPortalTicketQuery, Result<PortalTicket>>
{
    public async Task<Result<PortalTicket>> Handle(GetPortalTicketQuery request, CancellationToken ct)
    {
        var t = await (await scope.VisibleAsync(ct)).AsNoTracking().Include(x => x.Customer).Include(x => x.Category).FirstOrDefaultAsync(x => x.Id == request.Id, ct);
        if (t is null) return Result.NotFound();
        var replies = await db.Comments.AsNoTracking().Where(x => x.TicketId == t.Id && !x.IsInternal).OrderBy(x => x.CreatedAtUtc)
            .Select(x => new PortalReply(x.Id, x.Body, x.AuthorName, x.FromStaff, x.CreatedAtUtc)).ToListAsync(ct);
        var mergedNumber = await db.Tickets.Where(x => x.Id == t.MergedIntoId).Select(x => (long?)x.Number).FirstOrDefaultAsync(ct);
        return new PortalTicket(t.Id, t.Number, t.Subject, t.Description, t.Customer!.Name, t.Category!.Name, t.Status, t.CreatedAtUtc, t.ResolvedAtUtc,
            mergedNumber, t.MergedIntoId, t.Status != TicketStatus.Closed, replies);
    }
}

internal record CreatePortalTicketCommand(string Subject, string Description, Guid CategoryId) : IRequest<Result<NewTicket>>;

internal class CreatePortalTicketValidator : AbstractValidator<CreatePortalTicketCommand>
{
    public CreatePortalTicketValidator()
    {
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(Ticket.MaxSubject);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(Ticket.MaxBody);
        RuleFor(x => x.CategoryId).NotEmpty().WithMessage("Pick a category.");
    }
}

internal class CreatePortalTicketHandler(ISender sender, ICurrentUser user) : IRequestHandler<CreatePortalTicketCommand, Result<NewTicket>>
{
    // Staff set the priority after reading it.
    public Task<Result<NewTicket>> Handle(CreatePortalTicketCommand r, CancellationToken ct) =>
        sender.Send(new CreateTicketCommand(r.Subject, r.Description, user.CustomerId ?? Guid.Empty, r.CategoryId,
            TicketPriority.Medium, TicketChannel.Web, null, null, null), ct);
}
