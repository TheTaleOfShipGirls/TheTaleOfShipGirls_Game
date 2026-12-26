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
        Assert.All(map.Ports.Values.Select(Pixels), x => Assert.True(x.X is >= 109 and <= Wide - 109 && x.Y is >= 109 and <= High - 99, $"{x} keeps clear of the edges"));

        static double Far(PortMap map, string a, string b) => Math.Sqrt(Math.Pow(Pixels(map.Ports[a]).X - Pixels(map.Ports[b]).X, 2) + Math.Pow(Pixels(map.Ports[a]).Y - Pixels(map.Ports[b]).Y, 2));
        static ChartPoint On(WorldChart world, string id) => world.Stations.Single(x => x.Id == id).Point;
    }

    [Fact]
    public void The_map_is_cut_where_no_port_is()
    {
        var map = Of(Run(["a", "b", "c"], "a", 0, ("a", "b")), World($"{Port("a", 0, 175)},{Port("b", 5, -175)},{Port("c", 0, 160)}"));

        Assert.True(map.Ports["c"].X < map.Ports["a"].X && map.Ports["a"].X < map.Ports["b"].X);
        var way = Assert.Single(map.Way("a", "b"));
        Assert.Equal((map.Ports["a"], map.Ports["b"]), (Near(way[0]), Near(way[^1])));

        ChartPoint Near(ChartPoint at) => map.Ports.Values.Single(x => Math.Abs(x.X - at.X) + Math.Abs(x.Y - at.Y) < 1e-6);
    }

    [Fact]
    public void A_way_over_the_edge_comes_back_at_the_other()
    {
        // Ports all around the world. Somewhere it has to be cut, here between a and d.
        var world = World($"{Port("a", 0, 0)},{Port("b", 0, 90)},{Port("c", 0, 180)},{Port("d", 0, -91)}");
        foreach (var share in new[] { 0.01, 0.3, 0.7, 0.99 })
        {
            var map = Of(Run(["a", "b", "c", "d"], null, share, ("a", "d")), world);
            var ways = map.Way("a", "d");
            Assert.Equal(2, ways.Count);
            Assert.All(ways, way => Assert.True(Math.Abs(way[0].X - way[^1].X) < 0.5, "neither piece crosses the map"));
            Assert.InRange(map.Convoy!.Value.X, 0, 1);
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

    [Fact]
    public void Names_take_only_free_room()
    {
        var room = new NameRoom(100, 10, 90);
        room.Hold(40, 40, 20, 20);

        Assert.False(room.Take(50, 50, 20, 20), "on something that is there");
        Assert.False(room.Take(90, 20, 20, 10), "over the right edge");
        Assert.False(room.Take(10, 5, 10, 10), "over the upper edge");
        Assert.False(room.Take(10, 85, 10, 10), "over the lower edge");
        Assert.True(room.Take(60, 40, 20, 20), "beside it");
        Assert.False(room.Take(70, 50, 20, 20), "on a name that was placed before");
    }
}
