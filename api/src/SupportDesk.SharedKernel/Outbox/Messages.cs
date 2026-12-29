using MediatR;

namespace SupportDesk.SharedKernel;

/// <summary>Something that happened which other modules may care about. Delivered through the outbox.</summary>
public abstract record IntegrationEvent : INotification
{
    public Guid EventId { get; init; } = Guid.CreateVersion7();
}

public interface IHasEvents
{
    IReadOnlyCollection<IntegrationEvent> Events { get; }
    void ClearEvents();
}
