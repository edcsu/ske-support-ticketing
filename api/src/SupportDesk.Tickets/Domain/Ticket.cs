using System.ComponentModel.DataAnnotations.Schema;
using Ardalis.Result;
using SupportDesk.SharedKernel.Data;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Tickets.Domain;

internal class Ticket : AuditableEntity
{
    public const int MaxSubject = 200;
    public const int MaxBody = 20_000;

    private Ticket() { }

    public long Number { get; private init; }
    public string Subject { get; private set; } = "";
    public string Description { get; private set; } = "";
    public Guid CustomerId { get; private set; }
    public Customer? Customer { get; private set; }

    /// <summary>Copied from the customer when the ticket is made, so company leads keep seeing it.</summary>
    public Guid? CompanyId { get; private set; }
    public Company? Company { get; private set; }
    public Guid CategoryId { get; private set; }
    public Category? Category { get; private set; }
    public TicketPriority Priority { get; private set; }
    public TicketChannel Channel { get; private set; }
    public TicketStatus Status { get; private set; } = TicketStatus.New;
    public Guid? AssigneeId { get; private set; }
    public Guid? TeamId { get; private set; }
    public List<string> Tags { get; private set; } = [];

    // SLA. The clock runs only while the ticket is New or Open.
    [NotAudited] public int TargetMinutes { get; private set; }
    [NotAudited] public DateTime DueAtUtc { get; private set; }
    [NotAudited] public DateTime DueSoonAtUtc { get; private set; }
    [NotAudited] public DateTime? PausedAtUtc { get; private set; }
    [NotAudited] public double PausedMinutes { get; private set; }
    [NotAudited] public bool DueSoonRaised { get; private set; }
    [NotAudited] public bool OverdueRaised { get; private set; }

    [NotAudited] public DateTime? FirstReplyAtUtc { get; private set; }
    [NotAudited] public DateTime? ResolvedAtUtc { get; private set; }
    [NotAudited] public DateTime? ClosedAtUtc { get; private set; }
    public Guid? MergedIntoId { get; private set; }

    /// <summary>Changes on every save. Used to spot two people editing at once.</summary>
    [NotAudited] public uint Version { get; private set; }

    [NotMapped] public bool IsActive => Status is TicketStatus.New or TicketStatus.Open or TicketStatus.Pending;

    public static Ticket Create(
        long number, string subject, string description, Customer customer, Guid categoryId, TicketPriority priority,
        TicketChannel channel, Guid? assigneeId, Guid? teamId, IEnumerable<string> tags, int targetMinutes, Guid? actorId, DateTime now)
    {
        var ticket = new Ticket
        {
            Number = number, Subject = subject.Trim(), Description = description.Trim(),
            CustomerId = customer.Id, CompanyId = customer.CompanyId, CategoryId = categoryId, Priority = priority, Channel = channel,
            AssigneeId = assigneeId, TeamId = teamId, Tags = CleanTags(tags), CreatedAtUtc = now, TargetMinutes = targetMinutes
        };
        ticket.SetDueDates();
        ticket.Raise(new TicketCreated(ticket.Snapshot(), actorId));
        return ticket;
    }

    public static bool CanMove(TicketStatus from, TicketStatus to) => (from, to) switch
    {
        (TicketStatus.New, TicketStatus.Open) => true,
        (TicketStatus.Open, TicketStatus.Pending or TicketStatus.Resolved) => true,
        (TicketStatus.Pending, TicketStatus.Open) => true,
        (TicketStatus.Resolved, TicketStatus.Closed or TicketStatus.Open) => true,
        (TicketStatus.Closed, TicketStatus.Open) => true,
        _ => false
    };

    public Result MoveTo(TicketStatus to, Guid? actorId, DateTime now)
    {
        if (to == Status) return Result.Success();
        if (MergedIntoId is not null) return Result.Error("This ticket was merged into another one.");
        if (!CanMove(Status, to)) return Result.Error($"A {Status} ticket can't go straight to {to}.");
        SetStatus(to, now);
        RaiseChanged([nameof(Status)], actorId);
        return Result.Success();
    }

    private void SetStatus(TicketStatus to, DateTime now)
    {
        Status = to;
        if (to is TicketStatus.New or TicketStatus.Open) ResumeClock(now);
        else PausedAtUtc ??= now;

        ResolvedAtUtc = to switch
        {
            TicketStatus.Resolved => now,
            TicketStatus.Closed => ResolvedAtUtc ?? now,
            _ => null
        };
        ClosedAtUtc = to == TicketStatus.Closed ? now : null;
    }

    private void ResumeClock(DateTime now)
    {
        if (PausedAtUtc is not { } pausedAt) return;
        PausedMinutes += (now - pausedAt).TotalMinutes;
        PausedAtUtc = null;
        SetDueDates();
    }

    /// <summary>Due soon means the last quarter of the allowed time.</summary>
    private void SetDueDates()
    {
        DueAtUtc = CreatedAtUtc.AddMinutes(TargetMinutes + PausedMinutes);
        DueSoonAtUtc = DueAtUtc.AddMinutes(-TargetMinutes / 4.0);
    }

    public void Assign(Guid? assigneeId, Guid? teamId, Guid? actorId, bool byRule = false)
    {
        var changed = new List<string>();
        if (AssigneeId != assigneeId) { AssigneeId = assigneeId; changed.Add(nameof(AssigneeId)); }
        if (TeamId != teamId) { TeamId = teamId; changed.Add(nameof(TeamId)); }
        if (changed.Count > 0) RaiseChanged(changed, actorId, byRule);
    }

    public void SetPriority(TicketPriority priority, int targetMinutes, Guid? actorId, DateTime now, bool byRule = false)
    {
        if (Priority == priority) return;
        Priority = priority;
        TargetMinutes = targetMinutes;
        SetDueDates();
        // The deadline moved, so warn again if the new one comes up.
        DueSoonRaised = now >= DueSoonAtUtc && DueSoonRaised;
        OverdueRaised = now >= DueAtUtc && OverdueRaised;
        RaiseChanged([nameof(Priority)], actorId, byRule);
    }

    public void SetTags(IEnumerable<string> tags, Guid? actorId, bool byRule = false)
    {
        var clean = CleanTags(tags);
        if (clean.SequenceEqual(Tags)) return;
        Tags = clean;
        RaiseChanged([nameof(Tags)], actorId, byRule);
    }

    public void Edit(string subject, string description, Customer customer, Guid categoryId, TicketChannel channel, Guid? actorId)
    {
        var changed = new List<string>();
        if (Subject != subject.Trim()) { Subject = subject.Trim(); changed.Add(nameof(Subject)); }
        if (Description != description.Trim()) { Description = description.Trim(); changed.Add(nameof(Description)); }
        if (CustomerId != customer.Id) { CustomerId = customer.Id; CompanyId = customer.CompanyId; changed.Add(nameof(CustomerId)); }
        if (CategoryId != categoryId) { CategoryId = categoryId; changed.Add(nameof(CategoryId)); }
        if (Channel != channel) { Channel = channel; changed.Add(nameof(Channel)); }
        if (changed.Count > 0) RaiseChanged(changed, actorId);
    }

    /// <summary>Adds a public reply or an internal note. A customer's reply brings a waiting ticket back to Open.</summary>
    public Result<Comment> Reply(string body, Guid? authorId, string authorName, bool fromStaff, bool isInternal, IReadOnlyList<Guid> mentions, DateTime now)
    {
        if (MergedIntoId is not null) return Result.Error("This ticket was merged into another one. Please reply there.");
        if (Status == TicketStatus.Closed && !isInternal) return Result.Error("This ticket is closed. Reopen it, or start a new one.");

        if (!fromStaff && (Status is TicketStatus.Pending or TicketStatus.Resolved))
        {
            SetStatus(TicketStatus.Open, now);
            RaiseChanged([nameof(Status)], authorId);
        }
        if (fromStaff && !isInternal) FirstReplyAtUtc ??= now;

        var comment = new Comment
        {
            TicketId = Id, Body = body.Trim(), AuthorId = authorId, AuthorName = authorName,
            FromStaff = fromStaff, IsInternal = isInternal && fromStaff, CreatedAtUtc = now
        };
        UpdatedAtUtc = now;
        Raise(new TicketReplied(Snapshot(), comment.Id, authorId, authorName, fromStaff, comment.IsInternal, comment.Body, mentions));
        return comment;
    }

    public Result MergeInto(Ticket target, Guid? actorId, DateTime now)
    {
        if (target.Id == Id) return Result.Error("A ticket can't be merged into itself.");
        if (target.CustomerId != CustomerId) return Result.Error("Only tickets from the same customer can be merged.");
        if (MergedIntoId is not null || target.MergedIntoId is not null) return Result.Error("One of these tickets was already merged.");
        SetStatus(TicketStatus.Closed, now);
        MergedIntoId = target.Id;
        Raise(new TicketMerged(Snapshot(), target.Id));
        RaiseChanged([nameof(Status), nameof(MergedIntoId)], actorId);
        return Result.Success();
    }

    /// <summary>Called by the SLA job each minute. Raises each warning once per deadline.</summary>
    public void CheckDeadline(DateTime now)
    {
        if (PausedAtUtc is not null || !IsActive) return;
        if (now >= DueAtUtc && !OverdueRaised)
        {
            OverdueRaised = DueSoonRaised = true;
            Raise(new TicketOverdue(Snapshot()));
        }
        else if (now >= DueSoonAtUtc && !DueSoonRaised)
        {
            DueSoonRaised = true;
            Raise(new TicketDueSoon(Snapshot()));
        }
    }

    public TicketSnapshot Snapshot() =>
        new(Id, Number, Subject, Status, Priority, Channel, CategoryId, CustomerId, CompanyId, AssigneeId, TeamId, [.. Tags]);

    private void RaiseChanged(IReadOnlyList<string> changed, Guid? actorId, bool byRule = false) =>
        Raise(new TicketChanged(Snapshot(), changed, actorId, byRule));

    private static List<string> CleanTags(IEnumerable<string> tags) =>
        [.. tags.Select(x => x.Trim().ToLowerInvariant()).Where(x => x.Length > 0).Distinct().Order()];
}
