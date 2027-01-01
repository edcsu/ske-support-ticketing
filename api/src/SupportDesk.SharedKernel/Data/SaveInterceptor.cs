using System.Reflection;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;
using SupportDesk.SharedKernel.Outbox;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.SharedKernel.Data;

/// <summary>
/// Runs just before every save. Fills in who and when, writes the audit trail, and moves events
/// into the outbox. It all goes in the same transaction as the change itself.
/// </summary>
public sealed class SaveInterceptor(ICurrentUser user, TimeProvider clock) : SaveChangesInterceptor
{
    private const string System = "system";

    private static readonly HashSet<string> BookkeepingColumns =
        [nameof(IAuditable.CreatedAtUtc), nameof(IAuditable.CreatedBy), nameof(IAuditable.UpdatedAtUtc), nameof(IAuditable.UpdatedBy)];

    public override InterceptionResult<int> SavingChanges(DbContextEventData e, InterceptionResult<int> result)
    {
        Prepare(e.Context!);
        return result;
    }

    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData e, InterceptionResult<int> result, CancellationToken ct = default)
    {
        Prepare(e.Context!);
        return ValueTask.FromResult(result);
    }

    private void Prepare(DbContext db)
    {
        var now = clock.GetUtcNow().UtcDateTime;
        var who = user.Id?.ToString() ?? System;

        db.ChangeTracker.DetectChanges();
        var changed = db.ChangeTracker.Entries<IAuditable>()
            .Where(x => x.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        foreach (var entry in changed)
        {
            // Sample data sets its own dates, so only fill in what's missing.
            if (entry.State == EntityState.Added)
            {
                if (entry.Entity.CreatedAtUtc == default) entry.Entity.CreatedAtUtc = now;
                if (string.IsNullOrEmpty(entry.Entity.CreatedBy)) entry.Entity.CreatedBy = who;
            }
            // Hidden columns are bookkeeping, so changing only those doesn't count as an update.
            else if (entry.State == EntityState.Modified && entry.Properties.Any(p => p.IsModified && !IsHidden(p)))
            {
                entry.Entity.UpdatedAtUtc = now;
                entry.Entity.UpdatedBy = who;
            }

            if (BuildTrail(entry, now) is { } trail) db.Add(trail);
        }

        foreach (var source in db.ChangeTracker.Entries<IHasEvents>().Select(x => x.Entity).ToList())
        {
            foreach (var e in source.Events) db.Add(OutboxMessage.From(e, now));
            source.ClearEvents();
        }
        // Events queued by hand get the same time as the rest of the save.
        foreach (var message in db.ChangeTracker.Entries<OutboxMessage>().Where(x => x.State == EntityState.Added))
        {
            message.Property(x => x.OccurredAtUtc).CurrentValue = now;
            message.Property(x => x.NextTryAtUtc).CurrentValue = now;
        }
    }

    private AuditTrail? BuildTrail(EntityEntry<IAuditable> entry, DateTime now)
    {
        var type = entry.State switch
        {
            EntityState.Added => TrailType.Create,
            EntityState.Deleted => TrailType.Delete,
            _ => TrailType.Update
        };
        var before = new Dictionary<string, object?>();
        var after = new Dictionary<string, object?>();

        foreach (var property in entry.Properties)
        {
            var name = property.Metadata.Name;
            if (property.Metadata.IsPrimaryKey() || BookkeepingColumns.Contains(name) || IsHidden(property)) continue;

            if (type == TrailType.Update && !(property.IsModified && !Equals(property.OriginalValue, property.CurrentValue))) continue;
            if (type != TrailType.Create) before[name] = property.OriginalValue;
            if (type != TrailType.Delete) after[name] = property.CurrentValue;
        }

        // Nothing worth recording, for example only a hidden column changed.
        if (type == TrailType.Update && after.Count == 0) return null;

        return new AuditTrail
        {
            UserId = user.Id,
            UserName = user.Name,
            Type = type,
            DateUtc = now,
            EntityName = entry.Metadata.ClrType.Name,
            EntityId = string.Join(',', entry.Properties.Where(p => p.Metadata.IsPrimaryKey()).Select(p => p.CurrentValue)),
            ChangedColumns = type == TrailType.Update ? [.. after.Keys] : [],
            OldValues = ToJson(before),
            NewValues = ToJson(after)
        };
    }

    private static bool IsHidden(PropertyEntry property) =>
        property.Metadata.IsConcurrencyToken ||
        property.Metadata.PropertyInfo?.GetCustomAttribute<NotAuditedAttribute>() is not null;

    // Enums read better by name. Everything else is stored as is.
    private static string ToJson(Dictionary<string, object?> values) =>
        JsonSerializer.Serialize(values.ToDictionary(x => x.Key, x => x.Value is Enum e ? e.ToString() : x.Value));
}
