using MediatR;
using SupportDesk.SharedKernel;

namespace SupportDesk.Notifications.Contracts;

/// <summary>Send an alert to people. Safe to repeat: the same source event only alerts someone once.</summary>
public record NotifyUsersCommand(Guid SourceEventId, IReadOnlyCollection<Guid> UserIds, string Title, string? Body, string Href) : IRequest;

/// <summary>New alerts were saved for these people. Used to refresh their bell.</summary>
public record AlertsAdded(IReadOnlyCollection<Guid> UserIds) : IntegrationEvent;
