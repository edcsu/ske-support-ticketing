using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace SupportDesk.SharedKernel.Data;

/// <summary>Base for module contexts: own schema, plus the shared audit and outbox tables.</summary>
public abstract class ModuleDbContext(DbContextOptions options, string schema) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema(schema);
        model.MapSharedTables();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder config) =>
        config.Properties<Enum>().HaveConversion<string>().HaveMaxLength(30);
}

/// <summary>List of contexts to migrate at start-up, in the order they were added.</summary>
public sealed record ModuleContext(Type Type);

public static class ModuleDbContextExtensions
{
    public static void AddModuleDbContext<T>(this IServiceCollection services, IConfiguration config, string schema)
        where T : DbContext
    {
        services.AddSingleton(new ModuleContext(typeof(T)));
        services.AddDbContext<T>((sp, options) => options
            .UseNpgsql(config.GetConnectionString("Database"), pg => pg.MigrationsHistoryTable("__migrations", schema))
            .UseSnakeCaseNamingConvention()
            .AddInterceptors(sp.GetRequiredService<SaveInterceptor>()));
    }

    public static async Task MigrateAllAsync(this IServiceProvider services)
    {
        await using var scope = services.CreateAsyncScope();
        foreach (var context in scope.ServiceProvider.GetServices<ModuleContext>())
            await ((DbContext)scope.ServiceProvider.GetRequiredService(context.Type)).Database.MigrateAsync();
    }
}
