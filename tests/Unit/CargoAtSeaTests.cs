using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>Cargo on the map of a run: only what its leader was told, and where the plan has it. See docs/plans/one-map.md.</summary>
public class CargoAtSeaTests
{
    private static Watch Open(string government, string? shipments = null)
    {
        var sample = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/supply.json")))!;
        sample.AsObject().Remove("fixture");
        sample["newsDelay"] = 0;
        sample["economy"]!["shipments"] = JsonNode.Parse(shipments ?? """
            [{"from":"st-a1","to":"st-a2","good":"steel","amount":5},{"from":"st-a1","to":"st-b1","good":"steel","amount":3},{"from":"st-b1","to":"st-a1","good":"supplies","amount":2}]
            """);
        return Watch.Open(new JsonScenarioSource().Load(new MemoryStream(Encoding.UTF8.GetBytes(sample.ToJsonString()))), government);
    }

    private static List<string> AtSea(Watch run) => [.. run.Map.Cargo.Select(x => FormattableString.Invariant($"{x.Way[0]} {x.Way[^1]} {x.Share(run.Now):F2} {x.Link.Id}")).Order()];

    [Fact]
    public void A_cargo_is_on_the_map_from_its_sailing_to_its_landing()
    {
        // Day 6 at noon. One route takes 30 hours, and the other 60.
        var (sender, receiver) = (Open("gov-a"), Open("gov-b"));
        Assert.Empty(sender.Map.Cargo);
        foreach (var run in new[] { sender, receiver }) run.Advance(5 * SimTime.MinutesPerDay + SimTime.MinutesPerDay / 2);
        Assert.Equal(["st-a1 st-a2 0.40 day-6", "st-a1 st-b1 0.20 day-6", "st-a1 st-b1 0.60 day-5", "st-b1 st-a1 0.20 day-6", "st-b1 st-a1 0.60 day-5"], AtSea(sender));
        // What sails between two ports of another nation is not told abroad.
        Assert.Equal(["st-a1 st-b1 0.20 day-6", "st-a1 st-b1 0.60 day-5", "st-b1 st-a1 0.20 day-6", "st-b1 st-a1 0.60 day-5"], AtSea(receiver));
        Assert.All(sender.Map.Cargo, x => Assert.NotNull(sender.Panel(x.Link.Place, x.Link.Id)));

        // The same map serves until something is told, and only the clock moves its marks.
        var map = sender.Map;
        sender.Advance(60);
        Assert.Same(map, sender.Map);
        Assert.Contains("st-a1 st-a2 0.43 day-6", AtSea(sender));
        sender.Advance(17 * 60);
        Assert.DoesNotContain(AtSea(sender), x => x.StartsWith("st-a1 st-a2", StringComparison.Ordinal) && x.EndsWith("day-6", StringComparison.Ordinal));
    }

    [Fact]
    public void A_cargo_without_a_route_of_its_own_goes_past_the_ports_between()
    {
        var run = Open("gov-a", """[{"from":"st-a1","to":"st-c1","good":"steel","amount":1}]""");
        run.Advance(2 * SimTime.MinutesPerDay);
        Assert.All(run.Map.Cargo, x => Assert.Equal(["st-a1", "st-b1", "st-c1"], x.Way));
        Assert.NotEmpty(run.Map.Cargo);
    }

    [Fact]
    public void The_outline_of_a_sea_is_drawn_where_it_was_pressed_also_beyond_the_cut()
    {
        // The map is a little wider than a turn, and the sea lies over its cut.
        var (world, run) = World(("a", 0, -100), ("b", 0, 0), ("c", 0, 100));
        var map = new PortMap(run with { Routes = [new("a", "b", 1, false), new("b", "c", 1, false), new("a", "c", 1, false)] }, world, 1200, 640);
        var west = world.PlaceOf(20, 140).X;
        ChartPoint[] sea = [world.PlaceOf(20, 140), new(west + 80, world.PlaceOf(20, 0).Y), new(west + 80, world.PlaceOf(-20, 0).Y), world.PlaceOf(-20, 140)];
        for (var x = 5; x < 1200; x += 10)
        {
            var isSea = ((map.At(x, 0).X - west) % WorldChart.Turn + WorldChart.Turn) % WorldChart.Turn <= 80;
            Assert.Equal(isSea, map.Outlines(sea).Any(line => line.Min(p => p.X) <= x && line.Max(p => p.X) >= x));
        }
        Assert.Equal(2, map.Outlines(sea).Count());
    }

    [Fact]
    public void A_way_past_a_port_goes_through_it_by_miles()
    {
        var (world, run) = World(("a", 0, 170), ("b", 0, -170), ("c", 0, -130));
        var map = new PortMap(run, world, 1200, 640);
        var track = world.Track(["a", "b", "c"])!;
        // 20 degrees and then 40, over the date line.
        Assert.Equal(Pixel("a"), On(0));
        Assert.Equal(Pixel("b"), On(1 / 3.0));
        Assert.Equal(Pixel("c"), On(1));
        Assert.True(map.On(track, "a", 0.5)!.Value.Ahead.X > map.On(track, "a", 0.5)!.Value.At.X, "it heads east");
        Assert.Null(world.Track(["a", "elsewhere"]));

        (double, double) Pixel(string id) => (Math.Round(map.Ports[id].X * 1200, 4), Math.Round(map.Ports[id].Y * 640, 4));
        (double, double) On(double share) => map.On(track, "a", share) is { } on ? (Math.Round(on.At.X, 4), Math.Round(on.At.Y, 4)) : default;
    }

    [Fact]
    public void A_cargo_stays_in_sight_on_the_whole_world()
    {
        // The window is wide enough for a whole turn. Ports lie all around the world, so the way from a to d can leave the map at one side and come back at the other.
        var (world, run) = World(("a", 0, 0), ("b", 0, 90), ("c", 0, 180), ("d", 0, -91));
        var map = new PortMap(run with { Routes = [new("a", "d", 100, false)] }, world, 1800, 640);
        var track = world.Track(["a", "d"])!;
        Assert.All(Enumerable.Range(0, 101), x => Assert.InRange(map.On(track, "a", x / 100.0)!.Value.At.X, -0.001, 1800.001));
        Assert.Equal(map.Ports["d"].X * 1800, map.On(track, "a", 1)!.Value.At.X, 4);
    }

    [Fact]
    public void The_land_lies_under_its_port_at_any_zoom()
    {
        var (world, run) = World(("a", 20, 170), ("b", -30, -170));
        for (var map = new PortMap(run, world, 1200, 640); ; map = new(run, world, 1200, 640, map.Zoomed(1.5, 200, 300)))
        {
            foreach (var station in world.Stations)
            {
                // What the land is drawn by, and what the signs are drawn by.
                var (pixel, port) = (map.Pixel(station.Point), map.Ports[station.Id]);
                Assert.Equal((Math.Round(port.X * 1200, 4), Math.Round(port.Y * 640, 4)), (Math.Round(pixel.X, 4), Math.Round(pixel.Y, 4)));
                var back = map.At(pixel.X, pixel.Y);
                Assert.True(WorldChart.Distance(back, station.Point) < 1e-6, "a press finds the same place");
            }
            if (map.Zoomed(1.5, 200, 300) == map.Look) break;
        }
    }

    [Theory]
    [InlineData(1200, 640)]
    [InlineData(2560, 1400)]
    public void A_sign_has_one_size_at_each_of_three_steps_and_never_more(double width, double height)
    {
        var (world, run) = World(("a", 60, 0), ("b", 0, 120), ("c", -50, -120));
        var (hers, yard, other) = (run.Stations[0] with { IsYours = true }, run.Stations[0] with { IsYours = true, HasYard = true }, run.Stations[0] with { IsYours = false, HasYard = true });
        var map = new PortMap(run, world, width, height);
        var whole = map.Scale;
        while (true)
        {
            // From the design: how wide each is, in points.
            var (step, size, build, small) = (map.Scale / whole) switch { < 1.6 => (MapStep.World, 7, 9, 4), <= 4.5 => (MapStep.Region, 10, 12, 6), _ => (MapStep.Close, 14, 16, 10) };
            Assert.Equal((step, size, build, small), (map.Step, 2 * map.RadiusOf(hers), 2 * map.RadiusOf(yard), 2 * map.RadiusOf(other)));
            var next = map.Zoomed(1.3, width / 2, height / 2);
            if (map.Scale / whole > 13.49) break;
            map = new(run, world, width, height, next);
        }
        Assert.True(map.IsNear);
        Assert.Equal(13.5, map.Scale / whole, 6);
        Assert.Equal(9, new PortMap(run, null, width, height).RadiusOf(other));
    }

    [Fact]
    public void A_sign_has_the_colour_of_the_land_that_its_nation_has()
    {
        // The file of the world has two nations in another order than the run, and one port of the first nation lies in the land of the second.
        var (world, run) = World(("a", 0, 10), ("b", 0, 20), ("c", 0, 30), ("d", 0, 40));
        var map = new PortMap(run with { Stations = [.. run.Stations.Select(x => x with { Government = x.Id == "d" ? "First" : "Second" })] }, world, 1200, 640);
        Assert.Equal((1, 0, null), (map.NationOf("First"), map.NationOf("Second"), map.NationOf("Third")));
    }

    [Fact]
    public void A_coast_is_only_where_land_is_seen_beside_water()
    {
        // Land, a sea laid over its eastern part and beyond it, and an island in that sea. The last outline lies on its own kind.
        const string land = """
            {"kind":"land","outline":[[10,0],[10,8],[10,20],[0,20],[0,8],[0,0]]},{"kind":"sea","outline":[[20,10],[20,40],[-10,40],[-10,10]]},
            {"kind":"land","outline":[[6,28],[6,32],[2,32],[2,28]]},{"kind":"land","outline":[[8,2],[8,4],[2,4],[2,2]]}
            """;
        var world = new WorldChart(JsonWorldSource.Load(new MemoryStream(Encoding.UTF8.GetBytes(
            "{\"schemaVersion\":1,\"view\":{\"north\":70,\"south\":-60,\"west\":0},\"land\":[" + land + "],\"zones\":[{\"id\":\"z\",\"name\":\"Sea\",\"anchor\":[0,10],\"outline\":[[60,0],[60,90],[-50,90]]}],\"nations\":[{\"id\":\"n\",\"name\":\"N\"}],\"stations\":[{\"id\":\"s\",\"name\":\"S\",\"position\":[0,50],\"zone\":\"z\",\"nation\":\"n\"}],\"routes\":[]}"))));
        var coast = world.Coast().Select(x => (x.From.X, x.To.X)).ToList();
        // The land as far as the sea does not cover it, the edge of the sea where it lies on the land, and the island.
        Assert.Equal([(0, 8), (8, 0), (0, 0), (10, 10), (28, 32), (32, 32), (32, 28), (28, 28)], coast);
    }

    /// <summary>The last port belongs to the second nation, the others to the first.</summary>
    private static (WorldChart, MapScreen) World(params (string Id, double Latitude, double Longitude)[] ports)
    {
        var stations = ports.Select((x, index) => FormattableString.Invariant($$"""{"id":"{{x.Id}}","name":"{{x.Id}}","position":[{{x.Latitude}},{{x.Longitude}}],"zone":"z","nation":"{{(index == ports.Length - 1 ? "m" : "n")}}"}"""));
        return (new(JsonWorldSource.Load(new MemoryStream(Encoding.UTF8.GetBytes(
            $$"""{"schemaVersion":1,"view":{"north":70,"south":-60,"west":0},"land":[],"zones":[{"id":"z","name":"Sea","anchor":[0,10],"outline":[[60,0],[60,90],[-50,90]]}],"nations":[{"id":"n","name":"N"},{"id":"m","name":"M"}],"stations":[{{string.Join(',', stations)}}],"routes":[]}""")))),
            new([.. ports.Select(x => new StationMark(x.Id, x.Id, "N", 'A', true, null, null, null))], [], null));
    }
}
