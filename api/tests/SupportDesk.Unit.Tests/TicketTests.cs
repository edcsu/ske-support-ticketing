using SupportDesk.Tickets.Contracts;
using SupportDesk.Tickets.Domain;

namespace SupportDesk.Unit.Tests;

public class TicketTests
{
    private static readonly DateTime Start = new(2026, 1, 5, 9, 0, 0, DateTimeKind.Utc);
    private static readonly Guid Agent = Guid.NewGuid();

    // 4 hours to resolve, so "due soon" starts after 3.
    private static Ticket New(int targetMinutes = 240) => Ticket.Create(
        1001, "Charged twice", "Please help", new Customer { Name = "Grace", Email = "grace@example.com" }, Guid.NewGuid(),
        TicketPriority.Urgent, TicketChannel.Email, Agent, null, [], targetMinutes, null, Start);

    private static Ticket In(TicketStatus status)
    {
        var ticket = New();
        TicketStatus[] steps = status switch
        {
            TicketStatus.New => [],
            TicketStatus.Open => [TicketStatus.Open],
            TicketStatus.Pending => [TicketStatus.Open, TicketStatus.Pending],
            TicketStatus.Resolved => [TicketStatus.Open, TicketStatus.Resolved],
            _ => [TicketStatus.Open, TicketStatus.Resolved, TicketStatus.Closed]
        };
        foreach (var step in steps) ticket.MoveTo(step, Agent, Start).IsSuccess.ShouldBeTrue();
        return ticket;
    }

    [Fact]
    public void Only_the_planned_moves_are_allowed()
    {
        (TicketStatus, TicketStatus)[] allowed =
        [
            (TicketStatus.New, TicketStatus.Open), (TicketStatus.Open, TicketStatus.Pending), (TicketStatus.Open, TicketStatus.Resolved),
            (TicketStatus.Pending, TicketStatus.Open), (TicketStatus.Resolved, TicketStatus.Closed), (TicketStatus.Resolved, TicketStatus.Open),
            (TicketStatus.Closed, TicketStatus.Open)
        ];
        foreach (var from in Enum.GetValues<TicketStatus>())
            foreach (var to in Enum.GetValues<TicketStatus>().Where(x => x != from))
                In(from).MoveTo(to, Agent, Start).IsSuccess.ShouldBe(allowed.Contains((from, to)), $"{from} to {to}");
    }

    [Fact]
    public void Pending_pauses_the_clock_and_moves_the_deadline()
    {
        var ticket = In(TicketStatus.Open);
        ticket.MoveTo(TicketStatus.Pending, Agent, Start.AddHours(1));
        ticket.DueAtUtc.ShouldBe(Start.AddHours(4));

        ticket.CheckDeadline(Start.AddDays(2));
        ticket.Events.OfType<TicketOverdue>().ShouldBeEmpty();

        ticket.MoveTo(TicketStatus.Open, Agent, Start.AddHours(11));
        ticket.DueAtUtc.ShouldBe(Start.AddHours(14));
        ticket.DueSoonAtUtc.ShouldBe(Start.AddHours(13));
    }

    [Theory]
    [InlineData(179, 0, 0)]
    [InlineData(180, 1, 0)]
    [InlineData(239, 1, 0)]
    [InlineData(240, 0, 1)]
    public void Warnings_come_at_the_right_minute(int minutes, int dueSoon, int overdue)
    {
        var ticket = New();
        ticket.CheckDeadline(Start.AddMinutes(minutes));
        ticket.Events.OfType<TicketDueSoon>().Count().ShouldBe(dueSoon);
        ticket.Events.OfType<TicketOverdue>().Count().ShouldBe(overdue);
    }

    [Fact]
    public void Each_warning_comes_once()
    {
        var ticket = New();
        foreach (var minutes in new[] { 180, 181, 240, 241, 500 }) ticket.CheckDeadline(Start.AddMinutes(minutes));
        ticket.Events.OfType<TicketDueSoon>().Count().ShouldBe(1);
        ticket.Events.OfType<TicketOverdue>().Count().ShouldBe(1);
    }

    [Fact]
    public void A_new_deadline_can_warn_again()
    {
        var ticket = New();
        ticket.CheckDeadline(Start.AddHours(4));
        ticket.SetPriority(TicketPriority.High, 480, Agent, Start.AddHours(4));
        ticket.CheckDeadline(Start.AddHours(8));
        ticket.Events.OfType<TicketOverdue>().Count().ShouldBe(2);
    }

    [Theory]
    [InlineData(TicketStatus.Pending, TicketStatus.Open)]
    [InlineData(TicketStatus.Resolved, TicketStatus.Open)]
    [InlineData(TicketStatus.New, TicketStatus.New)]
    public void A_customer_reply_brings_a_waiting_ticket_back(TicketStatus before, TicketStatus after)
    {
        var ticket = In(before);
        ticket.Reply("Still broken", null, "Grace", fromStaff: false, isInternal: false, [], Start.AddHours(1)).IsSuccess.ShouldBeTrue();
        ticket.Status.ShouldBe(after);
    }

    [Fact]
    public void Closed_tickets_take_no_replies()
    {
        In(TicketStatus.Closed).Reply("Hello?", null, "Grace", false, false, [], Start).IsSuccess.ShouldBeFalse();
        In(TicketStatus.Closed).Reply("For the record", Agent, "Maya", true, isInternal: true, [], Start).IsSuccess.ShouldBeTrue();
    }

    [Fact]
    public void A_customer_can_never_write_an_internal_note() =>
        New().Reply("Hi", null, "Grace", fromStaff: false, isInternal: true, [], Start).Value.IsInternal.ShouldBeFalse();

    [Fact]
    public void An_internal_note_is_not_a_first_reply()
    {
        var ticket = New();
        ticket.Reply("Looks like a double charge", Agent, "Maya", true, isInternal: true, [], Start);
        ticket.FirstReplyAtUtc.ShouldBeNull();
    }

    [Fact]
    public void Only_tickets_from_the_same_customer_can_be_merged() =>
        New().MergeInto(New(), Agent, Start).IsSuccess.ShouldBeFalse();
}
