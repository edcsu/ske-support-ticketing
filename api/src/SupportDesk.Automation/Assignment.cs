using MediatR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Automation;

/// <summary>One way of choosing who gets a ticket.</summary>
internal interface IAssignmentStrategy
{
    Task<Guid> PickAsync(string group, IReadOnlyList<StaffMember> people, CancellationToken ct);
}

/// <summary>Everyone gets a ticket in turn.</summary>
internal class TakeTurns(AutomationDbContext db) : IAssignmentStrategy
{
    public async Task<Guid> PickAsync(string group, IReadOnlyList<StaffMember> people, CancellationToken ct)
    {
        var last = await db.Turns.FindAsync([group], ct);
        var order = people.OrderBy(x => x.Id).ToList();
        var next = order.Find(x => last is not null && x.Id.CompareTo(last.UserId) > 0) ?? order[0];
        if (last is null) db.Turns.Add(new LastTurn { Group = group, UserId = next.Id });
        else last.UserId = next.Id;
        return next.Id; // Saved together with the rest of the rule's work.
    }
}

/// <summary>Whoever has the fewest active tickets gets it.</summary>
internal class LeastBusy(ISender sender) : IAssignmentStrategy
{
    public async Task<Guid> PickAsync(string group, IReadOnlyList<StaffMember> people, CancellationToken ct)
    {
        var load = await sender.Send(new GetAgentLoadQuery(), ct);
        return people.OrderBy(x => load.GetValueOrDefault(x.Id)).ThenBy(x => x.Id).First().Id;
    }
}

/// <summary>Uses the feature flag to choose a strategy. Nothing else needs to know the flag exists.</summary>
internal class AssignmentPicker(IServiceProvider services, IFeatureFlagProvider flags, ISender sender, ILogger<AssignmentPicker> logger)
{
    public async Task<Guid?> PickAsync(TicketSnapshot ticket, CancellationToken ct)
    {
        var agents = (await sender.Send(new GetStaffQuery(), ct)).Where(x => x is { IsActive: true, Role: UserRole.Agent }).ToList();
        var inTeam = agents.Where(x => ticket.TeamId is not null && x.TeamId == ticket.TeamId).ToList();
        var people = ticket.TeamId is null ? agents : inTeam;
        if (people.Count == 0)
        {
            logger.LogWarning("Nobody is free to take ticket {Number}.", ticket.Number);
            return null;
        }
        var leastBusy = await flags.IsEnabledAsync(Feature.LeastBusyAssignment, new(CompanyId: ticket.CompanyId), ct);
        IAssignmentStrategy strategy = leastBusy ? services.GetRequiredService<LeastBusy>() : services.GetRequiredService<TakeTurns>();
        return await strategy.PickAsync(ticket.TeamId?.ToString() ?? "everyone", people, ct);
    }
}
