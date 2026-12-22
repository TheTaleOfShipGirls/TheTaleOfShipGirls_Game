using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

public class ScheduleTests
{
    [Fact]
    public void Events_run_by_time_then_phase_then_source_then_sequence()
    {
        var schedule = Schedule<string>.Empty
            .Add(new(6), Phase.Completion, "a", "later minute")
            .Add(new(5), Phase.Report, "a", "report")
            .Add(new(5), Phase.Deadline, "a", "deadline default")
            .Add(new(5), Phase.Command, "b", "reply b")
            .Add(new(5), Phase.Command, "a", "reply a, first")
            .Add(new(5), Phase.Command, "a", "reply a, second")
            .Add(new(5), Phase.Loss, "z", "loss")
            .Add(new(5), Phase.Completion, "z", "arrival")
            .Add(new(5), Phase.Planning, "a", "plan");
        Assert.Equal(["arrival", "loss", "reply a, first", "reply a, second", "reply b", "deadline default", "plan",
            "report", "later minute"], Drain(schedule));
    }

    [Fact]
    public void Sources_compare_by_code_point_not_by_culture()
    {
        var schedule = Schedule<string>.Empty
            .Add(new(1), Phase.Command, "a", "a").Add(new(1), Phase.Command, "B", "B").Add(new(1), Phase.Command, "é", "é");
        Assert.Equal(["B", "a", "é"], Drain(schedule));
    }

    [Fact]
    public void An_event_can_schedule_a_later_phase_of_its_own_minute()
    {
        var due = Schedule<string>.Empty.Add(new(5), Phase.Completion, "a", "x").Take(new(5))!.Value;
        Assert.Equal(["y"], Drain(due.Remaining.Add(new(5), Phase.Report, "a", "y")));
    }

    [Theory]
    [InlineData(5, Phase.Command)]
    [InlineData(5, Phase.Completion)]
    [InlineData(4, Phase.Report)]
    public void An_event_cannot_schedule_its_own_phase_or_the_past(long minute, Phase phase)
    {
        var due = Schedule<string>.Empty.Add(new(5), Phase.Command, "a", "x").Take(new(5))!.Value;
        Assert.Throws<InvalidOperationException>(() => due.Remaining.Add(new(minute), phase, "a", "y"));
    }

    [Fact]
    public void A_finished_minute_accepts_nothing_more()
    {
        var schedule = Schedule<string>.Empty.FinishAt(new(5));
        Assert.Throws<InvalidOperationException>(() => schedule.Add(new(5), Phase.Report, "a", "x"));
        Assert.Throws<InvalidOperationException>(() => schedule.FinishAt(new(4)));
    }

    [Fact]
    public void The_clock_cannot_pass_an_event_that_has_not_run()
    {
        var schedule = Schedule<string>.Empty.Add(new(5), Phase.Report, "a", "x");
        Assert.Null(schedule.Take(new(4)));
        Assert.Throws<InvalidOperationException>(() => schedule.FinishAt(new(5)));
    }

    private static List<string> Drain(Schedule<string> schedule)
    {
        var seen = new List<string>();
        while (schedule.Take(new(100)) is { } due)
        {
            seen.Add(due.Item);
            schedule = due.Remaining;
        }
        return seen;
    }
}
