using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Api.Tests;

/// <summary>Rate limits, headers, feature flags, and the smaller modules.</summary>
[Collection(nameof(App))]
public class ProtectionTests(App app)
{
    [Fact]
    public async Task Too_many_requests_get_a_429_and_people_do_not_share_a_limit()
    {
        await using var strict = app.WithWebHostBuilder(b => b.UseSetting("RateLimits:PerMinute", "10"));
        var first = await app.SignInAsync(UserRole.Agent, app: strict);
        var second = await app.SignInAsync(UserRole.Agent, app: strict);

        HttpResponseMessage? blocked = null;
        for (var i = 0; i < 12 && blocked is null; i++)
            if (await first.Client.GetAsync("/api/v1/staff") is { StatusCode: HttpStatusCode.TooManyRequests } response) blocked = response;

        blocked.ShouldNotBeNull();
        blocked.Headers.RetryAfter!.Delta!.Value.TotalSeconds.ShouldBeInRange(1, 60);
        blocked.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        (await second.StatusOfAsync("/api/v1/staff")).ShouldBe(200);
    }

    [Fact]
    public async Task Sign_in_and_exports_have_tighter_limits()
    {
        await using var strict = app.WithWebHostBuilder(b => b.UseSetting("RateLimits:SignInPerAccount", "3").UseSetting("RateLimits:ExportsPerMinute", "2"));
        var agent = await app.SignInAsync(UserRole.Agent, app: strict);
        var visitor = new Person(Guid.Empty, "", "", app.Browser(strict));
        var codes = new List<int>();
        for (var i = 0; i < 4; i++) codes.Add((int)(await visitor.PostAsync("/api/v1/auth/sign-in", new { email = "nobody@example.com", password = "wrong", rememberMe = false })).StatusCode);
        codes.Last().ShouldBe(429);
        codes.Take(3).ShouldNotContain(429);

        var exports = new List<int>();
        for (var i = 0; i < 3; i++) exports.Add(await agent.StatusOfAsync("/api/v1/tickets/export?format=csv&q=nothing-like-this"));
        exports.ShouldBe([200, 200, 429]);
    }

    [Fact]
    public async Task Every_response_carries_the_security_headers()
    {
        foreach (var url in new[] { "/api/v1/tickets", "/no-such-page", "/health" })
        {
            var headers = (await app.Browser().GetAsync(url)).Headers;
            headers.GetValues("X-Content-Type-Options").ShouldBe(["nosniff"]);
            headers.GetValues("Content-Security-Policy").Single().ShouldContain("default-src 'none'");
            headers.Contains("Server").ShouldBeFalse();
        }
    }

    [Fact]
    public async Task A_feature_that_is_off_acts_as_if_it_is_not_there()
    {
        var admin = await app.SignInAsync(UserRole.Admin);
        var company = await app.CompanyAsync();
        var other = await app.CompanyAsync();
        try
        {
            await app.SetFlagAsync(admin, "portal", false);
            (await company.Member.StatusOfAsync("/api/v1/portal/tickets")).ShouldBe(404);

            await app.SetFlagAsync(admin, "portal", true, [new { attribute = "Company", values = new[] { company.Id.ToString() }, rollout = 100 }], rollout: 0);
            (await company.Member.StatusOfAsync("/api/v1/portal/tickets")).ShouldBe(200);
            (await other.Member.StatusOfAsync("/api/v1/portal/tickets")).ShouldBe(404);
        }
        finally { await app.SetFlagAsync(admin, "portal", true); }
    }

    [Fact]
    public async Task Flags_use_their_safe_default_when_the_lookup_fails()
    {
        await using var broken = app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IMemoryCache, BrokenCache>()));
        var flags = broken.Services.GetRequiredService<IFeatureFlagProvider>();
        (await flags.IsEnabledAsync(Feature.Portal, new())).ShouldBeTrue();
        (await flags.IsEnabledAsync(Feature.Automation, new())).ShouldBeFalse();
    }

    [Fact]
    public async Task Customers_only_find_published_articles_meant_for_them()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var customer = (await app.CompanyAsync()).Member;
        var word = $"zebra{Guid.NewGuid():N}"[..12];
        object Article(string title, string audience, bool isPublished) => new { title = $"{title} {word}", summary = "", body = "Text", topic = "General", audience, isPublished };
        await agent.PostAsync("/api/v1/articles", Article("Open", "Everyone", true));
        await agent.PostAsync("/api/v1/articles", Article("Draft", "Everyone", false));
        var secret = (await (await agent.PostAsync("/api/v1/articles", Article("Inside", "Staff", true))).ReadAsync()).GetGuid();

        (await agent.GetAsync($"/api/v1/articles?q={word}")).GetArrayLength().ShouldBe(3);
        (await customer.GetAsync($"/api/v1/portal/help?q={word}")).GetArrayLength().ShouldBe(1);
        (await customer.GetAsync($"/api/v1/portal/help/suggest?q=my {word} is broken")).GetArrayLength().ShouldBe(1);
        var slug = (await agent.GetAsync($"/api/v1/articles/{secret}")).Text("slug");
        (await customer.StatusOfAsync($"/api/v1/portal/help/{slug}")).ShouldBe(404);
        (await agent.Client.DeleteAsync($"/api/v1/articles/{secret}")).StatusCode.ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task A_resolved_ticket_can_be_rated_once_and_shows_in_the_report()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var manager = await app.SignInAsync(UserRole.Manager);
        var company = await app.CompanyAsync();
        var ticket = await app.TicketAsync(agent, company.MemberId, assignee: agent.Id);
        var url = $"/api/v1/portal/tickets/{ticket}/rating";
        (await company.Member.PostAsync(url, new { stars = 4 })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        await agent.MoveAsync(ticket, TicketStatus.Open, TicketStatus.Resolved);
        (await company.Member.PostAsync(url, new { stars = 9 })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        (await company.Member.PostAsync(url, new { stars = 4, comment = "Quick!" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await company.Member.PostAsync(url, new { stars = 1 })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);

        app.Clock.Advance(TimeSpan.FromMinutes(1));
        var to = Uri.EscapeDataString(app.Clock.GetUtcNow().AddDays(1).ToString("O"));
        var from = Uri.EscapeDataString(DateTimeOffset.UtcNow.AddDays(-1).ToString("O"));
        var mine = (await manager.GetAsync($"/api/v1/reports?from={from}&to={to}")).GetProperty("agents").EnumerateArray().Single(x => x.Text("agentId") == agent.Id.ToString());
        mine.GetProperty("rating").GetDouble().ShouldBe(4);
        mine.GetProperty("resolved").GetInt32().ShouldBe(1);
    }

    private sealed class BrokenCache : IMemoryCache
    {
        public ICacheEntry CreateEntry(object key) => throw new InvalidOperationException("Broken");
        public bool TryGetValue(object key, out object? value) => throw new InvalidOperationException("Broken");
        public void Remove(object key) { }
        public void Dispose() { }
    }
}
