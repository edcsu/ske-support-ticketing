using Microsoft.EntityFrameworkCore;
using SupportDesk.SharedKernel.Data;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Automation;

internal enum RuleTrigger { Created, Updated, DueSoon, Overdue }
internal enum RuleField { Priority, Status, Category, Channel, Company, Team, Tag, SubjectContains }

/// <summary>True when the ticket's field is any one of the values.</summary>
internal record RuleCondition(RuleField Field, string[] Values)
{
    public bool Matches(TicketSnapshot t) => Field switch
    {
        RuleField.Priority => Has(t.Priority.ToString()),
        RuleField.Status => Has(t.Status.ToString()),
        RuleField.Channel => Has(t.Channel.ToString()),
        RuleField.Category => Has(t.CategoryId.ToString()),
        RuleField.Company => Has(t.CompanyId?.ToString()),
        RuleField.Team => Has(t.TeamId?.ToString()),
        RuleField.Tag => t.Tags.Any(Has),
        RuleField.SubjectContains => Values.Any(v => t.Subject.Contains(v, StringComparison.OrdinalIgnoreCase)),
        _ => false
    };

    private bool Has(string? value) => value is not null && Values.Contains(value, StringComparer.OrdinalIgnoreCase);
}

/// <param name="AutoAssign">Pick someone for a ticket nobody owns yet. Uses the ticket's team if it has one.</param>
internal record RuleActions(Guid? AssignTo, bool AutoAssign, Guid? SetTeam, TicketPriority? SetPriority, string[] AddTags, bool NotifyAssignee, Guid[] NotifyPeople)
{
    public bool DoesSomething => AssignTo is not null || AutoAssign || SetTeam is not null || SetPriority is not null || AddTags.Length > 0 || NotifyAssignee || NotifyPeople.Length > 0;
}

internal class Rule : AuditableEntity
{
    public required string Name { get; set; }
    public bool IsEnabled { get; set; }
    public RuleTrigger Trigger { get; set; }

    /// <summary>All of these must match. None means every ticket.</summary>
    public List<RuleCondition> Conditions { get; set; } = [];
    public required RuleActions Actions { get; set; }

    /// <summary>Rules run from low to high.</summary>
    public int Position { get; set; }

    public bool Matches(TicketSnapshot ticket) => Conditions.All(x => x.Matches(ticket));
}

internal class RuleRun
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public Guid RuleId { get; init; }
    public Guid TicketId { get; init; }
    public long TicketNumber { get; init; }
    public DateTime RanAtUtc { get; init; } = DateTime.UtcNow;
    public required string Summary { get; init; }
}

/// <summary>Who got the last ticket in each group, so turns carry on after a restart.</summary>
internal class LastTurn
{
    public required string Group { get; init; }
    public Guid UserId { get; set; }
}

internal class AutomationDbContext(DbContextOptions<AutomationDbContext> options) : ModuleDbContext(options, "automation")
{
    public DbSet<Rule> Rules => Set<Rule>();
    public DbSet<RuleRun> Runs => Set<RuleRun>();
    public DbSet<LastTurn> Turns => Set<LastTurn>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        base.OnModelCreating(model);
        model.Entity<Rule>(b =>
        {
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Name).HasMaxLength(100);
            b.Property(x => x.Conditions).AsJson();
            b.Property(x => x.Actions).AsJson();
        });
        model.Entity<RuleRun>(b =>
        {
            b.Property(x => x.Id).ValueGeneratedNever();
            b.Property(x => x.Summary).HasMaxLength(500);
            b.HasIndex(x => new { x.RuleId, x.RanAtUtc });
            b.HasOne<Rule>().WithMany().HasForeignKey(x => x.RuleId);
        });
        model.Entity<LastTurn>().HasKey(x => x.Group);
    }
}
