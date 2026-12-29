using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Outbox;

namespace SupportDesk.SharedKernel.Data;

public static class SharedTables
{
    /// <summary>
    /// Lets a module write audit rows and outbox messages in the same transaction as its own data.
    /// Only one context creates each table. The rest just use it.
    /// </summary>
    public static void MapSharedTables(this ModelBuilder model, bool createAudit = false, bool createOutbox = false)
    {
        model.Entity<AuditTrail>(b =>
        {
            b.ToTable("audit_trails", "audit", t => { if (!createAudit) t.ExcludeFromMigrations(); });
            b.HasIndex(x => new { x.EntityName, x.EntityId });
            b.HasIndex(x => x.DateUtc);
            b.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            b.Property(x => x.EntityName).HasMaxLength(100);
            b.Property(x => x.EntityId).HasMaxLength(100);
            b.Property(x => x.OldValues).HasColumnType("jsonb");
            b.Property(x => x.NewValues).HasColumnType("jsonb");
        });

        model.Entity<OutboxMessage>(b =>
        {
            b.ToTable("messages", "outbox", t => { if (!createOutbox) t.ExcludeFromMigrations(); });
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Payload).HasColumnType("jsonb");
            b.HasIndex(x => x.NextTryAtUtc).HasFilter("processed_at_utc is null and parked_at_utc is null");
        });

        model.Entity<InboxRecord>(b =>
        {
            b.ToTable("handled", "outbox", t => { if (!createOutbox) t.ExcludeFromMigrations(); });
            b.HasKey(x => new { x.EventId, x.Handler });
            b.Property(x => x.Handler).HasMaxLength(200);
        });
    }
}
