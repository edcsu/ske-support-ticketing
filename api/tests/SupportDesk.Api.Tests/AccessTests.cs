using System.Net;
using System.Text.Json;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Api.Tests;

/// <summary>Who can see and do what.</summary>
[Collection(nameof(App))]
public class AccessTests(App app)
{
    [Fact]
    public async Task A_customer_only_sees_their_own_tickets_and_files()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var ours = await app.CompanyAsync();
        var theirs = await app.CompanyAsync();
        var leadsTicket = await app.TicketAsync(agent, ours.LeadId);
        var otherTicket = await app.TicketAsync(agent, theirs.MemberId);
        var file = (await (await agent.UploadAsync(leadsTicket, "a.txt", "hello"u8.ToArray())).ReadAsync()).GetProperty("id").GetGuid();

        foreach (var ticket in new[] { leadsTicket, otherTicket })
        {
            (await ours.Member.StatusOfAsync($"/api/portal/tickets/{ticket}")).ShouldBe(404);
            (await ours.Member.StatusOfAsync($"/api/tickets/{ticket}/documents")).ShouldBe(404);
            (await ours.Member.PostAsync($"/api/portal/tickets/{ticket}/replies", new { body = "hi" })).StatusCode.ShouldBe(HttpStatusCode.NotFound);
            (await ours.Member.UploadAsync(ticket, "a.txt", "x"u8.ToArray())).StatusCode.ShouldBe(HttpStatusCode.NotFound);
        }
        (await ours.Member.StatusOfAsync($"/api/documents/{file}/download")).ShouldBe(404);
        (await ours.Member.GetAsync("/api/portal/tickets?wholeCompany=true")).GetProperty("total").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task A_lead_sees_the_whole_company_until_the_switch_is_turned_off()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var manager = await app.SignInAsync(UserRole.Manager);
        var ours = await app.CompanyAsync();
        var theirs = await app.CompanyAsync();
        var membersTicket = await app.TicketAsync(agent, ours.MemberId);
        var outsideTicket = await app.TicketAsync(agent, theirs.MemberId);

        (await ours.Lead.StatusOfAsync($"/api/portal/tickets/{membersTicket}")).ShouldBe(200);
        (await ours.Lead.PostAsync($"/api/portal/tickets/{membersTicket}/replies", new { body = "Any news?" })).StatusCode.ShouldBe(HttpStatusCode.NoContent);
        (await ours.Lead.StatusOfAsync($"/api/portal/tickets/{outsideTicket}")).ShouldBe(404);
        (await ours.Lead.GetAsync("/api/portal/tickets")).GetProperty("total").GetInt32().ShouldBe(0);
        (await ours.Lead.GetAsync("/api/portal/tickets?wholeCompany=true")).GetProperty("total").GetInt32().ShouldBe(1);

        var change = new { name = "Lead", email = $"{Guid.NewGuid():N}@example.com", phone = (string?)null, companyId = ours.Id, isCompanyLead = false };
        (await manager.PutAsync($"/api/customers/{ours.LeadId}", change)).EnsureSuccessStatusCode();
        (await ours.Lead.StatusOfAsync($"/api/portal/tickets/{membersTicket}")).ShouldBe(404);
        (await ours.Lead.GetAsync("/api/portal/tickets?wholeCompany=true")).GetProperty("total").GetInt32().ShouldBe(0);
    }

    [Fact]
    public async Task Customers_never_receive_internal_notes_or_files()
    {
        var agent = await app.SignInAsync(UserRole.Agent);
        var company = await app.CompanyAsync();
        var ticket = await app.TicketAsync(agent, company.MemberId);
        await agent.PostAsync($"/api/tickets/{ticket}/replies", new { body = "SECRET note", isInternal = true });
        await agent.PostAsync($"/api/tickets/{ticket}/replies", new { body = "Hello there", isInternal = false });
        var file = (await (await agent.UploadAsync(ticket, "secret.txt", "SECRET"u8.ToArray(), isInternal: true)).ReadAsync()).GetProperty("id").GetGuid();

        var seen = JsonSerializer.Serialize(await company.Member.GetAsync($"/api/portal/tickets/{ticket}")) + JsonSerializer.Serialize(await company.Member.GetAsync($"/api/tickets/{ticket}/documents"));
        seen.ShouldContain("Hello there");
        seen.ShouldNotContain("SECRET");
        seen.ShouldNotContain("secret");
        (await company.Member.StatusOfAsync($"/api/documents/{file}/download")).ShouldBe(404);
    }

    [Theory]
    [InlineData(UserRole.Agent, "/api/tickets", 200)]
    [InlineData(UserRole.Agent, "/api/dashboard", 200)]
    [InlineData(UserRole.Agent, "/api/reports", 403)]
    [InlineData(UserRole.Agent, "/api/rules", 403)]
    [InlineData(UserRole.Agent, "/api/admin/flags", 403)]
    [InlineData(UserRole.Manager, "/api/reports", 200)]
    [InlineData(UserRole.Manager, "/api/admin/audit", 403)]
    [InlineData(UserRole.Admin, "/api/admin/audit", 200)]
    [InlineData(UserRole.Admin, "/api/portal/tickets", 403)]
    [InlineData(UserRole.Customer, "/api/tickets", 403)]
    [InlineData(UserRole.Customer, "/api/tickets/export?format=csv", 403)]
    [InlineData(UserRole.Customer, "/api/customers", 403)]
    [InlineData(UserRole.Customer, "/api/staff", 403)]
    [InlineData(UserRole.Customer, "/api/dashboard", 403)]
    [InlineData(UserRole.Customer, "/api/notifications", 403)]
    [InlineData(UserRole.Customer, "/api/articles", 403)]
    public async Task Each_role_reaches_only_its_own_pages(UserRole role, string url, int expected)
    {
        var customer = role == UserRole.Customer ? (await app.CompanyAsync()).Member : null;
        (await (customer ?? await app.SignInAsync(role)).StatusOfAsync(url)).ShouldBe(expected);
    }

    [Fact]
    public async Task Signed_out_people_get_a_401_and_changes_need_our_header()
    {
        (await app.Browser().GetAsync("/api/tickets")).StatusCode.ShouldBe(HttpStatusCode.Unauthorized);
        var agent = await app.SignInAsync(UserRole.Agent);
        agent.Client.DefaultRequestHeaders.Remove("X-Requested-By");
        (await agent.PostAsync("/api/auth/sign-out", new { })).StatusCode.ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact]
    public async Task Someone_who_is_turned_off_cannot_sign_in()
    {
        var admin = await app.SignInAsync(UserRole.Admin);
        var agent = await app.SignInAsync(UserRole.Agent);
        (await admin.PutAsync($"/api/admin/staff/{agent.Id}", new { name = agent.Name, email = agent.Email, role = UserRole.Agent, teamId = (Guid?)null, isActive = false })).EnsureSuccessStatusCode();
        (await app.Browser().PostAsync("/api/auth/sign-in", System.Net.Http.Json.JsonContent.Create(new { email = agent.Email, password = App.Password, rememberMe = false })))
            .IsSuccessStatusCode.ShouldBeFalse();
    }

    [Fact]
    public async Task A_new_person_sets_a_password_with_their_link_once()
    {
        var admin = await app.SignInAsync(UserRole.Admin);
        var email = $"{Guid.NewGuid():N}@example.com";
        var made = await (await admin.PostAsync("/api/admin/staff", new { name = "New Person", email, role = UserRole.Agent, teamId = (Guid?)null, isActive = true })).ReadAsync();
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(made.Text("setupUrl")!).Query);
        var visitor = new Person(Guid.Empty, "", "", app.Browser());
        var body = new { userId = query["user"].ToString(), token = query["token"].ToString(), password = "brand-new-password" };

        (await visitor.PostAsync("/api/auth/setup", body)).IsSuccessStatusCode.ShouldBeTrue();
        (await visitor.PostAsync("/api/auth/setup", body with { password = "someone-elses-password" })).IsSuccessStatusCode.ShouldBeFalse();
        (await visitor.PostAsync("/api/auth/sign-in", new { email, password = "brand-new-password", rememberMe = false })).IsSuccessStatusCode.ShouldBeTrue();
        // The link itself must not be stored anywhere an admin can browse.
        JsonSerializer.Serialize(await admin.GetAsync("/api/admin/audit")).ShouldNotContain(query["token"].ToString());
    }
}
