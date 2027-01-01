using Ardalis.Result;
using MediatR;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.Users.Contracts;

public record StaffMember(Guid Id, string Name, string Email, UserRole Role, Guid? TeamId, bool IsActive);
public record TeamInfo(Guid Id, string Name);
public record PortalUser(Guid UserId, Guid CustomerId, bool IsActive);
public record SetupLink(Guid UserId, string Url);

/// <summary>Everyone on the support team, including people who left, so old tickets still show a name.</summary>
public record GetStaffQuery : IRequest<IReadOnlyList<StaffMember>>;
public record GetTeamsQuery : IRequest<IReadOnlyList<TeamInfo>>;
public record GetPortalUsersQuery(IReadOnlyCollection<Guid> CustomerIds) : IRequest<IReadOnlyList<PortalUser>>;

public record GrantPortalAccessCommand(Guid CustomerId, string Name, string Email) : IRequest<Result<SetupLink>>;
public record SetPortalAccessCommand(Guid CustomerId, bool IsActive) : IRequest<Result>;
public record UpdatePortalUserCommand(Guid CustomerId, string Name, string Email) : IRequest<Result>;

/// <summary>Makes a fresh one-time link for someone to choose their password.</summary>
public record CreateSetupLinkCommand(Guid UserId) : IRequest<Result<SetupLink>>;

/// <summary>Someone was given an account. Holds no link, because that would leave a secret in the outbox.</summary>
public record AccountCreated(Guid UserId, string Name, string Email) : IntegrationEvent;
