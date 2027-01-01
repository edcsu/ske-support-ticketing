using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;
using SupportDesk.Tickets.Domain;
using SupportDesk.Users.Contracts;

namespace SupportDesk.Tickets.UseCases;

internal record NewTicket(Guid Id, long Number);

internal record CreateTicketCommand(
    string Subject, string Description, Guid CustomerId, Guid CategoryId, TicketPriority Priority, TicketChannel Channel,
    Guid? AssigneeId, Guid? TeamId, string[]? Tags) : IRequest<Result<NewTicket>>;

internal class CreateTicketValidator : AbstractValidator<CreateTicketCommand>
{
    public CreateTicketValidator()
    {
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(Ticket.MaxSubject);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(Ticket.MaxBody);
        RuleFor(x => x.CustomerId).NotEmpty().WithMessage("Pick a customer.");
        RuleFor(x => x.CategoryId).NotEmpty().WithMessage("Pick a category.");
        RuleFor(x => x.Priority).IsInEnum();
        RuleFor(x => x.Channel).IsInEnum();
        RuleForEach(x => x.Tags).MaximumLength(40);
    }
}

/// <summary>Checks and steps that several ticket commands share.</summary>
internal class TicketTools(TicketsDbContext db, ISender sender)
{
    public Task<int> TargetFor(TicketPriority priority, CancellationToken ct) =>
        db.SlaPolicies.Where(x => x.Priority == priority).Select(x => x.TargetMinutes).FirstAsync(ct);

    public async Task<ValidationError?> CheckAssignee(Guid? assigneeId, Guid? teamId, CancellationToken ct)
    {
        if (assigneeId is { } person && !(await sender.Send(new GetStaffQuery(), ct)).Any(x => x.Id == person && x.IsActive))
            return Problem("assigneeId", "Pick someone who's still on the team.");
        if (teamId is { } team && (await sender.Send(new GetTeamsQuery(), ct)).All(x => x.Id != team))
            return Problem("teamId", "Pick a team from the list.");
        return null;
    }

    /// <summary>Remembers new tags, so they show up as suggestions next time.</summary>
    public async Task RememberTags(IEnumerable<string> tags, CancellationToken ct)
    {
        var wanted = tags.ToList();
        var known = await db.Tags.Where(x => wanted.Contains(x.Name)).Select(x => x.Name).ToListAsync(ct);
        db.Tags.AddRange(wanted.Except(known).Select(x => new Tag { Name = x }));
    }

    public static ValidationError Problem(string field, string message) => new(field, message, field, ValidationSeverity.Error);
}

internal class CreateTicketHandler(TicketsDbContext db, TicketTools tools, ICurrentUser user, TimeProvider clock)
    : IRequestHandler<CreateTicketCommand, Result<NewTicket>>
{
    public async Task<Result<NewTicket>> Handle(CreateTicketCommand r, CancellationToken ct)
    {
        var customer = await db.Customers.FindAsync([r.CustomerId], ct);
        if (customer is null) return Result.Invalid(TicketTools.Problem("customerId", "Pick a customer from the list."));
        if (!await db.Categories.AnyAsync(x => x.Id == r.CategoryId && x.IsActive, ct))
            return Result.Invalid(TicketTools.Problem("categoryId", "Pick a category from the list."));
        if (await tools.CheckAssignee(r.AssigneeId, r.TeamId, ct) is { } problem) return Result.Invalid(problem);

        var ticket = Ticket.Create(await db.NextTicketNumberAsync(ct), r.Subject, r.Description, customer, r.CategoryId, r.Priority, r.Channel,
            r.AssigneeId, r.TeamId, r.Tags ?? [], await tools.TargetFor(r.Priority, ct), user.Id, clock.GetUtcNow().UtcDateTime);
        db.Tickets.Add(ticket);
        await tools.RememberTags(ticket.Tags, ct);
        await db.SaveChangesAsync(ct);
        return new NewTicket(ticket.Id, ticket.Number);
    }
}

/// <param name="Version">The version the person was looking at. If the ticket changed since, they get a 409.</param>
internal record EditTicketCommand(
    Guid Id, string Subject, string Description, Guid CustomerId, Guid CategoryId, TicketPriority Priority, TicketChannel Channel,
    Guid? AssigneeId, Guid? TeamId, string[]? Tags, uint Version) : IRequest<Result>;

internal class EditTicketValidator : AbstractValidator<EditTicketCommand>
{
    public EditTicketValidator()
    {
        RuleFor(x => x.Subject).NotEmpty().MaximumLength(Ticket.MaxSubject);
        RuleFor(x => x.Description).NotEmpty().MaximumLength(Ticket.MaxBody);
        RuleFor(x => x.Priority).IsInEnum();
        RuleFor(x => x.Channel).IsInEnum();
        RuleForEach(x => x.Tags).MaximumLength(40);
    }
}

internal class EditTicketHandler(TicketsDbContext db, TicketTools tools, ICurrentUser user, TimeProvider clock) : IRequestHandler<EditTicketCommand, Result>
{
    public async Task<Result> Handle(EditTicketCommand r, CancellationToken ct)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(x => x.Id == r.Id, ct);
        if (ticket is null) return Result.NotFound();
        if (ticket.Version != r.Version) return Result.Conflict("This ticket changed while you were editing. Reload it and try again.");

        var customer = await db.Customers.FindAsync([r.CustomerId], ct);
        if (customer is null) return Result.Invalid(TicketTools.Problem("customerId", "Pick a customer from the list."));
        if (r.CategoryId != ticket.CategoryId && !await db.Categories.AnyAsync(x => x.Id == r.CategoryId && x.IsActive, ct))
            return Result.Invalid(TicketTools.Problem("categoryId", "Pick a category from the list."));
        // Someone who left can stay on an old ticket, so only check a new choice.
        if (await tools.CheckAssignee(r.AssigneeId == ticket.AssigneeId ? null : r.AssigneeId, r.TeamId, ct) is { } problem) return Result.Invalid(problem);

        ticket.Edit(r.Subject, r.Description, customer, r.CategoryId, r.Channel, user.Id);
        if (r.Priority != ticket.Priority) ticket.SetPriority(r.Priority, await tools.TargetFor(r.Priority, ct), user.Id, clock.GetUtcNow().UtcDateTime);
        ticket.Assign(r.AssigneeId, r.TeamId, user.Id);
        ticket.SetTags(r.Tags ?? [], user.Id);
        await tools.RememberTags(ticket.Tags, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

/// <summary>Quick changes from the list, board and side panel. Only the parts that are set get changed.</summary>
internal record UpdateTicketsCommand(
    Guid[] Ids, TicketStatus? Status, TicketPriority? Priority, bool SetAssignee, Guid? AssigneeId, bool SetTeam, Guid? TeamId, string[]? Tags)
    : IRequest<Result<UpdatedTickets>>;

internal record UpdatedTickets(int Changed, IReadOnlyList<string> Problems);

internal class UpdateTicketsValidator : AbstractValidator<UpdateTicketsCommand>
{
    public UpdateTicketsValidator()
    {
        RuleFor(x => x.Ids).NotEmpty().Must(x => x is null || x.Length <= 200).WithMessage("Pick 200 tickets or fewer.");
        RuleForEach(x => x.Tags).MaximumLength(40);
    }
}

internal class UpdateTicketsHandler(TicketsDbContext db, TicketTools tools, ICurrentUser user, TimeProvider clock)
    : IRequestHandler<UpdateTicketsCommand, Result<UpdatedTickets>>
{
    public async Task<Result<UpdatedTickets>> Handle(UpdateTicketsCommand r, CancellationToken ct)
    {
        if (await tools.CheckAssignee(r.SetAssignee ? r.AssigneeId : null, r.SetTeam ? r.TeamId : null, ct) is { } problem) return Result.Invalid(problem);
        var tickets = await db.Tickets.Where(x => r.Ids.Contains(x.Id)).ToListAsync(ct);
        if (tickets.Count == 0) return Result.NotFound();

        var now = clock.GetUtcNow().UtcDateTime;
        var target = r.Priority is { } p ? await tools.TargetFor(p, ct) : 0;
        var problems = new List<string>();
        foreach (var ticket in tickets)
        {
            if (r.Status is { } status && ticket.MoveTo(status, user.Id, now) is { IsSuccess: false } failed)
            {
                problems.Add($"#{ticket.Number}: {string.Join(" ", failed.Errors)}");
                continue;
            }
            if (r.Priority is { } priority) ticket.SetPriority(priority, target, user.Id, now);
            if (r.SetAssignee || r.SetTeam) ticket.Assign(r.SetAssignee ? r.AssigneeId : ticket.AssigneeId, r.SetTeam ? r.TeamId : ticket.TeamId, user.Id);
            if (r.Tags is not null) ticket.SetTags(r.Tags, user.Id);
        }
        // One ticket is a direct action, so say plainly that it failed.
        if (tickets.Count == 1 && problems.Count == 1) return Result.Error(problems[0]);
        if (r.Tags is not null) await tools.RememberTags(tickets[0].Tags, ct);
        await db.SaveChangesAsync(ct);
        return new UpdatedTickets(tickets.Count - problems.Count, problems);
    }
}

internal class ApplyRuleActionsHandler(TicketsDbContext db, TicketTools tools, TimeProvider clock) : IRequestHandler<ApplyRuleActionsCommand, Result>
{
    public async Task<Result> Handle(ApplyRuleActionsCommand r, CancellationToken ct)
    {
        var ticket = await db.Tickets.FirstOrDefaultAsync(x => x.Id == r.TicketId, ct);
        if (ticket is null) return Result.NotFound();
        if (r.Priority is { } priority && priority != ticket.Priority)
            ticket.SetPriority(priority, await tools.TargetFor(priority, ct), null, clock.GetUtcNow().UtcDateTime, byRule: true);
        ticket.Assign(r.AssigneeId ?? ticket.AssigneeId, r.TeamId ?? ticket.TeamId, null, byRule: true);
        ticket.SetTags(ticket.Tags.Concat(r.AddTags), null, byRule: true);
        await tools.RememberTags(ticket.Tags, ct);
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}
