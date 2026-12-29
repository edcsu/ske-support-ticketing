using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Users.Data;
using SupportDesk.Users.Domain;
using SupportDesk.Users.Endpoints;
using SupportDesk.Users.UseCases;

namespace SupportDesk.Users;

public sealed class UsersModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddModuleDbContext<UsersDbContext>(config, "users");
        services.AddSingleton(new SignInLimiter(config.GetValue("RateLimits:SignInPerAccount", 5)));

        services.AddIdentityCore<AppUser>(o =>
            {
                o.User.RequireUniqueEmail = true;
                o.User.AllowedUserNameCharacters = null!; // Emails can hold more than Identity's default list.
                // Length matters more than odd characters.
                o.Password.RequiredLength = 10;
                o.Password.RequireNonAlphanumeric = false;
                o.Password.RequireUppercase = false;
                o.Password.RequireLowercase = false;
                o.Password.RequireDigit = false;
                o.Lockout.MaxFailedAccessAttempts = 8;
                o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<UsersDbContext>()
            .AddSignInManager()
            .AddClaimsPrincipalFactory<ClaimsFactory>()
            .AddDefaultTokenProviders();
        services.Configure<DataProtectionTokenProviderOptions>(o => o.TokenLifespan = TimeSpan.FromDays(3));
        // How soon a turned-off account or changed role is noticed.
        services.Configure<SecurityStampValidatorOptions>(o => o.ValidationInterval = TimeSpan.FromSeconds(30));

        services.AddAuthentication(IdentityConstants.ApplicationScheme).AddCookie(IdentityConstants.ApplicationScheme, o =>
        {
            o.Cookie.Name = "supportdesk";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Lax;
            o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            o.ExpireTimeSpan = TimeSpan.FromDays(7);
            o.SlidingExpiration = true;
            // This is an API, so answer with a status code instead of sending people to a page.
            o.Events = new CookieAuthenticationEvents
            {
                OnValidatePrincipal = SecurityStampValidator.ValidatePrincipalAsync,
                OnRedirectToLogin = c => { c.Response.StatusCode = 401; return Task.CompletedTask; },
                OnRedirectToAccessDenied = c => { c.Response.StatusCode = 403; return Task.CompletedTask; }
            };
        });
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => UserEndpoints.Map(app);

    /// <summary>Creates the first admin from settings, so there's someone who can sign in.</summary>
    public static async Task CreateFirstAdminAsync(IServiceProvider services, IConfiguration config)
    {
        if (config["Seed:AdminEmail"] is not { Length: > 0 } email || config["Seed:AdminPassword"] is not { Length: > 0 } password) return;
        await using var scope = services.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        if (await users.Users.AnyAsync(x => x.Role == UserRole.Admin)) return;

        var admin = new AppUser { Id = Guid.CreateVersion7(), Name = config["Seed:AdminName"] ?? "Admin", Email = email, UserName = email, Role = UserRole.Admin };
        var created = await users.CreateAsync(admin, password);
        if (!created.Succeeded) throw new InvalidOperationException("Couldn't create the first admin: " + string.Join(" ", created.Errors.Select(e => e.Description)));
    }

    /// <summary>Adds made-up staff and portal users for development. Returns staff IDs in the order given.</summary>
    public static async Task<IReadOnlyList<Guid>> AddSampleUsersAsync(
        IServiceProvider services, string password, IEnumerable<(string Name, string Email, UserRole Role, string? Team, Guid? CustomerId)> people)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<UsersDbContext>();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
        var ids = new List<Guid>();
        foreach (var p in people)
        {
            Guid? teamId = null;
            if (p.Team is not null)
            {
                var team = await db.Teams.FirstOrDefaultAsync(x => x.Name == p.Team) ?? db.Teams.Add(new Team { Name = p.Team }).Entity;
                await db.SaveChangesAsync();
                teamId = team.Id;
            }
            var user = new AppUser { Id = Guid.CreateVersion7(), Name = p.Name, Email = p.Email, UserName = p.Email, Role = p.Role, TeamId = teamId, CustomerId = p.CustomerId };
            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded) throw new InvalidOperationException(string.Join(" ", created.Errors.Select(e => e.Description)));
            ids.Add(user.Id);
        }
        return ids;
    }
}
