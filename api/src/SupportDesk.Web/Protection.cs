using System.Security.Claims;
using System.Threading.RateLimiting;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.Web;

/// <summary>Who may do what, how often, and which headers go out.</summary>
internal static class Protection
{
    public const string AppHeader = "X-Requested-By";

    public static void AddPolicies(this IServiceCollection services) => services.AddAuthorizationBuilder()
        .SetFallbackPolicy(new Microsoft.AspNetCore.Authorization.AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build())
        .AddPolicy(Policies.Staff, x => x.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Manager), nameof(UserRole.Agent)))
        .AddPolicy(Policies.Manager, x => x.RequireRole(nameof(UserRole.Admin), nameof(UserRole.Manager)))
        .AddPolicy(Policies.Admin, x => x.RequireRole(nameof(UserRole.Admin)))
        .AddPolicy(Policies.Customer, x => x.RequireRole(nameof(UserRole.Customer)));

    public static void AddHeaders(this IServiceCollection services) => services.AddSecurityHeaderPolicies()
        .SetDefaultPolicy(x => x.AddDefaultApiSecurityHeaders().AddCustomHeader("Cache-Control", "no-store"))
        .AddPolicy(HeaderPolicies.Download, x => x.AddDefaultApiSecurityHeaders().AddCustomHeader("Cache-Control", "private, no-store")
            .AddContentSecurityPolicy(csp => { csp.AddDefaultSrc().None(); csp.AddFrameAncestors().None(); csp.AddSandbox(); }))
        // The docs page needs its own scripts and styles. It only runs in development.
        .AddPolicy(HeaderPolicies.ApiDocs, x => x.AddDefaultSecurityHeaders().AddContentSecurityPolicy(csp =>
        {
            csp.AddDefaultSrc().Self();
            csp.AddScriptSrc().Self().UnsafeInline();
            csp.AddStyleSrc().Self().UnsafeInline();
            csp.AddImgSrc().Self().Data();
            csp.AddFontSrc().Self().Data();
            csp.AddFrameAncestors().None();
        }));

    public static void AddLimits(this IServiceCollection services, IConfiguration config)
    {
        var limits = config.GetSection("RateLimits");
        int Limit(string name, int usual) => limits.GetValue(name, usual);
        static FixedWindowRateLimiterOptions PerMinute(int count) => new() { PermitLimit = count, Window = TimeSpan.FromMinutes(1) };

        services.AddRateLimiter(o =>
        {
            var everything = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                RateLimitPartition.GetFixedWindowLimiter(Caller(http), _ => PerMinute(Limit("PerMinute", 300))));
            // These two also limit how many can run at the same time.
            var atOnce = PartitionedRateLimiter.Create<HttpContext, string>(http =>
                http.Request.Path.StartsWithSegments(LiveHub.Path) ? AtOnce($"live:{Caller(http)}", Limit("LiveConnections", 5))
                : http.Request.Path.Value?.EndsWith("/export", StringComparison.OrdinalIgnoreCase) == true ? AtOnce($"export:{Caller(http)}", Limit("ExportsAtOnce", 2))
                : RateLimitPartition.GetNoLimiter(""));
            o.GlobalLimiter = PartitionedRateLimiter.CreateChained(everything, atOnce);

            o.AddPolicy(RateLimits.SignIn, http => RateLimitPartition.GetFixedWindowLimiter($"sign-in:{Ip(http)}", _ => PerMinute(Limit("SignInPerIp", 20))));
            o.AddPolicy(RateLimits.Uploads, http => RateLimitPartition.GetFixedWindowLimiter($"uploads:{Caller(http)}", _ => PerMinute(Limit("UploadsPerMinute", 20))));
            o.AddPolicy(RateLimits.Exports, http => RateLimitPartition.GetFixedWindowLimiter($"exports:{Caller(http)}", _ => PerMinute(Limit("ExportsPerMinute", 5))));

            o.OnRejected = async (context, ct) =>
            {
                var http = context.HttpContext;
                var wait = context.Lease.TryGetMetadata(MetadataName.RetryAfter, out var after) ? (int)Math.Ceiling(after.TotalSeconds) : 5;
                http.Response.StatusCode = 429;
                http.Response.Headers.RetryAfter = wait.ToString();
                await http.RequestServices.GetRequiredService<IProblemDetailsService>().TryWriteAsync(new()
                {
                    HttpContext = http,
                    ProblemDetails = new() { Status = 429, Title = "Too many requests", Detail = $"Please wait {wait} seconds and try again." }
                });
            };
        });
    }

    /// <summary>
    /// Other sites can't add this header to a request, so it proves a change came from our own pages.
    /// </summary>
    public static void RequireAppHeader(this WebApplication app) => app.Use(async (http, next) =>
    {
        var changesThings = !HttpMethods.IsGet(http.Request.Method) && !HttpMethods.IsHead(http.Request.Method) && !HttpMethods.IsOptions(http.Request.Method);
        if (changesThings && http.Request.Path.StartsWithSegments("/api") && !http.Request.Headers.ContainsKey(AppHeader))
        {
            await Results.Problem(statusCode: 400, title: "Missing header", detail: $"Requests that change data need the {AppHeader} header.").ExecuteAsync(http);
            return;
        }
        await next(http);
    });

    private static RateLimitPartition<string> AtOnce(string key, int count) =>
        RateLimitPartition.GetConcurrencyLimiter(key, _ => new ConcurrencyLimiterOptions { PermitLimit = count });

    private static string Caller(HttpContext http) => http.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? Ip(http);
    private static string Ip(HttpContext http) => http.Connection.RemoteIpAddress?.ToString() ?? "unknown";
}
