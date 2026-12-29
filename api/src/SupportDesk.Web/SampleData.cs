using SupportDesk.KnowledgeBase;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets;
using SupportDesk.Users;

namespace SupportDesk.Web;

/// <summary>Fills an empty database with made-up people and tickets, so there's something to look at in development.</summary>
internal static class SampleData
{
    public static async Task AddAsync(IServiceProvider services, string password)
    {
        if (await TicketsModule.HasTicketsAsync(services)) return;
        (string Name, string Email, UserRole Role, string? Team)[] staff =
        [
            ("Maya Fernandez", "maya@example.com", UserRole.Agent, "Billing"), ("Noah Brooks", "noah@example.com", UserRole.Agent, "Technical"),
            ("Amara Obi", "amara@example.com", UserRole.Agent, "Technical"), ("Leo Hart", "leo@example.com", UserRole.Agent, "Billing"),
            ("Sofia Marin", "sofia@example.com", UserRole.Manager, null)
        ];
        var ids = await UsersModule.AddSampleUsersAsync(services, password, staff.Select(x => (x.Name, x.Email, x.Role, x.Team, (Guid?)null)));
        var customers = await TicketsModule.AddSampleCustomersAsync(services);
        await UsersModule.AddSampleUsersAsync(services, password, customers.Select(x => (x.Name, x.Email, UserRole.Customer, (string?)null, (Guid?)x.Id)));
        await TicketsModule.AddSampleTicketsAsync(services, [.. staff.Zip(ids).Where(x => x.First.Role == UserRole.Agent).Select(x => (x.Second, x.First.Name))]);
        await KnowledgeBaseModule.AddSampleArticlesAsync(services);
    }
}
