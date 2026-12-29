using System.Security.Claims;
using Microsoft.AspNetCore.Http;

namespace SupportDesk.SharedKernel.Security;

public enum UserRole { Admin, Manager, Agent, Customer }

/// <summary>Who is making this request. Everything is null when the system itself is doing the work.</summary>
public interface ICurrentUser
{
    Guid? Id { get; }
    string? Name { get; }
    UserRole? Role { get; }

    /// <summary>Set only for portal users. Points at their customer record.</summary>
    Guid? CustomerId { get; }

    bool IsStaff => Role is UserRole.Admin or UserRole.Manager or UserRole.Agent;
    bool IsManager => Role is UserRole.Admin or UserRole.Manager;
}

public static class AppClaims
{
    public const string CustomerId = "customer_id";
}

/// <summary>Reads the person's details from their sign-in cookie.</summary>
public class ClaimsUser(Func<ClaimsPrincipal?> read) : ICurrentUser
{
    private ClaimsPrincipal? Principal => read() is { Identity.IsAuthenticated: true } user ? user : null;

    public Guid? Id => ReadGuid(ClaimTypes.NameIdentifier);
    public string? Name => Principal?.FindFirstValue(ClaimTypes.Name);
    public Guid? CustomerId => ReadGuid(AppClaims.CustomerId);

    public UserRole? Role =>
        Enum.TryParse<UserRole>(Principal?.FindFirstValue(ClaimTypes.Role), out var role) ? role : null;

    private Guid? ReadGuid(string claim) =>
        Guid.TryParse(Principal?.FindFirstValue(claim), out var id) ? id : null;
}

internal sealed class HttpCurrentUser(IHttpContextAccessor accessor) : ClaimsUser(() => accessor.HttpContext?.User);
