using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Users.Contracts;
using SupportDesk.Users.Data;
using SupportDesk.Users.Domain;

namespace SupportDesk.Users.UseCases;

internal class GetStaffHandler(UsersDbContext db) : IRequestHandler<GetStaffQuery, IReadOnlyList<StaffMember>>
{
    public async Task<IReadOnlyList<StaffMember>> Handle(GetStaffQuery request, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(x => x.Role != UserRole.Customer).OrderBy(x => x.Name)
            .Select(x => new StaffMember(x.Id, x.Name, x.Email!, x.Role, x.TeamId, x.IsActive)).ToListAsync(ct);
}

internal class GetPortalUsersHandler(UsersDbContext db) : IRequestHandler<GetPortalUsersQuery, IReadOnlyList<PortalUser>>
{
    public async Task<IReadOnlyList<PortalUser>> Handle(GetPortalUsersQuery request, CancellationToken ct) =>
        await db.Users.AsNoTracking().Where(x => x.CustomerId != null && request.CustomerIds.Contains(x.CustomerId.Value))
            .Select(x => new PortalUser(x.Id, x.CustomerId!.Value, x.IsActive)).ToListAsync(ct);
}

internal record SaveStaffCommand(Guid? Id, string Name, string Email, UserRole Role, Guid? TeamId, bool IsActive)
    : IRequest<Result<SavedStaff>>;

/// <summary>The setup link is only filled in for a new account.</summary>
internal record SavedStaff(StaffMember Member, string? SetupUrl);

internal class SaveStaffValidator : AbstractValidator<SaveStaffCommand>
{
    public SaveStaffValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(120);
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(254);
        RuleFor(x => x.Role).IsInEnum().NotEqual(UserRole.Customer).WithMessage("Give customers access from the Customers page.");
    }
}

internal class SaveStaffHandler(UserManager<AppUser> users, UsersDbContext db, ICurrentUser current, ISender sender)
    : IRequestHandler<SaveStaffCommand, Result<SavedStaff>>
{
    public async Task<Result<SavedStaff>> Handle(SaveStaffCommand request, CancellationToken ct)
    {
        if (request.TeamId is { } team && !await db.Teams.AnyAsync(x => x.Id == team, ct))
            return Result.Invalid(new ValidationError("teamId", "Pick a team from the list.", "team", ValidationSeverity.Error));

        var isNew = request.Id is null;
        var user = isNew
            ? new AppUser { Id = Guid.CreateVersion7(), Name = "" }
            : await db.Users.FirstOrDefaultAsync(x => x.Id == request.Id && x.Role != UserRole.Customer, ct);
        if (user is null) return Result.NotFound();

        // Stops an admin locking themselves out by accident.
        if (user.Id == current.Id && (request.Role != user.Role || !request.IsActive))
            return Result.Error("You can't change your own role or turn off your own account.");

        var signOut = !isNew && (user.IsActive != request.IsActive || user.Role != request.Role);
        user.Name = request.Name.Trim();
        user.Email = user.UserName = request.Email.Trim();
        user.Role = request.Role;
        user.TeamId = request.TeamId;
        user.IsActive = request.IsActive;
        if (isNew) user.Raise(new AccountCreated(user.Id, user.Name, user.Email));

        var saved = isNew ? await users.CreateAsync(user) : await users.UpdateAsync(user);
        if (!saved.Succeeded) return IdentityErrors.ToInvalid(saved, "email");

        // A new stamp makes their current sign-in stop working, so the change applies right away.
        if (signOut) await users.UpdateSecurityStampAsync(user);

        var link = isNew ? (await sender.Send(new CreateSetupLinkCommand(user.Id), ct)).Value.Url : null;
        return new SavedStaff(new(user.Id, user.Name, user.Email, user.Role, user.TeamId, user.IsActive), link);
    }
}

internal class CreateSetupLinkHandler(UserManager<AppUser> users, IConfiguration config)
    : IRequestHandler<CreateSetupLinkCommand, Result<SetupLink>>
{
    public async Task<Result<SetupLink>> Handle(CreateSetupLinkCommand request, CancellationToken ct)
    {
        var user = await users.FindByIdAsync(request.UserId.ToString());
        if (user is null || !user.IsActive) return Result.NotFound();
        var token = await users.GeneratePasswordResetTokenAsync(user);
        var url = QueryHelpers.AddQueryString($"{config["App:WebUrl"]?.TrimEnd('/')}/setup-account",
            new Dictionary<string, string?> { ["user"] = user.Id.ToString(), ["token"] = token });
        return new SetupLink(user.Id, url);
    }
}

internal class GrantPortalAccessHandler(UserManager<AppUser> users, UsersDbContext db, ISender sender)
    : IRequestHandler<GrantPortalAccessCommand, Result<SetupLink>>
{
    public async Task<Result<SetupLink>> Handle(GrantPortalAccessCommand request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.CustomerId == request.CustomerId, ct);
        if (user is null)
        {
            user = new AppUser
            {
                Id = Guid.CreateVersion7(), Name = request.Name, Email = request.Email, UserName = request.Email,
                Role = UserRole.Customer, CustomerId = request.CustomerId
            };
            user.Raise(new AccountCreated(user.Id, user.Name, user.Email));
            var created = await users.CreateAsync(user);
            if (!created.Succeeded) return IdentityErrors.ToInvalid(created, "email");
        }
        else if (!user.IsActive)
        {
            user.IsActive = true;
            await users.UpdateAsync(user);
        }
        return await sender.Send(new CreateSetupLinkCommand(user.Id), ct);
    }
}

internal class SetPortalAccessHandler(UserManager<AppUser> users, UsersDbContext db) : IRequestHandler<SetPortalAccessCommand, Result>
{
    public async Task<Result> Handle(SetPortalAccessCommand request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.CustomerId == request.CustomerId, ct);
        if (user is null) return Result.NotFound();
        user.IsActive = request.IsActive;
        await users.UpdateSecurityStampAsync(user);
        return Result.Success();
    }
}

internal class UpdatePortalUserHandler(UserManager<AppUser> users, UsersDbContext db) : IRequestHandler<UpdatePortalUserCommand, Result>
{
    public async Task<Result> Handle(UpdatePortalUserCommand request, CancellationToken ct)
    {
        var user = await db.Users.FirstOrDefaultAsync(x => x.CustomerId == request.CustomerId, ct);
        if (user is null) return Result.Success(); // No sign-in to keep in step.
        user.Name = request.Name;
        user.Email = user.UserName = request.Email;
        var saved = await users.UpdateAsync(user);
        return saved.Succeeded ? Result.Success() : IdentityErrors.ToInvalid(saved, "email");
    }
}
