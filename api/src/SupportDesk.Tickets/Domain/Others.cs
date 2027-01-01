using SupportDesk.SharedKernel.Data;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Tickets.Domain;

internal class Comment
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid TicketId { get; set; }
    public required string Body { get; init; }
    public Guid? AuthorId { get; init; }
    public required string AuthorName { get; init; }
    public bool FromStaff { get; init; }

    /// <summary>Staff only. Must never reach a customer.</summary>
    public bool IsInternal { get; init; }
    public DateTime CreatedAtUtc { get; init; }
}

internal class Company : AuditableEntity
{
    public required string Name { get; set; }
}

internal class Customer : AuditableEntity
{
    public required string Name { get; set; }
    public required string Email { get; set; }
    public string? Phone { get; set; }
    public Guid? CompanyId { get; set; }
    public Company? Company { get; set; }

    /// <summary>Leads see every ticket in their company, not just their own.</summary>
    public bool IsCompanyLead { get; set; }
}

internal class Category : AuditableEntity
{
    public required string Name { get; set; }
    public bool IsActive { get; set; } = true;
}

internal class SlaPolicy : AuditableEntity
{
    public TicketPriority Priority { get; init; }
    public int TargetMinutes { get; set; }
}

internal class Tag : AuditableEntity
{
    public required string Name { get; set; }
}

internal class SavedReply : AuditableEntity
{
    public required string Title { get; set; }
    public required string Body { get; set; }
}

internal class SavedView : AuditableEntity
{
    public required string Name { get; set; }

    /// <summary>The filter part of the list page's web address.</summary>
    public required string Query { get; set; }
    public Guid OwnerId { get; init; }
    public bool IsShared { get; set; }
}

internal class Watcher
{
    public Guid TicketId { get; init; }
    public Guid UserId { get; init; }
}

/// <summary>Two related tickets. Saved once, with the smaller ID first.</summary>
internal class TicketLink
{
    public Guid FirstId { get; init; }
    public Guid SecondId { get; init; }

    public static TicketLink Between(Guid a, Guid b) =>
        a.CompareTo(b) < 0 ? new() { FirstId = a, SecondId = b } : new() { FirstId = b, SecondId = a };
}
