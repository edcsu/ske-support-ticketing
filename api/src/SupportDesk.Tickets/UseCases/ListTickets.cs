using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Tickets.UseCases;

internal record TicketRow(
    Guid Id, long Number, string Subject, Guid CustomerId, string Customer, string? Company, string Category,
    TicketPriority Priority, TicketStatus Status, TicketChannel Channel, Guid? AssigneeId, string? Assignee, Guid? TeamId,
    IReadOnlyList<string> Tags, DateTime CreatedAtUtc, DateTime UpdatedAtUtc, DateTime DueAtUtc, DateTime DueSoonAtUtc, DateTime? PausedAtUtc);

internal record TabCounts(int All, int Active, int DueSoon, int Overdue, int Resolved);
internal record TicketPage(IReadOnlyList<TicketRow> Items, int Total, int Page, int PageSize, TabCounts Counts);

internal record ListTicketsQuery(TicketFilter Filter, int Page, int PageSize) : IRequest<TicketPage>;

internal class ListTicketsHandler(TicketScope scope, ICurrentUser user, ISender sender, TimeProvider clock)
    : IRequestHandler<ListTicketsQuery, TicketPage>
{
    public async Task<TicketPage> Handle(ListTicketsQuery request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var pageSize = Math.Clamp(request.PageSize, 1, 200);
        var page = Math.Max(1, request.Page);

        var matching = (await scope.VisibleAsync(ct)).AsNoTracking().Matching(request.Filter, user.Id);
        Task<int> Count(TicketTab tab) => matching.InTab(tab, now).CountAsync(ct);
        var counts = new TabCounts(await Count(TicketTab.All), await Count(TicketTab.Active), await Count(TicketTab.DueSoon),
            await Count(TicketTab.Overdue), await Count(TicketTab.Resolved));

        var tab = request.Filter.Tab ?? TicketTab.All;
        var rows = await matching.InTab(tab, now).SortedBy(request.Filter.Sort)
            .Skip((page - 1) * pageSize).Take(pageSize)
            .Select(x => new TicketRow(
                x.Id, x.Number, x.Subject, x.CustomerId, x.Customer!.Name, x.Company!.Name, x.Category!.Name, x.Priority, x.Status, x.Channel,
                x.AssigneeId, null, x.TeamId, x.Tags, x.CreatedAtUtc, x.UpdatedAtUtc ?? x.CreatedAtUtc, x.DueAtUtc, x.DueSoonAtUtc, x.PausedAtUtc))
            .ToListAsync(ct);

        var names = (await sender.Send(new GetStaffQuery(), ct)).ToDictionary(x => x.Id, x => x.Name);
        var total = tab switch
        {
            TicketTab.Active => counts.Active,
            TicketTab.DueSoon => counts.DueSoon,
            TicketTab.Overdue => counts.Overdue,
            TicketTab.Resolved => counts.Resolved,
            _ => counts.All
        };
        return new TicketPage(
            [.. rows.Select(x => x.AssigneeId is { } id ? x with { Assignee = names.GetValueOrDefault(id) } : x)], total, page, pageSize, counts);
    }
}

internal class CountTicketsHandler(TicketScope scope, ICurrentUser user, TimeProvider clock) : IRequestHandler<CountTicketsQuery, int>
{
    public async Task<int> Handle(CountTicketsQuery request, CancellationToken ct) =>
        await (await scope.VisibleAsync(ct)).Matching(request.Filter, user.Id)
            .InTab(request.Filter.Tab ?? TicketTab.All, clock.GetUtcNow().UtcDateTime).CountAsync(ct);
}

/// <summary>Reads tickets one at a time, so a big export doesn't fill up memory.</summary>
internal class StreamTicketsHandler(TicketScope scope, ICurrentUser user, ISender sender, TimeProvider clock)
    : IStreamRequestHandler<StreamTicketsQuery, TicketExportRow>
{
    public async IAsyncEnumerable<TicketExportRow> Handle(StreamTicketsQuery request, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var names = (await sender.Send(new GetStaffQuery(), ct)).ToDictionary(x => x.Id, x => x.Name);
        var rows = (await scope.VisibleAsync(ct)).AsNoTracking().Matching(request.Filter, user.Id)
            .InTab(request.Filter.Tab ?? TicketTab.All, now).SortedBy(request.Filter.Sort)
            .Select(x => new { Ticket = x, Customer = x.Customer!.Name, Company = x.Company!.Name, Category = x.Category!.Name });

        await foreach (var x in rows.AsAsyncEnumerable().WithCancellation(ct))
        {
            var t = x.Ticket;
            yield return new TicketExportRow(t.Number, t.Subject, x.Customer, x.Company, x.Category,
                t.AssigneeId is { } id ? names.GetValueOrDefault(id) : null, t.Priority, t.Status, t.Channel,
                t.CreatedAtUtc, t.UpdatedAtUtc, t.DueAtUtc, t.ResolvedAtUtc, (t.PausedAtUtc ?? now) > t.DueAtUtc);
        }
    }
}
