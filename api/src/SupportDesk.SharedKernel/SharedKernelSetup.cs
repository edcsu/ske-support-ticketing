using System.Reflection;
using FluentValidation;
using MediatR;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Outbox;
using SupportDesk.SharedKernel.Security;

namespace SupportDesk.SharedKernel;

public static class SharedKernelSetup
{
    public static void AddSharedKernel(this IServiceCollection services, IConfiguration config, Assembly[] moduleAssemblies)
    {
        services.AddHttpContextAccessor();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<ICurrentUser, HttpCurrentUser>();
        services.AddScoped<SaveInterceptor>();

        services.AddMediatR(x =>
        {
            x.RegisterServicesFromAssemblies(moduleAssemblies);
            x.AddOpenBehavior(typeof(ValidationBehavior<,>));
            x.NotificationPublisher = new RunAllPublisher();
        });
        services.AddValidatorsFromAssemblies(moduleAssemblies, includeInternalTypes: true);

        services.AddModuleDbContext<PlatformDbContext>(config, "outbox");
        // Contracts assemblies hold the event classes, so look in everything the modules reference.
        services.AddSingleton(new EventTypes(moduleAssemblies.Concat(moduleAssemblies
            .SelectMany(a => a.GetReferencedAssemblies())
            .Where(n => n.Name!.StartsWith("SupportDesk."))
            .Select(Assembly.Load))));
        services.AddSingleton<OutboxProcessor>();
        services.AddSingleton(new NpgsqlListener(config.GetConnectionString("Database")!));
        services.AddHostedService<OutboxWorker>();
    }
}
