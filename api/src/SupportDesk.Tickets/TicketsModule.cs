using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.SharedKernel;
using SupportDesk.SharedKernel.Data;
using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Data;
using SupportDesk.Tickets.Domain;
using SupportDesk.Tickets.Endpoints;
using SupportDesk.Tickets.UseCases;

namespace SupportDesk.Tickets;

public sealed class TicketsModule : IModule
{
    public void AddServices(IServiceCollection services, IConfiguration config)
    {
        services.AddModuleDbContext<TicketsDbContext>(config, "tickets");
        services.AddScoped<TicketScope>();
        services.AddScoped<TicketTools>();
        services.AddHostedService<SlaJob>();
    }

    public void MapEndpoints(IEndpointRouteBuilder app) => TicketEndpoints.Map(app);

    /// <summary>Starting categories and SLA targets. Only fills in what's missing.</summary>
    public static async Task AddDefaultsAsync(IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TicketsDbContext>();
        if (!await db.Categories.AnyAsync())
            db.Categories.AddRange(new[] { "Billing", "Technical issue", "Account and login", "Subscription", "Other" }.Select(x => new Category { Name = x }));

        var hours = new Dictionary<TicketPriority, int> { [TicketPriority.Urgent] = 4, [TicketPriority.High] = 8, [TicketPriority.Medium] = 24, [TicketPriority.Low] = 72 };
        var have = await db.SlaPolicies.Select(x => x.Priority).ToListAsync();
        db.SlaPolicies.AddRange(hours.Where(x => !have.Contains(x.Key)).Select(x => new SlaPolicy { Priority = x.Key, TargetMinutes = x.Value * 60 }));
        await db.SaveChangesAsync();
    }

    public static Task<bool> HasTicketsAsync(IServiceProvider services) => SampleTickets.ExistAsync(services);

    /// <summary>Made-up customers and tickets for development. Returns the customers who should get a portal sign-in.</summary>
    public static Task<IReadOnlyList<(Guid Id, string Name, string Email)>> AddSampleCustomersAsync(IServiceProvider services) => SampleTickets.AddCustomersAsync(services);
    public static Task AddSampleTicketsAsync(IServiceProvider services, IReadOnlyList<(Guid Id, string Name)> agents) => SampleTickets.AddTicketsAsync(services, agents);
}
