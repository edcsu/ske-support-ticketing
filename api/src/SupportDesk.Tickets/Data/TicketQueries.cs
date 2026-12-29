using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Domain;

namespace SupportDesk.Tickets.Data;

/// <summary>Decides which tickets a person may see. Every read goes through here.</summary>
internal class TicketScope(TicketsDbContext db, ICurrentUser user)
{
    public async Task<IQueryable<Ticket>> VisibleAsync(CancellationToken ct)
    {
        if (user.IsStaff) return db.Tickets;
        if (user.CustomerId is not { } id) return db.Tickets.Where(x => false);

        // Read fresh each time, so losing the lead switch or changing company applies on the next request.
        var me = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (me is null) return db.Tickets.Where(x => false);
        return me is { IsCompanyLead: true, CompanyId: { } company }
            ? db.Tickets.Where(x => x.CustomerId == id || x.CompanyId == company)
            : db.Tickets.Where(x => x.CustomerId == id);
    }

    public async Task<Ticket?> FindAsync(Guid ticketId, CancellationToken ct) =>
        await (await VisibleAsync(ct)).FirstOrDefaultAsync(x => x.Id == ticketId, ct);
}

internal static class TicketFilters
{
    private static readonly TicketStatus[] Active = [TicketStatus.New, TicketStatus.Open, TicketStatus.Pending];
    private static readonly TicketStatus[] Done = [TicketStatus.Resolved, TicketStatus.Closed];

    // For a paused ticket, "now" is the moment it was paused.
    public static IQueryable<Ticket> InTab(this IQueryable<Ticket> q, TicketTab tab, DateTime now) => tab switch
    {
        TicketTab.Active => q.Where(x => Active.Contains(x.Status)),
        TicketTab.DueSoon => q.Where(x => Active.Contains(x.Status) && (x.PausedAtUtc ?? now) >= x.DueSoonAtUtc && (x.PausedAtUtc ?? now) < x.DueAtUtc),
        TicketTab.Overdue => q.Where(x => Active.Contains(x.Status) && (x.PausedAtUtc ?? now) >= x.DueAtUtc),
        TicketTab.Resolved => q.Where(x => Done.Contains(x.Status)),
        _ => q
    };

    /// <summary>Applies everything except the tab, so the tab counts can share it.</summary>
    public static IQueryable<Ticket> Matching(this IQueryable<Ticket> q, TicketFilter f, Guid? me)
    {
        if (!string.IsNullOrWhiteSpace(f.Q))
        {
            var text = f.Q.Trim();
            var pattern = $"%{text.Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_")}%";
            long.TryParse(text.TrimStart('#'), out var number);
            q = q.Where(x => EF.Functions.ILike(x.Subject, pattern) || x.Number == number
                || EF.Functions.ILike(x.Customer!.Name, pattern) || EF.Functions.ILike(x.Customer.Email, pattern)
                || (x.Company != null && EF.Functions.ILike(x.Company.Name, pattern)));
        }
        if (f.Status is { Length: > 0 }) q = q.Where(x => f.Status.Contains(x.Status));
        if (f.Priority is { Length: > 0 }) q = q.Where(x => f.Priority.Contains(x.Priority));
        if (f.Channel is { Length: > 0 }) q = q.Where(x => f.Channel.Contains(x.Channel));
        if (f.Category is { Length: > 0 }) q = q.Where(x => f.Category.Contains(x.CategoryId));
        if (f.Team is { Length: > 0 }) q = q.Where(x => x.TeamId != null && f.Team.Contains(x.TeamId.Value));
        if (f.Tag is { Length: > 0 }) q = q.Where(x => x.Tags.Any(t => f.Tag.Contains(t)));
        if (f.CustomerId is { } customer) q = q.Where(x => x.CustomerId == customer);
        if (f.CreatedFrom is { } createdFrom) q = q.Where(x => x.CreatedAtUtc >= createdFrom.ToUniversalTime());
        if (f.CreatedTo is { } createdTo) q = q.Where(x => x.CreatedAtUtc < createdTo.ToUniversalTime());
        // A paused ticket has no running deadline, so it isn't on the calendar.
        if (f.DueFrom is { } dueFrom) q = q.Where(x => x.PausedAtUtc == null && x.DueAtUtc >= dueFrom.ToUniversalTime());
        if (f.DueTo is { } dueTo) q = q.Where(x => x.PausedAtUtc == null && x.DueAtUtc < dueTo.ToUniversalTime());

        if (f.Agent is { Length: > 0 })
        {
            var includeNone = f.Agent.Contains("none");
            var ids = f.Agent.Select(x => x == "me" ? me : Guid.TryParse(x, out var id) ? id : null).OfType<Guid>().ToArray();
            q = q.Where(x => (includeNone && x.AssigneeId == null) || (x.AssigneeId != null && ids.Contains(x.AssigneeId.Value)));
        }
        return q;
    }

    public static IQueryable<Ticket> SortedBy(this IQueryable<Ticket> q, string? sort)
    {
        var down = sort?.StartsWith('-') ?? true;
        IOrderedQueryable<Ticket> By<TKey>(System.Linq.Expressions.Expression<Func<Ticket, TKey>> key) => down ? q.OrderByDescending(key) : q.OrderBy(key);
        var ordered = sort?.TrimStart('-').ToLowerInvariant() switch
        {
            "subject" => By(x => x.Subject),
            "customer" => By(x => x.Customer!.Name),
            // Saved as text, so give each one its place in the order.
            "priority" => By(x => x.Priority == TicketPriority.Urgent ? 3 : x.Priority == TicketPriority.High ? 2 : x.Priority == TicketPriority.Medium ? 1 : 0),
            "status" => By(x => x.Status == TicketStatus.New ? 0 : x.Status == TicketStatus.Open ? 1 : x.Status == TicketStatus.Pending ? 2 : x.Status == TicketStatus.Resolved ? 3 : 4),
            "created" => By(x => x.CreatedAtUtc),
            "updated" => By(x => x.UpdatedAtUtc ?? x.CreatedAtUtc),
            "due" => By(x => x.DueAtUtc),
            _ => By(x => x.Number)
        };
        return ordered.ThenByDescending(x => x.Number);
    }
}
