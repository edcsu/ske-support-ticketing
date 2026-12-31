using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Time.Testing;
using Npgsql;
using SupportDesk.SharedKernel.Outbox;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;
using SupportDesk.Tickets.Domain;
using SupportDesk.Users;
using Testcontainers.PostgreSql;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace SupportDesk.Api.Tests;

[CollectionDefinition(nameof(App))]
public class AppCollection : ICollectionFixture<App>;

/// <summary>
/// The real app on a real Postgres. Uses the server in TEST_DATABASE when that's set, and starts one in Docker when it isn't.
/// Background workers are off, so tests decide when events are delivered.
/// </summary>
public class App : WebApplicationFactory<Program>, IAsyncLifetime
{
    public const string Password = "a-long-test-password";
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { Converters = { new JsonStringEnumConverter() } };

    private readonly string _database = $"supportdesk_test_{Guid.NewGuid():N}";
    private PostgreSqlContainer? _container;
    private string _server = "";
    private int _next;

    public string ConnectionString { get; private set; } = "";
    public FakeTimeProvider Clock { get; } = new(DateTimeOffset.UtcNow);
    public Guid CategoryId { get; private set; }

    public async ValueTask InitializeAsync()
    {
        _server = Environment.GetEnvironmentVariable("TEST_DATABASE") ?? "";
        if (_server.Length == 0)
        {
            _container = new PostgreSqlBuilder("postgres:17").Build();
            await _container.StartAsync();
            _server = _container.GetConnectionString();
        }
        await RunOnServerAsync($"create database {_database}");
        ConnectionString = new NpgsqlConnectionStringBuilder(_server) { Database = _database }.ConnectionString;
        CategoryId = await UseAsync<TicketsDbContext, Guid>(db => db.Categories.OrderBy(x => x.Name).Select(x => x.Id).FirstAsync());
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Database", ConnectionString);
        foreach (var limit in new[] { "PerMinute", "SignInPerAccount", "SignInPerIp", "UploadsPerMinute", "ExportsPerMinute", "ExportsAtOnce", "LiveConnections" })
            builder.UseSetting($"RateLimits:{limit}", "10000");
        builder.ConfigureServices(services =>
        {
            foreach (var worker in services.Where(x => x.ServiceType == typeof(IHostedService) && x.ImplementationType?.Namespace?.StartsWith("SupportDesk") == true).ToList())
                services.Remove(worker);
            services.AddSingleton<TimeProvider>(Clock);
        });
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await RunOnServerAsync($"drop database {_database} with (force)");
        if (_container is not null) await _container.DisposeAsync();
        GC.SuppressFinalize(this);
    }

    private async Task RunOnServerAsync(string sql)
    {
        await using var connection = new NpgsqlConnection(_server);
        await connection.OpenAsync();
        await new NpgsqlCommand(sql, connection).ExecuteNonQueryAsync();
    }

    public async Task<TResult> UseAsync<T, TResult>(Func<T, Task<TResult>> work) where T : notnull
    {
        await using var scope = Services.CreateAsyncScope();
        return await work(scope.ServiceProvider.GetRequiredService<T>());
    }

    /// <summary>Hands every waiting event to its handlers, like the background worker does.</summary>
    public async Task DeliverAsync()
    {
        while (await Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(default) > 0) { }
    }

    public HttpClient Browser(WebApplicationFactory<Program>? app = null)
    {
        var client = (app ?? this).CreateClient(new() { AllowAutoRedirect = false });
        client.DefaultRequestHeaders.Add("X-Requested-By", "tests");
        return client;
    }

    public async Task<Person> SignInAsync(UserRole role, Guid? customerId = null, WebApplicationFactory<Program>? app = null)
    {
        var n = Interlocked.Increment(ref _next);
        var email = $"person{n}@example.com";
        var ids = await UsersModule.AddSampleUsersAsync(Services, Password, [($"Person {n}", email, role, null, customerId)]);
        var client = Browser(app);
        (await client.PostAsJsonAsync("/api/v1/auth/sign-in", new { email, password = Password, rememberMe = false })).EnsureSuccessStatusCode();
        return new Person(ids[0], $"Person {n}", email, client);
    }

    /// <summary>A company with a lead and a normal customer, both with portal sign-ins.</summary>
    public async Task<TestCompany> CompanyAsync()
    {
        var n = Interlocked.Increment(ref _next);
        var company = new Company { Name = $"Company {n}" };
        var lead = new Customer { Name = $"Lead {n}", Email = $"lead{n}@example.com", CompanyId = company.Id, IsCompanyLead = true };
        var member = new Customer { Name = $"Member {n}", Email = $"member{n}@example.com", CompanyId = company.Id };
        await UseAsync<TicketsDbContext, int>(db =>
        {
            db.Add(company);
            db.AddRange(lead, member);
            return db.SaveChangesAsync();
        });
        return new TestCompany(company.Id, lead.Id, member.Id, await SignInAsync(UserRole.Customer, lead.Id), await SignInAsync(UserRole.Customer, member.Id));
    }

    public async Task<Guid> TicketAsync(Person staff, Guid customerId, string subject = "Something broke", TicketPriority priority = TicketPriority.Medium, Guid? assignee = null, Guid? team = null)
    {
        var made = await staff.PostAsync("/api/v1/tickets", new
        {
            subject, description = "Please help.", customerId, categoryId = CategoryId, priority, channel = TicketChannel.Email, assigneeId = assignee, teamId = team, tags = Array.Empty<string>()
        });
        return (await made.ReadAsync()).GetProperty("id").GetGuid();
    }

    public Task SetFlagAsync(Person admin, string key, bool on, object[]? rules = null, int rollout = 100) =>
        admin.PutAsync($"/api/v1/admin/flags/{key}", new { key, isEnabled = on, rollout, rules = rules ?? [] });
}

public record TestCompany(Guid Id, Guid LeadId, Guid MemberId, Person Lead, Person Member);

/// <summary>Someone signed in, with a few shortcuts for calling the API.</summary>
public record Person(Guid Id, string Name, string Email, HttpClient Client)
{
    public async Task<JsonElement> GetAsync(string url) => await (await Client.GetAsync(url)).ReadAsync();
    public async Task<int> StatusOfAsync(string url) => (int)(await Client.GetAsync(url)).StatusCode;
    public Task<HttpResponseMessage> PostAsync(string url, object body) => Client.PostAsJsonAsync(url, body, App.Json);
    public Task<HttpResponseMessage> PutAsync(string url, object body) => Client.PutAsJsonAsync(url, body, App.Json);
    public Task<HttpResponseMessage> ChangeAsync(object body) => Client.PatchAsJsonAsync("/api/v1/tickets", body, App.Json);

    public async Task MoveAsync(Guid ticket, params TicketStatus[] steps)
    {
        foreach (var status in steps) (await ChangeAsync(new { ids = new[] { ticket }, status })).EnsureSuccessStatusCode();
    }

    public Task<HttpResponseMessage> UploadAsync(Guid ticket, string name, byte[] bytes, bool isInternal = false)
    {
        var form = new MultipartFormDataContent { { new ByteArrayContent(bytes), "file", name }, { new StringContent(isInternal ? "true" : "false"), "isInternal" } };
        return Client.PostAsync($"/api/v1/tickets/{ticket}/documents", form);
    }
}

public static class ResponseExtensions
{
    public static async Task<JsonElement> ReadAsync(this HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new InvalidOperationException($"{(int)response.StatusCode}: {text}");
        return JsonDocument.Parse(text).RootElement;
    }

    public static string? Text(this JsonElement element, string name) => element.GetProperty(name).GetString();
}
