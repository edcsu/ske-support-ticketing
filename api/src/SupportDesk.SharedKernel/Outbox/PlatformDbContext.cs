using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Data;

namespace SupportDesk.SharedKernel.Outbox;

/// <summary>Owns the outbox tables. The dispatcher is the only thing that reads them.</summary>
public sealed class PlatformDbContext(DbContextOptions<PlatformDbContext> options) : DbContext(options)
{
    public DbSet<OutboxMessage> Messages => Set<OutboxMessage>();
    public DbSet<InboxRecord> Handled => Set<InboxRecord>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema("outbox");
        model.MapSharedTables(createOutbox: true);
    }
}
