using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.Api.Tests;

/// <summary>The version in the address, like /api/v1/tickets.</summary>
[Collection(nameof(App))]
public class VersionTests(App app)
{
    [Fact]
    public async Task Responses_list_the_versions_on_offer()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var response = await agent.Client.GetAsync("/api/v1/tickets");
        response.StatusCode.ShouldBe(HttpStatusCode.OK);
        response.Headers.GetValues("api-supported-versions").ShouldBe(["1"]);
    }

    [Theory]
    [InlineData("/api/tickets")]
    [InlineData("/api/v9/tickets")]
    public async Task An_address_without_a_real_version_is_not_found(string url)
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        (await agent.StatusOfAsync(url)).ShouldBe(404);
    }

    [Fact]
    public void Every_api_route_has_a_version_except_live_updates()
    {
        var routes = app.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Select(x => "/" + x.RoutePattern.RawText!.TrimStart('/')).Where(x => x.StartsWith("/api")).ToList();
        routes.Count.ShouldBeGreaterThan(50);
        routes.Where(x => !x.StartsWith("/api/v{version:apiVersion}/") && !x.StartsWith("/api/live")).ShouldBeEmpty();
    }

    [Fact]
    public async Task A_new_ticket_points_to_its_own_address()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var company = await app.CompanyAsync();
        var made = await agent.PostAsync("/api/v1/tickets", new
        {
            subject = "Where do I live?", description = "Here.", customerId = company.MemberId, categoryId = app.CategoryId, priority = "Low", channel = "Email", tags = Array.Empty<string>()
        });
        made.StatusCode.ShouldBe(HttpStatusCode.Created);
        (await agent.StatusOfAsync(made.Headers.Location!.ToString())).ShouldBe(200);
    }

    [Fact]
    public async Task Changes_still_need_the_app_header()
    {
        var response = await app.CreateClient().PostAsJsonAsync("/api/v1/auth/sign-in", new { email = "a@example.com", password = "x", rememberMe = false });
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await response.Content.ReadAsStringAsync()).ShouldContain("X-Requested-By");
    }

    [Fact]
    public async Task The_docs_show_the_full_address()
    {
        await using var development = app.WithWebHostBuilder(b => b.UseEnvironment("Development").UseSetting("Seed:SamplePassword", ""));
        var docs = await (await development.CreateClient().GetAsync("/openapi/v1.json")).ReadAsync();
        var paths = docs.GetProperty("paths").EnumerateObject().Select(x => x.Name).ToList();
        paths.Count.ShouldBeGreaterThan(50);
        paths.ShouldAllBe(x => x.StartsWith("/api/v1/"));
    }
}
