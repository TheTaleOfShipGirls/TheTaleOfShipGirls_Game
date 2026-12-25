using System.Diagnostics;
using System.Text.Json;
using Maritime.Simulation;

namespace Maritime.Headless;

/// <summary>What docs/figures.md reports. Each kind runs in a process of its own, so that peak memory belongs to it. Run tools/figures.sh.</summary>
internal static class Figures
{
    private const long Start = 14399, End = 43200;

    public static bool Print(string kind, string root)
    {
        switch (kind)
        {
            case "runs": Runs(root); break;
            case "save": Save(root); break;
            case "idle": Idle(root); break;
            case "records": Records(root); break;
            case "length": Length(root); break;
            default: return false;
        }
        return true;
    }

    /// <summary>The 32 runs of tools/compare.sh, with the files they write.</summary>
    private static void Runs(string root)
    {
        var folder = Directory.CreateTempSubdirectory("figures-");
        try
        {
            string[] scripts = [.. new[] { "on-time", "at-home", "interrupted", "default" }.Select(name => Path.Combine(root, $"samples/convoy-{name}.json"))];
            var time = Time(() => Compare.Run(Sample(root), Path.Combine(root, "samples/convoy.json"), Path.Combine(root, "tests/fixtures/convoy-14399.json"),
                14700, folder.FullName, scripts));
            Line($"32 runs of {(End - Start) / 1440.0:F0} days: {time.TotalSeconds:F2} s");
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static void Save(string root)
    {
        using var file = File.OpenRead(Path.Combine(root, "samples/convoy-interrupted.json"));
        var script = JsonReplaySource.Load(file);
        var replay = new Replay(Campaign.Start(Sample(root), script.Seed), script);
        replay.StepTo(End);
        var save = replay.Campaign.Save();
        var saving = Several(() => replay.Campaign.Save());
        var loading = Several(() => Campaign.Load(Sample(root), save));
        Line($"at the end of the sample, {CountOf(save)} records, {save.Length:N0} bytes: save {saving}, load {loading}");
    }

    /// <summary>Nothing is planned any more. One call for each minute is what a running clock does at most.</summary>
    private static void Idle(string root)
    {
        foreach (var (name, minutes) in new[] { ("day", (long)SimTime.MinutesPerDay), ("year", 365L * SimTime.MinutesPerDay) })
        {
            var campaign = Campaign.Start(Sample(root), 7);
            campaign.AdvanceTo(new(End));
            var records = CountOf(campaign.Save());
            var steps = Time(() =>
            {
                for (var i = 0L; i < minutes; i++) campaign.AdvanceTo(campaign.Now.Plus(1));
            });
            var leap = Time(() => campaign.AdvanceTo(campaign.Now.Plus(minutes)));
            if (CountOf(campaign.Save()) != records) throw new InvalidOperationException("Something happened.");
            Line($"an empty {name}, minute by minute: {steps.TotalMilliseconds:F2} ms, in one step: {leap.TotalMilliseconds:F3} ms");
        }
    }

    /// <summary>
    /// Three ships of one fleet sail to and fro without a pause, in the sample's world but with fuel that never ends and
    /// without its script. A record is a dated entry of the log or a dated event.
    /// </summary>
    private static void Records(string root)
    {
        foreach (var wanted in new[] { 1, 100, 10_000, 100_000 })
        {
            var (scenario, campaign) = Traffic(root);
            // Six of ten records of this traffic are entries of the log. The line says how many there really are.
            Sail(campaign, () => campaign.View().Log.Count >= wanted * 0.6);
            Report(scenario, campaign);
        }
    }

    /// <summary>The same traffic for as long as the sample, and for ten times as long.</summary>
    private static void Length(string root)
    {
        foreach (var days in new[] { 30, 300 })
        {
            var (scenario, campaign) = Traffic(root);
            var time = Time(() => Sail(campaign, () => campaign.Now.Minutes >= days * SimTime.MinutesPerDay));
            Line($"{days} days of traffic: played in {time.TotalSeconds:F2} s");
            Report(scenario, campaign);
        }
    }

    private static (Scenario, Campaign) Traffic(string root)
    {
        var sample = Sample(root).Details!;
        var scenario = Scenario.From(sample with
        {
            Stations = [.. sample.Stations.Select(x => x with { Fuel = 2_000_000_000 })],
            Fixture = null
        });
        return (scenario, Campaign.Start(scenario, 7));
    }

    private static void Sail(Campaign campaign, Func<bool> isEnough)
    {
        while (!isEnough())
        {
            foreach (var ship in campaign.View().Escorts.Where(x => x.Id.Value is "sh-a1" or "sh-a2" or "sh-a3" && x.Station is not null))
            {
                var command = new DispatchEscort(ship.Id, new(ship.Station!.Value.Value == "st-a1" ? "st-a2" : "st-a1"));
                if (campaign.Submit(new("po-af", campaign.NextNumber("po-af"), command)) is { Rejection: { } code })
                    throw new InvalidOperationException(code);
            }
            campaign.AdvanceTo(campaign.Now.Plus(1));
        }
    }

    private static void Report(Scenario scenario, Campaign campaign)
    {
        var save = campaign.Save();
        var records = CountOf(save);
        if (campaign.View().Log.OfType<OrderRefused>().Any()) throw new InvalidOperationException("An order was refused.");
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var copy = Campaign.Load(scenario, save);
        var held = GC.GetTotalMemory(forceFullCollection: true) - before;
        GC.KeepAlive(copy);
        Line($"{records:N0} records after {campaign.Now.Minutes / 1440.0:F1} days: {save.Length:N0} bytes, {held / 1024.0:N0} KiB in memory, "
            + $"save {Several(() => campaign.Save())}, load {Several(() => Campaign.Load(scenario, save))}, "
            + $"the leader's reports {Several(() => campaign.Reports("leader:gov-a"))}");
    }

    private static int CountOf(byte[] save)
    {
        using var file = JsonDocument.Parse(save);
        var state = file.RootElement.GetProperty("state");
        return state.GetProperty("log").GetArrayLength() + (state.TryGetProperty("events", out var events) ? events.GetArrayLength() : 0);
    }

    private static Scenario Sample(string root)
    {
        using var file = File.OpenRead(Path.Combine(root, "samples/convoy.json"));
        return new JsonScenarioSource(allowFixture: true).Load(file);
    }

    private static TimeSpan Time(Action action)
    {
        var watch = Stopwatch.StartNew();
        action();
        return watch.Elapsed;
    }

    /// <summary>The first time includes compiling the code. A player meets that once.</summary>
    private static string Several(Action action)
    {
        var times = Enumerable.Range(0, 21).Select(_ => Time(action).TotalMilliseconds).ToList();
        return $"{times.Skip(1).Order().ElementAt(10):F2} ms (first {times[0]:F0})";
    }

    private static void Line(string text) => Console.WriteLine(text + ".");
}
