using Godot;

namespace Maritime.Desktop;

/// <summary>
/// Compares what is seen with what a press would say, in a small world that is hard to paint: land past the edges of the
/// view and across the date line, borders both ways, zones that overlap there, and two zones over an inland sea.
/// </summary>
internal sealed partial class ConvoyCheck
{
    private const string HardWorld = """
        {"schemaVersion":1,"view":{"north":60,"south":-20,"west":0},
        "land":[{"kind":"land","outline":[[50,20],[50,60],[-85,60],[-85,20]]},{"kind":"sea","outline":[[42,26],[42,54],[28,54],[28,26]]},{"kind":"land","outline":[[10,170],[10,200],[-10,200],[-10,170]]}],
        "zones":[{"id":"a","name":"A","anchor":[30,120],"outline":[[45,100],[45,190],[-15,190],[-15,100]]},{"id":"b","name":"B","anchor":[30,-120],"outline":[[45,-190],[45,-100],[-15,-100],[-15,-190]]},
        {"id":"c","name":"C","anchor":[40,30],"outline":[[45,22],[45,44],[25,44],[25,22]]},{"id":"d","name":"D","anchor":[40,50],"outline":[[45,36],[45,58],[25,58],[25,36]]}],
        "nations":[{"id":"n1","name":"One"},{"id":"n2","name":"Two"},{"id":"n3","name":"Three"}],
        "stations":[STATIONS],"routes":[],"holdings":[HOLDINGS]}
        """;

    private async Task EveryPixel()
    {
        if (DisplayServer.GetName() == "headless") return;
        byKeyboard = false;
        var folder = Directory.CreateTempSubdirectory("world-check-").FullName;
        var file = Path.Combine(folder, "world.json");
        // Two stations of one nation in each zone, so that each has a colour.
        var stations = "a1 a n1 30 110,a2 a n1 20 110,b1 b n2 30 -110,b2 b n2 20 -110,c1 c n3 32 28,c2 c n3 38 28,d1 d n1 32 52,d2 d n1 38 52".Split(',').Select(x => x.Split(' '))
            .Select(x => $$"""{"id":"{{x[0]}}","name":"{{x[0]}}","zone":"{{x[1]}}","nation":"{{x[2]}}","position":[{{x[3]}},{{x[4]}}]}""");
        var holdings = Enumerable.Range(-20, 70).Select(row => $$"""{"lat":{{row}},"runs":[{{(row >= 20 ? $"[20,{row + 10},\"a1\"],[{row + 10},60,\"b1\"]" : "[20,60,\"c1\"]")}}{{(row is >= -10 and < 10 ? $",{Island(row)},[-180,-160,\"b1\"]" : "")}}]}""");
        File.WriteAllText(file, HardWorld.Replace("STATIONS", string.Join(',', stations)).Replace("HOLDINGS", string.Join(',', holdings)));
        scene.LoadWorld(file);
        scene.GoToStart();
        await Use("world-open");
        await Compare("whole");
        foreach (var (latitude, longitude) in new[] { (0, 180), (20, 40), (-19, 40), (35, 40), (30, -178), (20, 1), (20, -1) })
        {
            Globe.GoTo(Globe.Chart.PlaceOf(latitude, longitude), 14);
            scene.Refresh();
            await Compare($"{latitude} {longitude}");
        }
        // The steps of a border, the corner of a land, and four lands that meet two by two, so near that a corner that is not cut would be seen.
        foreach (var (latitude, longitude) in new[] { (24, 34), (-9, 171), (-4, 175) })
        {
            Globe.GoTo(Globe.Chart.PlaceOf(latitude, longitude), 120);
            scene.Refresh();
            await Compare($"near {latitude} {longitude}");
        }
        await Press(Key.Escape);
        Directory.Delete(folder, recursive: true);

        static string Island(int row) => row switch { -5 => "[170,175,\"b1\"],[175,180,\"a1\"]", -4 => "[170,175,\"a1\"],[175,180,\"b1\"]", _ => "[170,180,\"b1\"]" };
    }

    /// <summary>Lines, marks and names lie over the colours, so a pixel is only wrong if it has the colour of something else.</summary>
    private async Task Compare(string view)
    {
        await Frames(2);
        await scene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var (chart, map, image) = (Globe.Chart, Convoy.Find<WorldMap>(scene, "world")!.GetGlobalRect(), scene.GetViewport().GetTexture().GetImage());
        var ratio = image.GetWidth() / scene.Size.X;
        var over = new[] { "world-info", "world-tools" }.Select(x => Convoy.Find<Control>(scene, x)!.GetGlobalRect()).ToList();
        Color[] lands = [WorldColours.Ground, .. Enumerable.Range(0, chart.Nations.Count).Select(WorldColours.OfLand)], seas = [Desktop.Look.Water, WorldColours.ShallowWater, .. Enumerable.Range(0, chart.Nations.Count).Select(WorldColours.OfHomeWaters)];
        var (right, all) = (0, 0);
        for (var y = 6f; y < map.Size.Y - 6; y += 7)
            for (var x = 6f; x < map.Size.X - 6; x += 7)
            {
                var at = new Vector2(x, y);
                // At a border a pixel can go either way, and a station's mark lies over it.
                if (over.Any(area => area.HasPoint(map.Position + at)) || Globe.At(at).Y < 0 || Globe.At(at).Y > chart.Height || Told(at) is not { } told || chart.StationNear(Globe.At(at), 12 / Globe.Scale) is not null
                    || new Vector2[] { new(-5, -5), new(5, -5), new(-5, 5), new(5, 5) }.Any(aside => Told(at + aside) is not { } beside || !Near(beside, told))) continue;
                var pixel = image.GetPixelv((Vector2I)((map.Position + at) * ratio));
                // The shallow band runs along every coast, and the scale of degrees below the upper edge.
                var isSea = !chart.IsLand(Globe.At(at));
                if (y < 12 || isSea && Near(pixel, WorldColours.ShallowWater)) continue;
                all++;
                if (Near(pixel, told)) right++;
                else Expect(!(isSea ? lands : [.. lands, .. seas]).Any(fill => Near(pixel, fill)), $"{view}: {Globe.At(at)} is {told} and not {pixel}");
            }
        Expect(all > 1000 && right > all * 0.9, $"{view}: {right} of {all} places have the colour of what a press says");

        Color? Told(Vector2 at)
        {
            var place = Globe.At(at);
            return chart.IsLand(place) ? chart.Holders.LandAt(place) is { } owner ? WorldColours.OfLand(owner.Nation) : WorldColours.Ground
                : Globe.Colours.WaterAt(place);
        }
    }
}
