using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;

namespace SupportDesk.Api.Tests;

[Collection(nameof(App))]
public class TicketApiTests(App app)
{
    [Fact]
    public async Task Filters_tabs_and_counts_agree()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var company = await app.CompanyAsync();
        var open = await app.TicketAsync(agent, company.MemberId, "Alpha", TicketPriority.Urgent, agent.Id);
        var done = await app.TicketAsync(agent, company.MemberId, "Beta", TicketPriority.Low);
        await agent.MoveAsync(open, TicketStatus.Open);
        await agent.MoveAsync(done, TicketStatus.Open, TicketStatus.Resolved);
        var only = $"customerId={company.MemberId}";

        var all = await agent.GetAsync($"/api/v1/tickets?{only}");
        all.GetProperty("total").GetInt32().ShouldBe(2);
        var counts = all.GetProperty("counts");
        (counts.GetProperty("active").GetInt32(), counts.GetProperty("resolved").GetInt32()).ShouldBe((1, 1));
        (await Subjects($"tab=Resolved&{only}")).ShouldBe(["Beta"]);
        (await Subjects($"status=Open&status=New&{only}")).ShouldBe(["Alpha"]);
        (await Subjects($"agent=me&{only}")).ShouldBe(["Alpha"]);
        (await Subjects($"agent=none&{only}")).ShouldBe(["Beta"]);
        (await Subjects($"q=alph&{only}")).ShouldBe(["Alpha"]);
        (await Subjects($"sort=-priority&{only}")).ShouldBe(["Alpha", "Beta"]);
        (await Subjects($"sort=priority&{only}")).ShouldBe(["Beta", "Alpha"]);

        async Task<string?[]> Subjects(string query) =>
            [.. (await agent.GetAsync($"/api/v1/tickets?{query}")).GetProperty("items").EnumerateArray().Select(x => x.Text("subject"))];
    }

    [Fact]
    public async Task The_api_refuses_moves_the_rules_do_not_allow()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var ticket = await app.TicketAsync(agent, (await app.CompanyAsync()).MemberId);
        (await agent.ChangeAsync(new { ids = new[] { ticket }, status = TicketStatus.Closed })).StatusCode.ShouldBe(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task The_second_person_to_save_gets_a_409()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var ticket = await app.TicketAsync(agent, (await app.CompanyAsync()).MemberId);
        var t = await agent.GetAsync($"/api/v1/tickets/{ticket}");
        object Edit(string subject) => new
        {
            subject, description = "x", customerId = t.GetProperty("customer").Text("id"), categoryId = t.Text("categoryId"), priority = "Medium", channel = "Email", tags = Array.Empty<string>(),
            version = t.GetProperty("version").GetUInt32()
        };
        (await agent.PutAsync($"/api/v1/tickets/{ticket}", Edit("First"))).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await agent.PutAsync($"/api/v1/tickets/{ticket}", Edit("Second"))).StatusCode.ShouldBe(HttpStatusCode.Conflict);
        (await agent.GetAsync($"/api/v1/tickets/{ticket}")).Text("subject").ShouldBe("First");
    }

    [Fact]
    public async Task Bad_input_comes_back_as_field_errors()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var response = await agent.PostAsync("/api/v1/tickets", new { subject = "", description = "x", customerId = Guid.Empty, categoryId = app.CategoryId, priority = "Medium", channel = "Email" });
        response.StatusCode.ShouldBe(HttpStatusCode.BadRequest);
        response.Content.Headers.ContentType!.MediaType.ShouldBe("application/problem+json");
        var errors = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("errors");
        errors.TryGetProperty("subject", out _).ShouldBeTrue();
        errors.TryGetProperty("customerId", out _).ShouldBeTrue();
    }

    [Fact]
    public async Task Every_change_is_audited_without_secrets()
    {
        var admin = await app.SignInAsync(UserRole.Admin);
        var ticket = await app.TicketAsync(admin, (await app.CompanyAsync()).MemberId);
        await admin.MoveAsync(ticket, TicketStatus.Open);

        var rows = (await admin.GetAsync($"/api/v1/admin/audit?entityId={ticket}")).GetProperty("items").EnumerateArray().ToList();
        rows.Count.ShouldBe(2);
        rows[0].GetProperty("oldValues").GetProperty("Status").ToString().ShouldBe("New");
        rows[0].GetProperty("newValues").GetProperty("Status").ToString().ShouldBe("Open");
        rows[0].Text("userName").ShouldBe(admin.Name);

        var everything = await app.UseAsync<TicketsDbContext, List<AuditTrail>>(db => db.Set<AuditTrail>().AsNoTracking().ToListAsync());
        var text = string.Join("\n", everything.Select(x => x.OldValues + x.NewValues + string.Join(",", x.ChangedColumns)));
        text.ShouldNotContain("PasswordHash");
        text.ShouldNotContain("SecurityStamp");
        text.ShouldNotContain("Bytes");
    }

    [Fact]
    public async Task Merging_keeps_replies_notes_and_files()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var company = await app.CompanyAsync();
        var from = await app.TicketAsync(agent, company.MemberId, "Duplicate");
        var into = await app.TicketAsync(agent, company.MemberId, "Main");
        await agent.PostAsync($"/api/v1/tickets/{from}/replies", new { body = "Public words", isInternal = false });
        await agent.PostAsync($"/api/v1/tickets/{from}/replies", new { body = "Private words", isInternal = true });
        await agent.UploadAsync(from, "photo.txt", "x"u8.ToArray());

        var number = (await agent.GetAsync($"/api/v1/tickets/{into}")).GetProperty("number").GetInt64();
        (await agent.PostAsync($"/api/v1/tickets/{from}/merge", new { intoNumber = number })).EnsureSuccessStatusCode();
        await app.DeliverAsync();

        var comments = (await agent.GetAsync($"/api/v1/tickets/{into}")).GetProperty("comments").EnumerateArray().ToList();
        comments.ShouldContain(x => x.Text("body") == "Public words" && !x.GetProperty("isInternal").GetBoolean());
        comments.ShouldContain(x => x.Text("body") == "Private words" && x.GetProperty("isInternal").GetBoolean());
        (await agent.GetAsync($"/api/v1/tickets/{into}/documents")).GetArrayLength().ShouldBe(1);
        var old = await agent.GetAsync($"/api/v1/tickets/{from}");
        old.Text("status").ShouldBe("Closed");
        old.GetProperty("mergedInto").Text("id").ShouldBe(into.ToString());
    }
}
