using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Data;
using SupportDesk.Tickets.Domain;

namespace SupportDesk.Tickets.Data;

internal class TicketsDbContext(DbContextOptions<TicketsDbContext> options) : ModuleDbContext(options, "tickets")
{
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<Comment> Comments => Set<Comment>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<SlaPolicy> SlaPolicies => Set<SlaPolicy>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<SavedReply> SavedReplies => Set<SavedReply>();
    public DbSet<SavedView> SavedViews => Set<SavedView>();
    public DbSet<Watcher> Watchers => Set<Watcher>();
    public DbSet<TicketLink> Links => Set<TicketLink>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.HasSequence<long>("ticket_number").StartsAt(1001);

        model.Entity<Ticket>(b =>
        {
            b.Property(x => x.Subject).HasMaxLength(Ticket.MaxSubject);
            b.Property(x => x.Version).IsRowVersion();
            b.HasIndex(x => x.Number).IsUnique();
            b.HasIndex(x => new { x.Status, x.DueAtUtc });
            b.HasIndex(x => x.CustomerId);
            b.HasIndex(x => x.CompanyId);
            b.HasIndex(x => x.AssigneeId);
            b.HasIndex(x => x.CreatedAtUtc);
            b.HasIndex(x => x.ResolvedAtUtc);
            b.HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
            b.HasOne(x => x.Category).WithMany().HasForeignKey(x => x.CategoryId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Comment>(b =>
        {
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.AuthorName).HasMaxLength(120);
            b.HasIndex(x => new { x.TicketId, x.CreatedAtUtc });
            b.HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId);
        });
        model.Entity<Customer>(b =>
        {
            b.Property(x => x.Name).HasMaxLength(120);
            b.Property(x => x.Email).HasMaxLength(254);
            b.Property(x => x.Phone).HasMaxLength(40);
            b.HasIndex(x => x.Email).IsUnique();
            b.HasOne(x => x.Company).WithMany().HasForeignKey(x => x.CompanyId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<Company>(b => { b.Property(x => x.Name).HasMaxLength(120); b.HasIndex(x => x.Name).IsUnique(); });
        model.Entity<Category>(b => { b.Property(x => x.Name).HasMaxLength(60); b.HasIndex(x => x.Name).IsUnique(); });
        model.Entity<SlaPolicy>().HasIndex(x => x.Priority).IsUnique();
        model.Entity<Tag>(b => { b.Property(x => x.Name).HasMaxLength(40); b.HasIndex(x => x.Name).IsUnique(); });
        model.Entity<SavedReply>().Property(x => x.Title).HasMaxLength(100);
        model.Entity<SavedView>(b => { b.Property(x => x.Name).HasMaxLength(60); b.HasIndex(x => x.OwnerId); });
        model.Entity<Watcher>(b =>
        {
            b.HasKey(x => new { x.TicketId, x.UserId });
            b.HasOne<Ticket>().WithMany().HasForeignKey(x => x.TicketId);
        });
        model.Entity<TicketLink>(b =>
        {
            b.HasKey(x => new { x.FirstId, x.SecondId });
            b.HasOne<Ticket>().WithMany().HasForeignKey(x => x.FirstId);
            b.HasOne<Ticket>().WithMany().HasForeignKey(x => x.SecondId);
        });

        // Ids are made in code, so tell EF a set id doesn't mean "already saved".
        foreach (var type in model.Model.GetEntityTypes().Where(t => typeof(AuditableEntity).IsAssignableFrom(t.ClrType)))
            model.Entity(type.ClrType).Property(nameof(AuditableEntity.Id)).ValueGeneratedNever();
    }

    public async Task<long> NextTicketNumberAsync(CancellationToken ct) =>
        (await Database.SqlQueryRaw<long>("select nextval('tickets.ticket_number') as \"Value\"").ToListAsync(ct))[0];
}
