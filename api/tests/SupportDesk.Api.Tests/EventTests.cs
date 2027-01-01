using MediatR;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.SignalR.Client;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.Notifications;
using SupportDesk.SharedKernel.Outbox;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;

namespace SupportDesk.Api.Tests;

/// <summary>The outbox and everything that runs from it: alerts, emails, live updates and automation.</summary>
[Collection(nameof(App))]
public class EventTests(App app)
{
    private Task<int> Waiting() => app.UseAsync<PlatformDbContext, int>(db => db.Messages.CountAsync(x => x.ProcessedAtUtc == null && x.ParkedAtUtc == null));

    [Fact]
    public async Task A_failed_save_sends_nothing()
    {
        await app.DeliverAsync();
        var agent = await app.SignInAsync(UserRole.Agent);
        var ticket = await app.TicketAsync(agent, (await app.CompanyAsync()).MemberId);
        await app.DeliverAsync();

        await app.UseAsync<TicketsDbContext, int>(async db =>
        {
            var row = await db.Tickets.FirstAsync(x => x.Id == ticket);
            row.MoveTo(TicketStatus.Open, agent.Id, DateTime.UtcNow);
            // Someone else saves first, so ours must fail.
            await db.Database.ExecuteSqlAsync($"update tickets.tickets set subject = 'Changed' where id = {ticket}");
            await Should.ThrowAsync<DbUpdateConcurrencyException>(() => db.SaveChangesAsync());
            return 0;
        });
        (await Waiting()).ShouldBe(0);
    }

    [Fact]
    public async Task A_message_comes_back_when_the_worker_that_took_it_crashed()
    {
        await app.DeliverAsync();
        var agent = await app.SignInAsync(UserRole.Agent);
        var owner = await app.SignInAsync(UserRole.Agent);
        await app.TicketAsync(agent, (await app.CompanyAsync()).MemberId, assignee: owner.Id);

        // Another worker took it a moment ago, so leave it alone.
        await app.UseAsync<PlatformDbContext, int>(db => db.Messages.Where(x => x.ProcessedAtUtc == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.LockedUntilUtc, app.Clock.GetUtcNow().UtcDateTime.AddMinutes(1))));
        await app.DeliverAsync();
        (await Alerts(owner)).ShouldBe(0);

        // That worker never finished. Once its minute is up, the message is ours.
        await app.UseAsync<PlatformDbContext, int>(db => db.Messages.Where(x => x.ProcessedAtUtc == null).ExecuteUpdateAsync(s => s.SetProperty(x => x.LockedUntilUtc, app.Clock.GetUtcNow().UtcDateTime.AddSeconds(-1))));
        await app.DeliverAsync();
        (await Alerts(owner)).ShouldBe(1);
    }

    [Fact]
    public async Task Several_workers_and_repeats_still_alert_once()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var owner = await app.SignInAsync(UserRole.Agent);
        var customer = (await app.CompanyAsync()).MemberId;
        for (var i = 0; i < 25; i++) await app.TicketAsync(agent, customer, $"Ticket {i}", assignee: owner.Id);

        await Task.WhenAll(Enumerable.Range(0, 4).Select(_ => app.DeliverAsync()));
        (await Alerts(owner)).ShouldBe(25);

        // Pretend every message was delivered a second time.
        await app.UseAsync<PlatformDbContext, int>(db => db.Messages.Where(x => x.Type.EndsWith("TicketCreated")).ExecuteUpdateAsync(s => s.SetProperty(x => x.ProcessedAtUtc, (DateTime?)null)));
        await app.DeliverAsync();
        (await Alerts(owner)).ShouldBe(25);
    }

    [Fact]
    public async Task A_message_that_keeps_failing_is_parked_and_can_be_retried()
    {
        await app.DeliverAsync();
        var admin = await app.SignInAsync(UserRole.Admin);
        var id = Guid.NewGuid();
        await app.UseAsync<PlatformDbContext, int>(db =>
        {
            db.Messages.Add(new OutboxMessage { Id = id, Type = "No.Such.Event", Payload = "{}", OccurredAtUtc = DateTime.UtcNow, NextTryAtUtc = DateTime.UtcNow, Attempts = OutboxProcessor.MaxAttempts - 1 });
            return db.SaveChangesAsync();
        });
        await app.DeliverAsync();

        var parked = (await admin.GetAsync("/api/v1/admin/outbox")).GetProperty("parked").EnumerateArray();
        parked.ShouldContain(x => x.Text("id") == id.ToString() && x.Text("lastError")!.Contains("No.Such.Event"));
        (await admin.PostAsync($"/api/v1/admin/outbox/{id}/retry", new { })).EnsureSuccessStatusCode();
        (await Waiting()).ShouldBe(1);
        await app.UseAsync<PlatformDbContext, int>(db => db.Messages.Where(x => x.Id == id).ExecuteDeleteAsync());
    }

    [Fact]
    public async Task The_minute_job_warns_once_when_a_ticket_runs_late()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var owner = await app.SignInAsync(UserRole.Agent);
        await app.TicketAsync(agent, (await app.CompanyAsync()).MemberId, priority: TicketPriority.Urgent, assignee: owner.Id);
        app.Clock.Advance(TimeSpan.FromHours(5));
        var job = ActivatorUtilities.CreateInstance<SlaJob>(app.Services);
        await job.RunOnceAsync(default);
        await job.RunOnceAsync(default);
        await app.DeliverAsync();
        var titles = (await owner.GetAsync("/api/v1/notifications")).GetProperty("items").EnumerateArray().Select(x => x.Text("title")!).ToList();
        titles.Count(x => x.Contains("overdue")).ShouldBe(1);
        titles.Count(x => x.Contains("due soon")).ShouldBe(0);
    }

    [Fact]
    public async Task Customer_emails_never_hold_internal_notes()
    {
        var admin = await app.SignInAsync(UserRole.Admin);
        await app.SetFlagAsync(admin, "email", true);
        var mail = new CatchEmails();
        await using var host = app.WithWebHostBuilder(b => b.ConfigureServices(s => s.AddSingleton<IEmailSender>(mail)));
        var company = await app.CompanyAsync();
        var ticket = await app.TicketAsync(admin, company.MemberId, "Email test");
        await admin.PostAsync($"/api/v1/tickets/{ticket}/replies", new { body = "SECRET note", isInternal = true });
        await admin.PostAsync($"/api/v1/tickets/{ticket}/replies", new { body = "We are on it", isInternal = false });

        while (await host.Services.GetRequiredService<OutboxProcessor>().RunOnceAsync(default) > 0) { }
        await app.SetFlagAsync(admin, "email", false);

        var toCustomer = mail.Sent.Where(x => x.Subject.Contains("Email test")).ToList();
        toCustomer.ShouldHaveSingleItem().Body.ShouldContain("We are on it");
        mail.Sent.ShouldAllBe(x => !x.Body.Contains("SECRET"));
    }

    [Fact]
    public async Task Mentions_and_watchers_get_alerts()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var colleague = await app.SignInAsync(UserRole.Agent);
        var watcher = await app.SignInAsync(UserRole.Agent);
        var ticket = await app.TicketAsync(agent, (await app.CompanyAsync()).MemberId);
        (await watcher.PutAsync($"/api/v1/tickets/{ticket}/watch", new { })).EnsureSuccessStatusCode();
        await agent.PostAsync($"/api/v1/tickets/{ticket}/replies", new { body = "Can you look?", isInternal = true, mentionedIds = new[] { colleague.Id } });
        await app.DeliverAsync();
        (await Alerts(colleague)).ShouldBe(1);
        (await Alerts(watcher)).ShouldBe(1);
        (await Alerts(agent)).ShouldBe(0);
    }

    [Fact]
    public async Task Open_pages_hear_about_changes_but_customers_do_not_hear_about_notes()
    {
        await app.DeliverAsync();
        var agent = await app.SignInAsync(UserRole.Agent);
        var company = await app.CompanyAsync();
        var outsider = await app.CompanyAsync();
        var ticket = await app.TicketAsync(agent, company.MemberId);
        await app.DeliverAsync();

        await using var staffPage = await ListenAsync(agent);
        await using var leadPage = await ListenAsync(company.Lead);
        await using var outsiderPage = await ListenAsync(outsider.Lead);

        await agent.PostAsync($"/api/v1/tickets/{ticket}/replies", new { body = "Between us", isInternal = true });
        await app.DeliverAsync();
        await staffPage.WaitForAsync(1);

        await agent.PostAsync($"/api/v1/tickets/{ticket}/replies", new { body = "Hello", isInternal = false });
        await app.DeliverAsync();
        await staffPage.WaitForAsync(2);
        await leadPage.WaitForAsync(1);

        leadPage.Heard.ShouldBe([ticket]);
        outsiderPage.Heard.ShouldBeEmpty();
    }

    [Fact]
    public async Task Rules_assign_in_turn_tag_and_never_loop()
    {
        var manager = await app.SignInAsync(UserRole.Manager);
        var admin = await app.SignInAsync(UserRole.Admin);
        var team = (await (await admin.PostAsync("/api/v1/admin/teams", new { name = $"Team {Guid.NewGuid():N}" })).ReadAsync()).GetProperty("id").GetGuid();
        var people = new[] { await app.SignInAsync(UserRole.Agent), await app.SignInAsync(UserRole.Agent) };
        foreach (var p in people)
            (await admin.PutAsync($"/api/v1/admin/staff/{p.Id}", new { name = p.Name, email = p.Email, role = "Agent", teamId = team, isActive = true })).EnsureSuccessStatusCode();
        await app.SetFlagAsync(admin, "automation", true);

        object Rule(string name, string trigger, object actions) => new { name, isEnabled = true, trigger, position = 1, conditions = new[] { new { field = "Team", values = new[] { team.ToString() } } }, actions };
        var assign = (await (await manager.PostAsync("/api/v1/rules", Rule("Share out", "Created", new { autoAssign = true, addTags = new[] { "Auto" }, notifyAssignee = false, notifyPeople = Array.Empty<Guid>() }))).ReadAsync()).GetGuid();
        // On its own, this one would set itself off for ever.
        var tag = (await (await manager.PostAsync("/api/v1/rules", Rule("Tag changes", "Updated", new { autoAssign = false, setPriority = "High", addTags = new[] { "touched" }, notifyAssignee = false, notifyPeople = Array.Empty<Guid>() }))).ReadAsync()).GetGuid();

        var customer = (await app.CompanyAsync()).MemberId;
        var tickets = new List<Guid>();
        for (var i = 0; i < 4; i++) tickets.Add(await app.TicketAsync(manager, customer, team: team));
        await app.DeliverAsync();

        var details = new List<System.Text.Json.JsonElement>();
        foreach (var id in tickets) details.Add(await manager.GetAsync($"/api/v1/tickets/{id}"));
        details.GroupBy(x => x.Text("assigneeId")).Select(x => (x.Key, x.Count())).ShouldBe([(people[0].Id.ToString(), 2), (people[1].Id.ToString(), 2)], ignoreOrder: true);
        details.ShouldAllBe(x => x.GetProperty("tags").EnumerateArray().Any(t => t.GetString() == "auto"));
        (await manager.GetAsync($"/api/v1/rules/{tag}/runs")).GetArrayLength().ShouldBe(0);

        await manager.MoveAsync(tickets[0], TicketStatus.Open);
        await app.DeliverAsync();
        (await manager.GetAsync($"/api/v1/rules/{tag}/runs")).GetArrayLength().ShouldBe(1);
        (await manager.GetAsync($"/api/v1/tickets/{tickets[0]}")).Text("priority").ShouldBe("High");

        await manager.Client.DeleteAsync($"/api/v1/rules/{assign}");
        await manager.Client.DeleteAsync($"/api/v1/rules/{tag}");
        await app.SetFlagAsync(admin, "automation", false);
    }

    private static async Task<int> Alerts(Person person) => (await person.GetAsync("/api/v1/notifications")).GetProperty("unread").GetInt32();

    private async Task<Listener> ListenAsync(Person person)
    {
        var me = person.Client;
        var connection = new HubConnectionBuilder().WithUrl(new Uri(app.Server.BaseAddress, "/api/live"), o =>
        {
            // Sends the person's own cookies, like their browser would.
            o.HttpMessageHandlerFactory = _ => new ThroughClient(me);
            o.Transports = Microsoft.AspNetCore.Http.Connections.HttpTransportType.LongPolling;
        }).Build();
        var listener = new Listener(connection);
        connection.On<Guid>("ticketChanged", id => { lock (listener.Heard) listener.Heard.Add(id); });
        await connection.StartAsync();
        return listener;
    }

    private sealed class ThroughClient(HttpClient client) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            var copy = new HttpRequestMessage(request.Method, request.RequestUri);
            if (request.Content is not null) copy.Content = new ByteArrayContent(await request.Content.ReadAsByteArrayAsync(ct));
            return await client.SendAsync(copy, HttpCompletionOption.ResponseHeadersRead, ct);
        }
    }

    private sealed class Listener(HubConnection connection) : IAsyncDisposable
    {
        public List<Guid> Heard { get; } = [];

        public async Task WaitForAsync(int count)
        {
            for (var i = 0; i < 100 && Heard.Count < count; i++) await Task.Delay(50);
            Heard.Count.ShouldBe(count);
        }

        public ValueTask DisposeAsync() => connection.DisposeAsync();
    }
}

internal class CatchEmails : IEmailSender
{
    public System.Collections.Concurrent.ConcurrentBag<EmailRequested> Sent { get; } = [];
    public Task SendAsync(EmailRequested email, CancellationToken ct)
    {
        Sent.Add(email);
        return Task.CompletedTask;
    }
}
