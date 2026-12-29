using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.Notifications;

internal record AlertInfo(Guid Id, AlertKind Kind, string Title, string? Body, string Href, DateTime CreatedAtUtc, bool IsRead);
internal record AlertList(int Unread, IReadOnlyList<AlertInfo> Items);
internal record MarkReadBody(Guid[]? Ids);
internal record EmailChoiceBody(List<AlertKind> Kinds);

public sealed class NotificationsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddModuleDbContext<NotificationsDbContext>(config, "notifications");
        services.AddScoped<AlertWriter>();
        services.AddSingleton<IEmailSender, SmtpEmailSender>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/notifications").WithTags("Notifications").RequireAuthorization(Policies.Staff);

        g.MapGet("", async Task<AlertList> (NotificationsDbContext db, ICurrentUser user, CancellationToken ct) => new AlertList(
            await db.Alerts.CountAsync(x => x.UserId == user.Id && x.ReadAtUtc == null, ct),
            await db.Alerts.AsNoTracking().Where(x => x.UserId == user.Id).OrderByDescending(x => x.CreatedAtUtc).Take(50)
                .Select(x => new AlertInfo(x.Id, x.Kind, x.Title, x.Body, x.Href, x.CreatedAtUtc, x.ReadAtUtc != null)).ToListAsync(ct)));

        // No IDs means "mark them all".
        g.MapPost("/read", async (MarkReadBody body, NotificationsDbContext db, ICurrentUser user, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var mine = db.Alerts.Where(x => x.UserId == user.Id && x.ReadAtUtc == null);
            if (body.Ids is { } ids) mine = mine.Where(x => ids.Contains(x.Id));
            await mine.ExecuteUpdateAsync(s => s.SetProperty(x => x.ReadAtUtc, now), ct);
            return Results.NoContent();
        }).Produces(204);

        g.MapGet("/email-choices", async Task<IReadOnlyList<AlertKind>> (NotificationsDbContext db, ICurrentUser user, CancellationToken ct) =>
            (await db.EmailChoices.AsNoTracking().FirstOrDefaultAsync(x => x.UserId == user.Id, ct))?.Kinds ?? [.. EmailChoice.Default]);

        g.MapPut("/email-choices", async (EmailChoiceBody body, NotificationsDbContext db, ICurrentUser user, CancellationToken ct) =>
        {
            var choice = await db.EmailChoices.FirstOrDefaultAsync(x => x.UserId == user.Id, ct)
                ?? db.EmailChoices.Add(new EmailChoice { UserId = user.Id!.Value }).Entity;
            choice.Kinds = [.. (body.Kinds ?? []).Distinct()];
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).Produces(204);
    }
}
