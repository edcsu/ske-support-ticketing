using Ardalis.Result;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NetEscapades.AspNetCore.SecurityHeaders;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Security;
using SupportDesk.SharedKernel.Web;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Reporting;

internal enum ReportName { Agents, Categories, Sla, Volume }

public sealed class ReportingModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton<IExportWriter, CsvWriterForExports>();
        services.AddSingleton<IExportWriter, XlsxWriterForExports>();
        services.AddSingleton<IExportWriter, PdfWriterForExports>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/dashboard", (ISender sender, CancellationToken ct) => sender.Send(new GetDashboardQuery(), ct))
            .WithTags("Reports").RequireAuthorization(Policies.Staff);

        app.MapGet("/api/reports", async (DateTime? from, DateTime? to, ISender sender, CancellationToken ct) =>
                (await sender.Send(new GetReportQuery(from, to), ct)).ToApi())
            .WithTags("Reports").RequireAuthorization(Policies.Manager).Produces<Report>();

        app.MapGet("/api/reports/{name}/export", async (string name, string format, DateTime? from, DateTime? to, ISender sender, IEnumerable<IExportWriter> writers, CancellationToken ct) =>
            {
                if (!Enum.TryParse<ReportName>(name, ignoreCase: true, out var which)) return Results.Problem(statusCode: 404, title: "Not found");
                if (Read(format) is not { } type) return UnknownFormat();
                var report = await sender.Send(new GetReportQuery(from, to), ct);
                return report.IsSuccess ? Send(TableFor(which, report.Value), type, $"{which.ToString().ToLowerInvariant()}-report", writers) : report.ToApi();
            })
            .WithTags("Reports").RequireAuthorization(Policies.Manager).RequireRateLimiting(RateLimits.Exports).WithSecurityHeadersPolicy(HeaderPolicies.Download);

        app.MapGet("/api/tickets/export", async ([AsParameters] TicketFilter filter, string format, ISender sender, IEnumerable<IExportWriter> writers, CancellationToken ct) =>
            {
                if (Read(format) is not { } type) return UnknownFormat();
                var count = await sender.Send(new CountTicketsQuery(filter), ct);
                if (type == ExportFormat.Pdf && count > PdfWriterForExports.MaxRows)
                    return Result.Error($"That's {count:N0} tickets. A PDF holds up to {PdfWriterForExports.MaxRows:N0}. Narrow it down, or pick Excel or CSV.").ToApi();
                return Send(TableFor(sender.CreateStream(new StreamTicketsQuery(filter), ct), count), type, "tickets", writers);
            })
            .WithTags("Tickets").RequireAuthorization(Policies.Staff).RequireRateLimiting(RateLimits.Exports).WithSecurityHeadersPolicy(HeaderPolicies.Download);
    }

    private static ExportFormat? Read(string format) => Enum.TryParse<ExportFormat>(format, ignoreCase: true, out var type) && Enum.IsDefined(type) ? type : null;
    private static Microsoft.AspNetCore.Http.IResult UnknownFormat() => Results.Problem(statusCode: 400, title: "Pick pdf, xlsx or csv");

    private static Microsoft.AspNetCore.Http.IResult Send(ExportTable table, ExportFormat format, string name, IEnumerable<IExportWriter> writers)
    {
        var writer = writers.First(x => x.Format == format);
        var fileName = $"{name}-{DateTime.UtcNow:yyyy-MM-dd}.{format.ToString().ToLowerInvariant()}";
        return new FileExport(table, writer, fileName);
    }

    private static ExportTable TableFor(IAsyncEnumerable<TicketExportRow> tickets, int count) => new(
        "Tickets", $"{count:N0} tickets. Times are in UTC. Made on {DateTime.UtcNow:d MMMM yyyy}.",
        [
            new("ID", 9), new("Subject", 32), new("Customer", 18), new("Company", 18), new("Category", 16), new("Assigned to", 16), new("Priority", 11),
            new("Status", 11), new("Channel", 11), new("Created", 16), new("Updated", 16), new("Due", 16), new("Resolved", 16), new("Late", 7)
        ],
        tickets.Select(x => new object?[]
        {
            x.Number, x.Subject, x.Customer, x.Company, x.Category, x.Assignee ?? "Unassigned", x.Priority, x.Status, x.Channel,
            x.CreatedAtUtc, x.UpdatedAtUtc, x.DueAtUtc, x.ResolvedAtUtc, x.SlaMissed ? "Yes" : "No"
        }));

    private static ExportTable TableFor(ReportName name, Report r)
    {
        var dates = $"{r.FromUtc:d MMM yyyy} to {r.ToUtc:d MMM yyyy}, in UTC.";
        return name switch
        {
            ReportName.Agents => new("Agent performance", dates,
                [new("Agent", 22), new("Active now", 12), new("Overdue now", 12), new("Resolved", 12), new("Hours to resolve", 16), new("Hours to first reply", 18), new("On time %", 12), new("Rating", 10), new("Ratings", 10)],
                Rows(r.Agents.Select(x => new object?[] { x.Name, x.Active, x.Overdue, x.Resolved, Hours(x.AverageResolveMinutes), Hours(x.AverageFirstReplyMinutes), Percent(x.SlaMet, x.Resolved), Round(x.Rating), x.Ratings }))),
            ReportName.Categories => new("Categories", dates,
                [new("Category", 24), new("Created", 12), new("Resolved", 12), new("Hours to resolve", 16), new("On time %", 12)],
                Rows(r.Categories.Select(x => new object?[] { x.Name, x.Created, x.Resolved, Hours(x.AverageResolveMinutes), Percent(x.SlaMet, x.Resolved) }))),
            ReportName.Sla => new("On-time results", dates,
                [new("Priority", 16), new("Target hours", 14), new("Resolved", 12), new("On time", 12), new("On time %", 12), new("Hours to resolve", 16)],
                Rows(r.Priorities.Select(x => new object?[] { x.Priority, x.TargetMinutes / 60.0, x.Resolved, x.SlaMet, Percent(x.SlaMet, x.Resolved), Hours(x.AverageResolveMinutes) }))),
            _ => new("Tickets per day", dates, [new("Day", 14), new("Created", 12), new("Resolved", 12)],
                Rows(r.Days.Select(x => new object?[] { x.Date.ToString("yyyy-MM-dd"), x.Created, x.Resolved })))
        };
    }

    private static IAsyncEnumerable<object?[]> Rows(IEnumerable<object?[]> rows) => rows.ToAsyncEnumerable();
    private static double? Hours(double? minutes) => Round(minutes / 60);
    private static double? Round(double? value) => value is { } v ? Math.Round(v, 1) : null;
    private static double? Percent(int part, int all) => all == 0 ? null : Math.Round(100.0 * part / all, 1);
}

internal class FileExport(ExportTable table, IExportWriter writer, string fileName) : Microsoft.AspNetCore.Http.IResult
{
    public Task ExecuteAsync(HttpContext http)
    {
        // The zip code inside .NET finishes an Excel file with a few tiny blocking writes. Allow that here only.
        if (http.Features.Get<IHttpBodyControlFeature>() is { } body) body.AllowSynchronousIO = true;
        http.Response.ContentType = writer.ContentType;
        http.Response.Headers.ContentDisposition = $"attachment; filename=\"{fileName}\"";
        return writer.WriteAsync(table, http.Response.Body, http.RequestAborted);
    }
}
