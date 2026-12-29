using Ardalis.Result;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;
using SupportDesk.Tickets.Domain;

namespace SupportDesk.Tickets.UseCases;

internal record CommentView(Guid Id, string Body, Guid? AuthorId, string AuthorName, bool FromStaff, bool IsInternal, DateTime CreatedAtUtc);
internal record TicketRef(Guid Id, long Number, string Subject, TicketStatus Status);
internal record TicketCustomer(Guid Id, string Name, string Email, string? Phone, string? Company);

internal record TicketDetails(
    Guid Id, long Number, string Subject, string Description, TicketCustomer Customer, Guid CategoryId, string Category,
    TicketPriority Priority, TicketStatus Status, TicketChannel Channel, Guid? AssigneeId, Guid? TeamId, IReadOnlyList<string> Tags,
    DateTime CreatedAtUtc, DateTime UpdatedAtUtc, DateTime DueAtUtc, DateTime DueSoonAtUtc, DateTime? PausedAtUtc,
    DateTime? FirstReplyAtUtc, DateTime? ResolvedAtUtc, uint Version, IReadOnlyList<TicketStatus> CanMoveTo,
    IReadOnlyList<CommentView> Comments, IReadOnlyList<TicketRef> Links, TicketRef? MergedInto, IReadOnlyList<Guid> WatcherIds);

internal record GetTicketQuery(Guid Id) : IRequest<Result<TicketDetails>>;

internal class GetTicketHandler(TicketsDbContext db) : IRequestHandler<GetTicketQuery, Result<TicketDetails>>
{
    public async Task<Result<TicketDetails>> Handle(GetTicketQuery request, CancellationToken ct)
    {
        var t = await db.Tickets.AsNoTracking().Include(x => x.Customer).Include(x => x.Company).Include(x => x.Category)
            .FirstOrDefaultAsync(x => x.Id == request.Id, ct);
        if (t is null) return Result.NotFound();

        var comments = await db.Comments.AsNoTracking().Where(x => x.TicketId == t.Id).OrderBy(x => x.CreatedAtUtc)
            .Select(x => new CommentView(x.Id, x.Body, x.AuthorId, x.AuthorName, x.FromStaff, x.IsInternal, x.CreatedAtUtc)).ToListAsync(ct);
        var linkedIds = await db.Links.Where(x => x.FirstId == t.Id || x.SecondId == t.Id)
            .Select(x => x.FirstId == t.Id ? x.SecondId : x.FirstId).ToListAsync(ct);
        var related = await db.Tickets.AsNoTracking().Where(x => linkedIds.Contains(x.Id) || x.Id == t.MergedIntoId)
            .Select(x => new TicketRef(x.Id, x.Number, x.Subject, x.Status)).ToListAsync(ct);
        var watchers = await db.Watchers.Where(x => x.TicketId == t.Id).Select(x => x.UserId).ToListAsync(ct);

        return new TicketDetails(
            t.Id, t.Number, t.Subject, t.Description, new(t.CustomerId, t.Customer!.Name, t.Customer.Email, t.Customer.Phone, t.Company?.Name),
            t.CategoryId, t.Category!.Name, t.Priority, t.Status, t.Channel, t.AssigneeId, t.TeamId, t.Tags,
            t.CreatedAtUtc, t.UpdatedAtUtc ?? t.CreatedAtUtc, t.DueAtUtc, t.DueSoonAtUtc, t.PausedAtUtc, t.FirstReplyAtUtc, t.ResolvedAtUtc, t.Version,
            t.MergedIntoId is null ? [.. Enum.GetValues<TicketStatus>().Where(s => Ticket.CanMove(t.Status, s))] : [],
            comments, [.. related.Where(x => linkedIds.Contains(x.Id))], related.FirstOrDefault(x => x.Id == t.MergedIntoId), watchers);
    }
}

internal class GetTicketAccessHandler(TicketScope scope, ICurrentUser user) : IRequestHandler<GetTicketAccessQuery, Result<TicketAccess>>
{
    public async Task<Result<TicketAccess>> Handle(GetTicketAccessQuery request, CancellationToken ct) =>
        await scope.FindAsync(request.TicketId, ct) is { } ticket ? new TicketAccess(ticket.Snapshot(), !user.IsStaff) : Result.NotFound();
}

internal class GetCustomerCompanyHandler(TicketsDbContext db) : IRequestHandler<GetCustomerCompanyQuery, Guid?>
{
    public Task<Guid?> Handle(GetCustomerCompanyQuery request, CancellationToken ct) =>
        db.Customers.Where(x => x.Id == request.CustomerId).Select(x => x.CompanyId).FirstOrDefaultAsync(ct);
}

internal class GetLeadCompanyHandler(TicketsDbContext db) : IRequestHandler<GetLeadCompanyQuery, Guid?>
{
    public Task<Guid?> Handle(GetLeadCompanyQuery request, CancellationToken ct) =>
        db.Customers.Where(x => x.Id == request.CustomerId && x.IsCompanyLead).Select(x => x.CompanyId).FirstOrDefaultAsync(ct);
}

internal class GetTicketPeopleHandler(TicketsDbContext db) : IRequestHandler<GetTicketPeopleQuery, TicketPeople?>
{
    public async Task<TicketPeople?> Handle(GetTicketPeopleQuery request, CancellationToken ct)
    {
        var customer = await db.Tickets.Where(x => x.Id == request.TicketId)
            .Select(x => new TicketContact(x.Customer!.Name, x.Customer.Email)).FirstOrDefaultAsync(ct);
        if (customer is null) return null;
        return new(customer, await db.Watchers.Where(x => x.TicketId == request.TicketId).Select(x => x.UserId).ToListAsync(ct));
    }
}

internal class GetAgentLoadHandler(TicketsDbContext db) : IRequestHandler<GetAgentLoadQuery, IReadOnlyDictionary<Guid, int>>
{
    public async Task<IReadOnlyDictionary<Guid, int>> Handle(GetAgentLoadQuery request, CancellationToken ct) =>
        await db.Tickets.InTab(TicketTab.Active, DateTime.UtcNow).Where(x => x.AssigneeId != null)
            .GroupBy(x => x.AssigneeId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
}
