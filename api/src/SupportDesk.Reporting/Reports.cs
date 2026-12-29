using Ardalis.Result;
using FluentValidation;
using MediatR;
using SupportDesk.Feedback.Contracts;
using SupportDesk.SharedKernel.Features;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Reporting;

internal record AgentReport(
    Guid? AgentId, string Name, int Active, int Overdue, int Resolved, double? AverageResolveMinutes, double? AverageFirstReplyMinutes, int SlaMet,
    double? Rating, int Ratings);

internal record MonthCount(string Month, int Created, int Resolved);

/// <summary>The "before" numbers cover the same length of time just before, so we can show the change.</summary>
internal record Report(
    DateTime FromUtc, DateTime ToUtc, int Created, int CreatedBefore, int Resolved, int ResolvedBefore, int SlaMet,
    double? AverageResolveMinutes, double? Rating, int Ratings,
    IReadOnlyList<AgentReport> Agents, IReadOnlyList<CategoryNumbers> Categories, IReadOnlyList<PriorityNumbers> Priorities,
    IReadOnlyList<GroupCount> Channels, IReadOnlyList<DayCount> Days);

internal record Dashboard(
    IReadOnlyList<StatusCount> ByStatus, int Active, int Overdue, int DueSoon, int Unassigned, Report Last30Days, IReadOnlyList<MonthCount> Months);

internal record GetDashboardQuery : IRequest<Dashboard>;
internal record GetReportQuery(DateTime? From, DateTime? To) : IRequest<Result<Report>>;

internal class GetReportValidator : AbstractValidator<GetReportQuery>
{
    public GetReportValidator()
    {
        RuleFor(x => x.To).GreaterThan(x => x.From).When(x => x.From is not null && x.To is not null).WithMessage("The end date must come after the start date.");
        RuleFor(x => x).Must(x => x.From is null || (x.To ?? DateTime.UtcNow) - x.From <= TimeSpan.FromDays(732)).WithMessage("Pick two years or less.");
    }
}

internal class ReportHandlers(ISender sender, TimeProvider clock, IFeatureFlagProvider flags) :
    IRequestHandler<GetDashboardQuery, Dashboard>, IRequestHandler<GetReportQuery, Result<Report>>
{
    public async Task<Dashboard> Handle(GetDashboardQuery request, CancellationToken ct)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var last30 = await sender.Send(new GetTicketNumbersQuery(now.AddDays(-30), now), ct);
        var firstMonth = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-11);
        var year = await sender.Send(new GetTicketNumbersQuery(firstMonth, now), ct);

        var months = Enumerable.Range(0, 12).Select(firstMonth.AddMonths).Select(m =>
        {
            var days = year.Days.Where(d => d.Date.Year == m.Year && d.Date.Month == m.Month).ToList();
            return new MonthCount(m.ToString("yyyy-MM"), days.Sum(x => x.Created), days.Sum(x => x.Resolved));
        });
        var active = last30.ByStatus.Where(x => x.Status is TicketStatus.New or TicketStatus.Open or TicketStatus.Pending).Sum(x => x.Count);
        return new Dashboard(last30.ByStatus, active, last30.Overdue, last30.DueSoon, last30.Unassigned,
            await BuildAsync(last30, now.AddDays(-30), now, ct), [.. months]);
    }

    public async Task<Result<Report>> Handle(GetReportQuery r, CancellationToken ct)
    {
        var to = (r.To ?? clock.GetUtcNow().UtcDateTime).ToUniversalTime();
        var from = r.From?.ToUniversalTime() ?? to.AddDays(-30);
        return await BuildAsync(await sender.Send(new GetTicketNumbersQuery(from, to), ct), from, to, ct);
    }

    private async Task<Report> BuildAsync(TicketNumbers n, DateTime from, DateTime to, CancellationToken ct)
    {
        var staff = (await sender.Send(new GetStaffQuery(), ct)).ToDictionary(x => x.Id);
        var ratings = await flags.IsEnabledAsync(Feature.Feedback, new(), ct) ? await sender.Send(new GetAgentRatingsQuery(from, to), ct) : [];

        // Active people show up even with nothing to do, so the workload view is complete.
        var ids = n.Agents.Select(x => x.AgentId).Union(staff.Values.Where(x => x.IsActive).Select(x => (Guid?)x.Id)).Union(ratings.Select(x => x.AgentId));
        var agents = ids.Select(id =>
        {
            var a = n.Agents.FirstOrDefault(x => x.AgentId == id) ?? new AgentNumbers(id, 0, 0, 0, null, null, 0);
            var rating = ratings.FirstOrDefault(x => x.AgentId == id);
            var name = id is null ? "Unassigned" : staff.GetValueOrDefault(id.Value)?.Name ?? "Someone who left";
            return new AgentReport(id, name, a.Active, a.Overdue, a.Resolved, a.AverageResolveMinutes, a.AverageFirstReplyMinutes, a.SlaMet, rating?.Average, rating?.Count ?? 0);
        }).OrderByDescending(x => x.Resolved).ThenByDescending(x => x.Active).ThenBy(x => x.Name).ToList();

        var rated = ratings.Sum(x => x.Count);
        var timed = n.Priorities.Where(x => x.AverageResolveMinutes is not null).ToList();
        return new Report(from, to, n.Created, n.CreatedBefore, n.Resolved, n.ResolvedBefore, n.Priorities.Sum(x => x.SlaMet),
            timed.Count > 0 ? timed.Sum(x => x.AverageResolveMinutes!.Value * x.Resolved) / timed.Sum(x => x.Resolved) : null,
            rated > 0 ? ratings.Sum(x => x.Average * x.Count) / rated : null, rated,
            agents, n.Categories, n.Priorities, n.Channels, n.Days);
    }
}
