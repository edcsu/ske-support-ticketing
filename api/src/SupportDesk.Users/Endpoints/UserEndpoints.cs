using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Routing;
using SupportDesk.SharedKernel.Security;
using SupportDesk.SharedKernel.Web;
using SupportDesk.Users.Contracts;
using SupportDesk.Users.Domain;
using SupportDesk.Users.UseCases;

namespace SupportDesk.Users.Endpoints;

internal static class UserEndpoints
{
    public static void Map(IEndpointRouteBuilder app)
    {
        var auth = app.MapGroup("/api/auth").WithTags("Sign-in");

        auth.MapPost("/sign-in", async (SignInCommand body, ISender sender, SignInLimiter limiter, HttpContext http, CancellationToken ct) =>
            {
                if (!limiter.Allow(http.Connection.RemoteIpAddress?.ToString(), body.Email)) return TooMany(http);
                return (await sender.Send(body, ct)).ToApi();
            })
            .AllowAnonymous().RequireRateLimiting(RateLimits.SignIn).Produces<Me>();

        auth.MapPost("/setup", async (SetupAccountCommand body, ISender sender, SignInLimiter limiter, HttpContext http, CancellationToken ct) =>
            {
                if (!limiter.Allow(http.Connection.RemoteIpAddress?.ToString(), body.UserId.ToString())) return TooMany(http);
                return (await sender.Send(body, ct)).ToApi();
            })
            .AllowAnonymous().RequireRateLimiting(RateLimits.SignIn).Produces(204);

        auth.MapPost("/sign-out", async (SignInManager<AppUser> signIn) =>
        {
            await signIn.SignOutAsync();
            return Results.NoContent();
        }).Produces(204);

        auth.MapGet("/me", async (ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetMeQuery(), ct)).ToApi()).Produces<Me>();
        auth.MapPut("/me", async (UpdateProfileCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body, ct)).ToApi()).Produces<Me>();

        var staff = app.MapGroup("/api/staff").WithTags("People").RequireAuthorization(Policies.Staff);
        staff.MapGet("", (ISender sender, CancellationToken ct) => sender.Send(new GetStaffQuery(), ct));
        staff.MapGet("/teams", (ISender sender, CancellationToken ct) => sender.Send(new GetTeamsQuery(), ct));

        var admin = app.MapGroup("/api/admin").WithTags("Admin: people").RequireAuthorization(Policies.Admin);
        admin.MapPost("/staff", async (SaveStaffCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = null }, ct)).ToApi()).Produces<SavedStaff>();
        admin.MapPut("/staff/{id:guid}", async (Guid id, SaveStaffCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = id }, ct)).ToApi()).Produces<SavedStaff>();
        admin.MapPost("/staff/{id:guid}/setup-link", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new CreateSetupLinkCommand(id), ct)).ToApi()).Produces<SetupLink>();
        admin.MapPost("/teams", async (SaveTeamCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = null }, ct)).ToApi()).Produces<TeamInfo>();
        admin.MapPut("/teams/{id:guid}", async (Guid id, SaveTeamCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = id }, ct)).ToApi()).Produces<TeamInfo>();
    }

    private static IResult TooMany(HttpContext http)
    {
        http.Response.Headers.RetryAfter = "60";
        return Results.Problem(statusCode: 429, title: "Too many tries", detail: "Please wait a minute and try again.");
    }
}
