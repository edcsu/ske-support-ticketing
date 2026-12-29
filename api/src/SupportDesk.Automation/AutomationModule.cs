using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Security;
using SupportDesk.SharedKernel.Web;

namespace SupportDesk.Automation;

internal record RuleInfo(Guid Id, string Name, bool IsEnabled, RuleTrigger Trigger, IReadOnlyList<RuleCondition> Conditions, RuleActions Actions, int Position, int Runs, DateTime? LastRunAtUtc);
internal record RuleRunInfo(Guid Id, Guid TicketId, long TicketNumber, DateTime RanAtUtc, string Summary);

internal record SaveRuleCommand(Guid? Id, string Name, bool IsEnabled, RuleTrigger Trigger, List<RuleCondition> Conditions, RuleActions Actions, int Position) : IRequest<Result<Guid>>;

internal class SaveRuleValidator : AbstractValidator<SaveRuleCommand>
{
    public SaveRuleValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Trigger).IsInEnum();
        RuleFor(x => x.Conditions).NotNull().Must(x => x is null || x.Count <= 10).WithMessage("Use 10 conditions or fewer.");
        RuleForEach(x => x.Conditions).Must(x => x.Values is { Length: > 0 } && x.Values.All(v => !string.IsNullOrWhiteSpace(v))).WithMessage("Each condition needs a value.");
        RuleFor(x => x.Actions).NotNull().Must(x => x is { AddTags: not null, NotifyPeople: not null, DoesSomething: true }).WithMessage("Pick at least one thing for the rule to do.");
        RuleForEach(x => x.Actions.AddTags).NotEmpty().MaximumLength(40).When(x => x.Actions?.AddTags is not null);
    }
}

internal class SaveRuleHandler(AutomationDbContext db) : IRequestHandler<SaveRuleCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(SaveRuleCommand r, CancellationToken ct)
    {
        var rule = r.Id is null ? db.Rules.Add(new Rule { Name = r.Name, Actions = r.Actions }).Entity : await db.Rules.FindAsync([r.Id], ct);
        if (rule is null) return Result.NotFound();
        rule.Name = r.Name.Trim();
        rule.IsEnabled = r.IsEnabled;
        rule.Trigger = r.Trigger;
        rule.Conditions = r.Conditions;
        rule.Actions = r.Actions;
        rule.Position = r.Position;
        await db.SaveChangesAsync(ct);
        return rule.Id;
    }
}

public sealed class AutomationModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddModuleDbContext<AutomationDbContext>(config, "automation");
        services.AddScoped<TakeTurns>();
        services.AddScoped<LeastBusy>();
        services.AddScoped<AssignmentPicker>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/rules").WithTags("Automation").RequireAuthorization(Policies.Manager).RequireFeature(Feature.Automation);

        g.MapGet("", async Task<IReadOnlyList<RuleInfo>> (AutomationDbContext db, CancellationToken ct) =>
            await db.Rules.AsNoTracking().OrderBy(x => x.Position).ThenBy(x => x.CreatedAtUtc).Select(x => new RuleInfo(
                x.Id, x.Name, x.IsEnabled, x.Trigger, x.Conditions, x.Actions, x.Position, db.Runs.Count(r => r.RuleId == x.Id),
                db.Runs.Where(r => r.RuleId == x.Id).Max(r => (DateTime?)r.RanAtUtc))).ToListAsync(ct));
        g.MapGet("/{id:guid}/runs", async Task<IReadOnlyList<RuleRunInfo>> (Guid id, AutomationDbContext db, CancellationToken ct) =>
            await db.Runs.AsNoTracking().Where(x => x.RuleId == id).OrderByDescending(x => x.RanAtUtc).Take(50)
                .Select(x => new RuleRunInfo(x.Id, x.TicketId, x.TicketNumber, x.RanAtUtc, x.Summary)).ToListAsync(ct));
        g.MapPost("", async (SaveRuleCommand body, ISender sender, CancellationToken ct) => (await sender.Send(body with { Id = null }, ct)).ToApi()).Produces<Guid>();
        g.MapPut("/{id:guid}", async (Guid id, SaveRuleCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = id }, ct)).ToApi()).Produces<Guid>();
        g.MapDelete("/{id:guid}", async (Guid id, AutomationDbContext db, CancellationToken ct) =>
        {
            if (await db.Rules.FindAsync([id], ct) is not { } rule) return Results.NotFound();
            db.Rules.Remove(rule);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).Produces(204);
    }
}
