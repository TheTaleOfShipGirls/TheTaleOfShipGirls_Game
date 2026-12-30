using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>The cargo of each day, as a leader reads it. The figures are those of the invented sample with shipments of docs/plans/cargo-list.md.</summary>
public class CargoDaysTests
{
    private const string Shipments = """
        [{"from":"st-a1","to":"st-a2","good":"steel","amount":5},{"from":"st-a1","to":"st-a2","good":"supplies","amount":2},
         {"from":"st-a1","to":"st-b1","good":"steel","amount":3},{"from":"st-b1","to":"st-a1","good":"supplies","amount":2}]
        """;

    private static Watch Open(string shipments = Shipments, string government = "gov-a", int? kept = null)
    {
        var sample = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/supply.json")))!;
        sample.AsObject().Remove("fixture");
        sample["newsDelay"] = 0;
        if (kept is not null) sample["historyDays"] = kept;
        sample["economy"]!["shipments"] = JsonNode.Parse(shipments);
        return Watch.Open(new JsonScenarioSource().Load(new MemoryStream(Encoding.UTF8.GetBytes(sample.ToJsonString()))), government);
    }

    private static List<string> Page(Watch run, string day) => [.. run.Panel(Place.Cargo, $"day-{day}")!.Lines.Select(x => $"{x.Label}: {x.Text}")];
    private static List<string> Rows(Watch run) => [.. run.List(ListKind.Cargo).Select(x => $"{x.Title}: {x.Text}")];

    [Fact]
    public void A_day_is_one_row_and_each_route_one_line_in_it()
    {
        var run = Open();
        Assert.True(run.HasCargo);
        Assert.Empty(Rows(run));
        run.Advance(5 * SimTime.MinutesPerDay);
        Assert.Equal(["Day 6: 3 cargoes sailed.", "Day 5: 3 cargoes sailed, 3 landed.", "Day 4: 3 cargoes sailed, 3 landed.", "Day 3: 3 cargoes sailed, 1 landed.", "Day 2: 3 cargoes sailed."], Rows(run));
        // Two goods for one port are one cargo.
        Assert.Equal(["Sailed: Amber Quay to Birch Haven: Steel 3 t. Due Day 7 · 12:00", "Sailed: Amber Quay to Saltmere: Steel 5 t, Supplies 2 t. Due Day 6 · 06:00", "Sailed: Birch Haven to Amber Quay: Supplies 2 t. Due Day 7 · 12:00",
            "Landed: Amber Quay, from Birch Haven: Supplies 2 t", "Landed: Birch Haven, from Amber Quay: Steel 3 t", "Landed: Saltmere, from Amber Quay: Steel 5 t, Supplies 2 t"], Page(run, "5"));
    }

    /// <summary>The game looks at every station for the figures of the bar, so they are kept until a midnight.</summary>
    [Fact]
    public void The_bar_has_the_figures_of_the_game_and_asks_once_a_day()
    {
        var run = Open();
        // Before the first midnight none was due, though four sail each day.
        Assert.Equal("No shipments due today", run.Top.Figures.Stores!.OfShipments);
        run.Advance(3 * SimTime.MinutesPerDay);
        var known = run.Campaign.Overview("leader:gov-a")!;
        var bar = run.Top.Figures;
        Assert.Equal((known.Ships, known.AtSea, known.Stations, known.InNeed, known.Shipments, known.Sailed), (bar.Ships, bar.AtSea, bar.Stores!.Stations, bar.Stores.Short, bar.Stores.Due, bar.Stores.Sailed));
        Assert.Equal($"Shipments sent {known.Sailed} of {known.Shipments}", bar.Stores.OfShipments);
        Assert.Equal(("The Amber League", "At Amber Quay"), ($"The {run.Top.Nation}", run.Top.Port));
        run.Advance(60);
        Assert.Same(bar, run.Top.Figures);
        run.Advance(SimTime.MinutesPerDay);
        Assert.NotSame(bar, run.Top.Figures);
        Assert.Equal("Supplied 9 of 12 · 3 short", new StoreFigures(12, 3, 0, 0).OfStations);
        Assert.Equal("Supplied 12 of 12", new StoreFigures(12, 0, 0, 0).OfStations);
    }

    /// <summary>What an office sends besides is somebody's decision. The leader of the port abroad hears that it sailed, and not that it was ordered.</summary>
    [Fact]
    public void A_cargo_sent_by_order_has_a_line_of_its_own()
    {
        var (sender, receiver) = (Open(), Open(government: "gov-b"));
        foreach (var run in new[] { sender, receiver })
        {
            // At 20:00 of the first day. The first standing one leaves four hours later, so both land on Day 4.
            run.Advance(1200);
            Assert.Null(run.Campaign.Submit(new("po-a1", 1, new SendCargo(new("st-a1"), new("st-b1"), CargoTests.Of(("steel", 4))))).Rejection);
            run.Advance(5);
        }
        Assert.Equal(["Day 1: 1 cargo sailed (1 by order).", "By order: Amber Quay to Birch Haven: Steel 4 t. Due Day 4 · 08:01"], [.. Rows(sender), .. Page(sender, "1")]);
        Assert.Equal(["Day 1: 1 cargo sailed.", "Sailed: Amber Quay to Birch Haven: Steel 4 t. Due Day 4 · 08:01"], [.. Rows(receiver), .. Page(receiver, "1")]);
        foreach (var run in new[] { sender, receiver })
        {
            run.Advance(4 * SimTime.MinutesPerDay);
            Assert.Contains("Landed: Birch Haven, from Amber Quay: 2 cargoes, Steel 7 t", Page(run, "4"));
        }
    }

    /// <summary>A sailing is kept while its cargo is at sea, also when the rest of its day is cut. A row for such a day would count too few.</summary>
    [Fact]
    public void A_day_that_is_cut_has_no_row_and_its_open_page_says_so()
    {
        var (run, whole) = (Open(kept: 1), Open());
        run.Advance(2 * SimTime.MinutesPerDay);
        whole.Advance(2 * SimTime.MinutesPerDay);
        Assert.Equal(3, Page(run, "2").Count);
        for (var day = 4; day < 12; day++)
        {
            run.Advance(SimTime.MinutesPerDay);
            whole.Advance(SimTime.MinutesPerDay);
            var from = run.Campaign.View().History.FromDay!.Value;
            Assert.Contains(run.Campaign.Reports("leader:gov-a"), x => x.Kind == EventKind.CargoSailed && x.Time.Minutes / SimTime.MinutesPerDay + 1 < from);
            Assert.All(run.List(ListKind.Cargo), x => Assert.True(long.Parse(x.Title[4..], null) >= from, $"{x.Title} on day {day}"));
            // The days that are left read as in a run that keeps them all.
            Assert.NotEmpty(Rows(run));
            Assert.Equal(Rows(whole).Take(Rows(run).Count), Rows(run));
            Assert.Equal(run.List(ListKind.Cargo).Count, run.CountOf(ListKind.Cargo));
            Assert.Equal([$"Kept: Days before Day {from} are no longer on record."], Page(run, "2"));
        }
    }

    /// <summary>For both leaders of the trade and one who has none of it, all goods on all pages are those of the reports, neither lost nor counted twice.</summary>
    [Fact]
    public void The_pages_add_up_to_the_reports()
    {
        foreach (var government in new[] { "gov-a", "gov-b", "gov-c" })
        {
            var run = Open(government: government);
            for (var step = 0; step < 90; step++)
            {
                run.Advance(700);
                var told = run.Campaign.Reports($"leader:{government}").Where(x => x.Kind is EventKind.CargoSailed or EventKind.CargoArrived).ToList();
                Assert.Equal(told.Select(x => x.Time.Minutes / SimTime.MinutesPerDay + 1).Distinct().OrderDescending().Select(x => $"Day {x}"), run.List(ListKind.Cargo).Select(x => x.Title));
                Assert.Equal(run.CountOf(ListKind.Cargo), run.List(ListKind.Cargo).Count);
                if (step % 15 > 0) continue;
                var lines = run.List(ListKind.Cargo).SelectMany(x => run.Panel(Place.Cargo, x.Actions.Single().Link!.Id)!.Lines).ToList();
                foreach (var (kind, labels) in new[] { (EventKind.CargoSailed, new[] { "Sailed", "By order" }), (EventKind.CargoArrived, ["Landed"]) })
                    foreach (var (good, name) in new[] { ("steel", "Steel"), ("supplies", "Supplies") })
                        Assert.Equal(told.Where(x => x.Kind == kind).Sum(x => x.Facts.Goods!.Amounts.GetValueOrDefault(good)),
                            lines.Where(x => labels.Contains(x.Label)).Sum(x => System.Text.RegularExpressions.Regex.Match(x.Text, $@"{name} (\d+) t") is { Success: true } found ? long.Parse(found.Groups[1].Value, null) : 0));
            }
            Assert.Equal(government == "gov-c", Rows(run).Count == 0);
        }
    }

    [Fact]
    public void Only_a_day_with_cargo_has_a_page_and_only_an_economy_has_the_list()
    {
        var run = Open();
        run.Advance(3 * SimTime.MinutesPerDay);
        foreach (var day in new[] { "day-0", "day-99", "", "day-", "day-x", "day--1", "2" }) Assert.Null(run.Panel(Place.Cargo, day));
        var convoy = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/convoy.json")))!;
        convoy.AsObject().Remove("fixture");
        var without = Watch.Open(new JsonScenarioSource().Load(new MemoryStream(Encoding.UTF8.GetBytes(convoy.ToJsonString()))));
        without.Advance(3 * SimTime.MinutesPerDay);
        Assert.False(without.HasCargo);
        Assert.Empty(without.List(ListKind.Cargo));
        Assert.Null(without.Panel(Place.Cargo, "day-2"));
    }
}
