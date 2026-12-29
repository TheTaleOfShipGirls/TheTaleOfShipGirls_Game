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
        var folder = Directory.CreateTempSubdirectory("scenario-check-").FullName;
        string Write(string name, string text)
        {
            var path = Path.Combine(folder, name);
            File.WriteAllText(path, text);
            return path;
        }

        var (scenario, world) = (Write("scenario.json", TenNations(0)), Write("world.json", WorldOfPorts()));
        byKeyboard = false;
        foreach (var (path, government, says) in new[]
            {
                (Write("late.json", TenNations(60)), null, "News take time in this scenario"), (Path.Combine(folder, "none.json"), null, "The file could not be read."),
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
            Expect(TextOf("you") == "You lead the Third Nation of the Long Coast" && TextOf("here") == $"You are at {LongName}", "the bar says who is led and where");
            Expect(!new[] { "inbox-button", "orders-button", "promises-button", "journal-button", "save", "convoy", "map-convoy" }.Any(Has), "has nothing of the convoy sample");
            await Look("scenario-2-map");
            foreach (var key in new[] { Key.I, Key.O, Key.R, Key.J }) await Press(key);
            Push(new InputEventKey { Keycode = Key.S, Pressed = true, MetaPressed = OS.GetName() == "macOS", CtrlPressed = OS.GetName() != "macOS" });
            await Frames(1);
            Expect(!Has("inbox") && !Has("window") && !Has("news"), "keys of the convoy sample do nothing");
            foreach (var (key, name) in new[] { (Key.N, "nation"), (Key.F, "fleets"), (Key.H, "ships"), (Key.T, "stations") })
            {
                await Press(key);
                Expect(Has("list"), $"{key} opens a list");
                await Look($"scenario-3-{name}");
            }
            await Use("row-st-3");
            await Use("act-st-3-0");
            Expect(Has("panel") && Says("80 t, 10 kept back. Uses 7 a day. Short on Day 12") && Says("Now, you are here"), "the page has the stocks of the first day");
            await Frames(3);
            var pages = Convoy.Find<Scroll>(scene, "panel-scroll")!;
            Expect(scene.FocusKey() == "panel-scroll" && pages.ScrollVertical == 0, "a long page opens at its beginning, although its first button stands at the end");
            await Press(Key.Down);
            Expect(pages.ScrollVertical > 0, "and the arrow keys move it");
            Expect(pages.DrawFocusBorder, "a line shows that it has the focus");
            // From one page to the next in the same sheet: a long one, a short one and the long one again.
            scene.Follow(new(Place.Station, "st-6", ""));
            await Frames(4);
            Expect(scene.FocusKey() is not "panel-scroll" || pages.ScrollVertical == 0, "the next page opens at its beginning too");
            scene.Follow(new(Place.Station, "st-4", ""));
            await Frames(4);
            Expect(scene.FocusKey() is not (null or "panel-scroll") && !pages.DrawFocusBorder, $"a short page leaves the focus on a button, not on {scene.FocusKey()}");
            scene.Follow(new(Place.Station, "st-3", ""));
            await Frames(4);
            Expect(scene.FocusKey() == "panel-scroll" && pages.ScrollVertical == 0, "and the long one begins at its beginning again");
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
            Expect(TextOf("station-st-3").Contains("117 t fuel", StringComparison.Ordinal), $"so does the map, not {TextOf("station-st-3")}");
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
            await Press(Key.T);
            await Use("row-st-4");
            await Use("act-st-4-0");
            Expect(Has("panel") && Says("Its commander, its stores and its ships"), "a port of another nation says what is not known");
            await Look("scenario-7-foreign");
            await CloseTop();
            if (Has("list")) await CloseTop();
            if (Has("panel")) await CloseTop();
            await Press(Key.M);
            Expect(Has("world") && !Has("world-convoy") && !Says("convoy"), "the world map has no convoy");
            await Look("scenario-8-world");
            await Press(Key.M);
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
            Expect(Has("panel") && Says("are no longer on record") && Says("No cargo is on record."), "a page whose day is no longer kept says so");
            await Look("scenario-9-gone");
            await CloseTop();
            await CloseTop();
            Expect(!Has("list") && !Has("panel"), "both close");
            // Two days a second, and Pause holds on the minute at which it was pressed. This comes last, because a slow window passes any number of days meanwhile.
            await Press(Key.Key4);
            Expect(scene.Pacer.Rate == 2880 && ChosenSpeed() == "speed-4" && Says("Fastest"), "4 is the fastest speed");
            for (var day = scene.Run.Now.Minutes / SimTime.MinutesPerDay; scene.Run.Now.Minutes / SimTime.MinutesPerDay < day + 3;) await Frames(1);
            Push(new InputEventKey { Keycode = Key.P, PhysicalKeycode = Key.P, Pressed = true });
            var stopped = scene.Run.Now;
            await Frames(10);
            Expect(scene.Run.Now == stopped && Says("PAUSED"), "Pause takes effect at once");
            await Press(Key.P);
            Expect(scene.Pacer.Rate == 2880, "P goes on at the fastest speed");
            await Use("speed-0");
            await Use("menu");
            Expect(Has("scenario-open") && scene.Run is null, "the menu ends the run without a question, because nothing can be lost");
        }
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
        Directory.Delete(folder, recursive: true);
        scene.LoadScenario(null, null);
        scene.LoadWorld(null);
        scene.GoToStart();
        Expect(!Has("scenario-open"), "without a scenario the first page says nothing of one");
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

    /// <summary>The same ports, spread over a sea without land.</summary>
    private static string WorldOfPorts()
    {
        var random = new Random(7);
        return $$"""
            {"schemaVersion": 1, "view": {"north": 70, "south": -60, "west": 0}, "land": [], "nations": [{"id": "n", "name": "Nation"}], "routes": [],
             "zones": [{"id": "z", "name": "Sea", "anchor": [0, 170], "outline": [[50, 140], [50, 220], [-50, 220], [-50, 140]]}],
             "stations": {{Rows(Enumerable.Range(0, 100).Select(x => $"{{\"id\":\"st-{x}\",\"name\":\"Harbour {x}\",\"position\":[{random.Next(-50, 60)},{random.Next(-175, 175)}],\"zone\":\"z\",\"nation\":\"n\"}}"))}} }
            """;
    }
}
