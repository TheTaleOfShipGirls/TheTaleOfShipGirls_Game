using System.Text;
using Maritime.Desk;
using Xunit;

namespace Maritime.Tests;

/// <summary>Where the ports of a run are drawn. The worlds are invented.</summary>
public class PortMapTests
{
    private const double Wide = 1182, High = 644;

    private static WorldChart World(string stations, string routes = "") => new(JsonWorldSource.Load(new MemoryStream(Encoding.UTF8.GetBytes(
        $$"""{"schemaVersion":1,"view":{"north":70,"south":-60,"west":0},"land":[],"zones":[{"id":"z","name":"Sea","anchor":[0,10],"outline":[[60,0],[60,90],[-50,90]]}],"nations":[{"id":"n","name":"Nation"}],"stations":[{{stations}}],"routes":[{{routes}}]}"""))));

    private static WorldChart PairFrom(double west) => World($"{Port("a", 0, Math.Round(west, 3))},{Port("b", 5, Math.Round(west + 5, 3))}");

    private static string Port(string id, double latitude, double longitude) =>
        FormattableString.Invariant($$"""{"id":"{{id}}","name":"{{id}}","position":[{{latitude}},{{longitude}}],"zone":"z","nation":"n"}""");

    private static MapScreen Run(string[] ports, string? at = null, double share = 0, params (string From, string To)[] routes) =>
        new([.. ports.Select(x => new StationMark(x, $"Port {x}", "Nation", 'A', true, null, null, null))], [.. routes.Select(x => new RouteMark(x.From, x.To, 100, false))],
            new("cv", "Convoy", ports[0], ports[^1], "", 0, at, share));

    private static PortMap Of(MapScreen run, WorldChart? world) => new(run, world, Wide, High);

    private static (double X, double Y) Pixels(ChartPoint share) => (share.X * Wide, share.Y * High);

    [Fact]
    public void Ports_lie_as_in_the_world_file()
    {
        var world = World($"{Port("station.001", 10, 20)},{Port("station.002", 40, 30)},{Port("station.003", -20, 60)},{Port("elsewhere", 0, 170)}");
        var map = Of(Run(["station.001", "station.002", "station.003"], "station.001"), world);

        Assert.True(map.IsOnWorld);
        Assert.Empty(map.Missing);
        Assert.Equal(["station.001", "station.002", "station.003"], map.Ports.Keys.Order());
        // One scale for both directions: every distance is as many times that of the world.
        var scales = (from a in map.Ports.Keys from b in map.Ports.Keys where string.CompareOrdinal(a, b) < 0 select Far(map, a, b) / WorldChart.Distance(On(world, a), On(world, b))).ToList();
        Assert.All(scales, x => Assert.Equal(scales[0], x, 6));
        Assert.True(map.Ports["station.002"].Y < map.Ports["station.001"].Y && map.Ports["station.001"].X < map.Ports["station.003"].X, "north is up and east is right");
        Assert.All(map.Ports.Values.Select(Pixels), x => Assert.True(x.X is >= 0 and <= Wide && x.Y is >= 0 and <= High, $"{x} is in sight"));

        static double Far(PortMap map, string a, string b) => Math.Sqrt(Math.Pow(Pixels(map.Ports[a]).X - Pixels(map.Ports[b]).X, 2) + Math.Pow(Pixels(map.Ports[a]).Y - Pixels(map.Ports[b]).Y, 2));
        static ChartPoint On(WorldChart world, string id) => world.Stations.Single(x => x.Id == id).Point;
    }

    [Fact]
    public void The_first_view_has_her_own_ports_in_its_middle()
    {
        // Over the date line, and a foreign port far away.
        var run = Run(["a", "b", "c"], "a", 0, ("a", "b"));
        run = run with { Stations = [.. run.Stations.Select(x => x with { IsYours = x.Id != "c" })] };
        var world = World($"{Port("a", 0, 170)},{Port("b", 5, -170)},{Port("c", 0, 20)}");
        var map = Of(run, world);
        Assert.Equal((Wide, true), (Math.Round(Pixels(map.Ports["a"]).X + Pixels(map.Ports["b"]).X, 6), map.Ports["a"].X < map.Ports["b"].X));
        // Beside a list, the middle is that of what stays free.
        var beside = new PortMap(run, world, Wide, High, null, 700);
        Assert.Equal(1400, Pixels(beside.Ports["a"]).X + Pixels(beside.Ports["b"]).X, 6);
        // A way goes the short way round, and is not torn.
        var way = map.Way("a", "b").Single(x => x.All(y => y.X is >= 0 and <= 1));
        Assert.Equal((map.Ports["a"].X, map.Ports["b"].X), (way[0].X, way[^1].X));
    }

    [Theory]
    [InlineData(1280, 720)]
    [InlineData(1920, 720)]
    [InlineData(700, 1300)]
    public void The_whole_world_fills_a_window_of_any_shape_once(double width, double height)
    {
        var world = World($"{Port("a", 60, 10)},{Port("b", -50, -100)}");
        var map = new PortMap(Run(["a", "b"], "a"), world, width, height);
        foreach (var each in new[] { map, new(Run(["a", "b"], "a"), world, width, height, map.Moved(300, 300)), new(Run(["a", "b"], "a"), world, width, height, map.Zoomed(0.1, 0, 0)) })
        {
            var (upper, lower) = (each.At(0, 0), each.At(width, height));
            Assert.True(upper.Y >= -1e-9 && lower.Y <= world.Height + 1e-9, $"no band above {upper} or below {lower}");
            Assert.True(lower.X - upper.X <= WorldChart.Turn + 1e-9, "nothing is there twice");
            Assert.True(each.IsWhole);
        }
        // A whole world stays whole in a window of another size, and what is near stays as near.
        Assert.True(new PortMap(Run(["a", "b"], "a"), world, width + 200, height + 200, map.Look).IsWhole);
        var near = new PortMap(Run(["a", "b"], "a"), world, width, height, map.Zoomed(3, 0, 0));
        Assert.Equal(near.Scale, new PortMap(Run(["a", "b"], "a"), world, width + 200, height + 200, near.Look).Scale);
        Assert.Equal((0, near.Look!.Middle.X), (near.Whole!.Scale, near.Whole.Middle.X));
    }

    [Theory]
    [InlineData(64)]
    [InlineData(5)]
    [InlineData(-54)]
    public void A_port_at_any_latitude_comes_into_the_free_part(double latitude)
    {
        // The bar covers the upper edge and tools the lower one.
        const double bar = 44;
        var (run, world) = (Run(["a", "b"], "a"), World($"{Port("a", 0, 0)},{Port("b", latitude, 150)}"));
        Box free = new(312, 100, 612, 480);
        var whole = new PortMap(run, world, Wide, High, null, null, bar);
        Assert.Equal((0, world.Height), (Math.Round(whole.At(0, bar).Y, 6), whole.At(0, High).Y));
        var map = new PortMap(run, world, Wide, High, whole.Into(whole.Ports["b"], free), null, bar);
        var (x, y) = Pixels(map.Ports["b"]);
        Assert.Equal(free.X + free.Width / 2, x, 6);
        Assert.InRange(y, free.Y, free.Y + free.Height);
        // No nearer than it has to be.
        Assert.Equal(latitude == 5, map.IsWhole);
    }

    [Fact]
    public void A_port_on_the_edge_of_the_world_does_not_bring_the_map_nearer_for_nothing()
    {
        var (run, world) = (Run(["a", "b"], "a"), World($"{Port("a", 0, 0)},{Port("b", 70, 150)}"));
        var whole = new PortMap(run, world, Wide, High, null, null, 44);
        Assert.Equal(0, whole.Into(whole.Ports["b"], new(312, 100, 612, 480))!.Scale);
    }

    [Fact]
    public void A_way_that_leaves_at_one_side_comes_back_at_the_other()
    {
        // Ports all around the world, looked at from every side.
        var world = World($"{Port("a", 0, 0)},{Port("b", 0, 90)},{Port("c", 0, 180)},{Port("d", 0, -91)}");
        var start = Of(Run(["a", "b", "c", "d"], null, 0.4, ("a", "d")), world);
        foreach (var turn in Enumerable.Range(0, 37))
        {
            var map = new PortMap(Run(["a", "b", "c", "d"], null, turn / 36.0, ("a", "d")), world, Wide, High, start.Moved(turn * 10 * start.Scale, 0));
            var ways = map.Way("a", "d");
            Assert.InRange(ways.Count, 0, 2);
            Assert.All(ways, way => Assert.True(Math.Abs(way[0].X - way[^1].X) < 0.6, "none crosses the map"));
            foreach (var end in new[] { "a", "d" }.Select(x => map.Ports[x]).Where(x => x.X is > 0 and < 1)) Assert.Contains(ways, way => way.Any(x => Math.Abs(x.X - end.X) < 1e-6));
            if (map.Convoy is { X: > 0 and < 1 } convoy) Assert.True(ways.Any(way => way.Zip(way.Skip(1)).Any(leg => IsBetween(convoy, leg.First, leg.Second))), $"after {turn} steps the convoy is on the way");
        }

        static bool IsBetween(ChartPoint at, ChartPoint a, ChartPoint b)
        {
            static double Far(ChartPoint a, ChartPoint b) => Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2));
            return Far(a, at) + Far(at, b) - Far(a, b) < 1e-6;
        }
    }

    [Fact]
    public void The_westernmost_port_stays_there_whatever_its_longitude()
    {
        // Some longitudes are not whole after a turn, and one of them once lay at the far end of the map.
        foreach (var west in Enumerable.Range(0, 20000).Select(x => 152 + x / 1000.0))
        {
            var map = Of(Run(["a", "b"], "a", 0, ("a", "b")), PairFrom(west));
            Assert.True(map.Ports["a"].X < map.Ports["b"].X && map.Way("a", "b").Count == 1, $"{west} is west of its neighbour");
        }
    }

    [Fact]
    public void Every_place_is_shown_in_the_turn_nearest_to_the_middle()
    {
        var random = new Random(5);
        for (var run = 0; run < 2000; run++)
        {
            var ids = Enumerable.Range(0, random.Next(1, 7)).Select(x => $"p{x}").ToArray();
            var world = World(string.Join(',', ids.Select(x => Port(x, random.Next(-50000, 60000) / 1000.0, random.Next(-180000, 180000) / 1000.0))),
                ids.Length < 2 || random.Next(2) == 0 ? "" : FormattableString.Invariant($$"""{"from":"{{ids[0]}}","to":"{{ids[^1]}}","waypoints":[[{{random.Next(-59, 69)}},{{random.Next(-180, 180)}}]]}"""));
            var first = Of(Run(ids, null, random.NextDouble(), (ids[0], ids[^1])), world);
            var map = new PortMap(Run(ids, null, random.NextDouble(), (ids[0], ids[^1])), world, Wide, High, first.Moved(random.Next(-5000, 5000), 0));
            var half = WorldChart.Turn / 2 * map.Scale;
            Assert.All(map.Ports.Values.Append(map.Convoy!.Value).Select(Pixels), x => Assert.InRange(x.X, Wide / 2 - half - 0.001, Wide / 2 + half + 0.001));
        }
    }

    [Fact]
    public void A_port_that_the_world_does_not_name_is_missing_and_not_guessed()
    {
        // The sample has places of its own for its ports. Among true positions they would be wrong.
        var map = Of(Run(["st-a1", "st-a2", "st-b1"], null, 0.5, ("st-a1", "st-b1"), ("st-a1", "st-a2")), World($"{Port("st-a1", 0, 10)},{Port("st-a2", 5, 20)}"));

        Assert.Equal(["Port st-b1"], map.Missing);
        Assert.False(map.Ports.ContainsKey("st-b1"));
        Assert.Empty(map.Way("st-a1", "st-b1"));
        Assert.Single(map.Way("st-a1", "st-a2"));
        Assert.Null(map.Convoy);
        Assert.Null(Of(Run(["st-a1", "st-b1"], "st-b1"), World(Port("st-a1", 0, 10))).Convoy);
    }

    [Fact]
    public void Without_the_players_world_the_sample_keeps_its_drawing()
    {
        string[] sample = ["st-a1", "st-a2", "st-b1", "st-b2", "st-c1", "st-c2"];
        foreach (var world in new[] { null, World(Port("other", 0, 0)) })
        {
            var map = Of(Run([.. sample, "station.001"], null, 0.9), world);
            Assert.False(map.IsOnWorld);
            Assert.Equal([(0.27f, 0.22f), (0.8f, 0.22f), (0.27f, 0.52f), (0.8f, 0.52f), (0.27f, 0.8f), (0.8f, 0.8f)], sample.Select(x => ((float)map.Ports[x].X, (float)map.Ports[x].Y)));
            Assert.Equal(["Port station.001"], map.Missing);
        }
        // At sea it stands at the middle, whatever share of the way lies behind it.
        var convoy = Of(Run(["st-a1", "st-a2"], null, 0.9), null).Convoy!.Value;
        Assert.Equal((0.535, 0.22), (Math.Round(convoy.X, 6), Math.Round(convoy.Y, 6)));
    }

    [Fact]
    public void The_convoy_follows_the_waypoints()
    {
        var world = World($"{Port("a", 0, 10)},{Port("b", 0, 30)}", """{"from":"a","to":"b","waypoints":[[-20,20]]}""");
        PortMap At(double share, string? port = null) => Of(Run(["a", "b"], port, share, ("a", "b")), world);

        Assert.Equal(At(0).Ports["a"].X, At(0).Convoy!.Value.X, 6);
        Assert.Equal(At(1).Ports["b"].X, At(1).Convoy!.Value.X, 6);
        Assert.Equal(At(0).Way("a", "b")[0][1].Y, At(0.5).Convoy!.Value.Y, 6);
        Assert.Equal(At(0).Ports["b"], At(0.2, "b").Convoy);
    }

    [Theory]
    [InlineData(Wide, High)]
    [InlineData(1, 1)]
    public void Ports_at_one_place_do_not_blow_it_up(double width, double height)
    {
        foreach (var stations in new[] { Port("a", 10, 10), $"{Port("a", 10, 10)},{Port("b", 10, 10)}" })
            Assert.All(new PortMap(Run(["a", "b"], "a"), World(stations), width, height).Ports.Values, x => Assert.True(double.IsFinite(x.X) && double.IsFinite(x.Y)));
    }
}
