using System.Security.Cryptography;
using System.Text;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

public class ComparisonTests
{
    private static readonly byte[] Start = File.ReadAllBytes(Repo.PathTo("tests/fixtures/convoy-14399.json"));

    internal static Scenario Sample()
    {
        using var file = File.OpenRead(Repo.PathTo("samples/convoy.json"));
        return new JsonScenarioSource(allowFixture: true).Load(file);
    }

    private static ReplayScript Script(string branch)
    {
        using var file = File.OpenRead(Repo.PathTo($"samples/convoy-{branch}.json"));
        return JsonReplaySource.Load(file);
    }

    /// <summary>Keeps saves in memory. What is read can differ from what was written.</summary>
    private sealed class Store(Func<byte[], byte[]>? read = null) : ICampaignStore
    {
        private readonly Dictionary<string, byte[]> saves = [];
        public void Write(string slot, ReadOnlySpan<byte> save) => saves[slot] = save.ToArray();
        public byte[] Read(string slot, bool previous = false) => read is null ? saves[slot] : read(saves[slot]);
    }

    private static Comparison Compare(Func<byte[], byte[]>? read = null) => new(Sample(), Start, new Store(read));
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
    [InlineData(RunPlan.Fast)]
    public void The_length_of_a_step_up_to_a_day_changes_nothing(long step)
    {
        var comparison = Compare();
        Assert.Null(Difference(comparison, Plan("interrupted"), Plan("interrupted", step: step)));
    }

    [Theory]
    [InlineData("on-time")]
    [InlineData("at-home")]
    [InlineData("interrupted")]
    public void One_step_across_all_midnights_gives_the_same_end(string branch)
    {
        // The comparison stops at every midnight. This stops only where the script gives an order.
        var replay = new Replay(Campaign.Load(Sample(), Start), Script(branch));
        replay.StepTo(Script(branch).UntilMinute);
        Assert.True(replay.IsFinished);
        Assert.Equal(Compare().Play(Plan(branch, step: 1)).Days[^1].Checksum, replay.Campaign.Checksum());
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
        // One more thing is scheduled. It is the first value that differs in the order of the save.
        var last = long.Parse(found.FirstValue!);
        Assert.Equal(("/lastSequence", $"{last + 1}"), (found.Path, found.SecondValue));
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
        var run = Compare(_ => throw new InvalidDataException("SAVE_CORRUPT")).Play(Plan("on-time", 16000));
        Assert.Equal(("SAVE_CORRUPT", null), (run.Error, run.ReloadMinute));
        Assert.Equal([14400, 15840], run.Days.Select(day => day.Minute));
        Assert.Equal(16000, run.Observed.Minute);
    }

    [Fact]
    public void A_reload_that_returns_another_state_stops_the_run()
    {
        var other = Campaign.Load(Sample(), Start);
        other.AdvanceTo(new(14700));
        Assert.NotNull(Compare(_ => other.Save()).Play(Plan("on-time", 14700)).Error);
    }

    [Fact]
    public void A_run_continues_from_what_the_store_returns()
    {
        // The same campaign in other bytes. Only reading them back can give this checksum.
        byte[] read = [];
        var run = Compare(save => read = [.. save, (byte)'\n']).Play(Plan("on-time", 14700));
        Assert.Equal((null, 14700L), (run.Error, run.ReloadMinute));
        Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(read)), run.ReloadSha256);
        Assert.Equal("SAVE_CORRUPT", Compare(save => Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(save).Replace("\"now\":14700", "\"now\":14701"))).Play(Plan("on-time", 14700)).Error);
    }

    [Theory]
    [InlineData(RunPlan.Normal)]
    [InlineData(RunPlan.Fast)]
    public void A_run_reports_the_steps_it_really_took(long step)
    {
        // To the first midnight one minute, then whole days.
        var run = Compare().Play(Plan("on-time", step: step));
        Assert.Equal((1 + 20 * ((1440 + step - 1) / step), step), (run.Stops, run.LongestStep));
        Assert.Null(run.ReloadSha256);
    }

    [Theory]
    [InlineData(-5)]
    [InlineData(14399)]
    [InlineData(43201)]
    public void A_reload_that_never_happens_is_an_error(long minute) =>
        Assert.Equal("NOT_RELOADED", Compare().Play(Plan("on-time", minute)).Error);

    [Theory]
    [InlineData(17040, new long[] { 14400, 15840, 17040 })]
    [InlineData(17041, new long[] { 14400, 15840, 17041 })]
    [InlineData(17280, new long[] { 14400, 15840, 17280 })]
    public void The_end_is_compared_even_within_a_day(long end, long[] expected) =>
        Assert.Equal(expected, Compare().Play(Plan("on-time") with { Script = Script("on-time") with { UntilMinute = end } }).Days.Select(day => day.Minute));

    [Fact]
    public void Every_run_that_should_agree_is_compared()
    {
        var comparison = Compare();
        var played = RunPlan.For("A", Script("on-time"), 14700).Select(plan => (Plan: plan, Result: comparison.Play(plan))).ToList();
        Assert.Empty(comparison.Differences(played));
        foreach (var index in Enumerable.Range(0, played.Count))
        {
            var changed = played.ToList();
            RunDay Alter(RunDay day) => day with { Checksum = "0", Effects = "0" };
            changed[index] = changed[index] with { Result = changed[index].Result with { Days = [.. changed[index].Result.Days.Select(Alter)] } };
            Assert.Contains(comparison.Differences(changed), found => new[] { found.First, found.Second }.Contains(changed[index].Plan.Name));
            changed[index] = changed[index] with { Result = changed[index].Result with { Error = "SAVE_CORRUPT" } };
            Assert.Empty(comparison.Differences(changed));
        }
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
