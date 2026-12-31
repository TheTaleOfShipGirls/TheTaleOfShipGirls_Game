using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>Opens an invented scenario of 100 ports, lets days pass and reads its pages, with the mouse and with keys alone.</summary>
internal sealed partial class ConvoyCheck
{
    /// <summary>Of a port whose name tells more than one thing.</summary>
    private const string LongName = "Northern lighthouse yard (Harbour of the Three)";

    /// <summary>Goods that only lie there. They make a page longer than the window.</summary>
    private static readonly string[] More = [.. Enumerable.Range(1, 9).Select(x => $"spare-{x}")];

    private async Task OwnScenario()
    {
        var files = Directory.CreateTempSubdirectory("scenario-check-").FullName;
        string Write(string name, string text)
        {
            var path = Path.Combine(files, name);
            File.WriteAllText(path, text);
            return path;
        }

        var (scenario, world) = (Write("scenario.json", TenNations(0)), Write("world.json", WorldOfPorts()));
        byKeyboard = false;
        foreach (var (path, government, says) in new[]
            {
                (Write("late.json", TenNations(60)), null, "News take time in this scenario"), (Path.Combine(files, "none.json"), null, "The file could not be read."),
                ("scenario.json", null, "The path must be a full one."), (scenario, "gov-z", "no government with the identifier"), (null, "gov-0", "but no scenario")
            })
        {
            scene.LoadScenario(path, government);
            scene.GoToStart();
            Expect(IsOff("scenario-open") && Says(says), $"says {says}");
            await Look("scenario-refused");
        }
        scene.LoadWorld(world);
        scene.LoadScenario(scenario, "gov-3");
        foreach (var keyboard in new[] { false, true })
        {
            byKeyboard = keyboard;
            scene.GoToStart();
            await Look("scenario-1-start");
            await Use("scenario-open");
            Expect(scene is { Desk: null, Watch: not null } && scene.Pacer.Rate == 0 && scene.FocusKey() == "speed-0", "opens the scenario, paused");
            Expect(TextOf("you") == "Third Nation of the Long Coast" && TextOf("here") == $"At {LongName}", "the bar says who is led and where");
            Expect((TextOf("supplied"), TextOf("sailed"), TextOf("ships")) == ("Supplied 10 of 10", "No shipments due today", "Ships 11, 0 at sea"), $"and how she stands, not {TextOf("supplied")}, {TextOf("sailed")}, {TextOf("ships")}");
            Expect(!new[] { "inbox-button", "promises-button", "journal-button", "convoy", "map-convoy" }.Any(Has), "has nothing of the convoy sample");
            await Look("scenario-2-map");
            foreach (var key in new[] { Key.I, Key.R, Key.J, Key.B, Key.S }) await Press(key);
            Expect(!Has("inbox") && !Has("window") && !Has("news"), "keys of the convoy sample do nothing");
            foreach (var (key, name) in new[] { (Key.N, "nation"), (Key.F, "fleets"), (Key.H, "ships"), (Key.T, "stations") })
            {
                await Press(key);
                Expect(key == Key.N ? Has("list") && !Has("yours") : FocusIn("yours") && !Has("list"), $"{key} opens its list");
                await Look($"scenario-3-{name}");
            }
            var (size, whole) = (Map.Size, scene.MapLook);
            await Press(Key.Q);
            await Press(Key.N);
            await Press(Key.C);
            await Look("scenario-3-reports");
            await Press(Key.T);
            Expect(Map.Size == size && scene.MapLook == whole && FocusIn("yours"), "no list moves or resizes the map");
            await Use("row-st-3");
            await Use("act-st-3-0");
            Expect(Has("panel") && Says("80 t, 10 kept back. Uses 7 a day. Short on Day 12") && Says("Now, you are here"), "the page has the stocks of the first day");
            Expect(Convoy.Find<Scroll>(scene, "panel-scroll")!.ScrollVertical == 0, "and is read from its top");
            await Look("scenario-4-station");
            await Press(Key.T);
            // The clock runs, and the page goes with it.
            await Use("speed-3");
            var (frames, clock) = (0, System.Diagnostics.Stopwatch.StartNew());
            while (scene.Run!.Now.Minutes < SimTime.MinutesPerDay)
            {
                await Frames(1);
                frames++;
            }
            GD.Print($"A picture of 100 ports with the clock running took {clock.Elapsed.TotalMilliseconds / frames:F1} ms.");
            await Press(Key.P);
            Expect(scene.Pacer.Rate == 0 && Says("73 t, 10 kept back. Uses 7 a day. Short on Day 12"), "after a day 7 t less are there");
            Expect(Convoy.Find<Act>(scene, "station-st-3")!.AccessibilityName.Contains("117 t fuel", StringComparison.Ordinal), "so does the map");
            await CloseTop();
            await SailingCargo();
            // Its page took the place of the station's.
            scene.Follow(new(Place.Station, "st-3", ""));
            scene.Step(12 * SimTime.MinutesPerDay - scene.Run.Now.Minutes);
            await Frames(2);
            Expect(Has("news") && NewsText().Contains(" is short of Supplies since Day 12. 4 t were missing. And 9 more.", StringComparison.Ordinal), $"the news line tells of the shortages, not {NewsText()}");
            Expect(Says("! Short since Day 12. 0 t"), "so does the page");
            await Look("scenario-5-short");
            if (keyboard) await Press(Key.G);
            else await Use(NewsKey("open"));
            Expect(Has("panel") && Says("! Short since Day 12. 0 t"), "the line opens a station that is short");
            Expect(!Has("news"), "and goes away");
            // An officer, from the station's page, and a port of another nation.
            await Use(Convoy.All(Convoy.Find<Control>(scene, "panel")!).Select(Patch.KeyOf).First(x => x?.StartsWith("panel-link-Person-", StringComparison.Ordinal) == true)!);
            Expect(Has("officer") && Says("Of 20: tactics 5, logistics 6, administration 7"), "an officer has a page");
            await Look("scenario-6-officer");
            await Press(Key.N);
            await Use("row-gov-4");
            await Use("act-gov-4-0");
            Expect(Has("panel") && Says("Its commander, its stores and its ships"), "a port of another nation says what is not known");
            await Look("scenario-7-foreign");
            // With keys, Esc goes back through all that was open.
            for (var i = 0; Has("list") || Has("panel"); i++)
            {
                Expect(i < 8, "all sheets close");
                await CloseTop();
            }
            await Colours();
            // What merchant ships carried. Two ports abroad send something to two of hers.
            await (keyboard ? Press(Key.C) : Use("list-Cargo"));
            Expect(Has("list") && Has("row-cargo-2") && Says("2 cargoes sailed.") && Says("2 cargoes sailed, 2 landed."), "C lists the days with cargo");
            await Use("row-cargo-3");
            await Look("scenario-9-cargo");
            await Use("act-cargo-3-0");
            Expect(Has("panel") && Says($"Harbour 4 to {LongName}: {More[0]} 1 t. Due ") && Says($"{LongName}, from Harbour 4: {More[0]} 1 t"), "a day has a line for each route");
            await Look("scenario-9-day");
            // Days are kept for 30 days, and the page is still open when its day goes.
            scene.Step(40 * SimTime.MinutesPerDay);
            await Frames(2);
            Expect(Has("panel") && Says("Show older, under Reports, looks for the days before.") && Says("No cargo on the newest days."), "a page whose day is no longer kept says where it is");
            await Look("scenario-9-gone");
            await OlderDays();
            for (var i = 0; Has("list") || Has("panel"); i++)
            {
                Expect(i < 4, "all of them close");
                await CloseTop();
            }
            // Two days a second, and Pause holds on the minute at which it was pressed. This comes last, because a slow window passes any number of days meanwhile.
            await Press(Key.Key4);
            Expect(scene.Pacer.Rate == 2880 && ChosenSpeed() == "speed-4" && TextOf("speed-4") == "Fastest", "4 is the fastest speed");
            for (var day = scene.Run.Now.Minutes / SimTime.MinutesPerDay; scene.Run.Now.Minutes / SimTime.MinutesPerDay < day + 3;) await Frames(1);
            Push(new InputEventKey { Keycode = Key.P, PhysicalKeycode = Key.P, Pressed = true });
            var stopped = scene.Run.Now;
            await Frames(10);
            Expect(scene.Run.Now == stopped && TextOf("speed-0") == "Paused", "Pause takes effect at once");
            await Press(Key.P);
            Expect(scene.Pacer.Rate == 2880, "P goes on at the fastest speed");
            await Use("speed-0");
            await Use("menu");
            await Use("leave");
            Expect(Has("scenario-open") && scene.Run is null, "and the run can be left without saving");
            await Cargo();
        }
        await OwnFile(files);
        // The sample is as it was.
        await Use("calm");
        await Press(Key.Key4);
        Expect(scene.Pacer.Rate == 0 && !Has("speed-4"), "the sample has no fourth speed");
        // The run before went on at the fourth speed last.
        await Press(Key.P);
        Expect(Has("question"), "P asks in the sample, also after a run at the fastest speed");
        await Use("let-stand");
        Expect(scene.Pacer.Rate == 120, $"and goes on at the third speed, not {scene.Pacer.Rate}");
        await Use("speed-0");
        await Press(Key.C);
        Expect(!Has("list") && !Has("list-Cargo"), "the sample has no list of cargo");
        Expect(scene is { Desk: not null, Watch: null } && Has("save") && Has("inbox-button"), "the convoy sample opens beside it");
        await Leave();
        Directory.Delete(files, recursive: true);
        scene.LoadScenario(null, null);
        scene.LoadWorld(null);
        scene.GoToStart();
        Expect(!Has("scenario-open"), "without a scenario the first page says nothing of one");
    }

    /// <summary>The land lies under the ports, and M says on the same map whose it is.</summary>
    private async Task Colours()
    {
        var chart = scene.World!.Chart;
        // A port near the edge of the world can have brought the map nearer.
        await Press(Key.M);
        Expect(!Has("world-info") && Map.Drawn.LandCorners > 0 && Map.View.Colours == scene.World.Colours, "the land is drawn under the ports");
        Expect(Map.Names!.Nations.Any(x => x.Name.Text == "NATION"), "the land has the name of its nation");
        await (byKeyboard ? Press(Key.V) : Use("map-colours"));
        Expect(Has("world-info") && !Has("world") && Says("Station, land and home waters by holder") && Map.Names!.Signs.Any(x => x.Id == "st-3"), "V opens the colours on the same map");
        await Look("scenario-8-colours");
        if (!byKeyboard)
        {
            await Bring(Inland);
            await Tap(OnMap(chart.PlaceOf(Inland.Latitude, Inland.Longitude)));
            Expect(!Has("panel") && Says("Land of Nation") && Says("It goes with Harbour 0."), "a press on land says whose it is");
            await Bring(AtSea);
            await Tap(OnMap(chart.PlaceOf(AtSea.Latitude, AtSea.Longitude)));
            Expect(Says("Home waters of Nation"), "a press on the sea says whose waters it is");
            await Look("scenario-8-sea");
        }
        else
        {
            Map.GrabFocus();
            await Press(Key.Enter);
            var at = Map.View.Free.GetCenter();
            var middle = Map.Ports.At(at.X, at.Y);
            var there = chart.ZoneAt(middle)?.Name ?? (chart.Holders.LandAt(middle) is null ? chart.IsLand(middle) ? "Land of nobody" : "Press a station, land" : "Land of");
            Expect(!Has("panel") && Says(there), $"Enter says what lies in the middle of the free map: {there}");
        }
        await Bring(Inland);
        await SeenOnMap((Inland, WorldColours.OfLand(0), "land"));
        await Bring(AtSea);
        await SeenOnMap((AtSea, WorldColours.OfHomeWaters(0), "home waters"));
        await Press(Key.Escape);
        Expect(!Has("world-info") && Has("yours"), "Esc closes the colours alone");
        // A page and the colours take turns, so what is opened is never under them.
        await Press(Key.V);
        scene.Follow(new(Place.Station, "st-3", ""));
        await Frames(2);
        Expect(Has("panel") && !Has("world-info") && Has("station-st-3") && Map.View.Free.HasPoint(OnMap(chart.Stations.Single(x => x.Id == "st-3").Point)), "a page takes the place of the colours, with its port in sight");
        await Press(Key.V);
        Expect(!Has("panel") && Has("world-info"), "and the colours take that of the page");
        await Press(Key.V);
        // What T replaced does not come back.
        await Press(Key.N);
        await Press(Key.T);
        await Press(Key.Escape);
        Expect(Has("yours") && !Has("list"), "Esc brings back no list that T closed");
        // Nearer, the land goes with its ports.
        await Press(Key.M);
        var (far, own) = (Map.Ports.Step, Map.Map.Stations.First(x => x.IsYours));
        var small = Map.Ports.RadiusOf(own);
        for (var press = 0; press < 3; press++) await Use("map-in");
        Expect(!Map.Ports.IsWhole && Map.Ports.Step > far && Map.Ports.RadiusOf(own) > small, "signs grow as the map comes nearer");
        await Look("scenario-8-near");
        await Use("map-all");
        Expect(Map.Ports.Step == MapStep.World && Map.Ports.RadiusOf(own) == small && small < 5, "and are small on the whole world");
    }

    /// <summary>What is before the days that are kept comes from the archive, a week or more with each press.</summary>
    private async Task OlderDays()
    {
        string Title() => Convoy.Find<Label>(scene, "older-title")!.Text;
        Expect(Title() == $"Before Day {scene.Run!.Now.Minutes / SimTime.MinutesPerDay - 29}", $"the reports end with the first day that is kept, not {Title()}");
        var presses = 0;
        for (; !IsOff("older"); presses++)
        {
            Expect(presses < 6, "the first day is reached");
            var had = scene.Run.CountOf(ListKind.Cargo);
            await Use("older");
            Expect(scene.Run.List(ListKind.Cargo).Skip(had).FirstOrDefault() is not { } first || scene.FocusKey() == $"row-{first.Id}", $"reading goes on at the first new day, not at {scene.FocusKey()}");
        }
        GD.Print($"All older days took {presses} presses.");
        Expect(Has("row-cargo-2") && Says("2 cargoes sailed.") && Says("2 cargoes sailed, 2 landed.") && Title() == "The first day", "Show older brings the first days back");
        Expect(Says($"Harbour 4 to {LongName}: {More[0]} 1 t. Due "), "and the page that is open has its lines again");
        await Look("scenario-9-older");
        await Use("row-cargo-2");
        await Use("act-cargo-2-0");
        Expect(Says("Cargo of Day 2"), "an older day opens like any other");
        scene.Step(SimTime.MinutesPerDay);
        await Frames(2);
        Expect(!Has("row-cargo-2") && !IsOff("older") && Says("looks for the days before."), "after a midnight they are asked for anew");
    }

    /// <summary>What sailed moves on with the clock, and the newest day can be read without a list.</summary>
    private async Task SailingCargo()
    {
        var newest = scene.Run!.List(ListKind.Cargo)[0];
        Expect(TextOf("map-day") == $"{newest.Title}: {newest.Text} {scene.Run.Map.Cargo.Count} at sea.", $"the map says what happened on the newest day, not {TextOf("map-day")}");
        // By noon the cargoes of this day are on their way.
        scene.Step(SimTime.MinutesPerDay - scene.Run.Now.Minutes % SimTime.MinutesPerDay + SimTime.MinutesPerDay / 2);
        await Frames(2);
        var (number, before) = (Map.Drawn.Number, new Dictionary<string, Vector2>(Map.Drawn.Cargo));
        Expect(before.Count > 0 && before.Count == scene.Run.Map.Cargo.Count, $"every cargo at sea is on the map, {before.Count} of {scene.Run.Map.Cargo.Count}");
        await Look("scenario-8-cargo");
        scene.Step(120);
        await Frames(2);
        Expect(Map.Drawn.Number == number, "the clock does not draw the land again");
        Expect(before.All(x => Map.Drawn.Cargo[x.Key].DistanceTo(x.Value) is > 0.1f and < 40), "and every cargo moved on a little");
        if (byKeyboard) await Use("map-day");
        else await Tap(Map.GetGlobalRect().Position + Map.Drawn.Cargo.Values.First());
        Expect(Has("panel") && Says("Cargo of Day"), $"{(byKeyboard ? "the line opens its day" : "a press on a cargo opens the day it sailed")}");
        await CloseTop();
    }

    private Sea Map => All().OfType<Sea>().Single();
    /// <summary>Where the invented world has land and water without a port near them.</summary>
    private static readonly (double Latitude, double Longitude) Inland = (55.5, 80.5), AtSea = (48.5, 150.5);

    /// <summary>To the middle of what no panel covers.</summary>
    private async Task Bring((double Latitude, double Longitude) place)
    {
        var at = Map.Ports.Pixel(scene.World!.Chart.PlaceOf(place.Latitude, place.Longitude));
        Map.View.Turn!(Map.Ports.Moved(Map.View.Free.GetCenter().X - at.X, 0));
        await Frames(3);
    }

    private Vector2 OnMap(ChartPoint place)
    {
        var at = Map.Ports.Pixel(place);
        return Map.GetGlobalRect().Position + new Vector2((float)at.X, (float)at.Y);
    }

    /// <summary>What is seen. Without a window nothing is drawn.</summary>
    private async Task SeenOnMap(params ((double Latitude, double Longitude) At, Color Color, string What)[] places)
    {
        if (DisplayServer.GetName() == "headless") return;
        await Frames(2);
        await scene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = scene.GetViewport().GetTexture().GetImage();
        foreach (var (at, color, what) in places)
        {
            var pixel = image.GetPixelv((Vector2I)(OnMap(scene.World!.Chart.PlaceOf(at.Latitude, at.Longitude)) * image.GetWidth() / scene.Size.X));
            Expect(Near(pixel, color), $"{what} is drawn in {color}, not {pixel}");
        }
    }

    private static string Rows(IEnumerable<string> rows) => $"[{string.Join(',', rows)}]";

    /// <summary>Ten nations with ten ports and eleven ships each. All names and figures are invented.</summary>
    private static string TenNations(int delay)
    {
        var (nations, ports, ships) = (Enumerable.Range(0, 10).ToList(), Enumerable.Range(0, 100).ToList(), Enumerable.Range(0, 110).ToList());
        string[] order = ["First", "Second", "Third", "Third", "Fourth", "Fifth", "Sixth", "Seventh", "Eighth", "Ninth"];
        var names = nations.Select(x => $"\"gov-{x}\":\"{(x == 3 ? "Third Nation of the Long Coast" : $"{order[x]} Nation {x}")}\"").Concat(nations.Select(x => $"\"fl-{x}\":\"Fleet {x}\"")).Concat(nations.Select(x => $"\"head-{x}\":\"Leader {x}\""))
            .Concat(ports.Select(x => $"\"st-{x}\":\"{(x == 3 ? LongName : $"Harbour {x}")}\"")).Concat(ships.SelectMany(x => new[] { $"\"sh-{x}\":\"Ship {x}\"", $"\"ch-{x}\":\"Officer {x}\"" }));
        return $$"""
            {"schemaVersion": 3, "newsDelay": {{delay}},
             "fitness": {"fleet": {"tactics": 6, "logistics": 4}, "station": {"logistics": 8, "administration": 2} },
             "names": { {{string.Join(',', names)}} }, "factions": [],
             "governments": {{Rows(nations.Select(x => $"{{\"id\":\"gov-{x}\",\"leader\":\"head-{x}\"}}"))}},
             "stations": {{Rows(ports.Select(x => $"{{\"id\":\"st-{x}\",\"government\":\"gov-{x % 10}\"}}"))}},
             "routes": {{Rows(ports.SelectMany(x => new[] { (From: x, To: (x + 1) % 100), (From: (x + 1) % 100, To: x) }).Select(x => $"{{\"from\":\"st-{x.From}\",\"to\":\"st-{x.To}\",\"distanceNm\":300}}"))}},
             "fleets": {{Rows(nations.Select(x => $"{{\"id\":\"fl-{x}\",\"government\":\"gov-{x}\"}}"))}},
             "escorts": {{Rows(ships.Select(x => $"{{\"id\":\"sh-{x}\",\"fleet\":\"fl-{x % 10}\",\"station\":\"st-{x % 100}\",\"speedKnots\":12,\"burnMilliPerNm\":50}}"))}},
             "characters": {{Rows(nations.Select(x => $"{{\"id\":\"head-{x}\",\"government\":\"gov-{x}\",\"factions\":[],\"station\":\"st-{x}\"}}")
                .Concat(ships.Select(x => $"{{\"id\":\"ch-{x}\",\"government\":\"gov-{x % 10}\",\"factions\":[],\"escort\":\"sh-{x}\",\"abilities\":{{\"tactics\":5,\"logistics\":6,\"administration\":7}}}}")))}},
             "posts": {{Rows(ports.Select(x => $"{{\"id\":\"po-{x}\",\"kind\":\"station\",\"of\":\"st-{x}\",\"holder\":\"ch-{x}\"}}")
                .Concat(nations.Select(x => $"{{\"id\":\"pf-{x}\",\"kind\":\"fleet\",\"of\":\"fl-{x}\",\"holder\":\"ch-{100 + x}\"}}")))}},
             "economy": {"plan": {"goods": ["fuel", "supplies", "steel", {{string.Join(", ", More.Select(x => $"\"{x}\""))}}], "shipGood": "fuel", "workGood": "supplies",
               "classes": [{"id": "port", "makes": {}, "uses": {"fuel": 3, "supplies": 7}, "opening": {"fuel": 120, "supplies": 80, {{string.Join(", ", More.Select(x => $"\"{x}\": 5"))}}}, "reserve": {"fuel": 20, "supplies": 10}, "full": {"fuel": 300, "supplies": 250}, "hasYard": false, "worksPerDay": 0, "shippingPerDay": 9}], "shipping": {"speedKnots": 10, "burnMilliPerNm": 1},
               "hulls": [], "labels": [{"good": "fuel", "name": "Fuel"}, {"good": "supplies", "name": "Supplies"}, {"good": "steel", "name": "Steel"}]},
              "stations": {{Rows(ports.Select(x => $"{{\"id\":\"st-{x}\",\"class\":\"port\"}}"))}},
              "shipments": [{"from": "st-4", "to": "st-3", "good": "{{More[0]}}", "amount": 1}, {"from": "st-12", "to": "st-13", "good": "{{More[1]}}", "amount": 1}]}
            }
            """;
    }

    /// <summary>The same ports, spread over the world, with one large land in it.</summary>
    private static string WorldOfPorts()
    {
        var random = new Random(7);
        return $$"""
            {"schemaVersion": 1, "view": {"north": 70, "south": -60, "west": 0}, "land": [{"kind": "land", "outline": [[60, 60], [60, 130], [10, 120], [15, 70]]}], "nations": [{"id": "n", "name": "Nation"}], "routes": [],
             "zones": [{"id": "z", "name": "Sea", "anchor": [0, 170], "outline": [[50, 140], [50, 220], [-50, 220], [-50, 140]]}],
             "stations": {{Rows(Enumerable.Range(0, 100).Select(x => $"{{\"id\":\"st-{x}\",\"name\":\"Harbour {x}\",\"position\":[{random.Next(-50, 60)},{random.Next(-175, 175)}],\"zone\":\"z\",\"nation\":\"n\"}}"))}},
             "holdings": {{Rows(Enumerable.Range(10, 50).Select(x => $"{{\"lat\":{x},\"runs\":[[60,130,\"st-0\"]]}}"))}} }
            """;
    }
}
