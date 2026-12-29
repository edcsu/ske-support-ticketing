using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.Feedback.Contracts;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Security;
using SupportDesk.SharedKernel.Web;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Feedback;

internal class Rating : AuditableEntity
{
    public Guid TicketId { get; init; }
    public Guid? AgentId { get; init; }
    public int Stars { get; init; }
    public string? Comment { get; init; }
}

internal class FeedbackDbContext(DbContextOptions<FeedbackDbContext> options) : ModuleDbContext(options, "feedback")
{
    public DbSet<Rating> Ratings => Set<Rating>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<Rating>(b =>
        {
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Comment).HasMaxLength(1000);
            b.HasIndex(x => x.TicketId).IsUnique();
            b.HasIndex(x => x.CreatedAtUtc);
        });
    }
}

internal record RatingInfo(int Stars, string? Comment, DateTime CreatedAtUtc);
/// <summary>Rating is empty until the customer gives one.</summary>
internal record TicketRating(RatingInfo? Rating);

internal record GetRatingQuery(Guid TicketId) : IRequest<Result<TicketRating>>;

internal class GetRatingHandler(FeedbackDbContext db, ISender sender) : IRequestHandler<GetRatingQuery, Result<TicketRating>>
{
    public async Task<Result<TicketRating>> Handle(GetRatingQuery r, CancellationToken ct)
    {
        if (!(await sender.Send(new GetTicketAccessQuery(r.TicketId), ct)).IsSuccess) return Result.NotFound();
        return new TicketRating(await db.Ratings.AsNoTracking().Where(x => x.TicketId == r.TicketId)
            .Select(x => new RatingInfo(x.Stars, x.Comment, x.CreatedAtUtc)).FirstOrDefaultAsync(ct));
    }
}

internal record RateTicketCommand(Guid TicketId, int Stars, string? Comment) : IRequest<Result>;

internal class RateTicketValidator : AbstractValidator<RateTicketCommand>
{
    public RateTicketValidator()
    {
        RuleFor(x => x.Stars).InclusiveBetween(1, 5);
        RuleFor(x => x.Comment).MaximumLength(1000);
    }
}

internal class RateTicketHandler(FeedbackDbContext db, ISender sender) : IRequestHandler<RateTicketCommand, Result>
{
    public async Task<Result> Handle(RateTicketCommand r, CancellationToken ct)
    {
        var access = await sender.Send(new GetTicketAccessQuery(r.TicketId), ct);
        if (!access.IsSuccess) return Result.NotFound();
        var ticket = access.Value.Ticket;
        if (ticket.Status is not (TicketStatus.Resolved or TicketStatus.Closed)) return Result.Error("You can rate this once it's resolved.");
        if (await db.Ratings.AnyAsync(x => x.TicketId == r.TicketId, ct)) return Result.Error("You already rated this ticket. Thank you!");
        db.Ratings.Add(new Rating { TicketId = r.TicketId, AgentId = ticket.AssigneeId, Stars = r.Stars, Comment = string.IsNullOrWhiteSpace(r.Comment) ? null : r.Comment.Trim() });
        await db.SaveChangesAsync(ct);
        return Result.Success();
    }
}

internal class GetAgentRatingsHandler(FeedbackDbContext db) : IRequestHandler<GetAgentRatingsQuery, IReadOnlyList<AgentRating>>
{
    public async Task<IReadOnlyList<AgentRating>> Handle(GetAgentRatingsQuery r, CancellationToken ct) =>
        await db.Ratings.Where(x => x.CreatedAtUtc >= r.FromUtc && x.CreatedAtUtc < r.ToUtc).GroupBy(x => x.AgentId)
            .Select(g => new AgentRating(g.Key, g.Count(), g.Average(x => x.Stars))).ToListAsync(ct);
}

public sealed class FeedbackModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config) =>
        services.AddModuleDbContext<FeedbackDbContext>(config, "feedback");

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        app.MapGet("/api/tickets/{id:guid}/rating", async (Guid id, ISender sender, CancellationToken ct) => (await sender.Send(new GetRatingQuery(id), ct)).ToApi())
            .WithTags("Feedback").RequireFeature(Feature.Feedback).Produces<TicketRating>();
        app.MapPost("/api/portal/tickets/{id:guid}/rating", async (Guid id, RateTicketCommand body, ISender sender, CancellationToken ct) =>
                (await sender.Send(body with { TicketId = id }, ct)).ToApi())
            .WithTags("Portal").RequireAuthorization(Policies.Customer).RequireFeature(Feature.Portal).RequireFeature(Feature.Feedback).Produces(204);
    }
}
