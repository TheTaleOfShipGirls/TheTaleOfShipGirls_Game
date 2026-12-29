using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Xunit;

namespace Maritime.Tests;

/// <summary>The world file, what is refused in it, and where things lie on the flat drawing.</summary>
public class WorldTests
{
    private static JsonNode Sample() => JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/world.json")))!;
    private static WorldChart Chart(JsonNode file) => new(JsonWorldSource.Load(new MemoryStream(Encoding.UTF8.GetBytes(file.ToJsonString()))));
    private static ChartStation Station(WorldChart chart, string id) => chart.Stations.Single(x => x.Id == id);

    [Fact]
    public void The_sample_loads() => Assert.Equal("Zones=9 Nations=3 Stations=9 Routes=8", Chart(Sample()).Summary);

    [Fact]
    public void The_samples_agree_on_names_and_holders()
    {
        var chart = Chart(Sample());
        var scenario = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/convoy.json")))!;
        string Name(JsonNode id) => (string)scenario["names"]![(string)id!]!;
        Assert.Equal(scenario["stations"]!.AsArray().Select(x => ((string)x!["id"]!, Name(x["id"]!), Name(x["government"]!))),
            chart.Stations.Where(x => !x.Id.StartsWith("st-w")).Select(x => (x.Id, x.Name, chart.Nations[x.Nation])));
    }

    [Theory]
    [InlineData("stations/0/nation", "\"gov-x\"", "WORLD_NATION Station 'st-a1' is held by the unknown nation 'gov-x'.")]
    [InlineData("stations/0/zone", "\"zo-x\"", "WORLD_ZONE Station 'st-a1' lies in the unknown zone 'zo-x'.")]
    [InlineData("routes/0/to", "\"st-x\"", "WORLD_STATION A route names the missing station 'st-x'.")]
    [InlineData("routes/0/from", "\"st-x\"", "WORLD_STATION A route names the missing station 'st-x'.")]
    [InlineData("routes/0/to", "\"st-a1\"", "WORLD_ROUTE The route between 'st-a1' and 'st-a1' leads nowhere or is there twice.")]
    [InlineData("routes/1", """{"from":"st-a2","to":"st-a1","waypoints":[]}""", "WORLD_ROUTE The route between 'st-a2' and 'st-a1' leads nowhere or is there twice.")]
    [InlineData("routes/0", "null", "WORLD_ROUTE A route is empty.")]
    [InlineData("stations", "[]", "WORLD_STATION The world has no station.")]
    [InlineData("stations/1/id", "\"st-a1\"", "WORLD_STATION The station 'st-a1' is there twice.")]
    [InlineData("nations/1/id", "\"gov-a\"", "WORLD_NATION The nation 'gov-a' is there twice.")]
    [InlineData("zones/1/id", "\"zo-1\"", "WORLD_ZONE The zone 'zo-1' is there twice.")]
    [InlineData("stations/0/position", "[0, 540.001]", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.stations[0].position.")]
    [InlineData("stations/0/position", "[0, -541]", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.stations[0].position.")]
    [InlineData("stations/1/name", "\" \"", "WORLD_STATION The station 'st-a2' has a blank, padded or unreadable name.")]
    [InlineData("zones/0/name", "\"North\\u2028Sea\"", "WORLD_ZONE The zone 'zo-1' has a blank, padded or unreadable name.")]
    [InlineData("nations/0/name", "\"North\\nLeague\"", "WORLD_NATION The nation 'gov-a' has a blank, padded or unreadable name.")]
    [InlineData("stations/1", "null", "WORLD_STATION A station is empty.")]
    [InlineData("stations/0/position", "[80, 0]", "WORLD_STATION Station 'st-a1' lies outside the view.")]
    [InlineData("nations/0/id", "\"\"", "WORLD_NATION A nation has a blank, padded or unreadable identifier.")]
    [InlineData("zones/0/outline", "[[1, 1], [1, 2], [1, 1]]", "WORLD_ZONE Zone 'zo-1' needs an outline of at least three points.")]
    [InlineData("zones/0/outline", "[[1, -200], [1, 200], [2, 0]]", "WORLD_ZONE Zone 'zo-1' is wider than the whole world.")]
    [InlineData("zones/0/outline", "[[1, -100], [1, 100], [2, 100], [2, -100]]", "WORLD_ZONE Zone 'zo-1' has an edge of more than 180 degrees. Put a point in between, or let it run past 180.")]
    [InlineData("land/0/outline", "[[1, 100], [2, 0], [1, -100]]", "WORLD_LAND Land 1 has an edge of more than 180 degrees. Put a point in between, or let it run past 180.")]
    [InlineData("zones/0/outline", "[[1, 1], [2, 2], [4, 4], [3, 3]]", "WORLD_ZONE Zone 'zo-1' lies on one line and holds no area.")]
    [InlineData("stations/0/position", "[-80, 0]", "WORLD_STATION Station 'st-a1' lies outside the view.")]
    [InlineData("land/0/kind", "\"swamp\"", "WORLD_LAND Land 1 has the unknown kind 'swamp'.")]
    [InlineData("land/0/outline", "[]", "WORLD_LAND Land 1 needs an outline of at least three points.")]
    [InlineData("view/north", "-70", "WORLD_VIEW The view must lie between 85 south and 85 north, with its left edge between -180 and 180.")]
    [InlineData("view/west", "181", "WORLD_VIEW The view must lie between 85 south and 85 north, with its left edge between -180 and 180.")]
    [InlineData("holdings/0", "null", "WORLD_HOLDING A row of holdings is empty.")]
    [InlineData("holdings/0/lat", "90", "WORLD_HOLDING The row of holdings at latitude 90 lies outside the Earth.")]
    [InlineData("holdings/0/lat", "-91", "WORLD_HOLDING The row of holdings at latitude -91 lies outside the Earth.")]
    [InlineData("holdings/0/runs", """[[-181, 2, "st-a1"]]""", "WORLD_HOLDING The row of holdings at latitude 56 has a run from -181 to 2. A run goes from west to east, between -180 and 180.")]
    [InlineData("holdings/1", """{"lat":56,"runs":[]}""", "WORLD_HOLDING The row of holdings at latitude 56 is there twice.")]
    [InlineData("holdings/0/runs", "[null]", "WORLD_HOLDING The row of holdings at latitude 56 has an empty run.")]
    [InlineData("holdings/0/runs", """[[5, 5, "st-a1"]]""", "WORLD_HOLDING The row of holdings at latitude 56 has a run from 5 to 5. A run goes from west to east, between -180 and 180.")]
    [InlineData("holdings/0/runs", """[[170, 190, "st-a1"]]""", "WORLD_HOLDING The row of holdings at latitude 56 has a run from 170 to 190. A run goes from west to east, between -180 and 180.")]
    [InlineData("holdings/0/runs", """[[3, 9, "st-a1"], [-2, 4, "st-b1"]]""", "WORLD_HOLDING The row of holdings at latitude 56 has two runs over the degree that begins at 3.")]
    [InlineData("holdings/0/runs", """[[3, 9, "st-x"]]""", "WORLD_STATION The row of holdings at latitude 56 names the missing station 'st-x'.")]
    [InlineData("holdings/0/runs", """[[3.5, 9, "st-a1"]]""", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.holdings[0].runs[0].")]
    [InlineData("holdings/0/runs", """[[3, 9, "st-a1", 1]]""", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.holdings[0].runs[0].")]
    [InlineData("holdings/0/runs", "null", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.holdings[0].runs.")]
    [InlineData("schemaVersion", "2", "WORLD_VERSION The file has version 2. This game reads version 1.")]
    [InlineData("nations", "null", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.nations.")]
    [InlineData("stations/0/position", "[1]", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.stations[0].position.")]
    [InlineData("stations/0/position", "[91, 0]", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.stations[0].position.")]
    [InlineData("stations/0/position", "[1.0001, 0]", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.stations[0].position.")]
    [InlineData("stations/0/holder", "\"gov-a\"", "WORLD_JSON The file is damaged or has a field that is missing or unknown at $.stations[0].holder.")]
    public void A_fault_is_named(string place, string value, string message)
    {
        var file = Sample();
        var steps = place.Split('/');
        var node = file;
        foreach (var step in steps[..^1]) node = int.TryParse(step, out var at) ? node[at]! : node[step]!;
        if (int.TryParse(steps[^1], out var index)) node[index] = JsonNode.Parse(value);
        else node[steps[^1]] = JsonNode.Parse(value);
        Assert.Equal(message, Assert.Throws<InvalidDataException>(() => Chart(file)).Message);
    }

    [Fact]
    public void Land_can_say_which_station_it_belongs_to()
    {
        static WorldData Load(JsonNode file) => JsonWorldSource.Load(new MemoryStream(Encoding.UTF8.GetBytes(file.ToJsonString())));
        var file = Sample();
        // Two runs that touch, given from east to west, and land across the date line.
        file["holdings"] = JsonNode.Parse("""[{"lat": -20, "runs": [[178, 180, "st-w2"], [-180, -176, "st-w2"]]}, {"lat": 41, "runs": [[-71, -66, "st-b1"], [-80, -71, "st-a1"]]}]""");
        var world = Load(file);
        Maritime.Simulation.World.WorldCheck.Inspect(world);
        Assert.Equal([-20, 41], world.Holdings!.Select(x => x.Latitude));
        Assert.Equal([new(-71, -66, "st-b1"), new(-80, -71, "st-a1")], world.Holdings![1].Runs);
        // A file of before has none.
        file.AsObject().Remove("holdings");
        world = Load(file);
        Maritime.Simulation.World.WorldCheck.Inspect(world);
        Assert.Null(world.Holdings);
    }

    [Fact]
    public void A_file_cut_short_anywhere_is_refused()
    {
        var bytes = File.ReadAllBytes(Repo.PathTo("samples/world.json")).AsSpan().TrimEnd("\n"u8).ToArray();
        for (var length = 0; length < bytes.Length; length += 7)
            Assert.StartsWith("WORLD_JSON ", Assert.Throws<InvalidDataException>(() => JsonWorldSource.Load(new MemoryStream(bytes, 0, length))).Message);
    }

    [Fact]
    public void The_projection_is_miller()
    {
        var file = Sample();
        (file["view"]!["north"], file["view"]!["south"]) = (45, -45);
        // 1.25 ln tan(45° + 0.4 · 45°), in degrees, above and below the equator.
        Assert.Equal(2 * 48.2914, Chart(file).Height, 0.001);
    }

    [Fact]
    public void A_place_is_a_station_a_zone_or_land()
    {
        var chart = Chart(Sample());
        var quay = Station(chart, "st-a1");
        Assert.Equal("st-a1", chart.StationNear(quay.Point with { X = quay.Point.X + 1 }, 2)?.Id);
        Assert.Null(chart.StationNear(quay.Point with { X = quay.Point.X + 2 }, 1.5));
        // Between Amber Quay and Saltmere, on the island in the west, and in the lake in the far island.
        Assert.Equal("Amber Sound", chart.ZoneAt(new(-24, quay.Point.Y))?.Name);
        Assert.Null(chart.ZoneAt(new(-28.6, quay.Point.Y - 2)));
        var lake = chart.Land.Single(x => !x.IsLand).Outline;
        Assert.Equal("Northern Reach", chart.ZoneAt(new(lake.Average(x => x.X), lake.Average(x => x.Y)))?.Name);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(1)]
    public void Everything_is_there_again_after_a_turn(int turns)
    {
        var chart = Chart(Sample());
        var station = Station(chart, "st-w2");
        Assert.Equal("st-w2", chart.StationNear(station.Point.Turned(turns), 0.1)?.Id);
        Assert.Equal("Turning Sea", chart.ZoneAt(new ChartPoint(-150, station.Point.Y).Turned(turns))?.Name);
    }

    [Fact]
    public void A_route_goes_the_short_way_round()
    {
        var chart = Chart(Sample());
        var way = chart.Way("st-w3", "st-w2")!;
        Assert.All(way.Zip(way.Skip(1)), leg => Assert.True(Math.Abs(leg.First.X - leg.Second.X) <= 180));
        Assert.Equal(-181.5, way[^1].X, 0.001);
        // Halfway, by either direction, is the same place.
        Assert.Equal(0, WorldChart.Distance(chart.Along("st-w3", "st-w2", 0.5)!.Value, chart.Along("st-w2", "st-w3", 0.5)!.Value), 0.001);
        Assert.Equal(0, WorldChart.Distance(chart.Along("st-w3", "st-w2", 1)!.Value, Station(chart, "st-w2").Point), 0.001);
        // With several points in between, backwards means in the opposite order.
        Assert.Equal(0, WorldChart.Distance(chart.Along("st-w2", "st-w1", 0.3)!.Value, chart.Along("st-w1", "st-w2", 0.7)!.Value), 0.001);
        Assert.Null(chart.Along("st-w3", "st-x", 0.5));
    }

    [Fact]
    public void Miles_grow_shorter_towards_the_pole()
    {
        var file = Sample();
        (file["stations"]![0]!["position"], file["stations"]![1]!["position"]) = (JsonNode.Parse("[0, 0]"), JsonNode.Parse("[60, 60]"));
        // 60 degrees north along a meridian, then 60 east, where the direct way measures 28.955 degrees.
        file["routes"]!.AsArray().Clear();
        file["routes"]!.AsArray().Add(JsonNode.Parse("""{"from":"st-a1","to":"st-a2","waypoints":[[60, 0]]}"""));
        var chart = Chart(file);
        Assert.Equal(30, chart.Along("st-a1", "st-a2", (60 + 28.955 / 2) / 88.955)!.Value.X, 0.01);
    }

    [Fact]
    public void A_zone_can_go_round_the_whole_world()
    {
        var file = Sample();
        file["zones"]![0]!["outline"] = JsonNode.Parse("[[-59, -180], [-59, 0], [-59, 180], [-58, 180], [-58, 0], [-58, -180]]");
        var chart = Chart(file);
        var y = chart.Zones[0].Outline.Average(x => x.Y);
        Assert.All(new[] { -179, -90, 1, 170 }, x => Assert.Equal(chart.Zones[0].Name, chart.ZoneAt(new(x, y))?.Name));
    }

    [Theory]
    [InlineData(RunKind.Calm)]
    [InlineData(RunKind.Interrupted)]
    public void The_convoy_moves_by_what_the_leader_was_told(RunKind kind)
    {
        var scenario = new JsonScenarioSource(allowFixture: true).Load(File.OpenRead(Repo.PathTo("samples/convoy.json")));
        var desk = Desk.Desk.Open(Demonstration.Convoy(scenario, File.ReadAllBytes(Repo.PathTo("tests/fixtures/convoy-14399.json"))), new FileCampaignStore(Path.GetTempPath()), kind);
        double At(long minute)
        {
            desk.Advance(minute - desk.Now.Minutes);
            return desk.Map.Convoy!.Share;
        }
        Assert.Equal(0, At(14399));
        var question = desk.Question!;
        Assert.True(question.Text.Length > 0 && question.Accept());
        // It sails at 14400 for 1,200 minutes. The interruption strikes at 15000.
        Assert.Equal(0.25, At(14700), 0.001);
        Assert.Equal(kind == RunKind.Calm ? 0.75 : 0.5, At(15300), 0.001);
        // Short of the port until she is reported there.
        Assert.Equal(kind == RunKind.Calm ? 0.95 : 0.5, At(15599), 0.001);
        Assert.Equal(kind == RunKind.Calm ? 1 : 0.5, At(15600), 0.001);
        Assert.Equal(1, At(17000));
    }
}
