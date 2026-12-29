using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.SharedKernel.Features;

/// <summary>
/// What we know when checking a flag. It's always built from the signed-in user or the ticket,
/// never from request headers, because a caller could fake those.
/// </summary>
public sealed record FlagContext(Guid? UserId = null, UserRole? Role = null, Guid? CompanyId = null);

public interface IFeatureFlagProvider
{
    /// <summary>Never throws. If the lookup fails, it returns the flag's safe default.</summary>
    Task<bool> IsEnabledAsync(string flag, FlagContext context, CancellationToken ct = default);
}

/// <summary>Builds the context for the current request.</summary>
public interface IFlagContextFactory
{
    Task<FlagContext> ForCurrentUserAsync(CancellationToken ct = default);
}

public sealed record FeatureDefinition(string Key, string Name, string Description, bool SafeDefault);

public static class Feature
{
    public const string Portal = "portal";
    public const string KnowledgeBase = "knowledge-base";
    public const string Automation = "automation";
    public const string Feedback = "feedback";
    public const string Email = "email";
    public const string CalendarView = "calendar-view";
    public const string LeastBusyAssignment = "least-busy-assignment";

    public static readonly IReadOnlyList<FeatureDefinition> All =
    [
        new(Portal, "Customer portal", "Customers can sign in, raise tickets and reply.", true),
        new(KnowledgeBase, "Knowledge base", "Help articles for staff and customers.", true),
        new(Automation, "Automation", "Rules that assign, tag and alert.", false),
        new(Feedback, "Customer feedback", "Ask for a rating once a ticket is resolved.", true),
        new(Email, "Outgoing email", "Send emails to staff and customers. Needs mail server settings.", false),
        new(CalendarView, "Calendar view", "See tickets by due date.", true),
        new(LeastBusyAssignment, "Assign to least busy", "Auto-assignment picks the agent with the fewest active tickets. When off, agents take turns.", false)
    ];
}

public static class FeatureEndpointExtensions
{
    /// <summary>Answers 404 when the feature is off, as if the endpoint isn't there.</summary>
    public static T RequireFeature<T>(this T builder, string flag) where T : IEndpointConventionBuilder =>
        builder.AddEndpointFilter(async (context, next) =>
        {
            var http = context.HttpContext;
            var flags = http.RequestServices.GetRequiredService<IFeatureFlagProvider>();
            var flagContext = await http.RequestServices.GetRequiredService<IFlagContextFactory>().ForCurrentUserAsync(http.RequestAborted);
            return await flags.IsEnabledAsync(flag, flagContext, http.RequestAborted)
                ? await next(context)
                : Results.Problem(statusCode: 404, title: "Not found");
        });
}
