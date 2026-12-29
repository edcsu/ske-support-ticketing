using SupportDesk.Automation;
using SupportDesk.Documents;
using SupportDesk.FeatureFlags;
using SupportDesk.SharedKernel.Features;
using SupportDesk.SharedKernel.Security;
using SupportDesk.Tickets.Contracts;

namespace SupportDesk.Unit.Tests;

public class OtherRulesTests
{
    private static readonly Guid Person = Guid.NewGuid();
    private static readonly Guid Company = Guid.NewGuid();
    private static Flag On(int rollout = 100, params FlagRule[] rules) => new() { Key = "test", IsEnabled = true, Rollout = rollout, Rules = [.. rules] };

    [Fact]
    public void A_flag_that_is_off_stays_off_whatever_the_rules_say() =>
        new Flag { Key = "test", IsEnabled = false, Rules = [new(FlagAttribute.User, [Person.ToString()], 100)] }.IsOnFor(new(Person), "Production").ShouldBeFalse();

    [Fact]
    public void Each_kind_of_rule_picks_the_right_people()
    {
        On(0, new FlagRule(FlagAttribute.User, [Person.ToString()], 100)).IsOnFor(new(Person), "Production").ShouldBeTrue();
        On(0, new FlagRule(FlagAttribute.Role, ["Manager"], 100)).IsOnFor(new(Person, UserRole.Manager), "Production").ShouldBeTrue();
        On(0, new FlagRule(FlagAttribute.Role, ["Manager"], 100)).IsOnFor(new(Person, UserRole.Agent), "Production").ShouldBeFalse();
        On(0, new FlagRule(FlagAttribute.Company, [Company.ToString()], 100)).IsOnFor(new(CompanyId: Company), "Production").ShouldBeTrue();
        On(0, new FlagRule(FlagAttribute.Environment, ["Staging"], 100)).IsOnFor(new(Person), "Staging").ShouldBeTrue();
        On(0, new FlagRule(FlagAttribute.Environment, ["Staging"], 100)).IsOnFor(new(Person), "Production").ShouldBeFalse();
    }

    [Fact]
    public void A_part_rollout_is_steady_and_about_the_right_size()
    {
        var people = Enumerable.Range(0, 2000).Select(_ => new FlagContext(Guid.NewGuid())).ToList();
        var first = people.Select(x => On(30).IsOnFor(x, "Production")).ToList();
        people.Select(x => On(30).IsOnFor(x, "Production")).ShouldBe(first);
        first.Count(x => x).ShouldBeInRange(500, 700);
        // Raising the share only ever adds people.
        people.Where((_, i) => first[i]).ShouldAllBe(x => On(60).IsOnFor(x, "Production"));
    }

    [Fact]
    public void Files_must_match_their_name()
    {
        FileRules.Check("a.pdf", "%PDF-1.7"u8.ToArray()).Problem.ShouldBeNull();
        FileRules.Check("a.pdf", "MZ this is a program"u8.ToArray()).Problem.ShouldNotBeNull();
        FileRules.Check("a.exe", "MZ"u8.ToArray()).Problem.ShouldNotBeNull();
        FileRules.Check("a.html", "<script>"u8.ToArray()).Problem.ShouldNotBeNull();
        FileRules.Check("a.txt", [1, 0, 2]).Problem.ShouldNotBeNull();
        FileRules.Check("a.docx", "PK broken"u8.ToArray()).Problem.ShouldNotBeNull();
        FileRules.Check("a.txt", []).Problem.ShouldNotBeNull();
        FileRules.CleanName(@"..\..\evil/../photo.png").ShouldBe("photo.png");
    }

    [Fact]
    public void Automation_rules_need_every_condition_to_match()
    {
        var ticket = new TicketSnapshot(Guid.NewGuid(), 1, "Refund please", TicketStatus.New, TicketPriority.Urgent, TicketChannel.Email, Guid.NewGuid(), Guid.NewGuid(), Company, null, null, ["vip"]);
        Rule With(params RuleCondition[] conditions) => new() { Name = "r", Conditions = [.. conditions], Actions = new(null, true, null, null, [], false, []) };

        With().Matches(ticket).ShouldBeTrue();
        With(new(RuleField.Priority, ["High", "Urgent"]), new(RuleField.SubjectContains, ["refund"]), new(RuleField.Tag, ["vip"])).Matches(ticket).ShouldBeTrue();
        With(new(RuleField.Priority, ["Urgent"]), new(RuleField.Channel, ["Phone"])).Matches(ticket).ShouldBeFalse();
        With(new RuleCondition(RuleField.Team, [Guid.NewGuid().ToString()])).Matches(ticket).ShouldBeFalse();
    }
}
