using Ardalis.Result;
using FluentValidation;
using MediatR;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Security;
using SupportDesk.SharedKernel.Web;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.FeatureFlags;

internal sealed class DatabaseFlagProvider(
    IServiceScopeFactory scopes, IMemoryCache cache, IHostEnvironment environment, ILogger<DatabaseFlagProvider> logger) : IFeatureFlagProvider
{
    public const string CacheKey = "feature-flags";

    public async Task<bool> IsEnabledAsync(string flag, FlagContext context, CancellationToken ct = default)
    {
        var safeDefault = Feature.All.FirstOrDefault(x => x.Key == flag)?.SafeDefault ?? false;
        try
        {
            var flags = await cache.GetOrCreateAsync(CacheKey, async entry =>
            {
                entry.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(30);
                await using var scope = scopes.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<FlagsDbContext>().Flags.AsNoTracking().ToDictionaryAsync(x => x.Key, ct);
            });
            return flags!.TryGetValue(flag, out var found) ? found.IsOnFor(context, environment.EnvironmentName) : safeDefault;
        }
        catch (Exception ex) when (!ct.IsCancellationRequested)
        {
            logger.LogError(ex, "Couldn't check flag {Flag}. Using its safe default ({Default}).", flag, safeDefault);
            return safeDefault;
        }
    }
}

internal sealed class FlagContextFactory(ICurrentUser user, ISender sender) : IFlagContextFactory
{
    private FlagContext? _context;

    public async Task<FlagContext> ForCurrentUserAsync(CancellationToken ct = default) =>
        _context ??= new FlagContext(user.Id, user.Role,
            user.CustomerId is { } customer ? await sender.Send(new GetCustomerCompanyQuery(customer), ct) : null);
}

internal record FlagDetails(string Key, string Name, string Description, bool IsEnabled, int Rollout, IReadOnlyList<FlagRule> Rules, DateTime? UpdatedAtUtc);

internal record ListFlagsQuery : IRequest<IReadOnlyList<FlagDetails>>;

internal class ListFlagsHandler(FlagsDbContext db) : IRequestHandler<ListFlagsQuery, IReadOnlyList<FlagDetails>>
{
    public async Task<IReadOnlyList<FlagDetails>> Handle(ListFlagsQuery request, CancellationToken ct)
    {
        var saved = await db.Flags.AsNoTracking().ToDictionaryAsync(x => x.Key, ct);
        return [.. Feature.All.Select(d => saved.TryGetValue(d.Key, out var f)
            ? new FlagDetails(d.Key, d.Name, d.Description, f.IsEnabled, f.Rollout, f.Rules, f.UpdatedAtUtc ?? f.CreatedAtUtc)
            : new FlagDetails(d.Key, d.Name, d.Description, d.SafeDefault, 100, [], null))];
    }
}

internal record SaveFlagCommand(string Key, bool IsEnabled, int Rollout, List<FlagRule> Rules) : IRequest<Result>;

internal class SaveFlagValidator : AbstractValidator<SaveFlagCommand>
{
    public SaveFlagValidator()
    {
        RuleFor(x => x.Rollout).InclusiveBetween(0, 100);
        RuleFor(x => x.Rules).NotNull().Must(x => x is null || x.Count <= 20).WithMessage("Use 20 rules or fewer.");
        RuleForEach(x => x.Rules).Must(r => r.Values is { Length: > 0 and <= 200 } && r.Rollout is >= 0 and <= 100)
            .WithMessage("Each rule needs at least one value and a share from 0 to 100.");
    }
}

internal class SaveFlagHandler(FlagsDbContext db, IMemoryCache cache) : IRequestHandler<SaveFlagCommand, Result>
{
    public async Task<Result> Handle(SaveFlagCommand request, CancellationToken ct)
    {
        if (Feature.All.All(x => x.Key != request.Key)) return Result.NotFound();
        var flag = await db.Flags.FirstOrDefaultAsync(x => x.Key == request.Key, ct) ?? db.Flags.Add(new Flag { Key = request.Key }).Entity;
        flag.IsEnabled = request.IsEnabled;
        flag.Rollout = request.Rollout;
        flag.Rules = request.Rules;
        await db.SaveChangesAsync(ct);
        cache.Remove(DatabaseFlagProvider.CacheKey);
        return Result.Success();
    }
}

public sealed class FeatureFlagsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddMemoryCache();
        services.AddModuleDbContext<FlagsDbContext>(config, "flags");
        services.AddSingleton<IFeatureFlagProvider, DatabaseFlagProvider>();
        services.AddScoped<IFlagContextFactory, FlagContextFactory>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        // The web app uses this to hide menus. The API still checks on every call.
        app.MapGet("/api/features", async (IFeatureFlagProvider flags, IFlagContextFactory factory, CancellationToken ct) =>
        {
            var context = await factory.ForCurrentUserAsync(ct);
            var on = new List<string>();
            foreach (var feature in Feature.All)
                if (await flags.IsEnabledAsync(feature.Key, context, ct)) on.Add(feature.Key);
            return on;
        }).WithTags("Features");

        var admin = app.MapGroup("/api/admin/flags").WithTags("Admin: feature flags").RequireAuthorization(Policies.Admin);
        admin.MapGet("", (ISender sender, CancellationToken ct) => sender.Send(new ListFlagsQuery(), ct));
        admin.MapPut("/{key}", async (string key, SaveFlagCommand body, ISender sender, CancellationToken ct) =>
            (await sender.Send(body with { Key = key }, ct)).ToApi()).Produces(StatusCodes.Status204NoContent);
    }
}
