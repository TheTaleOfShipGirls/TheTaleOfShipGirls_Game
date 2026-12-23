using System.Security.Cryptography;
using System.Text.Json.Nodes;

namespace Maritime.Simulation;

/// <summary>One of several runs that must agree. It starts from a save, and reloads its own save at one minute if that is given.</summary>
public sealed record RunPlan(string Branch, ReplayScript Script, Decider DecidedBy, long Step, long? ReloadAt)
{
    public const long Normal = 7, Fast = SimTime.MinutesPerDay;

    /// <summary>For example A-P-N-R: branch A, player, normal steps, reloaded.</summary>
    public string Name => $"{Branch}-{(DecidedBy == Decider.Ai ? 'I' : 'P')}-{(Step == Fast ? 'F' : 'N')}-{(ReloadAt is null ? 'C' : 'R')}";

    /// <summary>The same orders for both deciders, in both steps, with and without a reload.</summary>
    public static IEnumerable<RunPlan> For(string branch, ReplayScript script, long reloadAt) =>
        from decider in new[] { Decider.Player, Decider.Ai }
        from step in new[] { Normal, Fast }
        from reload in new long?[] { null, reloadAt }
        select new RunPlan(branch, script with
        {
            Orders = [.. script.Orders.Select(order => order?.Issuer is null ? order! : order with { DecidedBy = decider == Decider.Ai ? "ai" : "player" })]
        }, decider, step, reload);
}

/// <param name="Effects">The checksum of the state without the marks of who decided.</param>
public sealed record RunDay(long Minute, string Checksum, string Effects, IReadOnlyDictionary<string, string> Places);

/// <param name="StepMinutes">The step that was asked for.</param>
/// <param name="Stops">How often the run really stopped, counted while it ran.</param>
/// <param name="LongestStep">The most minutes the comparison advanced it at once.</param>
/// <param name="ReloadMinute">When the run continued from what the store returned.</param>
/// <param name="ReloadSha256">Of what the store returned.</param>
/// <param name="Error">Why the run stopped early, or null.</param>
public sealed record RunResult(string Name, string Branch, string Decider, long StepMinutes, long Stops, long LongestStep,
    long? ReloadMinute, string? ReloadSha256, string? Error,
    IReadOnlyList<RunDay> Days, Observed Observed);

/// <param name="Day">The first compared minute at which the runs differ: a day boundary or the end.</param>
/// <param name="Minute">The first differing minute, or the same as Day if they do not differ in small steps.</param>
/// <param name="Path">Where the first differing value is in the saved state. Empty if the difference did not come back.</param>
/// <param name="InSmallSteps">Whether the runs also differ when both advance one minute at a time.</param>
public sealed record RunDifference(string First, string Second, long Day, long Minute, string Path, string? FirstValue, string? SecondValue, bool InSmallSteps);

/// <summary>Plays runs from one save and finds where two of them part.</summary>
public sealed class Comparison(Scenario scenario, ReadOnlyMemory<byte> save, ICampaignStore store)
{
    /// <summary>A run that stops early still gives a result, with its error.</summary>
    public RunResult Play(RunPlan plan)
    {
        var run = Start(plan);
        var days = new List<RunDay>();
        string? error = null;
        try
        {
            // The end counts as a boundary, so that the last part of a day is compared too.
            while (run.Now < plan.Script.UntilMinute)
            {
                run.To(Math.Min(NextDay(run.Now), plan.Script.UntilMinute), plan.Step);
                days.Add(new(run.Now, run.Campaign.Checksum(), run.Campaign.EffectsChecksum(), Observed.PlacesIn(run.Campaign.View())));
            }
            if (plan.ReloadAt is not null && run.ReloadedAt is null) throw new InvalidDataException("NOT_RELOADED");
        }
        catch (Exception failure)
        {
            error = failure is InvalidDataException ? failure.Message : failure.GetType().Name;
        }
        return new(plan.Name, plan.Branch, plan.DecidedBy == Decider.Ai ? "ai" : "player", plan.Step, run.Stops, run.LongestStep,
            run.ReloadedAt, run.ReloadSha256, error, days, Observed.Of(run.Campaign, scenario));
    }

    private Run Start(RunPlan plan) => new(plan, new(Campaign.Load(scenario, save), plan.Script), scenario, store);

    /// <summary>
    /// Every difference between runs that should agree. Each is compared with the first of its branch and decider,
    /// and the first of each decider with the first of its branch by effects alone. Runs that stopped early are left out.
    /// </summary>
    public IReadOnlyList<RunDifference> Differences(IReadOnlyList<(RunPlan Plan, RunResult Result)> played)
    {
        var found = new List<RunDifference>();
        foreach (var branch in played.Where(run => run.Result.Error is null).GroupBy(run => run.Plan.Branch))
        {
            var groups = branch.GroupBy(run => run.Plan.DecidedBy).Select(group => group.ToList()).ToList();
            var pairs = groups.SelectMany(group => group.Skip(1).Select(run => (First: group[0], Second: run, WithDeciders: true)))
                .Concat(groups.Skip(1).Select(group => (First: groups[0][0], Second: group[0], WithDeciders: false)));
            foreach (var (first, second, withDeciders) in pairs)
                if (FirstDifference(first.Plan, second.Plan, first.Result, second.Result, withDeciders) is { } difference) found.Add(difference);
        }
        return found;
    }

    /// <summary>
    /// The first difference between two runs, or null. Both are repeated, from the last day on which they were
    /// equal in steps of one minute. Without deciders, the marks of who decided do not count.
    /// </summary>
    public RunDifference? FirstDifference(RunPlan first, RunPlan second, RunResult firstResult, RunResult secondResult, bool withDeciders)
    {
        var days = firstResult.Days.Zip(secondResult.Days).ToList();
        var parted = days.FindIndex(pair => withDeciders ? pair.First.Checksum != pair.Second.Checksum : pair.First.Effects != pair.Second.Effects);
        if (parted < 0) return null;
        var until = days[parted].First.Minute;
        Run left = Start(first), right = Start(second);
        if (parted > 0)
        {
            left.To(days[parted - 1].First.Minute, first.Step);
            right.To(days[parted - 1].First.Minute, second.Step);
        }
        while (left.Now < until)
        {
            left.To(left.Now + 1, 1);
            right.To(right.Now + 1, 1);
            if (Differ(true) is { } found) return found;
        }
        // The size of the steps matters. That is a fault of its own.
        (left, right) = (Start(first), Start(second));
        left.To(until, first.Step);
        right.To(until, second.Step);
        // Without a path the difference did not come back, so a run does not repeat itself.
        return Differ(false) ?? new(first.Name, second.Name, until, until, "", null, null, false);

        RunDifference? Differ(bool inSmallSteps)
        {
            byte[] a = left.Campaign.StateBytes(withDeciders), b = right.Campaign.StateBytes(withDeciders);
            return a.AsSpan().SequenceEqual(b) ? null : FirstPath(JsonNode.Parse(a), JsonNode.Parse(b), "") is var (path, x, y)
                ? new(first.Name, second.Name, until, left.Now, path, x, y, inSmallSteps) : null;
        }
    }

    private static (string Path, string? First, string? Second)? FirstPath(JsonNode? a, JsonNode? b, string path)
    {
        if (JsonNode.DeepEquals(a, b)) return null;
        if (a is JsonObject x && b is JsonObject y)
            return x.Select(pair => pair.Key).Union(y.Select(pair => pair.Key)).Select(key => FirstPath(x[key], y[key], $"{path}/{key}")).First(found => found is not null);
        if (a is JsonArray list && b is JsonArray other)
            return Enumerable.Range(0, Math.Max(list.Count, other.Count))
                .Select(index => FirstPath(index < list.Count ? list[index] : null, index < other.Count ? other[index] : null, $"{path}/{index}")).First(found => found is not null);
        return (path, a?.ToJsonString(), b?.ToJsonString());
    }

    private static long NextDay(long minute) => (minute / SimTime.MinutesPerDay + 1) * SimTime.MinutesPerDay;

    private sealed class Run(RunPlan plan, Replay replay, Scenario scenario, ICampaignStore store)
    {
        public Campaign Campaign => replay.Campaign;
        public long Now => Campaign.Now.Minutes;
        public long Stops { get; private set; }
        public long LongestStep { get; private set; }
        public long? ReloadedAt { get; private set; }
        public string? ReloadSha256 { get; private set; }

        /// <summary>A step ends early at a day boundary, at the reload and at the target. Orders are given on time.</summary>
        public void To(long target, long step)
        {
            while (Now < target)
            {
                var stop = Math.Min(Math.Min(Now + step, NextDay(Now)), target);
                if (plan.ReloadAt is { } minute && minute > Now) stop = Math.Min(stop, minute);
                var before = Now;
                replay.StepTo(stop);
                (Stops, LongestStep) = (Stops + 1, Math.Max(LongestStep, Now - before));
                if (Now != plan.ReloadAt) continue;
                var slot = plan.Name.ToLowerInvariant();
                store.Write(slot, Campaign.Save());
                var stored = store.Read(slot);
                replay.ContinueWith(Campaign.Load(scenario, stored));
                (ReloadedAt, ReloadSha256) = (Now, Convert.ToHexStringLower(SHA256.HashData(stored)));
            }
        }
    }
}
