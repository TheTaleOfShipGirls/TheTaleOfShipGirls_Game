using System.Text;
using Maritime.Desk;
using Xunit;

namespace Maritime.Tests;

/// <summary>What a player reads on the map of a run when she comes nearer. The world is invented: 100 ports, a third of them in three crowds.</summary>
public class MapNamesTests
{
    private const double Wide = 1182, High = 644, Top = 44, Bottom = High - 82;
    private static readonly Box Tools = new(Wide - 330, Top, 318, 32);
    private static readonly (double Latitude, double Longitude)[] Places = [.. Invent()];
    private static readonly WorldChart World = Chart(Places);
    /// <summary>Some lie at a port, so that not all find room.</summary>
    private static readonly LandName[] Lands = [.. World.Stations.Where((_, index) => index % 7 == 0).Select((x, index) => new LandName($"Nation of {x.Id}", x.Point, 10 + 5 * index))];
    private static readonly MapScreen Run = Screen(Places.Length);

    private static IEnumerable<(double, double)> Invent()
    {
        var random = new Random(11);
        var made = new List<(double Latitude, double Longitude)>();
        while (made.Count < 100)
        {
            var (latitude, longitude) = made.Count % 3 == 0
                ? ((made.Count % 9) * 8 - 20 + random.NextDouble() * 8, 40 * (made.Count % 9) - 150 + random.NextDouble() * 10)
                : (random.Next(-5000, 6500) / 100.0, random.Next(-17000, 17000) / 100.0);
            // No two at one place: about as near as a harbour and the next one.
            if (made.All(x => Math.Abs(x.Latitude - latitude) + Math.Abs(x.Longitude - longitude) > 0.8)) made.Add((Math.Round(latitude, 3), Math.Round(longitude, 3)));
        }
        return made;
    }

    private static WorldChart Chart((double Latitude, double Longitude)[] places) => new(JsonWorldSource.Load(new MemoryStream(Encoding.UTF8.GetBytes(
        $$"""{"schemaVersion":1,"view":{"north":70,"south":-60,"west":0},"land":[],"zones":[{"id":"z","name":"Sea","anchor":[0,10],"outline":[[60,0],[60,90],[-50,90]]}],"nations":[{"id":"n","name":"Nation"}],"stations":[{{string.Join(',', places.Select((x, index) => FormattableString.Invariant($$"""{"id":"p{{index}}","name":"p{{index}}","position":[{{x.Latitude}},{{x.Longitude}}],"zone":"z","nation":"n"}""")))}}],"routes":[]}"""))));

    /// <summary>Every tenth port is the leader's own, and two of those build ships. She trades with every fourth. Each has a route to the next one.</summary>
    private static MapScreen Screen(int count, string? at = null) =>
        new([.. Enumerable.Range(0, count).Select(x => new StationMark($"p{x}", $"Invented Port {x}", "Nation", 'A', x % 10 == 0, null, null, null) { HasYard = x is 10 or 50, IsHere = x == 20, Trades = x % 4 == 1 })],
            [.. Enumerable.Range(1, count - 1).Select(x => new RouteMark($"p{x - 1}", $"p{x}", 100 * x, false))],
            new("cv", "Convoy", "p0", $"p{count - 1}", "", 0, at, 0.4));

    private static PortMap Map(MapLook? look = null, double width = Wide, double height = High) => new(Run, World, width, height, look);

    private static MapLook? Near(PortMap map, ChartPoint place) => map.Near(place, 0, map.Width);

    /// <summary>As near as the map goes, with all ports around the middle.</summary>
    private static PortMap Nearest(MapScreen run, WorldChart chart) =>
        new(run, chart, Wide, High, new(1e6, new(chart.Stations.Average(x => x.Point.X), chart.Stations.Average(x => x.Point.Y))));

    private static MapNames Names(PortMap map, MapScreen? run = null) => new(run ?? Run, map, Top, Bottom, [Tools], x => $"{x.Name}\nNation", "Convoy", Button, Text, Lands);

    /// <summary>About what the letters of the window take.</summary>
    private static (double, double) Button(string text)
    {
        var lines = text.Split('\n');
        return (Math.Max(32, lines.Max(x => x.Length) * 8.5 + 18), Math.Max(32, lines.Length * 25 + 8));
    }

    private static (double, double) Text(MapText text)
    {
        var lines = text.Text.Split('\n');
        return (lines.Max(x => x.Length) * text.Size * (text.IsNation ? 0.8 : 0.55) + 4, lines.Length * text.Size * 1.4);
    }

    private static (double X, double Y) Pixel(PortMap map, string id) => (map.Ports[id].X * map.Width, map.Ports[id].Y * map.Height);

    private static Box Around(PortMap map, string id, double half) => new(Pixel(map, id).X - half, Pixel(map, id).Y - half, 2 * half, 2 * half);

    private static IEnumerable<PortMap> Views(int count)
    {
        var random = new Random(3);
        for (var index = 0; index < count; index++)
        {
            var map = Map();
            for (var step = 0; step < 4; step++) map = Map(map.Zoomed(1 + 2 * random.NextDouble(), random.NextDouble() * Wide, random.NextDouble() * High));
            yield return map;
        }
    }

    [Fact]
    public void Every_port_shows_its_name_when_the_player_comes_near()
    {
        var far = Names(Map());
        Assert.True(far.Ports.Count > 60 && far.Ports.Count(x => x.Text == "") > 20, $"the whole world has {far.Ports.Count} signs in sight, and too little room for their names");
        foreach (var station in Run.Stations)
        {
            var map = Map(Near(Map(), Map().Ports[station.Id]));
            while (Names(map).Ports.SingleOrDefault(x => x.Station == station) is not { Text: not "" })
            {
                var nearer = map.Zoomed(1.25, Pixel(map, station.Id).X, Pixel(map, station.Id).Y);
                Assert.True(nearer != map.Look, $"{station.Name} has a name before the map is as near as it goes");
                map = Map(nearer);
            }
        }
    }

    [Fact]
    public void Nothing_lies_on_anything_in_any_view()
    {
        var (free, over, placed, view) = (false, false, 0, 0);
        // At sea, and in each port.
        foreach (var (map, run) in Views(200).Prepend(Map()).Select(x => (x, Run)).Concat(Run.Stations.Select(x => Screen(100, x.Id)).Select(x => (new PortMap(x, World, Wide, High), x))))
        {
            Box[] covers = view++ % 2 == 0 ? [Tools] : [Tools, new(0, Top, 352, 300), new(Wide - 340, Top, 340, 480)];
            var names = new MapNames(run, map, Top, Bottom, covers, x => $"{x.Name}\nNation", "Convoy", Button, Text, Lands);
            var signs = names.Ports.Select(x => (x.Station.Id, Box: Around(map, x.Station.Id, map.RadiusOf(x.Station) + 1))).ToList();
            var texts = names.Ports.Where(x => x.Text != "").Select(x => (x.Station.Id, x.Box)).ToList();
            Assert.Equal(100, names.Ports.Count + names.Outside);
            var miles = names.Miles.Select(x => new Box(x.X, x.Y - 14, x.Text.Length * 7, 20)).ToList();
            Assert.All(miles, x => Assert.DoesNotContain(texts.Select(y => y.Box).Concat(signs.Select(y => y.Box)).Concat(covers), x.Meets));
            Assert.All(miles.SelectMany((x, i) => miles.Skip(i + 1).Select(y => (x, y))), x => Assert.False(x.x.Meets(x.y)));
            if (names.Convoy is { } convoy)
            {
                // It may lie over ports if it has to, and says so.
                var isOver = texts.Any(x => x.Box.Meets(convoy)) || signs.Any(x => x.Box.Meets(convoy));
                Assert.True(!isOver || names.IsConvoyOverOthers);
                if (!run.Convoy!.IsAtSea) Assert.DoesNotContain(texts, x => x.Box.Meets(convoy));
                (free, over) = (free || !isOver, over || isOver);
            }
            placed += names.Nations.Count;
            texts.AddRange(names.Nations.Select(x => (x.Name.Text, x.Box)));
            for (var index = 0; index < texts.Count; index++)
            {
                var (id, box) = texts[index];
                Assert.True(box.X >= 0 && box.X + box.Width <= Wide && box.Y >= Top && box.Y + box.Height <= Bottom && !covers.Any(box.Meets), $"the name of {id} is in sight");
                Assert.DoesNotContain(texts.Skip(index + 1), x => x.Box.Meets(box));
                Assert.DoesNotContain(signs, x => x.Box.Meets(box));
            }
            Assert.All(signs.Select(x => (x.Id, Box: Around(map, x.Id, MapNames.Reach))), x => Assert.True(x.Box.X >= 0 && x.Box.X + 32 <= Wide && x.Box.Y >= Top && x.Box.Y + 32 <= Bottom && !covers.Any(x.Box.Meets), $"the sign of {x.Id} can be pressed"));
        }
        Assert.True(free && over, "the convoy was seen with room and without");
        Assert.True(placed > 200, $"nations had names, {placed} in all views");
    }

    [Fact]
    public void Far_away_only_a_few_ports_have_names_and_no_letter_is_larger_than_its_step()
    {
        var seen = new HashSet<(MapStep, string)>();
        foreach (var map in Views(200).Prepend(Map()).Concat(new[] { "p10", "p20", "p35" }.SelectMany(x => new[] { (x, 3), (x, 9) }).Select(at => at is var (x, nearer) ? Map(Map().Zoomed(nearer, Pixel(Map(), x).X, Pixel(Map(), x).Y)) : null!)))
        {
            var names = new MapNames(Run, map, Top, Bottom, [], x => $"{x.Name}\nNation", "Convoy", Button, Text, Lands, "p35");
            var (hers, others, nation) = map.Step switch { MapStep.World => (11, 11, 18), MapStep.Region => (12, 11, 25), _ => (13, 12, 26) };
            Assert.All(names.Nations, x => Assert.InRange(x.Name.Size, 11, nation));
            foreach (var port in names.Ports.Where(x => x.Text != ""))
            {
                var kind = port.Station switch { { Id: "p35" } => "open", { IsHere: true } => "here", { HasYard: true } => "yard", { IsYours: true } => "hers", { Trades: true } => "partner", _ => "other" };
                Assert.Equal(port.Station.IsYours ? hers : others, port.Size);
                Assert.True(map.IsNear || !port.Text.Contains('\n', StringComparison.Ordinal));
                seen.Add((map.Step, kind));
            }
        }
        string[] Kinds(MapStep step) => [.. seen.Where(x => x.Item1 == step).Select(x => x.Item2).Order()];
        Assert.Equal(["here", "open", "yard"], Kinds(MapStep.World));
        Assert.Equal(["here", "hers", "open", "partner", "yard"], Kinds(MapStep.Region));
        Assert.Equal(["here", "hers", "open", "other", "partner", "yard"], Kinds(MapStep.Close));

        // Her nation's name keeps clear of the port where she is, and comes before her other ports.
        var home = Run.Stations.Single(x => x.IsHere);
        var land = new MapNames(Run, Map(), Top, Bottom, [], x => x.Name, "Convoy", Button, Text, [new("Nation", World.Stations.Single(x => x.Id == home.Id).Point, 60, true), new("Neighbour", World.Stations.Single(x => x.Id == home.Id).Point, 60)]);
        Assert.NotEqual("", land.Ports.Single(x => x.Station == home).Text);
        Assert.Equal("NATION", land.Nations[0].Name.Text);

        // So it stands at the same place, however long the names of her other ports are.
        var wordy = Run with { Stations = [.. Run.Stations.Select(x => x.IsYours && !x.IsHere ? x with { Name = $"{x.Name} with a much longer name" } : x)] };
        List<Box> Stands(MapScreen run) => [.. World.Stations.SelectMany(x => new MapNames(run, Map(), Top, Bottom, [], y => y.Name, "Convoy", Button, Text, [new("Nation", x.Point, 60, true)]).Nations).Select(x => x.Box)];
        Assert.Equal(Stands(Run), Stands(wordy));

        // It looks longer for room than another nation's, and takes smaller letters.
        List<MapText> Named(bool isHers) => [.. World.Stations.SelectMany(x => new MapNames(Run, Map(), Top, Bottom, [], y => y.Name, "Convoy", Button, Text, [new("Hard Pressed Nation", x.Point, 60, isHers)]).Nations).Select(x => x.Name)];
        var (own, another) = (Named(true), Named(false));
        Assert.True(own.Count > another.Count + 10, $"{own.Count} and {another.Count}");
        Assert.Single(another.Select(x => x.Size).Distinct());
        Assert.Contains(own, x => x.Size < another[0].Size);

        // Who builds no ships reads all of hers.
        var plain = Run with { Stations = [.. Run.Stations.Select(x => x with { HasYard = false })] };
        Assert.True(Names(Map(), plain).Ports.Count(x => x.Text != "" && x.Station.IsYours) > 5);
    }

    [Fact]
    public void A_nations_name_is_as_large_as_its_land_allows()
    {
        MapText Of(double width, PortMap map) => new MapNames(new([], [], null), map, Top, Bottom, [], x => x.Name, "Convoy", Button, Text, [new("Nation", new(map.At(600, 300).X, map.At(600, 300).Y), width)]).Nations.Single().Name;
        var far = Map();
        Assert.Equal((11, 18), (Of(5, far).Size, Of(120, far).Size));
        Assert.InRange(Of(25, far).Size, 12, 17);
        Assert.Equal("NATION", Of(25, far).Text);
    }

    [Fact]
    public void A_press_opens_the_sign_that_is_seen()
    {
        // Hers is first in the list and is drawn last. The three lie 10 pixels from each other.
        var run = Screen(3);
        var apart = 10 / Nearest(run, World).Scale;
        var chart = Chart([(0, 10), (0, Math.Round(10 + apart, 3)), (0, Math.Round(10 + 2 * apart, 3))]);
        var names = new MapNames(run, Nearest(run, chart), Top, Bottom, [], x => x.Name, "Convoy", Button, _ => (1, 1));
        var at = Nearest(run, chart);
        var (x, y) = Pixel(at, "p0");

        Assert.Equal(["p1", "p2", "p0"], names.Signs.Select(x => x.Id));
        Assert.Equal("p0", names.PortAt(x + 6, y)!.Value.Station.Id);
        Assert.Equal("p1", names.PortAt(x + 10, y)!.Value.Station.Id);
        Assert.Equal("p2", names.PortAt(x + 17, y)!.Value.Station.Id);
        // Beside the sign, because a small one would be hard to hit.
        Assert.Equal("p0", names.PortAt(x - 15, y)!.Value.Station.Id);
        Assert.Equal((0, 15), (names.PortAt(x, y)!.Value.Far, names.PortAt(x - 15, y)!.Value.Far));
        Assert.Null(names.PortAt(x - 17, y));
    }

    [Fact]
    public void Her_own_ports_are_named_first_and_then_the_nearest()
    {
        // Seven ports in a column, too near each other for all the names. The fourth is in the middle.
        var apart = 30 / Nearest(Run, World).Scale;
        var places = Enumerable.Range(0, 7).Select(x => (Math.Round((3 - x) * apart, 3), 10.0)).ToArray();
        MapNames Column(int own) => Of(new MapScreen([.. Enumerable.Range(0, 7).Select(x => new StationMark($"p{x}", $"Port {x}", "Nation", 'A', x == own, null, null, null))], [], new("cv", "Convoy", "p0", "p6", "", 0, null, 0)));
        // As near as the map goes, it is 30 pixels from one to the next.
        MapNames Of(MapScreen run) => new(run, Nearest(run, Chart(places)), Top, Bottom, [], x => x.Name, "Convoy", _ => (400, 100), _ => (400, 100));
        // Each name is as high as three ports and there are two sides, so some have none.
        Assert.InRange(Column(-1).Ports.Count(x => x.Text != ""), 1, 6);
        foreach (var own in Enumerable.Range(0, 7)) Assert.NotEqual("", Column(own).Ports.Single(x => x.Station.IsYours).Text);
        Assert.NotEqual("", Column(-1).Ports[3].Text);
    }

    [Fact]
    public void The_place_under_the_pointer_stays_when_the_map_comes_nearer()
    {
        var map = Map();
        var id = Run.Stations.Select(x => x.Id).MinBy(x => Math.Abs(Pixel(map, x).X - Wide / 2) + Math.Abs(Pixel(map, x).Y - High / 2))!;
        var before = Pixel(map, id);
        for (var step = 0; step < 6; step++) map = Map(map.Zoomed(1.25, before.X, before.Y));
        Assert.Equal((Math.Round(before.X, 6), Math.Round(before.Y, 6)), (Math.Round(Pixel(map, id).X, 6), Math.Round(Pixel(map, id).Y, 6)));
        var moved = Map(map.Moved(30, -20));
        Assert.Equal((Math.Round(before.X + 30, 6), Math.Round(before.Y - 20, 6)), (Math.Round(Pixel(moved, id).X, 6), Math.Round(Pixel(moved, id).Y, 6)));
        for (var step = 0; step < 6; step++) map = Map(map.Zoomed(1 / 1.25, 0, 0));
        Assert.True(map.IsWhole && map.Look!.Scale == 0, "the whole world again");
    }

    [Fact]
    public void The_view_ends_above_and_below_and_goes_round_to_the_sides()
    {
        var near = Map(Map().Zoomed(5, Wide / 2, High / 2));
        Assert.Equal(0, Map(near.Moved(0, 1e6)).At(0, 0).Y, 6);
        Assert.Equal(World.Height, Map(near.Moved(0, -1e6)).At(0, High).Y, 6);
        // Once round the world is the same view.
        var round = Map(near.Moved(WorldChart.Turn * near.Scale, 0));
        Assert.All(near.Ports.Keys, id => Assert.True(Math.Abs(Pixel(near, id).X - Pixel(round, id).X) < 1e-6 && Math.Abs(Pixel(near, id).Y - Pixel(round, id).Y) < 1e-6, id));
        // And a step to a side is a step, also from the whole world.
        var id = Names(Map()).Ports[0].Station.Id;
        Assert.Equal(Pixel(Map(), id).X + 1, Pixel(Map(Map().Moved(1, 0)), id).X, 6);
    }

    [Fact]
    public void A_panel_covers_ports_and_moves_nothing()
    {
        var map = Map();
        Box panel = new(Wide - 340, Top, 340, Bottom - Top);
        var (open, beside) = (Names(map), new MapNames(Run, map, Top, Bottom, [Tools, panel], x => $"{x.Name}\nNation", "Convoy", Button, Text, Lands));
        var under = open.Ports.Where(x => panel.Meets(Around(map, x.Station.Id, 1))).Select(x => x.Station.Id).ToList();
        Assert.NotEmpty(under);
        Assert.Equal(open.Signs, beside.Signs);
        Assert.DoesNotContain(beside.Ports, x => under.Contains(x.Station.Id) || panel.Meets(x.Box) && x.Text != "");
        Assert.DoesNotContain(beside.Nations, x => panel.Meets(x.Box));
        Assert.Equal(100, beside.Ports.Count + beside.Outside);
    }

    [Fact]
    public void A_port_out_of_sight_is_brought_into_the_free_part()
    {
        foreach (var station in Run.Stations)
        {
            var near = Map(Map().Zoomed(6, 0, 0));
            var map = Map(near.To(near.Ports[station.Id], 0, Wide));
            Assert.Equal(near.Look!.Scale, map.Look!.Scale);
            Assert.Contains(Names(map).Ports, x => x.Station == station);
            // A list covers the left part.
            Assert.Equal((418 + Wide) / 2, Pixel(Map(near.To(near.Ports[station.Id], 418, Wide)), station.Id).X, 6);
        }
        // Also from the whole world, because it goes round.
        Assert.Equal(700, Pixel(Map(Map().To(Map().Ports["p50"], 600, 800)), "p50").X, 6);
    }

    [Fact]
    public void A_convoy_out_of_sight_has_no_mark()
    {
        var near = Map(Map(Near(Map(), Map().Convoy!.Value)).Zoomed(5, Wide / 2, High / 2));
        Assert.NotNull(Names(near).Convoy);
        Assert.Null(Names(Map(near.Moved(1000, 0))).Convoy);
        // In port it is there with the port.
        var run = Screen(100, "p0");
        var map = new PortMap(run, World, Wide, High);
        Assert.NotNull(Names(map, run).Convoy);
    }

    [Fact]
    public void Names_take_only_free_room()
    {
        var room = new NameRoom(100, 10, 90);
        room.Hold(new(40, 40, 20, 20));

        Assert.False(room.Take(new(50, 50, 20, 20)), "on something that is there");
        Assert.False(room.Take(new(90, 20, 20, 10)), "over the right edge");
        Assert.False(room.Take(new(10, 5, 10, 10)), "over the upper edge");
        Assert.False(room.Take(new(10, 85, 10, 10)), "over the lower edge");
        Assert.True(room.Take(new(60, 40, 20, 20)), "beside it");
        Assert.False(room.Take(new(70, 50, 20, 20)), "on a name that was placed before");
    }
}
