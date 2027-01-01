using System.Net;
using System.Text.Json.Serialization;
using Asp.Versioning;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.OpenApi;
using NetEscapades.AspNetCore.SecurityHeaders;
using Scalar.AspNetCore;
using SupportDesk.Audit;
using SupportDesk.Automation;
using SupportDesk.Documents;
using SupportDesk.FeatureFlags;
using SupportDesk.Feedback;
using SupportDesk.KnowledgeBase;
using SupportDesk.Notifications;
using SupportDesk.Reporting;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets;
using SupportDesk.Users;
using SupportDesk.Web;

var builder = WebApplication.CreateBuilder(args);
var services = builder.Services;
var config = builder.Configuration;
builder.WebHost.ConfigureKestrel(o => o.AddServerHeader = false);

// Audit goes first, because the others write to its table.
IModule[] modules =
[
    new AuditModule(), new FeatureFlagsModule(), new UsersModule(), new TicketsModule(), new DocumentsModule(), new NotificationsModule(),
    new KnowledgeBaseModule(), new AutomationModule(), new FeedbackModule(), new ReportingModule()
];
services.AddSharedKernel(config, [typeof(Program).Assembly, .. modules.Select(x => x.GetType().Assembly)]);
foreach (var module in modules) module.AddServices(services, config);

services.AddPolicies();
services.AddHeaders();
services.AddLimits(config);
services.AddSignalR();
services.AddProblemDetails();
services.AddExceptionHandler<ExpectedErrorHandler>();
services.AddExceptionHandler<UnexpectedErrorHandler>();
services.Configure<RouteHandlerOptions>(o => o.ThrowOnBadRequest = false);
services.ConfigureHttpJsonOptions(o =>
{
    o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
    o.SerializerOptions.NumberHandling = JsonNumberHandling.Strict;
});
services.AddApiVersioning(o =>
{
    o.ApiVersionReader = new UrlSegmentApiVersionReader();
    o.ReportApiVersions = true;
}).AddApiExplorer(o =>
{
    o.GroupNameFormat = "'v'V";
    o.SubstituteApiVersionInUrl = true;
}).AddOpenApi(o => o.Document.AddDocumentTransformer((doc, _, _) =>
{
    doc.Info.Title = "Support desk API";
    doc.Info.Description = $"Sign in first. Requests that change data also need the {Protection.AppHeader} header.";
    return Task.CompletedTask;
}));

// Sign-in cookies are locked with these keys. Keep them somewhere lasting, or everyone is signed out on a restart.
var keys = services.AddDataProtection().SetApplicationName("SupportDesk");
if (config["DataProtection:Folder"] is { Length: > 0 } folder) keys.PersistKeysToFileSystem(new DirectoryInfo(folder));

// Only believe the visitor address when it comes from our own web server.
services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var network in config.GetSection("TrustedProxies").Get<string[]>() ?? []) o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
});

var app = builder.Build();

app.UseSecurityHeaders();
app.UseForwardedHeaders();
app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseRouting();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();
app.RequireAppHeader();

// Every module's routes live under /api/v1. To add a v2, list it here and see "Versions" in the README.
var api = app.NewVersionedApi().MapGroup("/api/v{version:apiVersion}").HasApiVersion(1);
foreach (var module in modules) module.MapEndpoints(api);
app.MapHub<LiveHub>(LiveHub.Path).ExcludeFromDescription();
app.MapGet("/health", () => "ok").AllowAnonymous().ExcludeFromDescription();
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi().AllowAnonymous().WithDocumentPerVersion();
    app.MapScalarApiReference(o =>
    {
        o.WithTitle("Support desk API").DisableDefaultFonts();
        foreach (var version in app.DescribeApiVersions()) o.AddDocument(version.GroupName);
    }).AllowAnonymous().WithSecurityHeadersPolicy(HeaderPolicies.ApiDocs);
}

await app.Services.MigrateAllAsync();
await TicketsModule.AddDefaultsAsync(app.Services);
await UsersModule.CreateFirstAdminAsync(app.Services, config);
if (app.Environment.IsDevelopment() && config["Seed:SamplePassword"] is { Length: > 0 } samplePassword)
    await SampleData.AddAsync(app.Services, samplePassword);

app.Run();

public partial class Program;
