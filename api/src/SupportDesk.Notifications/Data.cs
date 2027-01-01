using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;

namespace SupportDesk.Notifications;

internal enum AlertKind { Assigned, Mentioned, Replied, Due, Other }

internal class Alert
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid UserId { get; init; }

    /// <summary>The event behind it. One event can alert each person only once.</summary>
    public Guid SourceEventId { get; init; }
    public AlertKind Kind { get; init; }
    public required string Title { get; init; }
    public string? Body { get; init; }
    public required string Href { get; init; }
    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;
    public DateTime? ReadAtUtc { get; set; }
}

/// <summary>Which alerts someone also wants by email. The bell always shows all of them.</summary>
internal class EmailChoice
{
    public static readonly AlertKind[] Default = [AlertKind.Assigned, AlertKind.Mentioned, AlertKind.Due];

    public Guid UserId { get; init; }
    public List<AlertKind> Kinds { get; set; } = [.. Default];
}

/// <summary>An email waiting to go out. It has its own event, so a mail server problem only retries the email.</summary>
internal record EmailRequested(string To, string ToName, string Subject, string Body, string? LinkText, string? Link) : IntegrationEvent;

internal class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : ModuleDbContext(options, "notifications")
{
    public DbSet<Alert> Alerts => Set<Alert>();
    public DbSet<EmailChoice> EmailChoices => Set<EmailChoice>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<Alert>(b =>
        {
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Title).HasMaxLength(300);
            b.Property(x => x.Body).HasMaxLength(500);
            b.Property(x => x.Href).HasMaxLength(300);
            b.HasIndex(x => new { x.SourceEventId, x.UserId }).IsUnique();
            b.HasIndex(x => new { x.UserId, x.CreatedAtUtc });
        });
        model.Entity<EmailChoice>(b =>
        {
            b.HasKey(x => x.UserId);
            b.Property(x => x.Kinds).AsJson();
        });
    }
}
