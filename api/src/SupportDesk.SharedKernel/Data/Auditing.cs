using System.ComponentModel.DataAnnotations.Schema;

namespace SupportDesk.SharedKernel.Data;

/// <summary>Anything with this interface gets its dates filled in and its changes written to the audit trail.</summary>
public interface IAuditable
{
    DateTime CreatedAtUtc { get; set; }
    DateTime? UpdatedAtUtc { get; set; }
    string CreatedBy { get; set; }
    string? UpdatedBy { get; set; }
}

public abstract class AuditableEntity : IAuditable, IHasEvents
{
    private readonly List<IntegrationEvent> _events = [];

    public Guid Id { get; init; } = Guid.CreateVersion7();
    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public string CreatedBy { get; set; } = "";
    public string? UpdatedBy { get; set; }

    [NotMapped]
    public IReadOnlyCollection<IntegrationEvent> Events => _events;

    protected void Raise(IntegrationEvent e) => _events.Add(e);
    public void ClearEvents() => _events.Clear();
}

/// <summary>Keeps a property out of the audit trail: secrets, file bytes, or noise.</summary>
[AttributeUsage(AttributeTargets.Property)]
public sealed class NotAuditedAttribute : Attribute;

public enum TrailType { Create, Update, Delete }

public class AuditTrail
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid? UserId { get; init; }
    public string? UserName { get; init; }
    public TrailType Type { get; init; }
    public DateTime DateUtc { get; init; }
    public required string EntityName { get; init; }
    public required string EntityId { get; init; }
    public string[] ChangedColumns { get; init; } = [];

    /// <summary>JSON object of column name to value.</summary>
    public string OldValues { get; init; } = "{}";
    public string NewValues { get; init; } = "{}";
}
