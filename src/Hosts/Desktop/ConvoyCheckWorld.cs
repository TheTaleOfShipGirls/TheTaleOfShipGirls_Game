using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>Looks around the sample world with real keys, clicks, drags and the wheel, and follows the convoy on it.</summary>
internal sealed partial class ConvoyCheck
{
    private Globe Globe => scene.World!;
    private ChartStation StationOf(string id) => Globe.Chart.Stations.Single(x => x.Id == id);
    private Vector2 OnScreen(ChartPoint place) => Convoy.Find<WorldMap>(scene, "world")!.GetGlobalRect().Position + Globe.On(place);

    private async Task LookAround()
    {
        await Look("world-1-start");
        var starts = Convoy.All(scene).Select(Patch.KeyOf).Where(x => x is "world-open" or "calm" or "interrupted" or "resume").ToList();
        Expect(starts[0] == "world-open", "the map is the first thing to open");
        await Use("world-open");
        Expect(Has("world") && scene.FocusKey() == "world" && Globe.Station is null && Globe.Zone is null, "opens with nothing chosen");
        Expect(Math.Abs(Globe.Scale * 360 - Globe.Size.X) < 1, "shows the whole world at first");
        await Look("world-2-whole");
        var chart = Globe.Chart;
        Expect(Drawn.LandCorners == Globe.Colours.Land.GetFaces().Length && Drawn.LandCorners > 0 && Drawn.Zones.Count == chart.Zones.Count && Drawn.Routes.Count == chart.Routes.Count, "draws all land, zones and routes");
        ExpectColours();
        ExpectContrast();
        await ExpectPixels();
        Expect(Drawn.Stations.Count == chart.Stations.Count && chart.Stations.All(x => chart.Stations.All(y => x.Nation == y.Nation == (Drawn.Stations[x.Id] == Drawn.Stations[y.Id])) && Drawn.Stations[x.Id] == WorldColours.ColorOf(x.Nation)),
            "draws every station in the colour that the legend has for its holder, and no two holders alike");
        Expect(Drawn.Names.Count(x => chart.Stations.Any(y => y.Name == x)) >= 5 && Drawn.Names.Any(x => chart.Zones.Any(y => y.Name == x)), "draws names of stations and zones");
        Expect(Drawn is { ChosenZones: 0, ChosenStation: null, Convoy: null, Ways: 0 }, "draws nothing as chosen, and no convoy");
        var size = Globe.Size;
        Globe.Fit(size / 2);
        Expect(Math.Abs(Globe.Scale * 360 - Globe.Size.X) < 1, "a smaller window still shows the whole world");
        Globe.Fit(size);
        await Choosing();
        await Moving();
        await Press(Key.Escape);
        Expect(Has("calm") && scene.FocusKey() == "title", "Esc returns to the start");
        foreach (var keyboard in new[] { false, true })
        {
            byKeyboard = keyboard;
            await FollowConvoy("calm");
            await FollowConvoy("interrupted");
        }
        await EveryPixel();
        await OwnPorts();
        await ManyPorts();
        await OwnScenario();
        await Refusals();
    }

    /// <summary>The picture of the holders agrees with the file, and no two nations have the same colour.</summary>
    private void ExpectColours()
    {
        var chart = Globe.Chart;
        foreach (var station in chart.Stations.Where(x => chart.Holders.LandAt(x.Point) is not null))
            Expect(Near(Globe.Colours.CellAt(station.Point), WorldColours.OfLand(chart.Holders.CellAt(station.Point)!.Nation)), $"the land at {station.Name} has the colour of its holder");
        var nations = Enumerable.Range(0, chart.Nations.Count).ToList();
        Expect(nations.Select(WorldColours.OfLand).Distinct().Count() == nations.Count && nations.Select(WorldColours.OfHomeWaters).Distinct().Count() == nations.Count, "each nation has colours of its own");
        Expect(chart.Zones.Count(x => !Near(Globe.Colours.WaterAt(x.Anchor), Desktop.Look.Water)) == 3 && chart.Nations.All(Drawn.Names.Contains), "three seas are home waters, and each nation's name is drawn");
    }

    /// <summary>Names need 4.5 to 1, large ones 3 to 1, and signs 3 to 1, on every land and sea that this game can show.</summary>
    private void ExpectContrast()
    {
        const int Many = 60;
        Color[] lands = [WorldColours.Ground, .. Enumerable.Range(0, Many).Select(WorldColours.OfLand)];
        Color[] all = [.. lands, .. Enumerable.Range(0, Many).Select(WorldColours.OfHomeWaters), Desktop.Look.Water, WorldColours.ShallowWater];
        foreach (var ink in new[] { Desktop.Look.Ink, Desktop.Look.Faded, Desktop.Look.Mine }) Expect(Desktop.Look.Ratio(ink, Desktop.Look.Halo) >= 4.5, $"{ink} can be read within its pale edge");
        foreach (var under in all) foreach (var sign in new[] { Desktop.Look.Mine, Desktop.Look.Coast })
            Expect(Desktop.Look.Ratio(sign, under) >= 3, $"a sign in {sign} stands out from {under}");
        foreach (var land in lands) foreach (var (size, least) in new[] { (11, 4.5), (26, 3.0) })
            Expect(Desktop.Look.Ratio(land.Lerp(Desktop.Look.Ink, Sea.Faint(size)), land) >= least, $"a nation's name can be read on {land}");
    }

    /// <summary>What is seen: the land of three stations, home waters, the open sea and an inland one. Without a window nothing is drawn.</summary>
    private async Task ExpectPixels()
    {
        if (DisplayServer.GetName() == "headless") return;
        var water = Desktop.Look.Water;
        await Seen(
            (45.5, 60.5, WorldColours.OfLand(0), "the west of the large land"), (52.5, 100.5, WorldColours.OfLand(1), "its east"), (40.0, -90.0, WorldColours.Ground, "land of nobody"),
            (-20.0, -93.0, water, "a sea with one station"), (45.5, 82.5, water, "the inland sea"), (12.0, -40.0, Globe.Colours.WaterAt(Globe.Chart.PlaceOf(12, -40)), "home waters"), (-12.0, -50.0, Globe.Colours.WaterAt(Globe.Chart.PlaceOf(-12, -50)), "home waters of another"));
        Globe.GoTo(Globe.Chart.PlaceOf(-22.5, 180));
        scene.Refresh();
        await Seen((-22.5, 178.5, WorldColours.OfLand(1), "land before the date line"), (-22.5, 183.5, WorldColours.OfLand(1), "land beyond it"));
        Globe.ShowAll();
        scene.Refresh();
        await Frames(2);

        async Task Seen(params (double Latitude, double Longitude, Color Color, string What)[] places)
        {
            await Frames(2);
            await scene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            var image = scene.GetViewport().GetTexture().GetImage();
            foreach (var (latitude, longitude, color, what) in places)
            {
                var pixel = image.GetPixelv((Vector2I)(OnScreen(Globe.Chart.PlaceOf(latitude, longitude)) * image.GetWidth() / scene.Size.X));
                Expect(Near(pixel, color), $"{what} is drawn in {color}, not {pixel}");
            }
        }
    }

    private static bool Near(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B) < 0.03f;

    private async Task Choosing()
    {
        foreach (var station in Globe.Chart.Stations)
        {
            Globe.GoTo(station.Point);
            var at = OnScreen(station.Point);
            // Near the lower edge a far station can lie under what is over the map. There it cannot be pressed.
            Mouse(at, true);
            Mouse(at, false);
            await Frames(2);
            Expect(Drawn.ChosenStation == station.Id && Drawn.Names.Contains(station.Name), $"{station.Name} is drawn as chosen, with its name");
            Expect(Globe.Station == station && Says(station.Name) && Says(Globe.Chart.Nations[station.Nation]) && Says(station.Zone), $"a press on {station.Name} shows its name, holder and waters");
        }
        await Look("world-3-station");
        Globe.GoTo(StationOf("st-a1").Point);
        await Tap(OnScreen(Between("st-a1", "st-a2")));
        Expect(Globe.Station is null && Globe.Zone?.Name == "Amber Sound" && Says("Amber Sound") && Says("Home waters of Amber League. No other nation has stations here."), "a press on the sea shows its zone");
        Expect(Drawn.ChosenZones > 0 && Drawn.ChosenStation is null, "the zone is drawn as chosen");
        await Look("world-4-zone");
        var land = Globe.Chart.Land[0].Outline;
        await Tap(OnScreen(new(land.Average(x => x.X), land.Average(x => x.Y))));
        Expect(Globe.Station is null && Globe.Zone is null && Says("Land of Amber League") && Says("It goes with Amber Quay."), "a press on land shows whose it is");
        await Look("world-4-land");
        Globe.GoTo(Globe.Chart.PlaceOf(40, -90));
        await Tap(OnScreen(Globe.Chart.PlaceOf(40, -90)));
        Expect(Globe.Station is null && Globe.Zone is null && Says("Land of nobody"), "a press on land that no station has says so");
        for (var index = 0; index <= Globe.Chart.Stations.Count; index++)
        {
            await Use("world-next");
            var next = Globe.Chart.Stations[index % Globe.Chart.Stations.Count];
            Expect(Globe.Station == next && new Rect2(Vector2.Zero, Globe.Size).HasPoint(Globe.On(next.Point)), $"the next station is {next.Name}, in sight");
        }
    }

    private async Task Moving()
    {
        await Use("world-all");
        Expect(Math.Abs(Globe.Scale * 360 - Globe.Size.X) < 1, "shows the whole world again");
        var map = Convoy.Find<WorldMap>(scene, "world")!;
        var corner = map.GetGlobalRect().Position;
        var pointer = new Vector2(500, 200);
        // While the world is lower than the map, it stays in the middle.
        foreach (var _ in new[] { 1, 2 }) await Use("world-in");
        var held = Globe.At(pointer);
        for (var i = 0; i < 10; i++)
        {
            foreach (var pressed in new[] { true, false })
                Push(new InputEventMouseButton { Position = corner + pointer, ButtonIndex = MouseButton.WheelUp, Pressed = pressed, Factor = 1 });
            await Frames(1);
        }
        Expect(Globe.Scale > 16 * Globe.Size.X / 360 && WorldChart.Distance(held, Globe.At(pointer)) < 0.1, "the wheel comes nearer to what is under the pointer");
        // A drag takes the sea with it and chooses nothing.
        held = Globe.At(pointer);
        Mouse(corner + pointer, true);
        for (var step = 1; step <= 10; step++)
        {
            Push(new InputEventMouseMotion { Position = corner + pointer + new Vector2(12, 7) * step, Relative = new(12, 7), ButtonMask = MouseButtonMask.Left });
            await Frames(1);
        }
        Push(new InputEventMouseButton { Position = corner + pointer + new Vector2(120, 70), ButtonIndex = MouseButton.Left });
        Expect(WorldChart.Distance(held, Globe.At(pointer + new Vector2(120, 70))) < 0.1, "a drag takes the map with it");
        Expect(Globe.Zone is null && Globe.Station == Globe.Chart.Stations[0], "a drag chooses nothing");
        map.GrabFocus();
        foreach (var (key, x, y) in new[] { (Key.Right, 1, 0), (Key.Down, 0, 1), (Key.Left, -1, 0), (Key.Up, 0, -1) })
        {
            var (before, number) = (Globe.Center, Drawn.Number);
            await Press(key);
            await Frames(2);
            Expect(Drawn.Number > number, $"{key} draws the map again");
            Expect(Math.Sign(Math.Round(Globe.Center.X - before.X, 6)) == x && Math.Sign(Math.Round(Globe.Center.Y - before.Y, 6)) == y && map.HasFocus(), $"{key} moves the map and nothing else");
        }
        var scale = Globe.Scale;
        Push(new InputEventKey { Keycode = Key.Minus, Unicode = '-', Pressed = true });
        Expect(Globe.Scale < scale, "- goes farther away");
        Push(new InputEventKey { Keycode = Key.Plus, Unicode = '+', Pressed = true });
        Expect(Math.Abs(Globe.Scale - scale) < 0.001, "+ comes nearer");
        await Use("world-in");
        Expect(Globe.Scale > scale, "the button comes nearer too");
        await Use("world-out");
        // All the way round, and against the upper edge.
        for (var i = 0; i < 400; i++) Globe.Pan(new(-200, 200));
        Expect(Globe.Center.X is >= 0 and < 360 && Globe.At(Vector2.Zero).Y >= -0.001, "the world goes round and ends at its upper edge");
        await Look("world-5-edge");
        for (var i = 0; i < 60; i++) Globe.Zoom(0.5f, pointer);
        Expect(Math.Abs(Globe.Scale * 360 - Globe.Size.X) < 1, "goes no farther than the whole world");
    }

    private async Task FollowConvoy(string kind)
    {
        await Use(kind);
        await Press(Key.M);
        Expect(Has("world") && Shift() == 0, "the convoy waits at its station");
        await Look($"world-6-{kind}-port");
        await Press(Key.M);
        Expect(!Has("world") && Has("station-st-a1"), "M returns to the sample's map");
        await Press(Key.M);
        await Press(Key.Escape);
        Expect(!Has("world") && Has("station-st-a1"), "Esc does too");
        await Use(Next);
        await Use("pick-convoy-0");
        await Use("confirm");
        await Use("world-button");
        await To(14700);
        var early = Shift();
        await To(14999);
        var late = Shift();
        Expect(early > 0.2 && late > early + 0.2, $"the convoy moves with the clock, from {early:F2} to {late:F2}");
        await Frames(2);
        Expect(Drawn.Convoy is { } mark && mark.DistanceTo(Globe.On(PinOf())) < 0.5f && Drawn.Ways > 0, "the convoy is drawn where it is now, with its way");
        await To(15300);
        Expect(kind == "calm" ? Shift() > late + 0.2 : Shift() < late + 0.01, $"{kind}: a reported delay stops it, and nothing else does");
        await Look($"world-7-{kind}-sea");
        var pin = OnScreen(PinOf());
        Mouse(pin, true);
        Mouse(pin, false);
        await Frames(2);
        Expect(Has("panel") && Says("Convoy CV-1"), "a press on the convoy opens its panel");
        await Look($"world-8-{kind}-panel");
        await CloseTop();
        Expect(!Has("panel") && Has("world"), "closing the panel leaves the map");
        await Press(Key.I);
        await Look($"world-9-{kind}-inbox");
        await CloseTop();
        await To(17000);
        Expect(Math.Abs(Shift() - 1) < 0.001, "the convoy has arrived");
        await Press(Key.Key3);
        var time = Desk.Now.Minutes;
        await Until(() => Desk.Now.Minutes > time + 30);
        await Tap(OnScreen(StationOf("st-a2").Point) + new Vector2(0, -12));
        Expect(Globe.Station?.Id == "st-a2", "a press works while the clock runs");
        await Press(Key.P);
        await Leave();
    }

    /// <summary>A run on a world of the player's: the ports lie where that world has them, and one that it does not name is said to be missing.</summary>
    private async Task OwnPorts()
    {
        const string first = """{"id":"st-a1","name":"One","position":[20,170],"zone":"z","nation":"n"},{"id":"st-a2","name":"Two","position":[-10,-170],"zone":"z","nation":"n"}""",
            near = """,{"id":"st-b1","name":"Three","position":[-10.1,-170],"zone":"z","nation":"n"},{"id":"st-b2","name":"Four","position":[25,-150],"zone":"z","nation":"n"},{"id":"st-c1","name":"Five","position":[-25,150],"zone":"z","nation":"n"}""";
        var folder = Directory.CreateTempSubdirectory("world-check-").FullName;
        var file = Path.Combine(folder, "world.json");
        void Load(string stations)
        {
            File.WriteAllText(file, """{"schemaVersion":1,"view":{"north":60,"south":-60,"west":0},"land":[],"zones":[{"id":"z","name":"Sea","anchor":[0,170],"outline":[[50,140],[50,220],[-50,220],[-50,140]]}],"nations":[{"id":"n","name":"Nation"}],"stations":[STATIONS],"routes":[ROUTES]}"""
                .Replace("STATIONS", stations).Replace("ROUTES", stations.Contains("st-a2") ? """{"from":"st-a1","to":"st-a2","waypoints":[[0,175]]}""" : ""));
            scene.LoadWorld(file);
            scene.GoToStart();
            Expect(scene.World is not null, "the world of the check can be used");
        }
        Sea Drawing() => All().OfType<Sea>().Single();
        Vector2 Sign(string id) => On(Drawing(), Drawing().Ports.Ports[id]);

        byKeyboard = false;
        await Use("calm");
        Expect(!Drawing().Ports.IsOnWorld && Drawing().Ports.Missing.Count == 0 && !Has("map-note") && Drawing().Ports.Ports["st-a1"] == new Maritime.Desk.ChartPoint(0.27f, 0.22f), "the program's own world leaves the drawing of the sample as it is");
        await Leave();
        Load(first + near);
        foreach (var keyboard in new[] { false, true })
        {
            byKeyboard = keyboard;
            await Use("calm");
            await Look("ports-1-start");
            Expect(Drawing().Ports.IsOnWorld && Sign("st-a1").X < Sign("st-a2").X && Sign("st-a2").X < Sign("st-b2").X && Sign("st-c1").X < Sign("st-a1").X, "ports on both sides of the date line lie side by side");
            Expect(Sign("st-b2").Y < Sign("st-a1").Y && Sign("st-a1").Y < Sign("st-a2").Y && Sign("st-a2").Y < Sign("st-c1").Y, "north is up");
            Expect(Has("map-note") && Says("no loaded world names it: Ashmouth") && !Has("station-st-c2"), "a port that the world does not name is said to be missing");
            foreach (var id in new[] { "st-a1", "st-a2", "st-b1", "st-b2", "st-c1" })
            {
                // What was opened before may have turned the world.
                if (!Has($"station-{id}")) Drawing().View.Turn!(Drawing().Ports.To(Drawing().Ports.Ports[id], Drawing().View.Free.Position.X, Drawing().View.Free.End.X));
                await Frames(1);
                await Use($"station-{id}");
                Expect(Has("panel") && scene.FocusKey() is not null, $"{id} can be opened on the map");
                if (id == "st-a1") await Look("ports-2-panel");
                await CloseTop();
            }
            await Press(Key.N);
            Expect(All().OfType<Label>().Any(x => x.Text.Contains("Ashmouth", StringComparison.Ordinal)), "the missing port is in the list");
            await CloseTop();
            await Use(Next);
            await Use("pick-convoy-0");
            await Use("confirm");
            await To(14999);
            var early = Drawing().Ports.Convoy!.Value;
            await To(15300);
            var late = Drawing().Ports.Convoy!.Value;
            await Look("ports-3-sea");
            Expect(late.Y > early.Y && late != early && Drawing().Drawn.Marked.Count == 1, "the convoy goes along its route by the plan");
            await To(17000);
            Expect(Drawing().Ports.Convoy == Drawing().Ports.Ports["st-a2"], "it lies at the port when its arrival was told");
            await Look("ports-4-arrived");
            await Leave();
        }
        byKeyboard = false;
        Load(first[..first.IndexOf(",{", StringComparison.Ordinal)]);
        await Use("calm");
        Expect(Drawing().Ports.Ports.Count == 1 && Says("Saltmere") && Says("and 2 more"), "one port alone has a place, and the others are named");
        await Use(Next);
        await Use("pick-convoy-0");
        await Use("confirm");
        await To(15000);
        Expect(Drawing().Ports.Convoy is null && Has("convoy"), "a convoy to a port without a place can still be opened");
        await Look("ports-5-one");
        await Use("convoy");
        Expect(Says("Convoy CV-1"), "and tells where it goes");
        await CloseTop();
        await Leave();
        Directory.Delete(folder, recursive: true);
        scene.LoadWorld(null);
        scene.GoToStart();
    }

    /// <summary>A run with 100 ports: the player comes nearer until she can read them, by mouse and by keys.</summary>
    private async Task ManyPorts()
    {
        var random = new Random(7);
        // The convoy's two ports first, then two others of the sample and 96 more. The file does not name six ports of the run.
        string[] ids = [.. new[] { "st-a1", "st-a2", "st-b1", "st-c1" }, .. Enumerable.Range(5, 96).Select(x => $"many-{x}")];
        var stations = ids.Select((id, index) =>
        {
            var (latitude, longitude) = index < 2 ? (10 + 5 * index, -170 + 25 * index) : (random.Next(-50, 60), random.Next(-175, 175));
            return FormattableString.Invariant($$"""{"id":"{{id}}","name":"Port {{index}}","position":[{{latitude}},{{longitude}}],"zone":"z","nation":"n"}""");
        });
        var folder = Directory.CreateTempSubdirectory("world-check-").FullName;
        var file = Path.Combine(folder, "world.json");
        File.WriteAllText(file, $$"""{"schemaVersion":1,"view":{"north":70,"south":-60,"west":0},"land":[],"zones":[{"id":"z","name":"Sea","anchor":[0,170],"outline":[[50,140],[50,220],[-50,220],[-50,140]]}],"nations":[{"id":"n","name":"Nation"}],"stations":[{{string.Join(',', stations)}}],"routes":[]}""");
        scene.LoadWorld(file);
        scene.GoToStart();
        scene.MoreOnMap = map => map with { Stations = [.. map.Stations, .. ids.Skip(4).Concat(["lost-1", "lost-2", "lost-3", "lost-4"]).Select((id, index) => new StationMark(id, id.StartsWith("lost", StringComparison.Ordinal) ? $"Forgotten Harbour {index}" : $"Invented {index}", "Many", 'D', false, null, null, null))] };
        Sea Drawing() => All().OfType<Sea>().Single();
        int Named() => Drawing().Names!.Ports.Count(x => x.Text != "");
        bool Shows(string id) => Drawing().Names!.Ports.Any(x => x.Station.Id == id);
        async Task Wheel(MouseButton way, Vector2 at)
        {
            foreach (var pressed in new[] { true, false }) Push(new InputEventMouseButton { Position = at, ButtonIndex = way, Pressed = pressed, Factor = 1 });
            await Frames(1);
        }

        foreach (var keyboard in new[] { false, true })
        {
            byKeyboard = keyboard;
            await Use("calm");
            await Look("many-1-whole");
            var (whole, corner) = (Drawing().Names!, Drawing().GetGlobalRect().Position);
            Expect(whole.Signs.Count is > 50 and <= 100 && Named() < whole.Signs.Count && Drawing().Ports.IsWhole, $"the whole world has {whole.Signs.Count} signs in this window and too little room, {Named()} names");
            Expect(Drawing().GetChildren().OfType<Act>().Count(x => Patch.KeyOf(x)!.StartsWith("station-", StringComparison.Ordinal)) == whole.Ports.Count, "each sign that nothing covers has a button");
            if (!keyboard)
            {
                Expect(whole.Ports.Any(x => x.Station.Id != "st-a1" && On(Drawing(), Drawing().Ports.Ports[x.Station.Id]).DistanceTo(On(Drawing(), Drawing().Ports.Ports["st-a1"])) < MapNames.Reach), "another sign lies under her own");
                await Tap(corner + On(Drawing(), Drawing().Ports.Ports["st-a1"]));
                Expect(Has("panel") && Says("Amber Quay"), "a press opens the port whose sign is on top");
                await Look("many-2-crowded");
                await CloseTop();
            }
            // Nearer around a port in the middle of the map.
            var chosen = whole.Ports.MinBy(x => On(Drawing(), Drawing().Ports.Ports[x.Station.Id]).DistanceTo(Drawing().View.Free.GetCenter()))!.Station.Id;
            var at = On(Drawing(), Drawing().Ports.Ports[chosen]);
            if (keyboard)
            {
                for (var i = 0; scene.FocusKey() != "sea"; i++)
                {
                    Expect(i < 80, "Tab reaches the map");
                    await Press(Key.Tab);
                }
                for (var i = 0; i < 20 && (i < 6 || Named() < Drawing().Names!.Ports.Count); i++)
                {
                    Push(new InputEventKey { Keycode = Key.Plus, Unicode = '+', Pressed = true });
                    await Frames(1);
                }
                Expect(scene.FocusKey() == "sea", "the focus stays on the map");
            }
            else
            {
                // Over a sign, where a button lies.
                for (var i = 0; i < 20 && (i < 6 || Named() < Drawing().Names!.Ports.Count); i++) await Wheel(MouseButton.WheelUp, corner + at);
                Expect(On(Drawing(), Drawing().Ports.Ports[chosen]).DistanceTo(at) < 1, "the port under the pointer stays there");
            }
            Expect(!Drawing().Ports.IsWhole && Drawing().Names!.Outside > 0, "comes nearer");
            Expect(Named() == Drawing().Names!.Ports.Count, $"every port in sight has its name, {Named()} of {Drawing().Names!.Ports.Count}");
            await Look("many-3-near");
            var look = scene.MapLook!;
            if (keyboard)
            {
                foreach (var (key, x, y) in new[] { (Key.Right, 1, 0), (Key.Down, 0, 1), (Key.Left, -1, 0), (Key.Up, 0, -1) })
                {
                    var before = scene.MapLook!.Middle;
                    await Press(key);
                    Expect(Math.Sign(Math.Round(scene.MapLook!.Middle.X - before.X, 6)) == x && Math.Sign(Math.Round(scene.MapLook.Middle.Y - before.Y, 6)) == y && scene.FocusKey() == "sea", $"{key} moves the map and nothing else");
                }
                Push(new InputEventKey { Keycode = Key.Minus, Unicode = '-', Pressed = true });
                await Frames(1);
                Expect(scene.MapLook!.Scale < look.Scale, "- goes farther away");
            }
            else
            {
                // Where no button lies.
                var free = Enumerable.Range(0, 40).SelectMany(x => Enumerable.Range(4, 12).Select(y => new Vector2(330 + x * 20, y * 30))).First(x => !Drawing().GetChildren().OfType<Act>().Any(y => new Rect2(y.Position, y.Size).HasPoint(x)));
                Mouse(corner + free, true);
                var clock = System.Diagnostics.Stopwatch.StartNew();
                for (var step = 1; step <= 10; step++) Push(new InputEventMouseMotion { Position = corner + free + new Vector2(12, 7) * step, Relative = new(12, 7), ButtonMask = MouseButtonMask.Left });
                GD.Print($"A step of a drag with 100 ports took {clock.Elapsed.TotalMilliseconds / 10:F1} ms.");
                Push(new InputEventMouseButton { Position = corner + free + new Vector2(120, 70), ButtonIndex = MouseButton.Left });
                await Frames(2);
                Expect(!Has("panel") && Math.Abs((look.Middle.X - scene.MapLook!.Middle.X) * look.Scale - 120) < 0.1 && Math.Abs((look.Middle.Y - scene.MapLook.Middle.Y) * look.Scale - 70) < 0.1, "a drag takes the map with it and opens nothing");
            }
            await Use("map-out");
            await Use("map-in");
            await Use("map-convoy");
            Expect(Has("convoy") && Shows("st-a1"), "the convoy is brought into sight");
            await Look("many-4-convoy");
            // A port at the other end, from the list.
            var far = new[] { "st-b1", "st-c1" }.First(x => !Shows(x));
            var nation = Desk.List(ListKind.Nation).Single(x => x.Actions.Any(y => y.Link?.Id == far));
            var open = $"act-{nation.Id}-{nation.Actions.ToList().FindIndex(x => x.Link?.Id == far)}";
            await Press(Key.N);
            if (!Has(open)) await Use($"row-{nation.Id}");
            await Use(open);
            Expect(Has("panel") && Shows(far) && Drawing().View.Free.HasPoint(On(Drawing(), Drawing().Ports.Ports[far])), $"{far} comes into sight beside the list when it is opened from there");
            await Look("many-5-opened");
            await CloseTop();
            if (Has("list")) await CloseTop();
            // Its panel is open already, and the map is elsewhere.
            await Use($"station-{far}");
            await Use("map-convoy");
            Expect(Has("panel") && !Shows(far), "the map can leave what is open");
            await Look("many-6-left");
            await Press(Key.N);
            if (!Has(open)) await Use($"row-{nation.Id}");
            await Use(open);
            Expect(Shows(far), $"{far} comes back into sight");
            await CloseTop();
            if (Has("list")) await CloseTop();
            if (Has("panel")) await CloseTop();
            // Closed again at once, it does not move the map.
            await Use("map-convoy");
            var kept = scene.MapLook;
            await Press(Key.V);
            Expect(Has("world-info") && !Has("world"), "V opens the colours on the same map");
            await Look("many-6-colours");
            await Press(Key.V);
            Expect(!Has("world-info") && scene.MapLook == kept && !Has("panel"), "and closes them, and the map stays where it is");
            // The focus stays on the map when what had it is out of sight.
            Convoy.Find<Act>(scene, "convoy")!.GrabFocus();
            for (var i = 0; i < 40 && Has("convoy"); i++)
            {
                await Wheel(MouseButton.WheelUp, corner + Drawing().Size / 2 + new Vector2(200, 0));
                Drawing().View.Turn!(Drawing().Ports.Moved(-100, 0));
                await Frames(1);
            }
            Expect(!Has("convoy") && scene.FocusKey() == "sea", $"the focus stays on the map, not on {scene.FocusKey()}");
            // At sea, seen from near.
            await Use(Next);
            await Use("pick-convoy-0");
            await Use("confirm");
            await To(14999);
            await Use("map-convoy");
            Expect(Has("convoy") && Desk.Map.Convoy!.IsAtSea, "the convoy is found at sea");
            await Look("many-7-sea");
            await Use("map-all");
            Expect(Drawing().Ports.IsWhole, "shows the whole world again");
            await Use("map-in");
            await Press(Key.M);
            Expect(Drawing().Ports.IsWhole, "and so does M");
            await Use("map-in");
            await Leave();
            Expect(scene.MapLook is null, "the next run starts with the whole world");
        }
        scene.MoreOnMap = null;
        Directory.Delete(folder, recursive: true);
        scene.LoadWorld(null);
        scene.GoToStart();
    }

    private async Task Refusals()
    {
        byKeyboard = false;
        var folder = Directory.CreateTempSubdirectory("world-check-").FullName;
        var file = Path.Combine(folder, "world.json");
        foreach (var (path, text) in new[] { (file, "WORLD_MISSING The file could not be read."), ("world.json", "WORLD_PATH The path must be a full one.") })
        {
            scene.LoadWorld(path);
            scene.GoToStart();
            Expect(IsOff("world-open") && Says(text), $"says {text}");
        }
        File.WriteAllText(file, "{");
        scene.LoadWorld(file);
        scene.GoToStart();
        await Look("world-10-refused");
        Expect(IsOff("world-open") && Says("WORLD_JSON"), "says that the file is damaged");
        await Use("calm");
        await Press(Key.M);
        Expect(IsOff("world-button") && !Has("world") && Has("station-st-a1"), "a run goes on without a world");
        await Leave();
        // An outline without any area, then one like a figure of eight in a world without the convoy's stations.
        const string bare = """{"schemaVersion":1,"view":{"north":60,"south":-60,"west":0},"land":[LAND],"zones":[{"id":"z","name":"Sea","anchor":[0,0],"outline":[[50,0],[50,90],[-50,90]]}],"nations":[{"id":"n","name":"Nation"}],"stations":[{"id":"s","name":"Port","position":[0,50],"zone":"z","nation":"n"}],"routes":[]}""";
        File.WriteAllText(file, bare.Replace("LAND", """{"kind":"land","outline":[[0,0],[0,10],[0,20],[0,10]]}"""));
        scene.LoadWorld(file);
        scene.GoToStart();
        Expect(IsOff("world-open") && Says("WORLD_LAND"), "says that an outline cannot be drawn");
        File.WriteAllText(file, bare.Replace("LAND", """{"kind":"land","outline":[[0,0],[10,10],[10,0],[0,10]]}"""));
        scene.LoadWorld(file);
        scene.GoToStart();
        Expect(Globe.Colours.Land.GetFaces().Length == 12, "both halves of a coast that crosses itself are drawn, at both turns that can be seen");
        await Use("calm");
        await Press(Key.M);
        Expect(Has("world") && !Has("world-convoy") && Says("does not have the convoy's stations"), "says why there is no convoy");
        await Look("world-11-elsewhere");
        await Leave();
        // The player's own world: a good one, a damaged one, a folder of that name, and none.
        void Own(string says, int stations)
        {
            scene.LoadWorld(null, file);
            scene.GoToStart();
            Expect(!IsOff("world-open") && Says(says) && Says(file) && Globe.Chart.Stations.Count == stations, $"says {says}");
        }
        Own("This is your own world", 1);
        // A world that was named is never replaced, neither by the player's own nor by the sample.
        scene.LoadWorld(Path.Combine(folder, "missing.json"), file);
        scene.GoToStart();
        Expect(IsOff("world-open") && Says("WORLD_MISSING"), "a named world that is missing is not replaced");
        scene.LoadWorld(file, Path.Combine(folder, "missing.json"));
        scene.GoToStart();
        Expect(!IsOff("world-open") && Says($"This is the world that was named at the start, {file}."), "says which world was named");
        File.WriteAllText(file, "{");
        Own("This is the invented sample, because your own world cannot be used", 9);
        Expect(Says("WORLD_JSON"), "says what is wrong with it");
        await Look("world-12-own-refused");
        File.Delete(file);
        Directory.CreateDirectory(file);
        Own("This is the invented sample, because your own world cannot be used", 9);
        Directory.Delete(file);
        Own("and there is none", 9);
        await Look("world-13-own-missing");
        Directory.Delete(folder, recursive: true);
    }

    private async Task Tap(Vector2 at)
    {
        Mouse(at, true);
        Mouse(at, false);
        await Frames(2);
    }

    private ChartPoint Between(string one, string other)
    {
        var (a, b) = (StationOf(one).Point, StationOf(other).Point);
        return new((a.X + b.X) / 2, (a.Y + b.Y) / 2);
    }

    private Drawing Drawn => Convoy.Find<WorldMap>(scene, "world")!.Drawn;

    private ChartPoint PinOf() => Convoy.Find<WorldMap>(scene, "world")!.Convoy!.At;

    /// <summary>How far east the convoy is drawn between its two stations, from 0 to 1.</summary>
    private double Shift()
    {
        var (from, to) = (StationOf("st-a1").Point.X, StationOf("st-a2").Point.X);
        return (PinOf().X - from) / (to - from);
    }
}
