using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;

namespace SupportDesk.Tickets.UseCases;

/// <summary>All the counts for the dashboard and reports. The database does the adding up.</summary>
internal class GetTicketNumbersHandler(TicketsDbContext db, TimeProvider clock) : IRequestHandler<GetTicketNumbersQuery, TicketNumbers>
{
    public async Task<TicketNumbers> Handle(GetTicketNumbersQuery r, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var (from, to) = (r.FromUtc.ToUniversalTime(), r.ToUtc.ToUniversalTime());
        var before = from - (to - from);

        // A merged ticket's work is counted on the ticket it was merged into.
        var tickets = db.Tickets.AsNoTracking().Where(x => x.MergedIntoId == null);
        var created = tickets.Where(x => x.CreatedAtUtc >= from && x.CreatedAtUtc < to);
        var resolved = tickets.Where(x => x.ResolvedAtUtc >= from && x.ResolvedAtUtc < to);
        var active = tickets.InTab(TicketTab.Active, now);

        var byStatus = await tickets.GroupBy(x => x.Status).Select(g => new StatusCount(g.Key, g.Count())).ToListAsync(ct);
        var channels = await created.GroupBy(x => x.Channel).Select(g => new { g.Key, Count = g.Count() }).ToListAsync(ct);

        var activeByAgent = await active.GroupBy(x => x.AssigneeId).Select(g => new
        {
            Agent = g.Key, Active = g.Count(), Overdue = g.Count(x => (x.PausedAtUtc ?? now) >= x.DueAtUtc)
        }).ToListAsync(ct);
        var resolvedByAgent = await resolved.GroupBy(x => x.AssigneeId).Select(g => new
        {
            Agent = g.Key, Count = g.Count(), Met = g.Count(x => x.ResolvedAtUtc <= x.DueAtUtc),
            Minutes = g.Average(x => (x.ResolvedAtUtc!.Value - x.CreatedAtUtc).TotalMinutes - x.PausedMinutes)
        }).ToListAsync(ct);
        var repliesByAgent = await created.Where(x => x.FirstReplyAtUtc != null).GroupBy(x => x.AssigneeId).Select(g => new
        {
            Agent = g.Key, Minutes = g.Average(x => (x.FirstReplyAtUtc!.Value - x.CreatedAtUtc).TotalMinutes)
        }).ToListAsync(ct);

        var createdByCategory = await created.GroupBy(x => x.Category!.Name).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var resolvedByCategory = await resolved.GroupBy(x => x.Category!.Name).Select(g => new
        {
            g.Key, Count = g.Count(), Met = g.Count(x => x.ResolvedAtUtc <= x.DueAtUtc),
            Minutes = g.Average(x => (x.ResolvedAtUtc!.Value - x.CreatedAtUtc).TotalMinutes - x.PausedMinutes)
        }).ToDictionaryAsync(x => x.Key, ct);

        var targets = await db.SlaPolicies.ToDictionaryAsync(x => x.Priority, x => x.TargetMinutes, ct);
        var resolvedByPriority = await resolved.GroupBy(x => x.Priority).Select(g => new
        {
            g.Key, Count = g.Count(), Met = g.Count(x => x.ResolvedAtUtc <= x.DueAtUtc),
            Minutes = g.Average(x => (x.ResolvedAtUtc!.Value - x.CreatedAtUtc).TotalMinutes - x.PausedMinutes)
        }).ToDictionaryAsync(x => x.Key, ct);

        var createdDays = await created.GroupBy(x => x.CreatedAtUtc.Date).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);
        var resolvedDays = await resolved.GroupBy(x => x.ResolvedAtUtc!.Value.Date).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count, ct);

        var agents = activeByAgent.Select(x => x.Agent).Union(resolvedByAgent.Select(x => x.Agent)).Union(repliesByAgent.Select(x => x.Agent))
            .Select(id =>
            {
                var a = activeByAgent.Find(x => x.Agent == id);
                var d = resolvedByAgent.Find(x => x.Agent == id);
                return new AgentNumbers(id, a?.Active ?? 0, a?.Overdue ?? 0, d?.Count ?? 0, d?.Minutes, repliesByAgent.Find(x => x.Agent == id)?.Minutes, d?.Met ?? 0);
            }).ToList();

        return new TicketNumbers(
            [.. Enum.GetValues<TicketStatus>().Select(s => byStatus.Find(x => x.Status == s) ?? new StatusCount(s, 0))],
            await tickets.InTab(TicketTab.Overdue, now).CountAsync(ct),
            await tickets.InTab(TicketTab.DueSoon, now).CountAsync(ct),
            await active.CountAsync(x => x.AssigneeId == null, ct),
            createdDays.Values.Sum(),
            await tickets.CountAsync(x => x.CreatedAtUtc >= before && x.CreatedAtUtc < from, ct),
            resolvedDays.Values.Sum(),
            await tickets.CountAsync(x => x.ResolvedAtUtc >= before && x.ResolvedAtUtc < from, ct),
            agents,
            [.. createdByCategory.Keys.Union(resolvedByCategory.Keys).Order().Select(name =>
            {
                var d = resolvedByCategory.GetValueOrDefault(name);
                return new CategoryNumbers(name, createdByCategory.GetValueOrDefault(name), d?.Count ?? 0, d?.Minutes, d?.Met ?? 0);
            })],
            [.. Enum.GetValues<TicketPriority>().Reverse().Select(p =>
            {
                var d = resolvedByPriority.GetValueOrDefault(p);
                return new PriorityNumbers(p, d?.Count ?? 0, d?.Met ?? 0, d?.Minutes, targets.GetValueOrDefault(p));
            })],
            [.. channels.OrderByDescending(x => x.Count).Select(x => new GroupCount(x.Key.ToString(), x.Count))],
            [.. createdDays.Keys.Union(resolvedDays.Keys).Order().Select(d =>
                new DayCount(DateOnly.FromDateTime(d), createdDays.GetValueOrDefault(d), resolvedDays.GetValueOrDefault(d)))]);
    }
}
