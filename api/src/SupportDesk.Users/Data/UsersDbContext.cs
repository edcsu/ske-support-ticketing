using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Data;
using SupportDesk.Users.Domain;

namespace SupportDesk.Users.Data;

internal class UsersDbContext(DbContextOptions<UsersDbContext> options) : IdentityUserContext<AppUser, Guid>(options)
{
    public DbSet<Team> Teams => Set<Team>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.HasDefaultSchema("users");
        model.Entity<AppUser>(b =>
        {
            b.ToTable("users");
            b.Property(x => x.Name).HasMaxLength(120);
            b.HasIndex(x => x.CustomerId).IsUnique();
            b.HasOne<Team>().WithMany().HasForeignKey(x => x.TeamId).OnDelete(DeleteBehavior.SetNull);
        });
        model.Entity<IdentityUserClaim<Guid>>().ToTable("user_claims");
        model.Entity<IdentityUserLogin<Guid>>().ToTable("user_logins");
        model.Entity<IdentityUserToken<Guid>>().ToTable("user_tokens");
        model.Entity<Team>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(80);
            b.HasIndex(x => x.Name).IsUnique();
        });
        model.MapSharedTables();
    }

    protected override void ConfigureConventions(ModelConfigurationBuilder config) =>
        config.Properties<Enum>().HaveConversion<string>().HaveMaxLength(30);
}
