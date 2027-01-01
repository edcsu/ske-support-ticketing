using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SupportDesk.Notifications.Contracts;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Outbox;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Notifications;

/// <summary>Saves alerts, and queues emails for people who want them.</summary>
internal class AlertWriter(NotificationsDbContext db, ISender sender, IFeatureFlagProvider flags, IConfiguration config)
{
    public string WebUrl(string path) => config["App:WebUrl"]?.TrimEnd('/') + path;

    public async Task AddAsync(Guid sourceEventId, IEnumerable<Guid> userIds, AlertKind kind, string title, string? body, string href, CancellationToken ct)
    {
        var staff = (await sender.Send(new GetStaffQuery(), ct)).Where(x => x.IsActive).ToDictionary(x => x.Id);
        var ids = userIds.Distinct().Where(staff.ContainsKey).ToList();
        var already = await db.Alerts.Where(x => x.SourceEventId == sourceEventId && ids.Contains(x.UserId)).Select(x => x.UserId).ToListAsync(ct);
        already.AddRange(db.Alerts.Local.Where(x => x.SourceEventId == sourceEventId).Select(x => x.UserId));
        ids = [.. ids.Except(already)];
        if (ids.Count == 0) return;

        db.Alerts.AddRange(ids.Select(id => new Alert { UserId = id, SourceEventId = sourceEventId, Kind = kind, Title = Short(title, 300)!, Body = Short(body, 300), Href = href }));
        db.QueueEvent(new AlertsAdded(ids));

        var choices = await db.EmailChoices.AsNoTracking().Where(x => ids.Contains(x.UserId)).ToDictionaryAsync(x => x.UserId, x => x.Kinds, ct);
        foreach (var id in ids)
        {
            var wants = choices.TryGetValue(id, out var picked) ? picked.Contains(kind) : EmailChoice.Default.Contains(kind);
            if (wants && await flags.IsEnabledAsync(Feature.Email, new(id, staff[id].Role), ct))
                db.QueueEvent(new EmailRequested(staff[id].Email, staff[id].Name, title, body ?? "", "Open the ticket", WebUrl(href)));
        }
    }

    public async Task EmailCustomerAsync(TicketSnapshot ticket, string subject, string body, string linkText, CancellationToken ct)
    {
        if (!await flags.IsEnabledAsync(Feature.Email, new(null, UserRole.Customer, ticket.CompanyId), ct)) return;
        if (await sender.Send(new GetTicketPeopleQuery(ticket.Id), ct) is not { } people) return;
        // Only offer the link to people who can sign in.
        var hasPortal = (await sender.Send(new GetPortalUsersQuery([ticket.CustomerId]), ct)).Any(x => x.IsActive);
        db.QueueEvent(new EmailRequested(people.Customer.Email, people.Customer.Name, subject, body,
            hasPortal ? linkText : null, hasPortal ? WebUrl($"/portal/tickets/{ticket.Id}") : null));
    }

    private static string? Short(string? text, int max) => text is { } t && t.Length > max ? t[..(max - 1)] + "…" : text;
}

/// <summary>Turns ticket events into alerts and emails.</summary>
internal class TicketAlerts(NotificationsDbContext db, AlertWriter alerts, ISender sender) :
    INotificationHandler<TicketCreated>, INotificationHandler<TicketChanged>, INotificationHandler<TicketReplied>,
    INotificationHandler<TicketDueSoon>, INotificationHandler<TicketOverdue>
{
    private static string Href(TicketEvent e) => $"/tickets/{e.Ticket.Id}";
    private static string Label(TicketEvent e) => $"#{e.Ticket.Number} {e.Ticket.Subject}";

    public Task Handle(TicketCreated e, CancellationToken ct) => Once(e, async () =>
    {
        if (e.Ticket.AssigneeId is { } person && person != e.ActorId)
            await alerts.AddAsync(e.EventId, [person], AlertKind.Assigned, $"You got a new ticket: {Label(e)}", null, Href(e), ct);
    }, ct);

    public Task Handle(TicketChanged e, CancellationToken ct) => Once(e, async () =>
    {
        if (e.Changed.Contains("AssigneeId") && e.Ticket.AssigneeId is { } person && person != e.ActorId)
            await alerts.AddAsync(e.EventId, [person], AlertKind.Assigned, $"You were assigned {Label(e)}", null, Href(e), ct);
        if (e.Changed.Contains("Status") && e.Ticket.Status == TicketStatus.Resolved)
            await alerts.EmailCustomerAsync(e.Ticket, $"Solved: {Label(e)}",
                "We've marked your ticket as resolved. If it isn't fixed, reply in the portal and we'll pick it up again. We'd also love to know how we did.",
                "See the ticket and rate our help", ct);
    }, ct);

    public Task Handle(TicketReplied e, CancellationToken ct) => Once(e, async () =>
    {
        var watchers = (await sender.Send(new GetTicketPeopleQuery(e.Ticket.Id), ct))?.WatcherIds ?? [];
        if (e.MentionedIds.Count > 0)
            await alerts.AddAsync(e.EventId, e.MentionedIds.Where(x => x != e.AuthorId), AlertKind.Mentioned, $"{e.AuthorName} mentioned you on {Label(e)}", e.Body, Href(e), ct);

        var followers = e.Ticket.AssigneeId is { } person ? watchers.Append(person) : watchers;
        await alerts.AddAsync(e.EventId, followers.Where(x => x != e.AuthorId), AlertKind.Replied,
            e.IsInternal ? $"{e.AuthorName} left a note on {Label(e)}" : $"{e.AuthorName} replied on {Label(e)}", e.Body, Href(e), ct);

        // Internal notes stop here. They must never go out in a customer email.
        if (e is { FromStaff: true, IsInternal: false })
            await alerts.EmailCustomerAsync(e.Ticket, $"New reply: {Label(e)}", $"{e.AuthorName} wrote:\n\n{e.Body}", "Reply in the portal", ct);
    }, ct);

    public Task Handle(TicketDueSoon e, CancellationToken ct) => Once(e, () => Deadline(e, "is due soon", ct), ct);
    public Task Handle(TicketOverdue e, CancellationToken ct) => Once(e, () => Deadline(e, "is overdue", ct), ct);

    private async Task Deadline(TicketEvent e, string what, CancellationToken ct)
    {
        // Nobody owns it yet, so tell the managers instead.
        var people = e.Ticket.AssigneeId is { } person
            ? [person]
            : (await sender.Send(new GetStaffQuery(), ct)).Where(x => x is { IsActive: true, Role: UserRole.Manager }).Select(x => x.Id).ToArray();
        await alerts.AddAsync(e.EventId, people, AlertKind.Due, $"{Label(e)} {what}", null, Href(e), ct);
    }

    private async Task Once(IntegrationEvent e, Func<Task> work, CancellationToken ct)
    {
        if (await db.AlreadyHandledAsync(e, nameof(TicketAlerts), ct)) return;
        await work();
        db.MarkHandled(e, nameof(TicketAlerts));
        await db.SaveChangesAsync(ct);
    }
}

internal class NotifyUsersHandler(NotificationsDbContext db, AlertWriter alerts) : IRequestHandler<NotifyUsersCommand>
{
    public async Task Handle(NotifyUsersCommand r, CancellationToken ct)
    {
        await alerts.AddAsync(r.SourceEventId, r.UserIds, AlertKind.Other, r.Title, r.Body, r.Href, ct);
        await db.SaveChangesAsync(ct);
    }
}
