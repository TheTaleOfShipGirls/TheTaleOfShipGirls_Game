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

/// <param name="ReloadMinute">When the run really continued from a stored save.</param>
/// <param name="Error">Why the run stopped early, or null.</param>
public sealed record RunResult(string Name, string Branch, string Decider, long StepMinutes, long? ReloadMinute, string? Error,
    IReadOnlyList<RunDay> Days, Observed Observed);

/// <param name="Day">The first day boundary at which the runs differ.</param>
/// <param name="Path">Where the first differing value is in the saved state. Empty if the difference did not come back.</param>
/// <param name="InSmallSteps">Whether the runs also differ when both advance one minute at a time.</param>
public sealed record RunDifference(string First, string Second, long Day, long Minute, string Path, string? FirstValue, string? SecondValue, bool InSmallSteps);

/// <summary>Plays runs from one save and finds where two of them part.</summary>
/// <param name="reload">Stores a save under a name and reads it back.</param>
public sealed class Comparison(Scenario scenario, ReadOnlyMemory<byte> save, Func<string, byte[], byte[]> reload)
{
    /// <summary>A run that stops early still gives a result, with its error.</summary>
    public RunResult Play(RunPlan plan)
    {
        var run = Start(plan);
        var days = new List<RunDay>();
        string? error = null;
        try
        {
            for (var day = NextDay(run.Now); day <= plan.Script.UntilMinute; day += SimTime.MinutesPerDay)
            {
                run.To(day, plan.Step);
                days.Add(new(day, run.Campaign.Checksum(), run.Campaign.EffectsChecksum(), Observed.PlacesIn(run.Campaign.View())));
            }
            run.To(plan.Script.UntilMinute, plan.Step);
        }
        catch (Exception failure)
        {
            error = failure is InvalidDataException ? failure.Message : failure.GetType().Name;
        }
        return new(plan.Name, plan.Branch, plan.DecidedBy == Decider.Ai ? "ai" : "player", plan.Step, run.ReloadedAt, error, days, Observed.Of(run.Campaign, scenario));
    }

    private Run Start(RunPlan plan) => new(plan, new(Campaign.Load(scenario, save), plan.Script), state => Campaign.Load(scenario, reload(plan.Name, state)));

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

    private sealed class Run(RunPlan plan, Replay replay, Func<byte[], Campaign> reload)
    {
        public Campaign Campaign => replay.Campaign;
        public long Now => Campaign.Now.Minutes;
        public long? ReloadedAt { get; private set; }

        /// <summary>A step ends early at a day boundary, at the reload and at the target. Orders are given on time.</summary>
        public void To(long target, long step)
        {
            while (Now < target)
            {
                var stop = Math.Min(Math.Min(Now + step, NextDay(Now)), target);
                if (plan.ReloadAt is { } minute && minute > Now) stop = Math.Min(stop, minute);
                replay.StepTo(stop);
                if (Now != plan.ReloadAt) continue;
                replay.ContinueWith(reload(Campaign.Save()));
                ReloadedAt = Now;
            }
        }
    }
}
