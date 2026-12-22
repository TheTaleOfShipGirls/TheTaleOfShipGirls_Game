using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

public class ComparisonTests
{
    private static readonly byte[] Start = File.ReadAllBytes(Repo.PathTo("tests/fixtures/convoy-14399.json"));

    private static Scenario Sample()
    {
        using var file = File.OpenRead(Repo.PathTo("samples/convoy.json"));
        return new JsonScenarioSource(allowFixture: true).Load(file);
    }

    private static ReplayScript Script(string branch)
    {
        using var file = File.OpenRead(Repo.PathTo($"samples/convoy-{branch}.json"));
        return JsonReplaySource.Load(file);
    }

    private static Comparison Compare(Func<string, byte[], byte[]>? reload = null) => new(Sample(), Start, reload ?? ((_, state) => state));
    private static RunPlan Plan(string branch, long? reload = null, long step = RunPlan.Normal, Decider by = Decider.Player) =>
        new(branch, Script(branch), by, step, reload);

    private static RunDifference? Difference(Comparison comparison, RunPlan first, RunPlan second, bool withDeciders = true) =>
        comparison.FirstDifference(first, second, comparison.Play(first), comparison.Play(second), withDeciders);

    [Theory]
    [InlineData("on-time", new long[] { 14400, 15120, 15600, 15840, 17040, 19920 })]
    [InlineData("at-home", new long[] { 14400, 15120, 15600, 15840, 16560, 19440 })]
    [InlineData("interrupted", new long[] { 14400, 15000, 15120, 15600, 15840, 16320, 17760, 20640 })]
    public void A_reload_just_before_at_or_after_any_event_changes_nothing(string branch, long[] events)
    {
        var comparison = Compare();
        var whole = comparison.Play(Plan(branch)).Days;
        foreach (var minute in events.SelectMany(at => new[] { at - 1, at, at + 1 }).Where(at => at > 14399))
        {
            var run = comparison.Play(Plan(branch, minute));
            Assert.Equal(minute, run.ReloadMinute);
            Assert.Null(run.Error);
            Assert.Equal(whole.Select(day => day.Checksum), run.Days.Select(day => day.Checksum));
        }
    }

    [Theory]
    [InlineData(1)]
    [InlineData(59)]
    [InlineData(100_000)]
    public void The_length_of_a_step_changes_nothing(long step)
    {
        var comparison = Compare();
        Assert.Null(Difference(comparison, Plan("interrupted"), Plan("interrupted", step: step)));
    }

    [Fact]
    public void Each_script_is_played_eight_ways()
    {
        var plans = RunPlan.For("A", Script("interrupted"), 14700).ToList();
        Assert.Equal(["A-P-N-C", "A-P-N-R", "A-P-F-C", "A-P-F-R", "A-I-N-C", "A-I-N-R", "A-I-F-C", "A-I-F-R"], plans.Select(plan => plan.Name));
        foreach (var plan in plans)
            Assert.Equal([plan.DecidedBy == Decider.Ai ? "ai" : "player", null, plan.DecidedBy == Decider.Ai ? "ai" : "player"],
                plan.Script.Orders.Select(order => order.DecidedBy));
    }

    [Fact]
    public void The_first_differing_minute_and_value_are_named()
    {
        // The interruption is given at 14999, so it waits in only one of the two states from then on.
        var found = Difference(Compare(), Plan("on-time"), Plan("interrupted"));
        Assert.NotNull(found);
        Assert.Equal((15840, 14999, true), (found.Day, found.Minute, found.InSmallSteps));
        Assert.StartsWith("/", found.Path);
        Assert.NotEqual(found.FirstValue, found.SecondValue);
    }

    [Fact]
    public void Who_decided_is_in_the_state_but_not_in_the_effects()
    {
        var comparison = Compare();
        var plans = RunPlan.For("A", Script("on-time"), 14700).ToList();
        Assert.Null(Difference(comparison, plans[0], plans[4], withDeciders: false));
        var found = Difference(comparison, plans[0], plans[4]);
        Assert.NotNull(found);
        Assert.Contains("decidedBy", found.Path, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Effects_leave_out_the_decider_of_every_order_that_is_kept()
    {
        // Waiting, carried out, replaced and refused.
        Campaign Play(string by)
        {
            var script = new ReplayScript(7,
            [
                new(0, "po-af", Escort: "sh-a1", Destination: "st-b1", DecidedBy: by),
                new(0, "po-af", Escort: "sh-a1", Destination: "st-a2", DecidedBy: by),
                new(1, "po-af", Escort: "sh-a2", Destination: "st-b1", DecidedBy: by)
            ], 5);
            var replay = new Replay(Campaign.Start(Sample(), 7), script);
            replay.StepTo(5);
            replay.Campaign.Submit(new("po-af", 4, new DispatchEscort(new("sh-a3"), new("st-a2"))) { DecidedBy = by == "ai" ? Decider.Ai : Decider.Player });
            return replay.Campaign;
        }
        Campaign player = Play("player"), ai = Play("ai");
        Assert.Single(player.View().Pending);
        Assert.Contains(player.View().Log, entry => entry is OrderCarriedOut);
        Assert.Contains(player.View().Log, entry => entry is OrderReplaced);
        Assert.Contains(player.View().Log, entry => entry is OrderRefused);
        Assert.NotEqual(player.Checksum(), ai.Checksum());
        Assert.Equal(player.EffectsChecksum(), ai.EffectsChecksum());
    }

    [Fact]
    public void Different_effects_are_not_hidden()
    {
        var comparison = Compare();
        Assert.NotNull(Difference(comparison, Plan("on-time"), Plan("at-home"), withDeciders: false));
    }

    [Fact]
    public void A_run_that_stops_early_is_still_a_result()
    {
        var run = Compare((_, _) => throw new InvalidDataException("SAVE_CORRUPT")).Play(Plan("on-time", 16000));
        Assert.Equal(("SAVE_CORRUPT", null), (run.Error, run.ReloadMinute));
        Assert.Equal([14400, 15840], run.Days.Select(day => day.Minute));
        Assert.Equal(16000, run.Observed.Minute);
    }

    [Fact]
    public void A_reload_that_returns_another_state_stops_the_run()
    {
        var other = Campaign.Load(Sample(), Start);
        other.AdvanceTo(new(14700));
        Assert.NotNull(Compare((_, _) => other.Save()).Play(Plan("on-time", 14700)).Error);
    }

    [Fact]
    public void A_difference_that_does_not_come_back_is_still_reported()
    {
        var comparison = Compare();
        var plan = Plan("on-time");
        var run = comparison.Play(plan);
        var altered = run with { Days = [.. run.Days.Select(day => day.Minute == 15840 ? day with { Checksum = "0" } : day)] };
        Assert.Equal(new(plan.Name, plan.Name, 15840, 15840, "", null, null, false), comparison.FirstDifference(plan, plan, run, altered, true));
    }

    [Fact]
    public void The_observed_state_shows_a_ship_at_sea_and_an_order_that_waits()
    {
        var campaign = Campaign.Load(Sample(), Start);
        campaign.Submit(new("po-af", 1, new DispatchEscort(new("sh-a1"), new("st-a2"))) { DecidedBy = Decider.Ai });
        var before = Observed.Of(campaign, Sample());
        Assert.Equal(new("po-af", 1, null, null, "AI", "sh-a1 to st-a2", null, "WAITING"), Assert.Single(before.Orders));
        campaign.AdvanceTo(new(14500));
        var after = Observed.Of(campaign, Sample());
        Assert.Equal("st-a1>st-a2", after.Places["sh-a1"]);
        Assert.Equal("CARRIED_OUT", Assert.Single(after.Orders).Result);
    }
}
