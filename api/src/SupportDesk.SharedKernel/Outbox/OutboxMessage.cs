using System.Text.Json;
using Microsoft.EntityFrameworkCore;

namespace SupportDesk.SharedKernel.Outbox;

public class OutboxMessage
{
    public Guid Id { get; init; }
    public required string Type { get; init; }
    public required string Payload { get; init; }
    public DateTime OccurredAtUtc { get; init; }
    public int Attempts { get; set; }
    public DateTime NextTryAtUtc { get; set; }
    public DateTime? LockedUntilUtc { get; set; }
    public DateTime? ProcessedAtUtc { get; set; }

    /// <summary>Set when we gave up. An admin can look at it and try again.</summary>
    public DateTime? ParkedAtUtc { get; set; }
    public string? LastError { get; set; }

    public static OutboxMessage From(IntegrationEvent e, DateTime now) => new()
    {
        Id = e.EventId,
        Type = e.GetType().FullName!,
        Payload = JsonSerializer.Serialize(e, e.GetType()),
        OccurredAtUtc = now,
        NextTryAtUtc = now
    };
}

/// <summary>Remembers that a handler already dealt with an event, so a repeat does nothing.</summary>
public class InboxRecord
{
    public Guid EventId { get; init; }
    public required string Handler { get; init; }
    public DateTime HandledAtUtc { get; init; }
}

public static class OutboxExtensions
{
    /// <summary>Queue an event with the current changes. It's only sent if the save works.</summary>
    public static void QueueEvent(this DbContext db, IntegrationEvent e) =>
        db.Set<OutboxMessage>().Add(OutboxMessage.From(e, DateTime.UtcNow));

    public static Task<bool> AlreadyHandledAsync(this DbContext db, IntegrationEvent e, string handler, CancellationToken ct) =>
        db.Set<InboxRecord>().AnyAsync(x => x.EventId == e.EventId && x.Handler == handler, ct);

    /// <summary>Call before saving, so the note and the handler's own changes are saved together.</summary>
    public static void MarkHandled(this DbContext db, IntegrationEvent e, string handler) =>
        db.Set<InboxRecord>().Add(new InboxRecord { EventId = e.EventId, Handler = handler, HandledAtUtc = DateTime.UtcNow });
}
