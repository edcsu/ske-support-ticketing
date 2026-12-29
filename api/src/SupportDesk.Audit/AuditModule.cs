using System.Text.Json;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Outbox;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.Audit;

/// <summary>Owns the audit table. Other modules write to it through the shared save interceptor.</summary>
internal class AuditDbContext(DbContextOptions<AuditDbContext> options) : DbContext(options)
{
    public DbSet<AuditTrail> Trails => Set<AuditTrail>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("audit");
        model.MapSharedTables(createAudit: true);
    }
}

internal record AuditEntry(
    Guid Id, string? UserName, TrailType Type, DateTime DateUtc, string EntityName, string EntityId, string[] ChangedColumns,
    Dictionary<string, JsonElement> OldValues, Dictionary<string, JsonElement> NewValues);

internal record ListAuditQuery(string? Entity, string? EntityId, Guid? UserId, DateTime? From, DateTime? To, int? Page) : IRequest<Paged<AuditEntry>>;

internal class ListAuditHandler(AuditDbContext db) : IRequestHandler<ListAuditQuery, Paged<AuditEntry>>
{
    private const int PageSize = 30;

    public async Task<Paged<AuditEntry>> Handle(ListAuditQuery q, CancellationToken ct)
    {
        var rows = db.Trails.AsNoTracking();
        if (!string.IsNullOrEmpty(q.Entity)) rows = rows.Where(x => x.EntityName == q.Entity);
        if (!string.IsNullOrEmpty(q.EntityId)) rows = rows.Where(x => x.EntityId == q.EntityId);
        if (q.UserId is { } user) rows = rows.Where(x => x.UserId == user);
        if (q.From is { } from) rows = rows.Where(x => x.DateUtc >= from.ToUniversalTime());
        if (q.To is { } to) rows = rows.Where(x => x.DateUtc < to.ToUniversalTime());

        var page = Math.Max(1, q.Page ?? 1);
        var items = await rows.OrderByDescending(x => x.DateUtc).ThenByDescending(x => x.Id)
            .Skip((page - 1) * PageSize).Take(PageSize).ToListAsync(ct);
        return new Paged<AuditEntry>([.. items.Select(x => new AuditEntry(
            x.Id, x.UserName, x.Type, x.DateUtc, x.EntityName, x.EntityId, x.ChangedColumns, Read(x.OldValues), Read(x.NewValues)))],
            await rows.CountAsync(ct), page, PageSize);
    }

    private static Dictionary<string, JsonElement> Read(string json) => JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json)!;
}

internal record ParkedMessage(Guid Id, string Type, DateTime OccurredAtUtc, int Attempts, string? LastError);
internal record PendingMessages(int Waiting, IReadOnlyList<ParkedMessage> Parked);

public sealed class AuditModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config) =>
        services.AddModuleDbContext<AuditDbContext>(config, "audit");

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tickets/{id:guid}/activity", (Guid id, int? page, ISender sender, CancellationToken ct) =>
                sender.Send(new ListAuditQuery("Ticket", id.ToString(), null, null, null, page), ct))
            .WithTags("Tickets").RequireAuthorization(Policies.Staff);

        var admin = app.MapGroup("/api/admin").WithTags("Admin: audit").RequireAuthorization(Policies.Admin);
        admin.MapGet("/audit", ([AsParameters] ListAuditQuery query, ISender sender, CancellationToken ct) => sender.Send(query, ct));

        admin.MapGet("/outbox", async Task<PendingMessages> (PlatformDbContext db, CancellationToken ct) => new PendingMessages(
            await db.Messages.CountAsync(x => x.ProcessedAtUtc == null && x.ParkedAtUtc == null, ct),
            await db.Messages.AsNoTracking().Where(x => x.ParkedAtUtc != null).OrderByDescending(x => x.ParkedAtUtc).Take(100)
                .Select(x => new ParkedMessage(x.Id, x.Type, x.OccurredAtUtc, x.Attempts, x.LastError)).ToListAsync(ct)));

        admin.MapPost("/outbox/{id:guid}/retry", async (Guid id, PlatformDbContext db, CancellationToken ct) =>
        {
            var now = DateTime.UtcNow;
            var found = await db.Messages.Where(x => x.Id == id && x.ParkedAtUtc != null).ExecuteUpdateAsync(s => s
                .SetProperty(x => x.ParkedAtUtc, (DateTime?)null).SetProperty(x => x.Attempts, 0).SetProperty(x => x.NextTryAtUtc, now), ct);
            return found == 0 ? Results.NotFound() : Results.NoContent();
        });
    }
}
