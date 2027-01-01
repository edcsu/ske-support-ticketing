using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.Users.Domain;

internal class AppUser : IdentityUser<Guid>, IAuditable, IHasEvents
{
    private readonly List<IntegrationEvent> _events = [];

    public required string Name { get; set; }
    public UserRole Role { get; set; }
    public bool IsActive { get; set; } = true;
    public Guid? TeamId { get; set; }

    /// <summary>Set for portal users only. Points at the customer record in the Tickets module.</summary>
    public Guid? CustomerId { get; set; }

    public DateTime CreatedAtUtc { get; set; }
    public DateTime? UpdatedAtUtc { get; set; }
    public string CreatedBy { get; set; } = "";
    public string? UpdatedBy { get; set; }

    // Secrets and sign-in noise stay out of the audit trail.
    [NotAudited] public override string? PasswordHash { get; set; }
    [NotAudited] public override string? SecurityStamp { get; set; }
    [NotAudited] public override string? ConcurrencyStamp { get; set; } = Guid.NewGuid().ToString();
    [NotAudited] public override int AccessFailedCount { get; set; }
    [NotAudited] public override string? NormalizedEmail { get; set; }
    [NotAudited] public override string? NormalizedUserName { get; set; }

    [NotMapped] public IReadOnlyCollection<IntegrationEvent> Events => _events;
    public void Raise(IntegrationEvent e) => _events.Add(e);
    public void ClearEvents() => _events.Clear();
}

internal class Team : AuditableEntity
{
    public required string Name { get; set; }
}
