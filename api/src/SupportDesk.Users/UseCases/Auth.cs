using System.Security.Claims;
using System.Threading.RateLimiting;
using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Users.Domain;

namespace SupportDesk.Users.UseCases;

internal record Me(Guid Id, string Name, string Email, UserRole Role, Guid? TeamId);

internal record SignInCommand(string Email, string Password, bool RememberMe) : IRequest<Result<Me>>;

internal class SignInHandler(UserManager<AppUser> users, SignInManager<AppUser> signIn, IFeatureFlagProvider flags)
    : IRequestHandler<SignInCommand, Result<Me>>
{
    // One message for every failure, so nobody can find out which emails have accounts.
    private const string Wrong = "That email and password don't match.";

    public async Task<Result<Me>> Handle(SignInCommand request, CancellationToken ct)
    {
        var user = await users.FindByEmailAsync(request.Email.Trim());
        if (user is null || !user.IsActive) return Result.Unauthorized(Wrong);

        var check = await signIn.CheckPasswordSignInAsync(user, request.Password, lockoutOnFailure: true);
        if (check.IsLockedOut) return Result.Unauthorized("Too many wrong tries. Please wait a few minutes.");
        if (!check.Succeeded) return Result.Unauthorized(Wrong);

        if (user.Role == UserRole.Customer && !await flags.IsEnabledAsync(Feature.Portal, new(user.Id, user.Role), ct))
            return Result.Forbidden("The customer portal is closed right now.");

        await signIn.SignInAsync(user, request.RememberMe);
        return new Me(user.Id, user.Name, user.Email!, user.Role, user.TeamId);
    }
}

internal record GetMeQuery : IRequest<Result<Me>>;

internal class GetMeHandler(UserManager<AppUser> users, ICurrentUser current) : IRequestHandler<GetMeQuery, Result<Me>>
{
    public async Task<Result<Me>> Handle(GetMeQuery request, CancellationToken ct)
    {
        var user = await users.Users.FirstOrDefaultAsync(x => x.Id == current.Id, ct);
        return user is null ? Result.Unauthorized() : new Me(user.Id, user.Name, user.Email!, user.Role, user.TeamId);
    }
}

internal record SetupAccountCommand(Guid UserId, string Token, string Password) : IRequest<Result>;

internal class SetupAccountHandler(UserManager<AppUser> users) : IRequestHandler<SetupAccountCommand, Result>
{
    public async Task<Result> Handle(SetupAccountCommand request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(request.UserId.ToString());
        if (user is null || !user.IsActive) return Result.Error("This link doesn't work any more. Please ask for a new one.");

        var outcome = await users.ResetPasswordAsync(user, request.Token, request.Password);
        if (outcome.Succeeded)
        {
            await users.SetLockoutEndDateAsync(user, null);
            return Result.Success();
        }
        return outcome.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.InvalidToken))
            ? Result.Error("This link doesn't work any more. Please ask for a new one.")
            : IdentityErrors.ToInvalid(outcome, "password");
    }
}

internal record UpdateProfileCommand(string Name, string? CurrentPassword, string? NewPassword) : IRequest<Result<Me>>;

internal class UpdateProfileValidator : AbstractValidator<UpdateProfileCommand>
{
    public UpdateProfileValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.CurrentPassword).NotEmpty().When(x => !string.IsNullOrEmpty(x.NewPassword))
            .WithMessage("Enter your current password to change it.");
    }
}

internal class UpdateProfileHandler(UserManager<AppUser> users, SignInManager<AppUser> signIn, ICurrentUser current)
    : IRequestHandler<UpdateProfileCommand, Result<Me>>
{
    public async Task<Result<Me>> Handle(UpdateProfileCommand request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(current.Id.ToString()!);
        if (user is null) return Result.Unauthorized();

        if (!string.IsNullOrEmpty(request.NewPassword))
        {
            var change = await users.ChangePasswordAsync(user, request.CurrentPassword!, request.NewPassword);
            if (!change.Succeeded)
            {
                var wrong = change.Errors.Any(e => e.Code == nameof(IdentityErrorDescriber.PasswordMismatch));
                return IdentityErrors.ToInvalid(change, wrong ? "currentPassword" : "newPassword");
            }
        }
        user.Name = request.Name.Trim();
        await users.UpdateAsync(user);
        await signIn.RefreshSignInAsync(user);
        return new Me(user.Id, user.Name, user.Email!, user.Role, user.TeamId);
    }
}

internal static class IdentityErrors
{
    public static Result ToInvalid(IdentityResult outcome, string field) =>
        Result.Invalid(outcome.Errors.Select(e => new ValidationError(
            e.Code.Contains("Email") || e.Code.Contains("UserName") ? "email" : field, e.Description, e.Code, ValidationSeverity.Error)));
}

/// <summary>Adds the role, name and customer to the sign-in cookie.</summary>
internal class ClaimsFactory(UserManager<AppUser> users, IOptions<IdentityOptions> options)
    : UserClaimsPrincipalFactory<AppUser>(users, options)
{
    protected override async Task<ClaimsIdentity> GenerateClaimsAsync(AppUser user)
    {
        var identity = await base.GenerateClaimsAsync(user);
        if (identity.FindFirst(ClaimTypes.Name) is { } old) identity.RemoveClaim(old);
        identity.AddClaim(new Claim(ClaimTypes.Name, user.Name));
        identity.AddClaim(new Claim(ClaimTypes.Role, user.Role.ToString()));
        if (user.CustomerId is { } customer) identity.AddClaim(new Claim(AppClaims.CustomerId, customer.ToString()));
        return identity;
    }
}

/// <summary>
/// Slows down password guessing against one account from one address. The normal rate limiter
/// can't do this, because it can't see the email inside the request body.
/// </summary>
internal sealed class SignInLimiter(int perMinute) : IDisposable
{
    private readonly PartitionedRateLimiter<string> _limiter = PartitionedRateLimiter.Create<string, string>(key =>
        RateLimitPartition.GetFixedWindowLimiter(key, _ => new() { PermitLimit = perMinute, Window = TimeSpan.FromMinutes(1) }));

    public bool Allow(string? ip, string account) =>
        _limiter.AttemptAcquire($"{ip}|{account.Trim().ToLowerInvariant()}").IsAcquired;

    public void Dispose() => _limiter.Dispose();
}
