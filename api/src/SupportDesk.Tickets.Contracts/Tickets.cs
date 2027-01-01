using Ardalis.Result;
using MediatR;
using SupportDesk.SharedKernel;

namespace SupportDesk.Tickets.Contracts;

public enum TicketStatus { New, Open, Pending, Resolved, Closed }
public enum TicketPriority { Low, Medium, High, Urgent }
public enum TicketChannel { Email, Chat, Phone, Web }
public enum TicketTab { All, Active, DueSoon, Overdue, Resolved }

/// <summary>Every way to narrow the ticket list. The list, board, calendar and exports all share it.</summary>
public record TicketFilter
{
    public TicketTab? Tab { get; init; }
    public string? Q { get; init; }
    public TicketStatus[]? Status { get; init; }
    public TicketPriority[]? Priority { get; init; }
    public TicketChannel[]? Channel { get; init; }

    /// <summary>Staff IDs, or "none" for unassigned, or "me".</summary>
    public string[]? Agent { get; init; }
    public Guid[]? Category { get; init; }
    public Guid[]? Team { get; init; }
    public string[]? Tag { get; init; }
    public Guid? CustomerId { get; init; }
    public DateTime? CreatedFrom { get; init; }
    public DateTime? CreatedTo { get; init; }
    public DateTime? DueFrom { get; init; }
    public DateTime? DueTo { get; init; }

    /// <summary>number, subject, customer, priority, status, created, updated or due. Add "-" in front for descending.</summary>
    public string? Sort { get; init; }
}

public record TicketSnapshot(
    Guid Id, long Number, string Subject, TicketStatus Status, TicketPriority Priority, TicketChannel Channel, Guid CategoryId,
    Guid CustomerId, Guid? CompanyId, Guid? AssigneeId, Guid? TeamId, IReadOnlyList<string> Tags);

// Events

public abstract record TicketEvent(TicketSnapshot Ticket) : IntegrationEvent;
public record TicketCreated(TicketSnapshot Ticket, Guid? ActorId) : TicketEvent(Ticket);

/// <param name="ByRule">True when an automation rule made the change, so rules don't set each other off.</param>
public record TicketChanged(TicketSnapshot Ticket, IReadOnlyList<string> Changed, Guid? ActorId, bool ByRule) : TicketEvent(Ticket);
public record TicketReplied(
    TicketSnapshot Ticket, Guid CommentId, Guid? AuthorId, string AuthorName, bool FromStaff, bool IsInternal,
    string Body, IReadOnlyList<Guid> MentionedIds) : TicketEvent(Ticket);
public record TicketDueSoon(TicketSnapshot Ticket) : TicketEvent(Ticket);
public record TicketOverdue(TicketSnapshot Ticket) : TicketEvent(Ticket);
public record TicketMerged(TicketSnapshot Ticket, Guid IntoTicketId) : TicketEvent(Ticket);

// Questions other modules can ask

/// <summary>The one check for who may see a ticket. Returns not found when the person can't, so IDs don't leak.</summary>
public record GetTicketAccessQuery(Guid TicketId) : IRequest<Result<TicketAccess>>;
public record TicketAccess(TicketSnapshot Ticket, bool IsCustomer);

public record GetCustomerCompanyQuery(Guid CustomerId) : IRequest<Guid?>;

/// <summary>The company this customer may see in full. Empty unless they're a company lead.</summary>
public record GetLeadCompanyQuery(Guid CustomerId) : IRequest<Guid?>;

public record TicketContact(string Name, string Email);
public record GetTicketPeopleQuery(Guid TicketId) : IRequest<TicketPeople?>;
public record TicketPeople(TicketContact Customer, IReadOnlyList<Guid> WatcherIds);

/// <summary>How many active tickets each person has right now.</summary>
public record GetAgentLoadQuery : IRequest<IReadOnlyDictionary<Guid, int>>;

public record TicketExportRow(
    long Number, string Subject, string Customer, string? Company, string Category, string? Assignee, TicketPriority Priority,
    TicketStatus Status, TicketChannel Channel, DateTime CreatedAtUtc, DateTime? UpdatedAtUtc, DateTime DueAtUtc, DateTime? ResolvedAtUtc, bool SlaMissed);
public record CountTicketsQuery(TicketFilter Filter) : IRequest<int>;
public record StreamTicketsQuery(TicketFilter Filter) : IStreamRequest<TicketExportRow>;

public record GetTicketNumbersQuery(DateTime FromUtc, DateTime ToUtc) : IRequest<TicketNumbers>;
public record StatusCount(TicketStatus Status, int Count);
public record GroupCount(string Name, int Count);
public record DayCount(DateOnly Date, int Created, int Resolved);

/// <summary>Resolution time leaves out time spent waiting on the customer.</summary>
public record AgentNumbers(Guid? AgentId, int Active, int Overdue, int Resolved, double? AverageResolveMinutes, double? AverageFirstReplyMinutes, int SlaMet);
public record CategoryNumbers(string Name, int Created, int Resolved, double? AverageResolveMinutes, int SlaMet);
public record PriorityNumbers(TicketPriority Priority, int Resolved, int SlaMet, double? AverageResolveMinutes, int TargetMinutes);
public record TicketNumbers(
    IReadOnlyList<StatusCount> ByStatus, int Overdue, int DueSoon, int Unassigned,
    int Created, int CreatedBefore, int Resolved, int ResolvedBefore,
    IReadOnlyList<AgentNumbers> Agents, IReadOnlyList<CategoryNumbers> Categories, IReadOnlyList<PriorityNumbers> Priorities,
    IReadOnlyList<GroupCount> Channels, IReadOnlyList<DayCount> Days);

// Things other modules can do

/// <summary>Applies an automation rule's changes. Setting the same values twice does nothing.</summary>
public record ApplyRuleActionsCommand(Guid TicketId, Guid? AssigneeId, Guid? TeamId, TicketPriority? Priority, IReadOnlyList<string> AddTags) : IRequest<Result>;
