using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Data;
using SupportDesk.SharedKernel.Features;

namespace SupportDesk.FeatureFlags;

internal enum FlagAttribute { Environment, Company, Role, User }

/// <summary>"For these companies (or roles, users, environments), turn it on for this share of people."</summary>
internal record FlagRule(FlagAttribute Attribute, string[] Values, int Rollout);

internal class Flag : AuditableEntity
{
    public required string Key { get; init; }
    public bool IsEnabled { get; set; }

    /// <summary>Share of people, 0 to 100, who get the feature when no rule matches them.</summary>
    public int Rollout { get; set; } = 100;
    public List<FlagRule> Rules { get; set; } = [];

    public bool IsOnFor(FlagContext context, string environment)
    {
        if (!IsEnabled) return false;
        var match = Rules.FirstOrDefault(rule => rule.Values.Contains(ValueOf(rule.Attribute), StringComparer.OrdinalIgnoreCase));
        return InRollout(match?.Rollout ?? Rollout, context);

        string? ValueOf(FlagAttribute attribute) => attribute switch
        {
            FlagAttribute.Environment => environment,
            FlagAttribute.Company => context.CompanyId?.ToString(),
            FlagAttribute.Role => context.Role?.ToString(),
            _ => context.UserId?.ToString()
        };
    }

    /// <summary>The same person always lands on the same side, so the feature doesn't flicker for them.</summary>
    private bool InRollout(int percent, FlagContext context)
    {
        if (percent >= 100) return true;
        if (percent <= 0) return false;
        var who = context.UserId ?? context.CompanyId;
        if (who is null) return false; // No one to pick for, so leave part rollouts off.
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes($"{Key}:{who}"));
        return BitConverter.ToUInt32(hash) % 100 < percent;
    }
}

internal class FlagsDbContext(DbContextOptions<FlagsDbContext> options) : ModuleDbContext(options, "flags")
{
    public DbSet<Flag> Flags => Set<Flag>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<Flag>(b =>
        {
            b.Property(x => x.Key).HasMaxLength(60);
            b.HasIndex(x => x.Key).IsUnique();
            b.Property(x => x.Rules).AsJson();
        });
    }
}
