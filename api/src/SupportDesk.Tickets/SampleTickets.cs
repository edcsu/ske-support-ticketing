using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;
using SupportDesk.Tickets.Domain;

namespace SupportDesk.Tickets;

/// <summary>Made-up data for development: 42 active tickets and about a year of finished ones.</summary>
internal static class SampleTickets
{
    private static readonly (string Name, string Company, bool Lead)[] People =
    [
        ("Daniel Osei", "Pine & Co", true), ("Grace Liu", "Pine & Co", false), ("Priya Nair", "Northwind Foods", true), ("Hannah Weiss", "Northwind Foods", false),
        ("Tom Becker", "Lakeside Clinic", true), ("Aisha Khan", "Lakeside Clinic", false), ("Kenji Mori", "Mori Trading", true), ("Mateo Cruz", "Bluebird Travel", true),
        ("Lena Fischer", "Bluebird Travel", false), ("Samuel Okello", "Kasese Coffee", true), ("Ruth Namara", "Kasese Coffee", false), ("Ivy Chen", "Harbor Books", true)
    ];

    private static readonly (string Subject, int Category, string Body)[] Topics =
    [
        ("Moving to the Business plan", 3, "We've outgrown the Starter plan. What changes if we move to Business, and does it start right away?"),
        ("Where is my replacement?", 4, "I was told a replacement was on its way last week. Nothing has arrived yet."),
        ("Charged twice for one order", 0, "My card was charged two times for the same order. Please refund one of them."),
        ("Discount code not working", 0, "The code from your newsletter says it's not valid when I check out."),
        ("Cannot reset my password", 2, "The reset email never arrives. I've checked my spam folder too."),
        ("Refund for a cancelled order", 0, "I cancelled within an hour but still haven't got my money back."),
        ("Invoice shows the old address", 0, "We moved offices in the spring. Can you put the new address on our invoices?"),
        ("Delay on a bulk order", 4, "We ordered 40 units and only 12 came. When will the rest ship?"),
        ("Invoice for November", 0, "I can't find the November invoice in my account."),
        ("App closes when I upload a photo", 1, "Every time I pick a photo from my phone, the app shuts down."),
        ("CSV import stops halfway", 1, "The import gets to about row 500 and then stops without a message."),
        ("Add a second admin", 2, "Our office manager needs admin rights as well. How do we add them?"),
        ("Remove unused seats", 3, "Three people left. Please take their seats off our next bill."),
        ("Reports page is very slow", 1, "The reports page takes almost a minute to open since Monday."),
        ("Two-step sign-in codes don't arrive", 2, "I don't get the text message with the code.")
    ];

    public static async Task<bool> ExistAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<TicketsDbContext>().Tickets.AnyAsync();
    }

    public static async Task<IReadOnlyList<(Guid, string, string)>> AddCustomersAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketsDbContext>();
        var companies = People.Select(x => x.Company).Distinct().ToDictionary(x => x, x => new Company { Name = x });
        db.Companies.AddRange(companies.Values);
        var customers = People.Select(p => new Customer
        {
            Name = p.Name, Email = $"{p.Name.ToLowerInvariant().Replace(' ', '.')}@example.com", CompanyId = companies[p.Company].Id, IsCompanyLead = p.Lead
        }).ToList();
        db.Customers.AddRange(customers);
        db.SavedReplies.AddRange(
            new SavedReply { Title = "Looking into it", Body = "Hi {customer},\n\nThanks for getting in touch about #{number}. I'm looking into it now and will write back soon.\n\n{agent}" },
            new SavedReply { Title = "Need more details", Body = "Hi {customer},\n\nCould you send a screenshot and tell us roughly when it happened? That will help us find it faster.\n\n{agent}" },
            new SavedReply { Title = "Refund sent", Body = "Hi {customer},\n\nYour refund is on its way. It can take up to 5 working days to show on your statement.\n\n{agent}" });
        await db.SaveChangesAsync();
        return [.. customers.Take(4).Select(x => (x.Id, x.Name, x.Email))];
    }

    public static async Task AddTicketsAsync(IServiceProvider services, IReadOnlyList<(Guid Id, string Name)> agents)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketsDbContext>();
        var random = new Random(42); // Same data every time.
        var now = DateTime.UtcNow;
        var customers = await db.Customers.ToListAsync();
        var categories = new[] { "Billing", "Technical issue", "Account and login", "Subscription", "Other" };
        var categoryIds = await db.Categories.ToDictionaryAsync(x => x.Name, x => x.Id);
        var targets = await db.SlaPolicies.ToDictionaryAsync(x => x.Priority, x => x.TargetMinutes);
        string[][] tagSets = [[], [], ["vip"], ["refund"], ["bug"], ["bug", "mobile"], ["renewal"]];

        // Oldest first, so numbers go up with time. A bit busier each month.
        var finished = Enumerable.Range(0, 434).Select(_ => now.AddDays(-365 * (1 - Math.Sqrt(random.NextDouble()))).AddDays(-4)).Order().Select(x => (At: x, Done: true));
        var active = Enumerable.Range(0, 42).Select(i => (At: now, Done: false));

        var index = 0;
        foreach (var (at, done) in finished.Concat(active))
        {
            var topic = Topics[done ? random.Next(Topics.Length) : index % Topics.Length];
            var priority = random.Next(10) switch { 0 => TicketPriority.Urgent, < 4 => TicketPriority.High, < 8 => TicketPriority.Medium, _ => TicketPriority.Low };
            var target = targets[priority];

            // Active tickets are spread over their allowed time: about 3 overdue, 8 due soon, the rest fine.
            var created = done ? at : now.AddMinutes(-target * (index < 3 ? 1.05 + index * 0.1 : index < 11 ? 0.78 + (index - 3) * 0.025 : random.NextDouble() * 0.7));
            var isNew = !done && index >= 11 && index % 4 == 0;
            var agent = agents[random.Next(agents.Count)];
            var ticket = Ticket.Create(await db.NextTicketNumberAsync(default), topic.Subject, topic.Body, customers[random.Next(customers.Count)],
                categoryIds[categories[topic.Category]], priority, (TicketChannel)random.Next(4), isNew && index % 8 == 0 ? null : agent.Id, null,
                tagSets[random.Next(tagSets.Length)], target, null, created);
            db.Tickets.Add(ticket);

            if (!isNew)
            {
                var worked = done ? target * (0.15 + random.NextDouble() * 1.0) : (now - created).TotalMinutes;
                var replyAt = created.AddMinutes(worked * 0.3);
                ticket.MoveTo(TicketStatus.Open, agent.Id, created.AddMinutes(worked * 0.1));
                db.Comments.Add(ticket.Reply($"Hi, thanks for writing in. I'm {agent.Name.Split(' ')[0]} and I'll sort this out with you.", agent.Id, agent.Name, true, false, [], replyAt).Value);
                if (random.Next(3) == 0)
                    db.Comments.Add(ticket.Reply("Seen this before. Check the account settings first.", agent.Id, agent.Name, true, true, [], replyAt.AddMinutes(worked * 0.1)).Value);
                if (done)
                {
                    ticket.MoveTo(TicketStatus.Resolved, agent.Id, created.AddMinutes(worked));
                    if (index % 9 != 0) ticket.MoveTo(TicketStatus.Closed, agent.Id, created.AddMinutes(worked + 60));
                }
                else if (index >= 11 && index % 5 == 0) ticket.MoveTo(TicketStatus.Pending, agent.Id, replyAt.AddMinutes(worked * 0.2));
            }
            ticket.CheckDeadline(now);
            ticket.ClearEvents(); // Old news. Nobody needs an alert about it.
            index++;
            if (done && index == 434) index = 0; // Start the active ones from zero.
        }
        db.Tags.AddRange(tagSets.SelectMany(x => x).Distinct().Select(x => new Tag { Name = x }));
        await db.SaveChangesAsync();
    }
}
