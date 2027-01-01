using MediatR;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SupportDesk.Notifications.Contracts;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Web;

/// <summary>
/// Tells open pages that something changed. Messages only carry IDs. The page then asks the API for the
/// details, so the normal access checks always apply.
/// </summary>
[Authorize]
public sealed class LiveHub(ISender sender) : Hub
{
    public const string Path = "/api/live";
    public const string Staff = "staff";
    public static string Person(Guid id) => $"person:{id}";
    public static string Customer(Guid id) => $"customer:{id}";
    public static string Company(Guid id) => $"company:{id}";

    public override async Task OnConnectedAsync()
    {
        // The usual ICurrentUser isn't reliable here, because a connection can outlive its first request.
        ICurrentUser user = new ClaimsUser(() => Context.User);
        if (user.Id is { } id) await Join(Person(id));
        if (user.IsStaff) await Join(Staff);
        if (user.CustomerId is { } customer)
        {
            await Join(Customer(customer));
            if (await sender.Send(new GetLeadCompanyQuery(customer), Context.ConnectionAborted) is { } company) await Join(Company(company));
        }
        await base.OnConnectedAsync();
    }

    private Task Join(string group) => Groups.AddToGroupAsync(Context.ConnectionId, group);
}

/// <summary>Passes events from the outbox on to open pages. A repeat only means one extra refresh.</summary>
public sealed class LiveUpdates(IHubContext<LiveHub> hub) :
    INotificationHandler<TicketCreated>, INotificationHandler<TicketChanged>, INotificationHandler<TicketReplied>,
    INotificationHandler<TicketDueSoon>, INotificationHandler<TicketOverdue>, INotificationHandler<TicketMerged>, INotificationHandler<AlertsAdded>
{
    public Task Handle(TicketCreated e, CancellationToken ct) => Tell(e, true, ct);
    public Task Handle(TicketChanged e, CancellationToken ct) => Tell(e, e.Changed.Contains("Status"), ct);
    // Customers must not even learn that an internal note was written.
    public Task Handle(TicketReplied e, CancellationToken ct) => Tell(e, !e.IsInternal, ct);
    public Task Handle(TicketDueSoon e, CancellationToken ct) => Tell(e, false, ct);
    public Task Handle(TicketOverdue e, CancellationToken ct) => Tell(e, false, ct);
    public Task Handle(TicketMerged e, CancellationToken ct) => Tell(e, true, ct);

    public Task Handle(AlertsAdded e, CancellationToken ct) =>
        hub.Clients.Groups([.. e.UserIds.Select(LiveHub.Person)]).SendAsync("alertsAdded", ct);

    private Task Tell(TicketEvent e, bool customerToo, CancellationToken ct)
    {
        List<string> groups = [LiveHub.Staff];
        if (customerToo)
        {
            groups.Add(LiveHub.Customer(e.Ticket.CustomerId));
            if (e.Ticket.CompanyId is { } company) groups.Add(LiveHub.Company(company));
        }
        return hub.Clients.Groups(groups).SendAsync("ticketChanged", e.Ticket.Id, ct);
    }
}
