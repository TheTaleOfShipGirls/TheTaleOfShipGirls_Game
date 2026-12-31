using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>A run of a scenario of the player's own, which only looks on. The figures are those of docs/plans/scenario-window.md and economy-panel.md.</summary>
public class WatchTests
{
    private static readonly ListKind[] Lists = Enum.GetValues<ListKind>();

    /// <summary>The invented sample with an economy, without its script and with news that arrive at once.</summary>
    private static JsonNode Sample()
    {
        var sample = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/supply.json")))!;
        sample.AsObject().Remove("fixture");
        sample["newsDelay"] = 0;
        return sample;
    }

    private static Scenario Read(JsonNode sample) => new JsonScenarioSource().Load(new MemoryStream(Encoding.UTF8.GetBytes(sample.ToJsonString())));

    private static Watch Open(Action<JsonNode>? change = null, string? government = null)
    {
        var sample = Sample();
        change?.Invoke(sample);
        return Watch.Open(Read(sample), government);
    }

    /// <summary>Its leader is the only one ashore, and nobody else may be there.</summary>
    private static string Leaderless(JsonNode sample, string nation)
    {
        sample["governments"]!.AsArray().Single(x => (string?)x!["id"] == $"gov-{nation}")!["leader"] = null;
        var people = sample["characters"]!.AsArray();
        people.Remove(people.Single(x => (string?)x!["id"] == $"ch-{nation}0"));
        sample["names"]!.AsObject().Remove($"ch-{nation}0");
        return $"gov-{nation}";
    }

    private static List<string> Page(Watch run, string station) => [.. run.Panel(Place.Station, station)!.Lines.Select(x => $"{x.Label}: {x.Text}")];

    private static List<Notice> ToDay(Watch run, int day) => [.. run.Advance((day - 1) * SimTime.MinutesPerDay - run.Now.Minutes)];

    [Fact]
    public void A_station_shows_its_stocks_and_when_each_runs_short()
    {
        var run = Open();
        Assert.Equal(["Belongs to: Amber League", "Commander: Lark", "In port: Lark", "Stores: Now",
            "Supplies: 80 t, 10 kept back. Uses 7 a day. Short on Day 12",
            "Fuel: 120 t, 20 kept back. Uses 3 a day. Short on Day 41, sooner if ships load here", "Yard: None"], Page(run, "st-a2"));
        ToDay(run, 6);
        Assert.Contains("Supplies: 45 t, 10 kept back. Uses 7 a day. Short on Day 12", Page(run, "st-a2"));
        Assert.Equal("Day 6 · 00:00", run.Top.Clock);
    }

    /// <summary>Amber Quay turns iron into steel and has no more of it on day 7. Nothing else at the station falls short by then.</summary>
    [Fact]
    public void Works_that_wait_stand_first_and_the_news_line_says_so_once()
    {
        var run = Open();
        Assert.Equal("You: You are here, with Teal, Marrow and Fulmar", Page(run, "st-a1")[0]);
        Assert.Contains("Stores: Now, you are here", Page(run, "st-a1"));
        Assert.Contains("Iron: 63 t. The works take 10 a day", Page(run, "st-a1"));
        Assert.Contains("Steel: 40 t. The works put out 4 a day", Page(run, "st-a1"));
        Assert.DoesNotContain(Page(run, "st-a1"), x => x.StartsWith("Essence", StringComparison.Ordinal));
        Assert.Empty(ToDay(run, 7));
        var notice = Assert.Single(ToDay(run, 8));
        Assert.Equal(("The works at Amber Quay wait for Iron since Day 7", new Link(Place.Station, "st-a1", "")), (notice.Text, notice.Link));
        var page = Page(run, "st-a1");
        Assert.Equal("Iron: ! The works wait for it since Day 7. 3 t", page[page.IndexOf("Stores: Now, you are here") + 1]);
        Assert.Contains("Steel: 64 t. The works wait", page);
        Assert.Empty(ToDay(run, 9));
    }

    [Fact]
    public void A_shortage_is_told_with_what_was_missing_and_comes_true_on_its_day()
    {
        var run = Open();
        Assert.DoesNotContain(ToDay(run, 12), x => x.Text.Contains("Saltmere", StringComparison.Ordinal));
        var notice = Assert.Single(ToDay(run, 13), x => x.Text.Contains("Saltmere", StringComparison.Ordinal));
        // Eleven days of 7 leave 3 of the 80.
        Assert.Equal("Saltmere is short of Supplies since Day 12. 4 t were missing", notice.Text);
        Assert.Contains(Page(run, "st-a2"), x => x.StartsWith("Supplies: ! Short since Day 12. 0 t", StringComparison.Ordinal) && !x.Contains("Short on", StringComparison.Ordinal));
    }

    /// <summary>What the page says of a day's work has to be what the day then does.</summary>
    [Fact]
    public void A_station_that_lacks_what_it_works_on_says_that_nothing_is_made()
    {
        var run = Open(sample => sample["economy"]!["stations"]!.AsArray().Single(x => (string?)x!["id"] == "st-a1")!["opening"] = JsonNode.Parse("""{"supplies":5,"iron":300}"""));
        ToDay(run, 2);
        var first = Page(run, "st-a1");
        Assert.Contains("Work: ! Nothing is made or built here since Day 1, for want of Supplies", first);
        Assert.Contains("Supplies: ! Short since Day 1. 0 t, 30 kept back. Uses 11 a day", first);
        Assert.Contains("Iron: 300 t", first);
        Assert.Contains("Steel: 40 t", first);
        Assert.Contains("! Short of Supplies.", run.List(ListKind.Stations).Single(x => x.Id == "st-a1").Text, StringComparison.Ordinal);
        ToDay(run, 20);
        Assert.Contains("Iron: 300 t", Page(run, "st-a1"));
    }

    /// <summary>The works make batches of 2 from 5, and the store holds 200. The next day does what the page says.</summary>
    [Theory]
    [InlineData(200, 0)]
    [InlineData(199, 0)]
    [InlineData(197, 1)]
    [InlineData(196, 2)]
    public void The_works_do_as_much_as_their_store_has_room_for(int steel, int batches)
    {
        var run = Open(sample => sample["economy"]!["stations"]!.AsArray().Single(x => (string?)x!["id"] == "st-a1")!["opening"] = JsonNode.Parse($$"""{"steel":{{steel}},"iron":300}"""));
        Assert.Contains($"Steel: {steel} t. {(batches > 0 ? $"The works put out {2 * batches} a day" : "Full, so the works stand")}", Page(run, "st-a1"));
        Assert.Contains($"Iron: 300 t{(batches > 0 ? $". The works take {5 * batches} a day" : "")}", Page(run, "st-a1"));
        ToDay(run, 2);
        Assert.Contains(Page(run, "st-a1"), x => x.StartsWith($"Iron: {300 - 5 * batches} t", StringComparison.Ordinal));
        Assert.Contains(Page(run, "st-a1"), x => x.StartsWith($"Steel: {steel + 2 * batches} t", StringComparison.Ordinal));
    }

    /// <summary>Every "makes" and "take" of a page, against the next day of the game. The works take iron before the station makes some, so there is room again.</summary>
    [Theory]
    [InlineData("iron", 13, 300, 0, 10)]
    [InlineData("iron", 4, 298, 0, 4)]
    [InlineData("iron", 13, 305, 0, 5)]
    [InlineData("steel", 9, 300, 193, 3)]
    [InlineData("steel", 9, 0, 40, 9)]
    public void A_good_that_the_works_handle_too_is_made_as_the_page_says(string good, int perDay, int iron, int steel, int makes)
    {
        var run = Open(sample =>
        {
            var station = sample["economy"]!["stations"]!.AsArray().Single(x => (string?)x!["id"] == "st-a1")!;
            (station["makes"], station["opening"]) = (new JsonObject { [good] = perDay }, new JsonObject { ["iron"] = iron, ["steel"] = steel });
        });
        long Stock() => run.Campaign.Read("leader:gov-a", new("st-a1"))!.Goods.Single(x => x.Good == good).Stock;
        var (row, before) = (Page(run, "st-a1").Single(x => x.StartsWith(good == "iron" ? "Iron" : "Steel", StringComparison.Ordinal)), Stock());
        Assert.Contains($"Makes {makes} a day", row, StringComparison.Ordinal);
        ToDay(run, 2);
        var works = row.Contains("works take 10", StringComparison.Ordinal) ? -10 : row.Contains("works put out 4", StringComparison.Ordinal) ? 4 : 0;
        Assert.Equal(before + makes + works, Stock());
    }

    [Fact]
    public void The_map_goes_with_the_days_and_only_with_them()
    {
        var run = Open();
        long? Fuel() => run.Map.Stations.Single(x => x.Id == "st-a2").Fuel;
        var first = run.Map;
        Assert.Equal(120, Fuel());
        run.Advance(SimTime.MinutesPerDay - 1);
        Assert.Same(first, run.Map);
        run.Advance(1);
        Assert.Equal(117, Fuel());
    }

    /// <summary>Cargo can leave and land at any minute. No page here sends it, so the test does.</summary>
    [Fact]
    public void A_cargo_changes_the_map_and_the_pages_on_the_minute_it_sails_and_lands()
    {
        var run = Open();
        run.Advance(100);
        Assert.Contains(Page(run, "st-a2"), x => x.StartsWith("Fuel: 120 t, 20 kept back. Uses 3 a day. Short on Day 41", StringComparison.Ordinal));
        Assert.Equal(120, run.Map.Stations.Single(x => x.Id == "st-a2").Fuel);
        Assert.Null(run.Campaign.Submit(new("po-a2", 1, new SendCargo(new("st-a2"), new("st-a1"), CargoTests.Of(("fuel", 30))))).Rejection);
        run.Advance(2);
        var fuel = run.Campaign.Read("leader:gov-a", new("st-a2"))!.Goods.Single(x => x.Good == "fuel").Stock;
        Assert.True(fuel <= 90, $"{fuel} t are left");
        Assert.Equal(fuel, run.Map.Stations.Single(x => x.Id == "st-a2").Fuel);
        Assert.Contains(Page(run, "st-a2"), x => x.StartsWith($"Fuel: {fuel} t", StringComparison.Ordinal) && !x.Contains("Day 41", StringComparison.Ordinal));
        // Nothing but the landing adds fuel at the other port.
        long Landed() => run.Campaign.Read("leader:gov-a", new("st-a1"))!.Goods.Single(x => x.Good == "fuel").Stock;
        var before = Landed();
        while (Landed() <= before)
        {
            Assert.True(run.Now.Minutes < 10 * SimTime.MinutesPerDay, "the cargo never landed");
            before = Landed();
            _ = (run.Map, Page(run, "st-a1"));
            run.Advance(1);
        }
        Assert.NotEqual(0, run.Now.Minutes % SimTime.MinutesPerDay);
        Assert.Equal(Landed(), run.Map.Stations.Single(x => x.Id == "st-a1").Fuel);
        Assert.Contains(Page(run, "st-a1"), x => x.StartsWith($"Fuel: {Landed()} t", StringComparison.Ordinal));
    }

    /// <summary>The sentence of the economy names parts of the file, and a log must not.</summary>
    [Fact]
    public void Only_the_code_of_a_fault_is_for_a_log()
    {
        var refused = Assert.Throws<InvalidDataException>(() => Open(sample => sample["economy"]!["stations"]![0]!["class"] = "secret"));
        Assert.Contains("secret'. The rules", WatchCodes.Explain(refused.Message), StringComparison.Ordinal);
        Assert.Equal("ECONOMY_CLASS", WatchCodes.CodeOf(refused.Message));
    }

    /// <summary>The rows are written from the readings of the game, and this asks the game itself.</summary>
    [Fact]
    public void Each_figure_is_what_the_game_says_on_any_day()
    {
        var run = Open();
        foreach (var day in new[] { 1, 2, 9, 30, 45 })
        {
            ToDay(run, day);
            foreach (var station in new[] { "st-a1", "st-a2" })
            {
                var (page, reading) = (Page(run, station), run.Campaign.Read("leader:gov-a", new(station))!);
                foreach (var good in reading.Goods.Where(x => x.Stock > 0)) Assert.Contains(page, x => x.StartsWith($"{good.Name}: ", StringComparison.Ordinal) && x.Contains($"{good.Stock} {good.Unit}", StringComparison.Ordinal));
                foreach (var due in run.Campaign.ShortDays("leader:gov-a", new(station))!)
                    Assert.Contains(page, x => x.StartsWith($"{reading.Goods.Single(y => y.Good == due.Good).Name}: ", StringComparison.Ordinal) && x.Contains($"Day {due.Day}", StringComparison.Ordinal));
            }
        }
    }

    [Fact]
    public void Without_an_economy_a_station_shows_its_fuel_alone()
    {
        var run = Open(sample =>
        {
            sample.AsObject().Remove("economy");
            foreach (var station in sample["stations"]!.AsArray()) (station!["fuel"], station["fuelReserve"]) = (200, 20);
        });
        Assert.Equal(["Belongs to: Amber League", "Commander: Lark", "Fuel: 200 t, 20 t kept back", "In port: Lark"], Page(run, "st-a2"));
    }

    [Theory]
    [InlineData("NEWS_DELAY", "News take time")]
    [InlineData("NO_NATIONS", "version 1")]
    [InlineData("UNKNOWN_GOVERNMENT", "no government with the identifier")]
    [InlineData("NO_LEADER", "Nobody leads")]
    [InlineData("FIXTURE", "scripted part")]
    [InlineData("INVALID_JSON", "not a scenario")]
    [InlineData("VERSION", "version that this program does not know")]
    public void What_cannot_be_watched_is_refused_with_a_sentence(string code, string says)
    {
        var sample = Sample();
        string? government = null;
        if (code == "NEWS_DELAY") sample["newsDelay"] = 1;
        else if (code == "UNKNOWN_GOVERNMENT") government = "gov-z";
        else if (code == "NO_LEADER") government = Leaderless(sample, "b");
        else if (code == "FIXTURE") sample["fixture"] = JsonNode.Parse("""{"convoys":[],"promises":[],"meetings":[],"disruptions":[]}""");
        else if (code == "INVALID_JSON") sample["surprise"] = 1;
        else if (code == "VERSION") sample["schemaVersion"] = 99;
        else sample = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/harbor.json")))!;
        var refused = Assert.Throws<InvalidDataException>(() => Watch.Open(Read(sample), government));
        Assert.Equal(code, refused.Message);
        Assert.Contains(says, WatchCodes.Explain(code), StringComparison.Ordinal);
    }

    [Fact]
    public void A_rule_of_the_game_that_the_file_breaks_is_named()
    {
        var refused = Assert.Throws<InvalidDataException>(() => Open(sample => sample["routes"]![0]!["distanceNm"] = 0));
        Assert.Equal("DISTANCE", refused.Message);
        Assert.Contains("DISTANCE", WatchCodes.Explain(refused.Message), StringComparison.Ordinal);
    }

    [Fact]
    public void The_first_government_with_a_leader_is_led_if_none_is_named()
    {
        Assert.Equal("You lead the Birch Compact", Open(sample => Leaderless(sample, "a")).Top.You);
        Assert.Equal("You lead the Cinder Union", Open(government: "gov-c").Top.You);
    }

    /// <summary>
    /// The map marks what her office may read and no more: her own yards, her partners, and the routes of her shipments.
    /// Amber Quay lies between Saltmere and the port of another nation. Two foreign nations trade among themselves, of which she hears nothing.
    /// </summary>
    [Fact]
    public void The_map_marks_only_yards_partners_and_routes_that_a_leader_knows_of()
    {
        var run = Open(x => x["economy"]!["shipments"] = JsonNode.Parse("""
            [{"from":"st-a2","to":"st-b1","good":"supplies","amount":1},{"from":"st-b1","to":"st-c1","good":"supplies","amount":1}]
            """), "gov-a");
        ToDay(run, 5);
        var map = run.Map;
        string[] Ports(Func<StationMark, bool> which) => [.. map.Stations.Where(which).Select(x => x.Id)];
        Assert.Equal(["st-a1"], Ports(x => x.HasYard));
        Assert.Equal(["st-a1"], Ports(x => x.IsHere));
        Assert.Equal(["st-b1"], Ports(x => x.Trades));
        Assert.Equal(["st-a1 st-a2", "st-a1 st-b1"], map.Routes.Where(x => x.HasShipments).Select(x => $"{x.From} {x.To}").Order());
        // The leader of the port between them hears of both.
        var between = Open(x => x["economy"]!["shipments"] = JsonNode.Parse("""
            [{"from":"st-a2","to":"st-b1","good":"supplies","amount":1},{"from":"st-b1","to":"st-c1","good":"supplies","amount":1}]
            """), "gov-b").Map;
        Assert.Equal(["st-a2", "st-c1"], between.Stations.Where(x => x.Trades).Select(x => x.Id));
        Assert.Equal(3, between.Routes.Count(x => x.HasShipments));
    }

    /// <summary>
    /// A report of cargo at a foreign port does not say what is left there. Amber Quay sends steel to a port of another
    /// nation every day and gets supplies from it. All pages of both leaders are read each half day, before and after it lands.
    /// </summary>
    [Theory]
    [InlineData("gov-a", "st-a1")]
    [InlineData("gov-b", "st-b1")]
    public void Shipments_to_and_from_another_nation_leave_no_page_blank(string government, string own)
    {
        var run = Open(x => x["economy"]!["shipments"] = JsonNode.Parse("""
            [{"from":"st-a1","to":"st-b1","good":"steel","amount":3},{"from":"st-b1","to":"st-a1","good":"supplies","amount":2}]
            """), government);
        for (var half = 0; half < 20; half++)
        {
            run.Advance(720);
            Assert.DoesNotContain(Lists.SelectMany(run.List), x => string.IsNullOrWhiteSpace(x.Title) || string.IsNullOrWhiteSpace(x.Text));
            foreach (var station in run.Map.Stations)
                Assert.All(Page(run, station.Id), x => Assert.Matches(@"^[^:]+: \S.*[^\s:]$", x));
            var fuel = run.Campaign.Read($"leader:{government}", new(own))!.Goods.Single(x => x.Good == "fuel").Stock;
            Assert.Equal(fuel, run.Map.Stations.Single(x => x.Id == own).Fuel);
            Assert.Contains(Page(run, own), x => x.StartsWith($"Fuel: {fuel} t", StringComparison.Ordinal) || x.StartsWith("Fuel: ! ", StringComparison.Ordinal));
        }
        // Both ways have landed, and at the other end the leader was told no stock.
        var told = run.Campaign.Reports($"leader:{government}");
        var landed = told.Where(x => x.Kind == EventKind.CargoArrived).ToList();
        Assert.Contains(landed, x => x.Facts.Station == own);
        Assert.Contains(landed, x => x.Facts.Station != own);
        Assert.All(landed.Where(x => x.Facts.Station != own), x => Assert.Null(x.Facts.Left));
    }

    /// <summary>Every page that a list or a page leads to, whoever is led and on a late day.</summary>
    [Fact]
    public void No_page_gives_an_order_or_leads_to_one_and_none_tells_of_other_nations()
    {
        foreach (var government in new[] { "gov-a", "gov-b", "gov-c" })
        {
            var run = Open(government: government);
            ToDay(run, 20);
            Assert.Null(run.Map.Convoy);
            var found = new HashSet<Link>();
            var open = new Queue<Link>(Lists.SelectMany(run.List).SelectMany(x => x.Actions).Select(x => x.Link ?? throw new InvalidOperationException(x.Why)));
            while (open.TryDequeue(out var link))
            {
                if (!found.Add(link with { Text = "" })) continue;
                Assert.True(link.Place is Place.Station or Place.Person, $"{link} leads out of what can be looked at");
                var page = run.Panel(link.Place, link.Id);
                Assert.NotNull(page);
                Assert.False(page.CanInstruct);
                foreach (var next in page.Links) open.Enqueue(next);
            }
            var file = run.Campaign.View();
            Assert.Equal(6, found.Count(x => x.Place == Place.Station));
            Assert.Equal(4, found.Count(x => x.Place == Place.Person));
            foreach (var station in run.Map.Stations.Where(x => !x.IsYours))
                Assert.Equal(["Belongs to", "Not known"], run.Panel(Place.Station, station.Id)!.Lines.Select(x => x.Label));
            Assert.Empty(file.Pending);
        }
    }

    [Fact]
    public void An_officer_shows_her_post_place_fleet_and_abilities()
    {
        var page = Open().Panel(Place.Person, "ch-a2")!;
        Assert.Equal(["Post: Commands Amber Quay", "Where: Amber Quay, since before the run", "Fleet: First Flotilla", "Abilities: Of 20: tactics 7, logistics 13, administration 16"], page.Lines.Select(x => $"{x.Label}: {x.Text}"));
        Assert.Equal("Amber Quay", Assert.Single(page.Links).Text);
        Assert.Null(Open().Panel(Place.Person, "ch-b2"));
    }

    /// <summary>A hundred ports and as many ships. The clock must keep up with the pictures of a window.</summary>
    [Fact]
    public void A_large_scenario_opens_and_its_days_pass()
    {
        var run = Watch.Open(Read(Large()), "gov-3");
        Assert.Equal((100, 10), (run.Map.Stations.Count, run.Map.Stations.Count(x => x.IsYours)));
        Assert.Equal([10, 1, 11, 100, 0], Lists.Select(x => run.List(x).Count));
        Assert.Equal([10, 1, 11, 100, 0], Lists.Select(run.CountOf));
        var clock = System.Diagnostics.Stopwatch.StartNew();
        // Two seconds at the fastest speed. Each step draws the map, a page and the lists.
        for (var step = 0; step < 120; step++)
        {
            run.Advance(48);
            _ = (run.Map, run.Top, run.Panel(Place.Station, "st-3"));
            foreach (var kind in Lists) _ = run.List(kind);
        }
        TestContext.Current.TestOutputHelper!.WriteLine($"A step took {clock.Elapsed.TotalMilliseconds / 120:F1} ms.");
        ToDay(run, 40);
        Assert.Contains(Page(run, "st-3"), x => x.StartsWith("Supplies: ! Short since Day 12", StringComparison.Ordinal));
    }

    /// <summary>Every port sends something to both of its neighbours every day. In 60 days a leader is told of well over a thousand cargoes.</summary>
    [Fact]
    public void The_list_of_cargo_is_as_long_as_the_days_that_are_kept()
    {
        var run = Watch.Open(Busy(), "gov-3");
        ToDay(run, 61);
        var rows = run.List(ListKind.Cargo);
        Assert.InRange(rows.Count, 25, 32);
        // Ten ports with two neighbours each, all of other nations.
        Assert.All(rows.Skip(1).SkipLast(1), x => Assert.Equal("40 cargoes sailed, 40 landed.", x.Text));
        Assert.All(rows, x => Assert.InRange(run.Panel(Place.Cargo, x.Actions[0].Link!.Id)!.Lines.Count, 1, 80));
    }

    internal static Scenario Busy(int? kept = null)
    {
        var sample = Large();
        if (kept is not null) sample["historyDays"] = kept;
        var port = sample["economy"]!["plan"]!["classes"]!.AsArray().Single(x => (string?)x!["id"] == "port")!;
        port["makes"] = JsonNode.Parse("""{"fuel":60,"supplies":60}""");
        sample["economy"]!["shipments"] = JsonNode.Parse($"[{string.Join(',', sample["routes"]!.AsArray().Select(x => $$"""{"from":"{{x!["from"]}}","to":"{{x["to"]}}","good":"supplies","amount":1}"""))}]");
        return Read(sample);
    }

    /// <summary>Ten nations with ten ports each. Every port has a ship, and every nation a second one at its first port.</summary>
    private static JsonNode Large()
    {
        var sample = Sample();
        static JsonArray Of(IEnumerable<string> rows) => (JsonArray)JsonNode.Parse($"[{string.Join(',', rows)}]")!;
        var (nations, ports) = (Enumerable.Range(0, 10), Enumerable.Range(0, 100));
        sample["names"] = new JsonObject();
        sample["factions"] = new JsonArray();
        sample["governments"] = Of(nations.Select(x => $$"""{"id":"gov-{{x}}","leader":"head-{{x}}"}"""));
        sample["stations"] = Of(ports.Select(x => $$"""{"id":"st-{{x}}","government":"gov-{{x % 10}}"}"""));
        sample["routes"] = Of(ports.SelectMany(x => new[] { (x, (x + 1) % 100), ((x + 1) % 100, x) }).Select(x => $$"""{"from":"st-{{x.Item1}}","to":"st-{{x.Item2}}","distanceNm":300}"""));
        sample["fleets"] = Of(nations.Select(x => $$"""{"id":"fl-{{x}}","government":"gov-{{x}}"}"""));
        sample["escorts"] = Of(Enumerable.Range(0, 110).Select(x => $$"""{"id":"sh-{{x}}","fleet":"fl-{{x % 10}}","station":"st-{{(x < 100 ? x : x - 100)}}","speedKnots":12,"burnMilliPerNm":50}"""));
        sample["characters"] = Of(nations.Select(x => $$"""{"id":"head-{{x}}","government":"gov-{{x}}","factions":[],"station":"st-{{x}}"}""")
            .Concat(Enumerable.Range(0, 110).Select(x => $$"""{"id":"ch-{{x}}","government":"gov-{{x % 10}}","factions":[],"escort":"sh-{{x}}","abilities":{"tactics":5,"logistics":6,"administration":7} }""")));
        sample["posts"] = Of(ports.Select(x => $$"""{"id":"po-{{x}}","kind":"station","of":"st-{{x}}","holder":"ch-{{x}}"}""")
            .Concat(nations.Select(x => $$"""{"id":"pf-{{x}}","kind":"fleet","of":"fl-{{x}}","holder":"ch-{{x + 100}}"}""")));
        sample["economy"]!["stations"] = Of(ports.Select(x => $$"""{"id":"st-{{x}}","class":"port"}"""));
        return sample;
    }
}
