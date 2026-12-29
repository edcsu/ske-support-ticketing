using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using NpgsqlTypes;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Security;
using SupportDesk.SharedKernel.Web;

namespace SupportDesk.KnowledgeBase;

internal enum Audience { Staff, Everyone }

internal class Article : AuditableEntity
{
    public required string Slug { get; set; }
    public required string Title { get; set; }
    public string Summary { get; set; } = "";
    public string Body { get; set; } = "";
    public string Topic { get; set; } = "";
    public Audience Audience { get; set; }
    public DateTime? PublishedAtUtc { get; set; }

    /// <summary>Filled in by Postgres. Title counts most, then summary, then body.</summary>
    [NotAudited] public NpgsqlTsVector Search { get; private set; } = null!;
}

internal class KnowledgeDbContext(DbContextOptions<KnowledgeDbContext> options) : ModuleDbContext(options, "knowledge")
{
    public DbSet<Article> Articles => Set<Article>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<Article>(b =>
        {
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Slug).HasMaxLength(120);
            b.Property(x => x.Title).HasMaxLength(160);
            b.Property(x => x.Summary).HasMaxLength(300);
            b.Property(x => x.Topic).HasMaxLength(60);
            b.HasIndex(x => x.Slug).IsUnique();
            b.Property(x => x.Search).HasComputedColumnSql(
                "setweight(to_tsvector('english', title), 'A') || setweight(to_tsvector('english', summary), 'B') || setweight(to_tsvector('english', body), 'C')", stored: true);
            b.HasIndex(x => x.Search).HasMethod("GIN");
        });
    }
}

internal record ArticleRow(Guid Id, string Slug, string Title, string Summary, string Topic, Audience Audience, bool IsPublished, DateTime UpdatedAtUtc);
internal record ArticleDetails(Guid Id, string Slug, string Title, string Summary, string Body, string Topic, Audience Audience, bool IsPublished, DateTime UpdatedAtUtc);

/// <param name="ForCustomers">Only published articles that customers may read.</param>
/// <param name="AnyWord">Match any of the words, not all. Good for guessing from a ticket subject.</param>
internal record SearchArticlesQuery(string? Q, bool ForCustomers, bool AnyWord = false, int Take = 100) : IRequest<IReadOnlyList<ArticleRow>>;

internal class SearchArticlesHandler(KnowledgeDbContext db) : IRequestHandler<SearchArticlesQuery, IReadOnlyList<ArticleRow>>
{
    public async Task<IReadOnlyList<ArticleRow>> Handle(SearchArticlesQuery r, CancellationToken ct)
    {
        var articles = db.Articles.AsNoTracking();
        if (r.ForCustomers) articles = articles.Where(x => x.PublishedAtUtc != null && x.Audience == Audience.Everyone);

        var words = Regex.Matches(r.Q ?? "", @"[\p{L}\p{N}]+").Select(x => x.Value).Take(20).ToList();
        if (words.Count == 0)
        {
            if (r.AnyWord) return [];
            articles = articles.OrderBy(x => x.Topic).ThenBy(x => x.Title);
        }
        else
        {
            var query = string.Join(r.AnyWord ? " or " : " ", words);
            var start = $"%{words[^1]}%";
            // The title check finds half-typed words, which full-text search misses.
            articles = articles
                .Where(x => x.Search.Matches(EF.Functions.WebSearchToTsQuery("english", query)) || (!r.AnyWord && EF.Functions.ILike(x.Title, start)))
                .OrderByDescending(x => x.Search.Rank(EF.Functions.WebSearchToTsQuery("english", query)));
        }
        return await articles.Take(r.Take).Select(x => new ArticleRow(x.Id, x.Slug, x.Title, x.Summary, x.Topic, x.Audience, x.PublishedAtUtc != null,
            x.UpdatedAtUtc ?? x.CreatedAtUtc)).ToListAsync(ct);
    }
}

internal record GetArticleQuery(Guid? Id, string? Slug, bool ForCustomers) : IRequest<Result<ArticleDetails>>;

internal class GetArticleHandler(KnowledgeDbContext db) : IRequestHandler<GetArticleQuery, Result<ArticleDetails>>
{
    public async Task<Result<ArticleDetails>> Handle(GetArticleQuery r, CancellationToken ct)
    {
        var x = await db.Articles.AsNoTracking().FirstOrDefaultAsync(a => r.Id != null ? a.Id == r.Id : a.Slug == r.Slug, ct);
        if (x is null || (r.ForCustomers && (x.PublishedAtUtc is null || x.Audience != Audience.Everyone))) return Result.NotFound();
        return new ArticleDetails(x.Id, x.Slug, x.Title, x.Summary, x.Body, x.Topic, x.Audience, x.PublishedAtUtc is not null, x.UpdatedAtUtc ?? x.CreatedAtUtc);
    }
}

internal record SaveArticleCommand(Guid? Id, string Title, string Summary, string Body, string Topic, Audience Audience, bool IsPublished) : IRequest<Result<Guid>>;

internal class SaveArticleValidator : AbstractValidator<SaveArticleCommand>
{
    public SaveArticleValidator()
    {
        RuleFor(x => x.Title).NotEmpty().MaximumLength(160);
        RuleFor(x => x.Summary).NotNull().MaximumLength(300);
        RuleFor(x => x.Body).NotNull().MaximumLength(100_000);
        RuleFor(x => x.Body).NotEmpty().When(x => x.IsPublished).WithMessage("Write something before you publish.");
        RuleFor(x => x.Topic).NotEmpty().MaximumLength(60);
        RuleFor(x => x.Audience).IsInEnum();
    }
}

internal class SaveArticleHandler(KnowledgeDbContext db, TimeProvider clock) : IRequestHandler<SaveArticleCommand, Result<Guid>>
{
    public async Task<Result<Guid>> Handle(SaveArticleCommand r, CancellationToken ct)
    {
        var article = r.Id is null ? new Article { Slug = await FreeSlugAsync(r.Title, ct), Title = r.Title } : await db.Articles.FindAsync([r.Id], ct);
        if (article is null) return Result.NotFound();
        // The web address stays the same when the title changes, so old links keep working.
        article.Title = r.Title.Trim();
        article.Summary = r.Summary.Trim();
        article.Body = r.Body;
        article.Topic = r.Topic.Trim();
        article.Audience = r.Audience;
        article.PublishedAtUtc = r.IsPublished ? article.PublishedAtUtc ?? clock.GetUtcNow().UtcDateTime : null;
        if (r.Id is null) db.Articles.Add(article);
        await db.SaveChangesAsync(ct);
        return article.Id;
    }

    private async Task<string> FreeSlugAsync(string title, CancellationToken ct)
    {
        var plain = new string([.. title.Normalize(NormalizationForm.FormD).Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)]);
        var slug = Regex.Replace(plain.ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        if (slug.Length == 0) slug = "article";
        if (slug.Length > 100) slug = slug[..100].TrimEnd('-');
        var taken = await db.Articles.Where(x => x.Slug.StartsWith(slug)).Select(x => x.Slug).ToListAsync(ct);
        return taken.Contains(slug) ? Enumerable.Range(2, taken.Count + 1).Select(n => $"{slug}-{n}").First(x => !taken.Contains(x)) : slug;
    }
}

public sealed class KnowledgeBaseModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config) =>
        services.AddModuleDbContext<KnowledgeDbContext>(config, "knowledge");

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var staff = app.MapGroup("/api/articles").WithTags("Knowledge base").RequireAuthorization(Policies.Staff).RequireFeature(Feature.KnowledgeBase);
        staff.MapGet("", (string? q, ISender sender, CancellationToken ct) => sender.Send(new SearchArticlesQuery(q, false), ct));
        staff.MapGet("/{id:guid}", async (Guid id, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetArticleQuery(id, null, false), ct)).ToApi()).Produces<ArticleDetails>();
        staff.MapPost("", async (SaveArticleCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = null }, ct)).ToApi()).Produces<Guid>();
        staff.MapPut("/{id:guid}", async (Guid id, SaveArticleCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Id = id }, ct)).ToApi()).Produces<Guid>();
        staff.MapDelete("/{id:guid}", async (Guid id, KnowledgeDbContext db, CancellationToken ct) =>
        {
            if (await db.Articles.FindAsync([id], ct) is not { } article) return Results.NotFound();
            db.Articles.Remove(article);
            await db.SaveChangesAsync(ct);
            return Results.NoContent();
        }).RequireAuthorization(Policies.Manager).Produces(204);

        var portal = app.MapGroup("/api/portal/help").WithTags("Portal").RequireAuthorization(Policies.Customer)
            .RequireFeature(Feature.Portal).RequireFeature(Feature.KnowledgeBase);
        portal.MapGet("", (string? q, ISender sender, CancellationToken ct) => sender.Send(new SearchArticlesQuery(q, true), ct));
        portal.MapGet("/suggest", (string? q, ISender sender, CancellationToken ct) => sender.Send(new SearchArticlesQuery(q, true, AnyWord: true, Take: 3), ct));
        portal.MapGet("/{slug}", async (string slug, ISender sender, CancellationToken ct) =>
            (await sender.Send(new GetArticleQuery(null, slug, true), ct)).ToApi()).Produces<ArticleDetails>();
    }

    /// <summary>A few made-up articles for development.</summary>
    public static async Task AddSampleArticlesAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<KnowledgeDbContext>();
        if (await db.Articles.AnyAsync()) return;
        var now = DateTime.UtcNow;
        db.Articles.AddRange(
            new Article { Slug = "reset-your-password", Title = "Reset your password", Topic = "Account", Audience = Audience.Everyone, PublishedAtUtc = now, Summary = "What to do when you can't sign in.", Body = "## Ask for a new link\n\n1. Open the sign-in page.\n2. Ask your support contact for a new setup link.\n3. Pick a password with at least 10 characters.\n\nNo email? Check your spam folder first." },
            new Article { Slug = "how-refunds-work", Title = "How refunds work", Topic = "Billing", Audience = Audience.Everyone, PublishedAtUtc = now, Summary = "How long refunds take and where they go.", Body = "Refunds go back to the **card you paid with**.\n\n- Most arrive within 5 working days.\n- Some banks take up to 10.\n\nIf it's been longer, open a ticket with your order number." },
            new Article { Slug = "import-a-csv-file", Title = "Import a CSV file", Topic = "Using the app", Audience = Audience.Everyone, PublishedAtUtc = now, Summary = "Get your import to finish the first time.", Body = "Save the file as **UTF-8**. Keep it under 5,000 rows.\n\nIf an import stops halfway, look for a blank row or a missing heading." },
            new Article { Slug = "refund-checklist-for-agents", Title = "Refund checklist for agents", Topic = "Billing", Audience = Audience.Staff, PublishedAtUtc = now, Summary = "Steps to follow before sending money back.", Body = "1. Check the order number.\n2. Look for a second charge.\n3. Ask a manager for anything over the limit." });
        await db.SaveChangesAsync();
    }
}
