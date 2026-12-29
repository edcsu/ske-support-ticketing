using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Data;
using SupportDesk.Tickets.Domain;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Tickets.UseCases;

/// <summary>Works for staff and customers. What a customer can do is checked here, not trusted from the request.</summary>
internal record ReplyCommand(Guid TicketId, string Body, bool IsInternal, Guid[]? MentionedIds) : IRequest<Result<CommentView>>;

internal class ReplyValidator : AbstractValidator<ReplyCommand>
{
    public ReplyValidator() => RuleFor(x => x.Body).NotEmpty().WithMessage("Write something first.").MaximumLength(Ticket.MaxBody);
}

internal class ReplyHandler(TicketsDbContext db, TicketScope scope, ICurrentUser user, ISender sender, TimeProvider clock)
    : IRequestHandler<ReplyCommand, Result<CommentView>>
{
    public async Task<Result<CommentView>> Handle(ReplyCommand r, CancellationToken ct)
    {
        var ticket = await scope.FindAsync(r.TicketId, ct);
        if (ticket is null) return Result.NotFound();

        var mentions = new List<Guid>();
        if (user.IsStaff && r.IsInternal && r.MentionedIds is { Length: > 0 } wanted)
            mentions = [.. (await sender.Send(new GetStaffQuery(), ct)).Where(x => x.IsActive && wanted.Contains(x.Id)).Select(x => x.Id)];

        var reply = ticket.Reply(r.Body, user.Id, user.Name ?? "Someone", user.IsStaff, r.IsInternal && user.IsStaff, mentions, clock.GetUtcNow().UtcDateTime);
        if (!reply.IsSuccess) return reply.Map(_ => (CommentView)null!);
        db.Comments.Add(reply.Value);

        // Someone who was pulled in keeps getting updates.
        var watching = await db.Watchers.Where(x => x.TicketId == ticket.Id && mentions.Contains(x.UserId)).Select(x => x.UserId).ToListAsync(ct);
        db.Watchers.AddRange(mentions.Except(watching).Select(id => new Watcher { TicketId = ticket.Id, UserId = id }));
        await db.SaveChangesAsync(ct);

        var c = reply.Value;
        return new CommentView(c.Id, c.Body, c.AuthorId, c.AuthorName, c.FromStaff, c.IsInternal, c.CreatedAtUtc);
    }
}

internal record WatchCommand(Guid TicketId, bool Watch) : IRequest<Result>;

internal class WatchHandler(TicketsDbContext db, ICurrentUser user) : IRequestHandler<WatchCommand, Result>
{
    public async Task<Result> Handle(WatchCommand r, CancellationToken ct)
    {
        if (!await db.Tickets.AnyAsync(x => x.Id == r.TicketId, ct)) return Result.NotFound();
        var existing = await db.Watchers.FindAsync([r.TicketId, user.Id!.Value], ct);
        if (r.Watch && existing is null) db.Watchers.Add(new Watcher { TicketId = r.TicketId, UserId = user.Id.Value });
        if (!r.Watch && existing is not null) db.Watchers.Remove(existing);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal record LinkTicketsCommand(Guid TicketId, long OtherNumber) : IRequest<Result>;

internal class LinkTicketsHandler(TicketsDbContext db) : IRequestHandler<LinkTicketsCommand, Result>
{
    public async Task<Result> Handle(LinkTicketsCommand r, CancellationToken ct)
    {
        var other = await db.Tickets.Where(x => x.Number == r.OtherNumber).Select(x => x.Id).FirstOrDefaultAsync(ct);
        if (other == Guid.Empty) return Result.Invalid(TicketTools.Problem("otherNumber", "There's no ticket with that number."));
        if (other == r.TicketId) return Result.Invalid(TicketTools.Problem("otherNumber", "Pick a different ticket."));
        if (!await db.Tickets.AnyAsync(x => x.Id == r.TicketId, ct)) return Result.NotFound();
        var link = TicketLink.Between(r.TicketId, other);
        if (await db.Links.FindAsync([link.FirstId, link.SecondId], ct) is not null) return Result.Success();
        db.Links.Add(link);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal record UnlinkTicketsCommand(Guid TicketId, Guid OtherId) : IRequest<Result>;

internal class UnlinkTicketsHandler(TicketsDbContext db) : IRequestHandler<UnlinkTicketsCommand, Result>
{
    public async Task<Result> Handle(UnlinkTicketsCommand r, CancellationToken ct)
    {
        var key = TicketLink.Between(r.TicketId, r.OtherId);
        if (await db.Links.FindAsync([key.FirstId, key.SecondId], ct) is not { } link) return Result.NotFound();
        db.Links.Remove(link);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal record MergeTicketCommand(Guid TicketId, long IntoNumber) : IRequest<Result<NewTicket>>;

internal class MergeTicketHandler(TicketsDbContext db, ICurrentUser user, TimeProvider clock) : IRequestHandler<MergeTicketCommand, Result<NewTicket>>
{
    public async Task<Result<NewTicket>> Handle(MergeTicketCommand r, CancellationToken ct)
    {
        var from = await db.Tickets.FirstOrDefaultAsync(x => x.Id == r.TicketId, ct);
        if (from is null) return Result.NotFound();
        var into = await db.Tickets.FirstOrDefaultAsync(x => x.Number == r.IntoNumber, ct);
        if (into is null) return Result.Invalid(TicketTools.Problem("intoNumber", "There's no ticket with that number."));

        var now = clock.GetUtcNow().UtcDateTime;
        var merged = from.MergeInto(into, user.Id, now);
        if (!merged.IsSuccess) return Result.Error(new ErrorList(merged.Errors));

        // Replies and notes move over. The first message becomes a reply, so nothing is lost.
        foreach (var comment in await db.Comments.Where(x => x.TicketId == from.Id).ToListAsync(ct)) comment.TicketId = into.Id;
        db.Comments.Add(new Comment
        {
            TicketId = into.Id, AuthorName = "Merged ticket", FromStaff = true, CreatedAtUtc = from.CreatedAtUtc,
            Body = $"From #{from.Number}: {from.Subject}\n\n{from.Description}"
        });

        var watchers = await db.Watchers.Where(x => x.TicketId == from.Id || x.TicketId == into.Id).ToListAsync(ct);
        var already = watchers.Where(x => x.TicketId == into.Id).Select(x => x.UserId);
        db.Watchers.AddRange(watchers.Where(x => x.TicketId == from.Id).Select(x => x.UserId).Except(already)
            .Select(id => new Watcher { TicketId = into.Id, UserId = id }));
        await db.SaveChangesAsync(ct);
        return new NewTicket(into.Id, into.Number);
    }
}
