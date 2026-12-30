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
            case "world": World(); break;
            case "leader" when File.Exists(root): Leader(root); break;
            case "leader": Leader(); break;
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
            // Old days may be cut, but nothing may be added.
            if (CountOf(campaign.Save()) > records) throw new InvalidOperationException("Something happened.");
            Line($"an empty {name}, minute by minute: {steps.TotalMilliseconds:F2} ms, in one step: {leap.TotalMilliseconds:F3} ms");
        }
    }

    /// <summary>
    /// Three ships of one fleet sail to and fro without a pause, in the sample's world but with fuel that never ends and
    /// without its script. A record is a dated entry of the log or a dated event.
    /// </summary>
    private static void Records(string root)
    {
        foreach (var wanted in new[] { 1, 100, 10_000, 25_000 })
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

    /// <summary>With the longest period, so that only the number of records could cut.</summary>
    private static (Scenario, Campaign) Traffic(string root)
    {
        var sample = Sample(root).Details!;
        var scenario = Scenario.From(sample with
        {
            Stations = [.. sample.Stations.Select(x => x with { Fuel = 2_000_000_000 })],
            Fixture = null,
            HistoryDays = 3650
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

    private static void Report(Scenario scenario, Campaign campaign, string leader = "leader:gov-a")
    {
        var save = campaign.Save();
        var records = CountOf(save);
        if (campaign.View().Log.OfType<OrderRefused>().Any()) throw new InvalidOperationException("An order was refused.");
        var before = GC.GetTotalMemory(forceFullCollection: true);
        var copy = Campaign.Load(scenario, save);
        var held = GC.GetTotalMemory(forceFullCollection: true) - before;
        GC.KeepAlive(copy);
        var kept = campaign.View().History;
        Line($"{records:N0} records, {(kept.FromDay is null ? "nothing cut" : $"kept from day {kept.FromDay}, cut by the {(kept.IsShorter ? "number" : "period")}")}, after {campaign.Now.Minutes / 1440.0:F1} days: {save.Length:N0} bytes, {held / 1024.0:N0} KiB in memory, "
            + $"save {Several(() => campaign.Save())}, load {Several(() => Campaign.Load(scenario, save))}, "
            + $"the leader's reports {Several(() => campaign.Reports(leader))}");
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

    /// <summary>In milliseconds, on the machine of docs/figures.md. No check fails on it, because a time depends on what else runs.</summary>
    private const double MidnightTarget = 50;

    /// <summary>
    /// The size of the whole world: 96 stations in 7 nations, and 300 ships with an officer each. Every ship sails to
    /// and fro without a pause, or a tenth of them do. Sea zones are not part of a campaign yet.
    /// </summary>
    private static void World()
    {
        const int nations = 7, stations = 96, ships = 300, year = 365;
        var scenario = WholeWorld(nations, stations, ships);
        Line($"{stations} stations, {nations} nations, {ships} ships");
        var idle = Campaign.Start(scenario, 7);
        var empty = Time(() =>
        {
            for (var i = 0; i < SimTime.MinutesPerDay; i++) idle.AdvanceTo(idle.Now.Plus(1));
        });
        Line($"an empty day, minute by minute: {empty.TotalMilliseconds:F2} ms");
        foreach (var (busy, distance, hasEconomy, hasShipments, isBuilding) in new[] { (ships / 10, 600, false, false, false), (ships, 600, false, false, false), (ships / 10, 600, true, false, false), (ships / 10, 600, true, true, false), (ships, 600, true, false, false), (ships, 600, true, true, false),
            (ships, 150, false, false, false), (ships, 150, true, false, false), (ships, 150, true, true, false), (ships, 600, true, true, true) })
        {
            scenario = WholeWorld(nations, stations, ships, distance);
            if (hasEconomy) scenario = WithEconomy(scenario);
            if (hasShipments) scenario = WithShipments(scenario);
            if (isBuilding) scenario = WithHulls(scenario);
            Line($"-- {busy} ships at sea, a voyage takes {distance / 15} hours{(hasEconomy ? ", with an economy" : "")}{(hasShipments ? $", with {scenario.Details!.Economy!.Shipments!.Length} shipments a day" : "")}{(isBuilding ? ", and every yard builds" : "")}");
            var campaign = Campaign.Start(scenario, 7);
            var midnights = new List<double>();
            var traffic = Shuttle(campaign, stations, busy, distance, midnights);
            if (isBuilding) traffic = Building(campaign, stations, traffic);
            // The first day compiles the code, and by the third every ship is at sea.
            traffic(3);
            // One can be in port for a minute between two voyages.
            if (campaign.View().Escorts.Count(x => x.Voyage is not null) < busy - 2) throw new InvalidOperationException("Not every ship sailed.");
            Line($"{busy} ships at sea, day 4: {Time(() => traffic(4)).TotalMilliseconds:F1} ms");
            traffic(30);
            Report(scenario, campaign, "leader:n-0");
            Line($"{busy} ships at sea, day 31: {Time(() => traffic(31)).TotalMilliseconds:F1} ms");
            Line($"{busy} ships at sea, from there to the end of the year: {Time(() => { for (var day = 32; day <= year; day++) traffic(day); }).TotalSeconds:F1} s");
            Report(scenario, campaign, "leader:n-0");
            if (isBuilding && campaign.View().Escorts.Count < 2 * ships) throw new InvalidOperationException("The yards did not build.");
            if (isBuilding) Line($"{campaign.View().Escorts.Count - ships} new ships, the leader's list of ships {Several(() => campaign.Ships("leader:n-0"))}");
            if (hasEconomy)
            {
                var order = new Order("ps-00", 99_999, new SetReserve(new("st-00"), "supplies", 1)) { InstructedBy = "leader:n-0" };
                Line($"the leader: {campaign.Reports("leader:n-0").Count:N0} reports, {campaign.Reports("leader:n-0").Count(x => x.Kind is EventKind.CargoSailed or EventKind.CargoArrived):N0} of cargo, "
                    + $"a page of a station {Several(() => campaign.Read("leader:n-0", new("st-00")))}, the days until a shortage of all her stations {Several(() => campaign.ShortDays("leader:n-0"))}, "
                    + $"the check of an order {Several(() => campaign.Preview(order))}");
            }
            Line($"what a fleet's move to each station would take {Several(() => campaign.Moves("leader:n-0", new("fl-00"), new("st-00")))}, loading the scenario {Several(() => Campaign.Start(scenario, 7))}");
            var kept = midnights.TakeLast(year - 31).Order().ToList();
            var most = kept[kept.Count * 95 / 100];
            Line($"the minute of midnight, days 32 to 365: median {kept[kept.Count / 2]:F1} ms, 95 of 100 below {most:F1} ms, longest {kept[^1]:F1} ms. "
                + $"Target of {MidnightTarget} ms for 95 of 100: {(most <= MidnightTarget ? "met" : "NOT MET")}");
        }
    }

    /// <summary>
    /// What a window asks once after a midnight, in a world of 96 stations with 290 standing shipments: for each of seven nations, and for
    /// one that holds all of it, which is the most that there can be.
    /// </summary>
    private static void Leader()
    {
        const int stations = 96, ships = 300, shipments = 290;
        foreach (var nations in new[] { 7, 1 })
        {
            var scenario = WithShipments(WithEconomy(WholeWorld(nations, stations, ships)));
            var economy = scenario.Details!.Economy!;
            var supplies = economy.Shipments!;
            scenario = Scenario.From(scenario.Details with { Economy = economy with { Shipments = [.. supplies, .. supplies.Take(shipments - supplies.Length).Select(x => x with { Good = "fuel" })] } });
            var campaign = Campaign.Start(scenario, 7);
            // Every fifth station keeps all supplies back, so there is something to tell.
            for (var station = 0; station < stations; station += 5)
                if (campaign.Submit(new($"ps-{station:D2}", 1, new SetReserve(new($"st-{station:D2}"), "supplies", 1_000_000)) { InstructedBy = $"leader:n-{station % nations}" }) is { Rejection: { } code })
                    throw new InvalidOperationException(code);
            AskEachLeader(scenario, campaign, Shuttle(campaign, stations, ships, 600, []));
        }
    }

    /// <summary>The same for a scenario from a file, in which nobody gives an order.</summary>
    private static void Leader(string path)
    {
        using var file = File.OpenRead(path);
        var scenario = new JsonScenarioSource(allowFixture: false).Load(file);
        var campaign = Campaign.Start(scenario, 7);
        AskEachLeader(scenario, campaign, day => campaign.AdvanceTo(new((long)day * SimTime.MinutesPerDay)));
    }

    /// <summary>Each leader asks for her alerts and her overview, together and only once, in the minute of each midnight.</summary>
    private static void AskEachLeader(Scenario scenario, Campaign campaign, Action<int> play)
    {
        const int warm = 5, days = 60;
        string[] offices = [.. scenario.Details!.Governments.Where(x => x.Leader is not null).Select(x => $"leader:{x.Id}")];
        var times = new List<(double Time, string Office, int Day)>();
        var first = 0.0;
        for (var day = 1; day <= days; day++)
        {
            play(day);
            foreach (var office in offices)
            {
                var time = Time(() => { campaign.Alerts(office, 15); campaign.Overview(office); }).TotalMilliseconds;
                // The first days compile the code. A player meets that once.
                if (day <= warm) first = Math.Max(first, time);
                else times.Add((time, office, day));
            }
        }
        times.Sort();
        var worst = times[^1];
        var seen = campaign.Overview(worst.Office)!;
        Line($"-- {offices.Length} leaders, {scenario.Details.Stations.Length} stations, {scenario.Details.Economy?.Shipments?.Length ?? 0} shipments, {scenario.Details.Escorts.Length} ships, each leader once at each midnight of days {warm + 1} to {days}");
        Line($"alerts and overview together: median {times[times.Count / 2].Time:F1} ms, 95 of 100 below {times[times.Count * 95 / 100].Time:F1} ms, longest {worst.Time:F1} ms "
            + $"for a leader of {seen.Stations} stations on day {worst.Day}, with {campaign.Alerts(worst.Office, 15).Count} alerts at the end. Days 1 to {warm}, while the code is compiled: at most {first:F0} ms");
        Forecasts(campaign, offices);
    }

    /// <summary>The leader with the most stations asks what each of several ports could send to one of them every day.</summary>
    private static void Forecasts(Campaign campaign, string[] offices)
    {
        var (office, stations) = offices.Select(x => (Office: x, Stations: campaign.ShortDays(x).Keys.Order().ToList())).MaxBy(x => x.Stations.Count);
        var plans = stations.Skip(1).Select(x => new CargoPlan(x, stations[0], new([KeyValuePair.Create("supplies", 1L)]), true)).ToList();
        plans = [.. plans.Zip(campaign.ForecastCargo(office, plans) ?? []).Where(x => x.Second.Code is null).Select(x => x.First)];
        foreach (var count in new[] { 1, 11 }.Where(x => x <= plans.Count))
        {
            CargoPlan[] asked = [.. plans.Take(count)];
            Line($"what {count} daily order{(count == 1 ? "" : "s")} for cargo would do, for a leader of {stations.Count} stations: {Several(() => campaign.ForecastCargo(office, asked))}");
        }
    }

    /// <summary>Each nation's stations form a chain, and each station has a fleet that shuttles to its neighbour.</summary>
    private static Scenario WholeWorld(int nations, int stations, int ships, int distance = 600)
    {
        string NationOf(int station) => $"n-{station % nations}";
        string Neighbour(int station) => $"st-{NeighbourOf(station, stations):D2}";
        int[] places = [.. Enumerable.Range(0, stations)], hulls = [.. Enumerable.Range(0, ships)];
        return Scenario.From(new(ScenarioV2.Version, new Dictionary<string, string>(),
            [.. Enumerable.Range(0, nations).Select(x => new Government($"n-{x}", $"ch-{x:D3}"))], [],
            [.. places.Select(x => new Station($"st-{x:D2}", NationOf(x), 2_000_000_000, 0))],
            [.. places.SelectMany(x => new[] { new Route($"st-{x:D2}", Neighbour(x), distance), new Route(Neighbour(x), $"st-{x:D2}", distance) }).Distinct()],
            [.. places.Select(x => new FleetEntry($"fl-{x:D2}", NationOf(x)))],
            [.. hulls.Select(x => new Ship($"sh-{x:D3}", $"fl-{x % stations:D2}", $"st-{x % stations:D2}", 15, 50))],
            [.. hulls.Select(x => new Character($"ch-{x:D3}", NationOf(x % stations), [], $"sh-{x:D3}"))],
            [.. places.Select(x => new Post($"ps-{x:D2}", Post.StationKind, $"st-{x:D2}", null)),
                .. places.Select(x => new Post($"pf-{x:D2}", Post.FleetKind, $"fl-{x:D2}", $"ch-{x:D3}"))]));
    }

    /// <summary>Five goods. Every third station has works that wait for iron on most days, and a port in six runs out of supplies for ever. News take six hours.</summary>
    private static Scenario WithEconomy(Scenario world)
    {
        static Dictionary<string, long> Of(params (string Good, long Amount)[] goods) => goods.ToDictionary(x => x.Good, x => x.Amount);
        var file = world.Details!;
        var plan = new EconomyPlan(["essence", "fuel", "iron", "steel", "supplies"], "fuel", "supplies",
        [
            new("yard", Of(("iron", 2), ("supplies", 20)), Of(("fuel", 5), ("supplies", 15)), Of(("fuel", 1_000_000), ("supplies", 200)), Of(("fuel", 50)),
                Of(("iron", 90), ("steel", 100_000), ("supplies", 900)), true, 4),
            new("port", Of(("supplies", 9)), Of(("fuel", 3), ("supplies", 7)), Of(("fuel", 1_000_000), ("supplies", 100)), Of(("fuel", 20)), Of(("supplies", 300)), false, 0)
        ], [], new("iron", 5, "steel", 2));
        return Scenario.From(file with
        {
            SchemaVersion = ScenarioV2.WithAbilities,
            Fitness = new(new(5, 5), new(5, 5)),
            NewsDelay = 360,
            Characters = [.. file.Characters.Select(x => x with { Abilities = new(10, 10, 10) })],
            Stations = [.. file.Stations.Select(x => x with { Fuel = null, FuelReserve = null })],
            Economy = new(plan, [.. file.Stations.Select((x, i) => i % 3 == 0 ? new EconomyStation(x.Id, "yard") : new EconomyStation(x.Id, "port", i % 6 == 1 ? Of(("supplies", 6)) : null))])
        });
    }

    /// <summary>Every station sends a little to each of its neighbours every day, so each hangs on all others of its nation.</summary>
    private static Scenario WithShipments(Scenario world)
    {
        var file = world.Details!;
        var economy = file.Economy!;
        return Scenario.From(file with
        {
            Economy = economy with
            {
                Plan = economy.Plan with { Shipping = new(8, 40), Classes = [.. economy.Plan.Classes.Select(x => x with { ShippingPerDay = 60 })] },
                Shipments = [.. file.Routes.Select(x => new Shipment(x.From, x.To, "supplies", 2))]
            }
        });
    }

    /// <summary>A hull takes ten days and becomes a ship.</summary>
    private static Scenario WithHulls(Scenario world)
    {
        var economy = world.Details!.Economy!;
        return Scenario.From(world.Details with { Economy = economy with { Plan = economy.Plan with { Hulls = [new("escort", "steel", new(10, 1), new(10, 1), 15, 50)] } } });
    }

    /// <summary>After each midnight every yard that is free lays down a hull for the fleet of its port.</summary>
    private static Action<int> Building(Campaign campaign, int stations, Action<int> traffic)
    {
        var played = 0;
        return day =>
        {
            while (played < day)
            {
                traffic(++played);
                for (var yard = 0; yard < stations; yard += 3)
                {
                    var (office, command) = ($"ps-{yard:D2}", new LayDownHull(new($"st-{yard:D2}"), "escort", new($"fl-{yard:D2}")));
                    // Nobody holds these posts, so the leader decides.
                    var order = new Order(office, campaign.NextNumber(office), command) { InstructedBy = $"leader:n-{yard % 7}" };
                    if (campaign.Preview(order) is not null) continue;
                    if (campaign.Submit(order) is { Rejection: { } code }) throw new InvalidOperationException(code);
                }
            }
        };
    }

    /// <summary>The next station of the same nation, or the one before at the end of the chain.</summary>
    private static int NeighbourOf(int station, int stations) => station + 7 < stations ? station + 7 : station - 7;

    /// <returns>Plays to the end of a day. The ships sail one after another and not all at once.</returns>
    private static Action<int> Shuttle(Campaign campaign, int stations, int busy, int distance, List<double> midnights)
    {
        var voyage = distance * 60 / 15;
        var next = new PriorityQueue<(int Ship, bool IsAway), (long Minute, int Ship)>();
        for (var ship = 0; ship < busy; ship++) next.Enqueue((ship, false), (1 + (long)ship * voyage / busy, ship));
        return day =>
        {
            while (next.TryPeek(out var item, out var due) && due.Minute < (long)day * SimTime.MinutesPerDay)
            {
                next.Dequeue();
                if (campaign.Now.Minutes < due.Minute) campaign.AdvanceTo(new(due.Minute));
                var home = item.Ship % stations;
                var order = new Order($"pf-{home:D2}", campaign.NextNumber($"pf-{home:D2}"),
                    new DispatchEscort(new($"sh-{item.Ship:D3}"), new($"st-{(item.IsAway ? home : NeighbourOf(home, stations)):D2}")));
                if (campaign.Submit(order) is { Rejection: { } code }) throw new InvalidOperationException(code);
                // The order acts a minute later, and she sails again the minute after she is in.
                next.Enqueue((item.Ship, !item.IsAway), (due.Minute + voyage + 1, item.Ship));
            }
            // To the last minute of the day first, so that the cut is measured alone. A call can play several days.
            var midnight = (long)day * SimTime.MinutesPerDay;
            campaign.AdvanceTo(new(Math.Max(campaign.Now.Minutes, midnight - 1)));
            midnights.Add(Time(() => campaign.AdvanceTo(new(midnight))).TotalMilliseconds);
        };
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
