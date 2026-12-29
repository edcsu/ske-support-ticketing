using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Notifications.Contracts;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Outbox;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Automation;

internal class RunRules(AutomationDbContext db, AssignmentPicker picker, IFeatureFlagProvider flags, ISender sender) :
    INotificationHandler<TicketCreated>, INotificationHandler<TicketChanged>, INotificationHandler<TicketDueSoon>, INotificationHandler<TicketOverdue>
{
    public Task Handle(TicketCreated e, CancellationToken ct) => RunAsync(e, RuleTrigger.Created, ct);
    public Task Handle(TicketDueSoon e, CancellationToken ct) => RunAsync(e, RuleTrigger.DueSoon, ct);
    public Task Handle(TicketOverdue e, CancellationToken ct) => RunAsync(e, RuleTrigger.Overdue, ct);

    // A rule's own change never sets off more rules, so they can't go round in circles.
    public Task Handle(TicketChanged e, CancellationToken ct) => e.ByRule ? Task.CompletedTask : RunAsync(e, RuleTrigger.Updated, ct);

    private async Task RunAsync(TicketEvent e, RuleTrigger trigger, CancellationToken ct)
    {
        if (!await flags.IsEnabledAsync(Feature.Automation, new(CompanyId: e.Ticket.CompanyId), ct)) return;
        if (await db.AlreadyHandledAsync(e, nameof(RunRules), ct)) return;

        var rules = await db.Rules.AsNoTracking().Where(x => x.IsEnabled && x.Trigger == trigger).OrderBy(x => x.Position).ThenBy(x => x.CreatedAtUtc).ToListAsync(ct);
        var ticket = e.Ticket;
        var notify = new HashSet<Guid>();
        string? notifyRule = null;

        foreach (var rule in rules.Where(x => x.Matches(ticket)))
        {
            var a = rule.Actions;
            var team = a.SetTeam ?? ticket.TeamId;
            var assignee = a.AssignTo;
            // Only fills an empty spot. It never takes a ticket off someone.
            if (assignee is null && a.AutoAssign && ticket.AssigneeId is null) assignee = await picker.PickAsync(ticket with { TeamId = team }, ct);

            await sender.Send(new ApplyRuleActionsCommand(ticket.Id, assignee, a.SetTeam, a.SetPriority, a.AddTags), ct);
            // Later rules should see what earlier ones did.
            ticket = ticket with
            {
                AssigneeId = assignee ?? ticket.AssigneeId, TeamId = team, Priority = a.SetPriority ?? ticket.Priority,
                Tags = [.. ticket.Tags.Union(a.AddTags.Select(x => x.ToLowerInvariant()))]
            };
            foreach (var person in a.NotifyPeople) notify.Add(person);
            if (a.NotifyAssignee && ticket.AssigneeId is { } owner) notify.Add(owner);
            if (a.NotifyAssignee || a.NotifyPeople.Length > 0) notifyRule ??= rule.Name;

            db.Runs.Add(new RuleRun { RuleId = rule.Id, TicketId = ticket.Id, TicketNumber = ticket.Number, Summary = await DescribeAsync(a, assignee, ct) });
        }

        if (notify.Count > 0)
            // Its own ID, so this alert isn't mistaken for a repeat of the "assigned to you" one.
            await sender.Send(new NotifyUsersCommand(DeriveId(e.EventId), notify, $"{notifyRule}: #{ticket.Number} {ticket.Subject}", null, $"/tickets/{ticket.Id}"), ct);

        db.MarkHandled(e, nameof(RunRules));
        await db.SaveChangesAsync(ct);
    }

    private async Task<string> DescribeAsync(RuleActions a, Guid? assignee, CancellationToken ct)
    {
        var parts = new List<string>();
        if (assignee is { } id) parts.Add($"assigned to {(await sender.Send(new GetStaffQuery(), ct)).FirstOrDefault(x => x.Id == id)?.Name ?? "someone"}");
        if (a.SetTeam is { } team) parts.Add($"team set to {(await sender.Send(new GetTeamsQuery(), ct)).FirstOrDefault(x => x.Id == team)?.Name ?? "a team"}");
        if (a.SetPriority is { } priority) parts.Add($"priority set to {priority}");
        if (a.AddTags.Length > 0) parts.Add($"tagged {string.Join(", ", a.AddTags)}");
        if (a.NotifyAssignee || a.NotifyPeople.Length > 0) parts.Add("sent an alert");
        var text = parts.Count > 0 ? string.Join(", ", parts) : "nothing to change";
        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    /// <summary>Always gives the same new ID for the same event.</summary>
    private static Guid DeriveId(Guid id)
    {
        var bytes = id.ToByteArray();
        bytes[15] ^= 0xFF;
        return new Guid(bytes);
    }
}
