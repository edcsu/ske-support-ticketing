using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;

namespace SupportDesk.Tickets;

/// <summary>Each minute, finds tickets that just became due soon or overdue and raises an event for each, once.</summary>
internal sealed class SlaJob(IServiceScopeFactory scopes, TimeProvider clock, ILogger<SlaJob> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(1));
        do
        {
            try { await RunOnceAsync(ct); }
            catch (Exception ex) when (!ct.IsCancellationRequested) { logger.LogError(ex, "The SLA check failed. It runs again in a minute."); }
        } while (await timer.WaitForNextTickAsync(ct));
    }

    internal async Task RunOnceAsync(CancellationToken ct)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketsDbContext>();
        var now = clock.GetUtcNow().UtcDateTime;
        var due = await db.Tickets.InTab(TicketTab.Active, now)
            .Where(x => x.PausedAtUtc == null && ((x.DueSoonAtUtc <= now && !x.DueSoonRaised) || (x.DueAtUtc <= now && !x.OverdueRaised)))
            .OrderBy(x => x.DueAtUtc).Take(200).ToListAsync(ct);

        foreach (var ticket in due)
        {
            ticket.CheckDeadline(now);
            try { await db.SaveChangesAsync(ct); }
            // Someone changed the ticket at the same moment. Leave it for the next run.
            catch (DbUpdateConcurrencyException) { db.ChangeTracker.Clear(); return; }
        }
    }
}
