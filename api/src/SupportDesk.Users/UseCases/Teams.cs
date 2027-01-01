using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.Users.Contracts;
using SupportDesk.Users.Data;
using SupportDesk.Users.Domain;

namespace SupportDesk.Users.UseCases;

internal class GetTeamsHandler(UsersDbContext db) : IRequestHandler<GetTeamsQuery, IReadOnlyList<TeamInfo>>
{
    public async Task<IReadOnlyList<TeamInfo>> Handle(GetTeamsQuery request, CancellationToken ct) =>
        await db.Teams.AsNoTracking().OrderBy(x => x.Name).Select(x => new TeamInfo(x.Id, x.Name)).ToListAsync(ct);
}

internal record SaveTeamCommand(Guid? Id, string Name) : IRequest<Result<TeamInfo>>;

internal class SaveTeamValidator : AbstractValidator<SaveTeamCommand>
{
    public SaveTeamValidator() => RuleFor(x => x.Name).NotEmpty().MaximumLength(80);
}

internal class SaveTeamHandler(UsersDbContext db) : IRequestHandler<SaveTeamCommand, Result<TeamInfo>>
{
    public async Task<Result<TeamInfo>> Handle(SaveTeamCommand request, CancellationToken ct)
    {
        var name = request.Name.Trim();
        if (await db.Teams.AnyAsync(x => x.Name == name && x.Id != request.Id, ct))
            return Result.Invalid(new ValidationError("name", "There's already a team with this name.", "taken", ValidationSeverity.Error));

        var team = request.Id is null ? db.Teams.Add(new Team { Name = name }).Entity : await db.Teams.FindAsync([request.Id], ct);
        if (team is null) return Result.NotFound();
        team.Name = name;
        await db.SaveChangesAsync(ct);
        return new TeamInfo(team.Id, team.Name);
    }
}
