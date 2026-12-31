using Godot;

namespace Maritime.Desktop;

/// <summary>
/// Plays the convoy sample with real keys and clicks, and measures every screen on the way. Run by tools/scenes.sh.
/// With a folder and a display it also saves pictures.
/// </summary>
internal sealed partial class ConvoyCheck
{
    private const string Letter = "letter:me-1";
    /// <summary>The checksums of the comparison runs, from tests/fixtures/convoy-expected.json.</summary>
    private static readonly (string Name, string Start, string? Choice, long AnswerAt, string? Answer, string Checksum)[] Branches =
    [
        ("both", "calm", "convoy-0", 17039, "Explain", "671fa3579e6093088907f8afe8e7f87542bc57dd63ed159165f7674980e95cda"),
        ("one", "calm", "convoy-1", 16559, "Promise", "8a52eea6f611217ec7ab3cc5fe17500b8bacc669e39ab7947a61a404fc4e3981"),
        ("interrupted", "interrupted", "convoy-0", 17759, "Promise", "334c31a8847dd1ff56ceeb3ddb56a0ac1c25d800314c4ff127d4436df3855aa8"),
        ("default", "calm", null, 0, null, "3128ce294e23890448b89ab234ca52fc9416a8cd768a7c804beb62839952398b")
    ];

    private sealed class CheckStore(ICampaignStore files) : ICampaignStore
    {
        public bool IsBroken { get; set; }
        public byte[] Read(string slot, bool previous = false) => files.Read(slot, previous);
        public void Write(string slot, ReadOnlySpan<byte> save)
        {
            if (IsBroken) throw new IOException("The disk is full.");
            files.Write(slot, save);
        }
    }

    private readonly Convoy scene;
    private readonly string? pictures;
    /// <summary>Where the saves of the check are.</summary>
    private string folder = "";
    private bool byKeyboard;
    private int measured, quits;

    private ConvoyCheck(Convoy scene, string? pictures) => (this.scene, this.pictures) = (scene, pictures);

    public static void Fail(Convoy scene, string message)
    {
        GD.PushError(message);
        scene.GetTree().Quit(1);
    }

    /// <param name="world">Check the world map and not the rest.</param>
    public static async void Run(Convoy scene, string? pictures, bool world = false)
    {
        // A new folder, so an old save can neither help nor be overwritten.
        var folder = Directory.CreateTempSubdirectory("convoy-check-");
        string? failure = null;
        try
        {
            Expect(scene.FocusKey() == "title", "the program itself starts with the focus on nothing that starts a run");
            scene.Store = new CheckStore(new FileCampaignStore(folder.FullName));
            scene.Archive = new FileHistoryArchive(Path.Combine(folder.FullName, "history"));
            // A folder that the developer uses for playing says nothing here.
            scene.Pictures = new(null);
            scene.GoToStart();
            var check = new ConvoyCheck(scene, pictures) { folder = folder.FullName };
            scene.QuitInstead = () => check.quits++;
            await check.Frames(5);
            await (world ? check.LookAround() : check.PlayAll());
            Expect(Cleaner.Unplanned == 0, $"memory is never cleared while a frame runs ({Cleaner.Unplanned?.ToString() ?? "the node for it does not work"})");
            GD.Print($"{check.measured} controls measured.");
        }
        catch (Exception error)
        {
            failure = error is InvalidOperationException ? error.Message : error.ToString();
        }
        folder.Delete(recursive: true);
        if (failure is not null)
        {
            Fail(scene, failure);
            return;
        }
        GD.Print(world ? "WORLD_CHECK_OK" : "CONVOY_CHECK_OK");
        scene.GetTree().Quit();
    }

    private async Task PlayAll()
    {
        Expect(IsOff("resume") && IsOff("compare"), "a first start offers no save and no comparison");
        Expect(scene.FocusKey() == "title", "starts with the focus on nothing that starts a run");
        await Press(Key.Tab, shift: true);
        Expect(scene.FocusKey() is not (null or "title"), "Shift+Tab leaves the title");
        scene.GoToStart();
        await Look("start");
        await Licences();
        foreach (var keyboard in new[] { false, true })
        {
            byKeyboard = keyboard;
            foreach (var branch in Branches) await PlayBranch(branch.Name, branch.Start, branch.Choice, branch.AnswerAt, branch.Answer, branch.Checksum);
        }
        await Officers();
        await Question();
        await RunningClock();
        await Refusal();
        await Sheets();
        await Saves();
    }

    private async Task PlayBranch(string name, string start, string? choice, long answerAt, string? answer, string checksum)
    {
        await Use(start);
        Expect(Desk.Now.Minutes == 14399 && scene.Pacer.Rate == 0, "starts at the save, paused");
        Expect(TextOf("you") == "Amber League" && TextOf("here") == "At Amber Quay" && TextOf("ships") == "Ships 5, 0 at sea", "the bar says who the player is and where");
        await Look($"{name}-1-map");
        if (choice is null)
        {
            await Use("speed-1");
            Expect(Has("question") && Desk.Now.Minutes == 14399, "asks before the plan stands");
            await Look($"{name}-2-question");
            await Use("let-stand");
            Expect(!Has("question") && scene.Pacer.Rate == 5, "goes on at the chosen speed");
            await Use("speed-0");
        }
        else
        {
            await Use(Next);
            Expect(IsOff("confirm"), "nothing is chosen for the player");
            foreach (var (option, index) in Desk.Decision.Choices.Select((x, index) => (x, index)))
                Expect(Convoy.Find<Act>(scene, $"pick-convoy-{index}")!.Text.Contains("DEFAULT", StringComparison.Ordinal) == option.IsDefault, "names the fleet's own plan as the default");
            await Look($"{name}-2-decision");
            await Use($"pick-{choice}");
            await Look($"{name}-3-chosen");
            await Use("confirm");
            Expect(!Has("window") && Desk.Orders.Count == 1, "gives the instruction");
            await Look($"{name}-4-given");
        }
        // Without a decision the clock ran for a moment, on a slow machine past this minute.
        if (Desk.Now.Minutes < 14401) await To(14401);
        await Use("convoy");
        await Look($"{name}-5-sailed");
        await Everything(name + "-6-sailed");
        if (answer is not null)
        {
            await To(answerAt);
            await Everything(name + "-7-letter");
            await Use("inbox-button");
            await Use($"item-{Letter}");
            await Look($"{name}-8-letter");
            await Use($"answer-{answer}");
            Expect(All().OfType<Label>().Any(x => x.Text.StartsWith("Answer given", StringComparison.Ordinal)), "says that the answer was given");
            await CloseTop();
            await CloseTop();
            Expect(!Has("window") && !Has("inbox"), "closes one thing after the other");
        }
        await To(43199);
        await Everything(name + "-9-late");
        scene.Step(100);
        await Frames(3);
        Expect(Desk.Now.Minutes == 43200 && Has("ending") && Has("comparison"), "ends with who decided what, and the comparison");
        await Look($"{name}-10-comparison");
        foreach (var row in Convoy.Find<Control>(scene, "comparison")!.GetChild(0).GetChildren().OfType<GridContainer>().Last().GetChildren().OfType<Label>().Skip(4).Chunk(4))
            Expect(row[0].Text.StartsWith('≠') == (row.Skip(1).Select(x => x.Text).Where(x => x != "").Distinct().Count() > 1), $"marks {row[0].Text} if the runs differ");
        quits = 0;
        await CloseWindow();
        Expect(quits == 1 && !Has("dialog"), "a stored run is closed without a question");
        await Use("close");
        Expect(IsOff("speed-1"), "a finished run does not go on");
        await Press(Key.H);
        await Use("row-sh-a5");
        Expect(IsOff("act-sh-a5-0") && Says("The run is over"), "a finished run takes no order");
        await Press(Key.Escape);
        scene.Follow(new(Maritime.Desk.Place.Decision, "", ""));
        Expect(Has("window") && !Has("confirm") && Says("The run is over"), "the instruction window of a finished run says so and offers nothing");
        await Press(Key.Escape);
        await Use("compare-now");
        Expect(Desk.Checksum == checksum, $"the branch {name} ends like its pinned run, not with {Desk.Checksum}");
        await Use("again");
        Expect(Has("calm"), "returns to the start");
    }

    /// <summary>Open every screen and every item, measure it and close it again.</summary>
    private async Task Everything(string name)
    {
        foreach (var (key, button) in new[] { (Key.O, "orders-button"), (Key.R, "promises-button"), (Key.J, "journal-button"), (Key.I, "inbox-button") })
        {
            if (byKeyboard) await Press(key);
            else await Click(button);
            var isInbox = key == Key.I;
            Expect(Has(isInbox ? "inbox" : "window") && FocusIn(isInbox ? "inbox" : "window"), $"{key} opens its screen and takes the focus");
            await Look($"{name}-{key}");
            if (isInbox)
            {
                foreach (var item in Desk.Inbox.SelectMany(x => x.Items).ToList())
                {
                    await Use($"item-{item.Key}");
                    Expect(Has("window"), $"opens {item.Subject}");
                    await Look($"{name}-{item.Key.Replace(':', '-')}");
                    await CloseTop();
                    Expect(!Has("window") && scene.FocusKey() == $"item-{item.Key}", $"returns to {item.Subject}");
                }
            }
            await CloseTop();
            Expect(!Has("inbox") && !Has("window"), "closes it");
        }
        await Lists(name);
        // Following a station closes the inbox, and Esc builds it anew. It must show the item that has the focus again.
        await Press(Key.I);
        var last = $"item-{Desk.Inbox[^1].Items[^1].Key}";
        Convoy.Find<Act>(scene, last)!.GrabFocus();
        scene.Follow(new(Maritime.Desk.Place.Station, "st-a2", ""));
        await Press(Key.Escape);
        await Frames(2);
        Expect(scene.FocusKey() == last && IsInSight(scene.GetViewport().GuiGetFocusOwner()), "the last inbox item is in sight when it gets the focus back");
        await Press(Key.Escape);
        foreach (var station in Desk.Map.Stations)
        {
            await Use($"station-{station.Id}");
            Expect(Has("panel"), "opens a station");
            await Look($"{name}-{station.Id}");
        }
        await Use("station-st-a1");
        foreach (var link in Desk.Panel(Maritime.Desk.Place.Station, "st-a1")!.Links)
        {
            await Use($"panel-link-{link.Place}-{link.Id}");
            await Look($"{name}-panel-{link.Id}");
            await Use("station-st-a1");
        }
        await CloseTop();
        Expect(!Has("panel") && scene.FocusKey() == "station-st-a1", "returns to the station when its panel closes");
    }

    /// <summary>Open every list, every row and every action in it.</summary>
    private async Task Lists(string name)
    {
        while (Has("panel")) await CloseTop();
        foreach (var (kind, key) in new[] { (Maritime.Desk.ListKind.Nation, Key.N), (Maritime.Desk.ListKind.Fleets, Key.F), (Maritime.Desk.ListKind.Ships, Key.H), (Maritime.Desk.ListKind.Stations, Key.T) })
        {
            var isNations = kind == Maritime.Desk.ListKind.Nation;
            var (sheet, own) = (isNations ? "list" : "yours", Desk.Map.Stations.Where(x => x.IsYours).Select(x => x.Id).ToHashSet());
            if (byKeyboard || !isNations) await Press(key);
            else await Click($"list-{kind}");
            Expect(Has(sheet) && FocusIn(sheet), $"opens the list of {kind}");
            await Look($"{name}-list-{kind}");
            foreach (var row in Desk.List(kind).Where(x => kind != Maritime.Desk.ListKind.Stations || own.Contains(x.Id)).ToList())
            {
                if (!Has($"act-{row.Id}-0")) await Use($"row-{row.Id}");
                Expect((byKeyboard || scene.FocusKey() == $"row-{row.Id}") && row.Actions.All(x => Says(x.Why ?? "")), $"opens {row.Title} in its place, with the reasons");
                await Look($"{name}-row-{row.Id}");
                foreach (var (action, index) in row.Actions.Select((x, index) => (x, index)))
                {
                    var act = $"act-{row.Id}-{index}";
                    Expect(IsOff(act) == action.Link is null, $"{action.Label} can be pressed if it can be done");
                    if (action.Link is null) continue;
                    await Use(act);
                    Expect(FocusIn(Has("window") ? "window" : "panel"), $"{action.Label} leads somewhere");
                    if (action.Link is { Place: Maritime.Desk.Place.Decision, Id: { Length: > 0 } ship })
                        Expect(scene.FocusKey()?.StartsWith($"pick-{ship}:", StringComparison.Ordinal) == true && IsOff("confirm")
                            && All().Select(Patch.KeyOf).Where(x => x?.StartsWith("pick-", StringComparison.Ordinal) == true).All(x => x!.StartsWith($"pick-{ship}:", StringComparison.Ordinal)), "offers this ship and no other");
                    if (action.Link.Place == Maritime.Desk.Place.Station) Expect(Says(Desk.Panel(Maritime.Desk.Place.Station, action.Link.Id)!.Title), "opens that station");
                    await Press(Key.Escape);
                    Expect(Has(sheet) && !Has("window") && !Has("panel") && scene.FocusKey() == act, $"Esc returns to {action.Label}");
                }
            }
            if (!isNations) continue;
            await CloseTop();
            Expect(!Has("list") && Has("yours"), "closes the list, and her own comes back");
        }
        await Press(Key.Q);
        Expect(!Has("yours") && scene.FocusKey() == "yours-button", "Q closes her own list");
        await Press(Key.Q);
        await Use("close-yours");
        Expect(!Has("yours") && scene.FocusKey() == "yours-button", "and so does its button");
        await Look($"{name}-no-list");
        await Use("yours-button");
        Expect(Has("yours") && FocusIn("yours"), "its button opens it again");
        // A list and a panel side by side, each closed by itself.
        await Use("you");
        Expect(Has("list"), "the nation in the bar opens its list");
        await Use("here");
        Expect(Has("list") && FocusIn("panel") && Says("You are here"), "the place in the bar opens the station beside the list");
        await Look($"{name}-list-and-panel");
        // The map names the station and the bar does not, and it is the same panel.
        scene.Follow(new(Maritime.Desk.Place.Station, "st-a1", "Amber Quay"));
        await Press(Key.Escape);
        Expect(Has("list") && !Has("panel"), "one Esc closes a panel that was opened twice");
        await Press(Key.I);
        Expect(Has("inbox") && !Has("list"), "the inbox takes the place of the list");
        while (Has("inbox") || Has("list") || Has("panel")) await Press(Key.Escape);
        scene.GetViewport().GuiReleaseFocus();
        await Press(Key.N);
        await Press(Key.Escape);
        Expect(!Has("list") && scene.FocusKey() == "speed-0", "with nothing open and nothing to return to, the focus goes to Pause");
    }

    /// <summary>The plan stands only after its question was drawn, and digits choose nothing in a window.</summary>
    private async Task Question()
    {
        byKeyboard = false;
        await Use("calm");
        scene.SetSpeed(3);
        // Before the next frame, so the engine has not drawn the question yet.
        scene.AcceptPlan();
        Expect(Desk.Question is not null && Has("question"), "a question that was not shown cannot be accepted");
        await Frames(2);
        // The desk still holds the question that was read, so only the label can notice this.
        var text = Convoy.Find<ProvenLabel>(scene, "question")!;
        text.Text += " It has changed.";
        scene.AcceptPlan();
        Expect(Desk.Question is not null && Has("question"), "a changed text must be drawn before it can be accepted");
        await Frames(2);
        Expect(text.WasDrawn, "the changed text is drawn");
        await Press(Key.Key2);
        await Press(Key.I);
        Expect(Has("question") && Desk.Now.Minutes == 14399 && !Has("inbox"), "nothing goes on behind the question");
        for (var i = 0; i < 6; i++)
        {
            await Press(Key.Tab);
            Expect(FocusIn("dialog"), "Tab stays inside the question");
        }
        await Press(Key.Escape);
        Expect(!Has("question") && scene.Pacer.Rate == 0 && Desk.Question is not null, "Esc leaves the decision open");
        await Press(Key.P);
        await Use("decide");
        Expect(Has("confirm"), "leads to the decision");
        await Press(Key.Key1);
        Expect(Has("question") && Desk.Orders.Count == 0, "a speed key gives no order");
        await Press(Key.Escape);
        // The window for one ship, over the one for the convoy.
        await Use("pick-convoy-1");
        await Press(Key.H);
        if (!Has("act-sh-a5-0")) await Use("row-sh-a5");
        await Use("act-sh-a5-0");
        Expect(scene.FocusKey()?.StartsWith("pick-sh-a5:", StringComparison.Ordinal) == true && !Has("pick-convoy-1"), "offers the ship over the convoy");
        await Press(Key.Enter);
        Expect(!IsOff("confirm"), "Enter chooses the ship");
        await Press(Key.Escape);
        await Press(Key.Escape);
        Expect(Has("pick-convoy-1") && IsOff("confirm"), "Esc brings back the convoy, and the ship is not chosen there");
        // The question comes up while an instruction is chosen but not confirmed.
        foreach (var way in new[] { "decide", "wait", "let-stand" })
        {
            await Use("pick-convoy-1");
            Convoy.Find<Act>(scene, "confirm")!.GrabFocus();
            await Press(Key.Key1);
            Convoy.Find<Act>(scene, way)!.GrabFocus();
            await Press(Key.Enter);
            scene.SetSpeed(0);
            Expect(!Has("question") && scene.FocusKey() != "confirm", $"{way} does not lead back to Confirm");
            await Press(Key.Enter);
            // Accepting the plan is an order of its own.
            Expect(Desk.Orders.Count == (way == "let-stand" ? 1 : 0), $"Enter pressed twice on {way} gives no instruction");
        }
        Expect(!Has("window") && Desk.Question is null, "accepting the plan closes the instruction window");
        while (Has("window") || Has("inbox") || Has("panel")) await Press(Key.Escape);
    }

    /// <summary>At the fastest speed the focus stays, and a press and its release still meet the same button.</summary>
    private async Task RunningClock()
    {
        var rates = new List<int>();
        foreach (var key in new[] { Key.Key1, Key.Key2, Key.Key3 })
        {
            await Press(key);
            var before = Desk.Now;
            await Until(() => Desk.Now > before);
            rates.Add(scene.Pacer.Rate);
            Expect(ChosenSpeed() == $"speed-{rates.Count}" && TextOf("speed-0") == "Pause", "shows the speed");
        }
        Expect(rates.SequenceEqual([5, 30, 120]), "each key sets its speed");
        Push(new InputEventKey { Keycode = Key.Key1, Pressed = true });
        Expect(scene.Pacer.Rate == 5, "a digit without a position sets the speed too");
        await Press(Key.Key3);
        await Press(Key.I);
        var focus = scene.FocusKey();
        Expect(focus?.StartsWith("item-", StringComparison.Ordinal) == true, "the inbox takes the focus");
        var time = Desk.Now.Minutes;
        await Until(() => Desk.Now.Minutes > time + 60);
        Expect(scene.FocusKey() == focus, "the focus survives the clock");
        var center = Center("orders-button");
        Mouse(center, true);
        time = Desk.Now.Minutes;
        await Until(() => Desk.Now.Minutes > time + 10);
        Mouse(center, false);
        await Frames(1);
        Expect(Has("window"), "a slow click works while the clock runs");
        await Press(Key.P);
        time = Desk.Now.Minutes;
        await Frames(10);
        Expect(Desk.Now.Minutes == time && scene.Pacer.Rate == 0 && TextOf("speed-0") == "Paused" && ChosenSpeed() == "speed-0", "P pauses");
        await Press(Key.P);
        Expect(scene.Pacer.Rate == 120, "P goes on at the last speed");
        // A key that is held down acts once.
        foreach (var isEcho in new[] { false, true, true, true })
            Push(new InputEventKey { Keycode = Key.P, PhysicalKeycode = Key.P, Pressed = true, Echo = isEcho });
        Push(new InputEventKey { Keycode = Key.P, PhysicalKeycode = Key.P, Pressed = false });
        await Frames(2);
        Expect(scene.Pacer.Rate == 0 && ChosenSpeed() == "speed-0", "a held P pauses and does not go on");
        await Press(Key.P);
        // Time stands behind a dialog.
        await Use("menu");
        time = Desk.Now.Minutes;
        await Frames(20);
        Expect(Has("dialog") && Desk.Now.Minutes == time && TextOf("speed-0") == "Paused" && ChosenSpeed() == "speed-0", "the clock stands behind a dialog");
        await Press(Key.Escape);
        await Quitting();
        // How long one refresh takes, with the most on the screen.
        await To(17000);
        await Press(Key.I);
        var watch = System.Diagnostics.Stopwatch.StartNew();
        const int rounds = 100;
        var orphans = Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount);
        for (var i = 0; i < rounds; i++) scene.Refresh();
        GD.Print($"One refresh takes {watch.Elapsed.TotalMilliseconds / rounds:F2} ms.");
        Expect(Performance.GetMonitor(Performance.Monitor.ObjectOrphanNodeCount) == orphans, "a refresh leaves no controls behind");
        await Leave();
    }

    /// <summary>Closing the window from outside asks like the menu does.</summary>
    private async Task Quitting()
    {
        while (Has("window") || Has("inbox")) await Press(Key.Escape);
        Expect(!scene.GetTree().AutoAcceptQuit, "the engine leaves closing to the scene");
        quits = 0;
        Convoy.Find<Act>(scene, "journal-button")!.GrabFocus();
        // A double click on the window's button, with its second half in the same frame or a little later.
        // Time from an earlier question must not count.
        scene.AskedFor = 1;
        foreach (var _ in new[] { 1, 2 }) scene.Notification((int)Node.NotificationWMCloseRequest);
        scene.AskedFor = 0.5;
        scene.Notification((int)Node.NotificationWMCloseRequest);
        Expect(quits == 0, "the second half of a double click does not close the window");
        await Until(() => scene.AskedFor >= 1);
        Expect(quits == 0 && Has("leave") && Says("Leave this run?"), "closing the window asks before a run is lost");
        await CloseWindow();
        Expect(quits == 1, "closing it again goes through");
        await Press(Key.Escape);
        Expect(!Has("dialog") && scene.FocusKey() == "journal-button", "Esc keeps the window open");
        await CloseWindow();
        await Use("leave");
        Expect(quits == 2 && Has("leave"), "leaving closes the window that was to be closed");
        await Press(Key.Escape);
        await Use("menu");
        // Long enough that only the reason for the question can stop it.
        scene.AskedFor = 1;
        await CloseWindow();
        Expect(quits == 2 && Has("leave"), "a question that the menu asked does not answer for closing the window");
        await Press(Key.Escape);
        await Leave();
        Expect(quits == 2, "leaving by the menu goes to the start");
        await CloseWindow();
        Expect(quits == 3, "closing the window at the start goes through");
        await Use("calm");
        Convoy.Find<Act>(scene, "journal-button")!.GrabFocus();
        scene.SetSpeed(1);
        await Frames(2);
        await CloseWindow();
        Expect(Has("leave") && !Has("question"), "the question gives way to closing the window");
        await Press(Key.Escape);
        Expect(!Has("dialog") && scene.FocusKey() == "journal-button", "the focus returns to where it was before both");
        // Another order while the question is open makes it out of date. No button can do that.
        scene.SetSpeed(1);
        await Frames(2);
        Desk.InstructConvoy(Desk.Decision.Choices[0].Escorts);
        scene.AcceptPlan();
        Expect(Has("question") && Desk.Orders.Count == 1 && scene.Pacer.Rate == 0, "an outdated question cannot be accepted");
        await Press(Key.Escape);
        await Leave();
        await Use("calm");
        // A save could stand before the decision's last minute. The question comes up by itself then.
        scene.Pacer.Rate = 120;
        await Until(() => Has("question"));
        Expect(scene.Pacer.Rate == 0 && Desk.Now.Minutes == 14399, "a running clock stops and asks");
        await Frames(2);
        await Use("let-stand");
        await Use("speed-0");
    }

    private async Task CloseWindow()
    {
        scene.Notification((int)Node.NotificationWMCloseRequest);
        await Frames(2);
    }

    private async Task Refusal()
    {
        await Use("calm");
        await Use(Next);
        await Use("pick-convoy-0");
        await Use("confirm");
        scene.Follow(new(Maritime.Desk.Place.Fleet, "fl-a", ""));
        await Frames(2);
        await Look("refused-1-fleet");
        await Use("instruct");
        await Use("kind-ship");
        await Look("refused-2-ships");
        // From here to one ship's own instruction and back again.
        var ship = Desk.List(Maritime.Desk.ListKind.Ships).First(x => x.Actions.Any(action => action.Link is { Place: Maritime.Desk.Place.Decision, Id: not "" }));
        await Press(Key.H);
        await Use($"row-{ship.Id}");
        await Use($"act-{ship.Id}-{ship.Actions.ToList().FindIndex(x => x.Link is { Place: Maritime.Desk.Place.Decision })}");
        Expect(Has("confirm") && !Has("pick-convoy-0"), "one ship has an instruction of her own");
        await Press(Key.Escape);
        await Press(Key.Escape);
        Expect(Has("confirm") && Has("pick-sh-a1:st-a2") && !Has("pick-convoy-0"), "Esc goes back to sending one ship, not to the convoy");
        await Use("pick-sh-a1:st-a2");
        await Look("refused-3-warning");
        Expect(Says("would be refused"), "warns of an order that would be refused");
        await Use("confirm");
        // The convoy sails while one ship's instruction lies over the convoy's.
        scene.Follow(new(Maritime.Desk.Place.Decision, "", ""));
        await Frames(2);
        Expect(Has("pick-convoy-0"), "the convoy can still be instructed");
        scene.Follow(new(Maritime.Desk.Place.Decision, "sh-a3", ""));
        await To(14401);
        await Press(Key.Escape);
        Expect(!Has("pick-convoy-0") && All().Any(x => Patch.KeyOf(x)?.StartsWith("pick-", StringComparison.Ordinal) == true), "Esc goes back to what can still be ordered");
        while (Has("window")) await Press(Key.Escape);
        await Use("instruct");
        Expect(!Has("pick-convoy-0") && All().Any(x => Patch.KeyOf(x)?.StartsWith("pick-", StringComparison.Ordinal) == true), "without a convoy to instruct it opens on single ships");
        await Press(Key.Escape);
        Expect(Has("news") && All().OfType<Label>().Any(x => x.Text.StartsWith("Order refused", StringComparison.Ordinal)), "says that an order was refused");
        // The next deadline changes while its button is held down.
        var deadline = Next;
        var pressed = Center(deadline);
        Mouse(pressed, true);
        await To(15200);
        Mouse(pressed, false);
        await Frames(2);
        Expect(Next != deadline && !Has("window"), "a held click does not open the deadline that followed");
        // While a link is held down, the officer's letter arrives and puts another link in its place.
        scene.Follow(new(Maritime.Desk.Place.Person, "ch-a1", ""));
        await Frames(2);
        var held = Center("panel-link-Fleet-fl-a");
        Mouse(held, true);
        await To(16000);
        Mouse(held, false);
        await Frames(2);
        Expect(Has($"panel-link-Reading-{Letter}"), "the letter has a link");
        Expect(!Has("window"), "a click does not open what came to lie under it");
        scene._Process(10);
        await Frames(2);
        Expect(Has("news"), "a refusal stays until it is dismissed");
        await Use("save");
        Expect(NewsText().StartsWith("Saved.", StringComparison.Ordinal), "a save is confirmed before older notices");
        var store = (CheckStore)scene.Store;
        store.IsBroken = true;
        await Use("save");
        scene._Process(10);
        await Frames(2);
        Expect(NewsText().StartsWith("Not saved.", StringComparison.Ordinal), "a failed save says so until it is dismissed");
        store.IsBroken = false;
        await Click(NewsKey("dismiss"));
        Expect(NewsText().StartsWith("Order refused", StringComparison.Ordinal), "the refusal is still there");
        await Use("orders-button");
        await Use("order-po-af:2");
        await Look("refused-4-order");
        await Click("close-window");
        Expect(!Has("window"), "Close on an order does not open the list again");
        await Use("orders-button");
        await Use("order-po-af:2");
        Expect(All().OfType<Label>().Any(x => x.Text.Contains("SHIP_COMMITTED", StringComparison.Ordinal)), "gives the reason");
        await Press(Key.Escape);
        await Press(Key.Escape);
        await Notices(store);
        await Leave();
    }

    /// <summary>Enter that is meant for a notice never answers a letter, however the notice goes away.</summary>
    private async Task Notices(CheckStore store)
    {
        bool IsOpen() => Has("answer-Explain") && !Says("Answer given");
        store.IsBroken = true;
        await Use("save");
        store.IsBroken = false;
        scene.Follow(new(Maritime.Desk.Place.Reading, Letter, ""));
        await Frames(2);
        Expect(IsOpen() && scene.FocusKey() == "close-window", "a letter opens without an answer under the focus");
        await Press(Key.Enter);
        Expect(!Has("window"), "Enter pressed twice closes the letter again");
        scene.Follow(new(Maritime.Desk.Place.Reading, Letter, ""));
        await Frames(2);
        Convoy.Find<Act>(scene, NewsKey("dismiss"))!.GrabFocus();
        await Press(Key.Enter);
        Expect(NewsText().StartsWith("Order refused", StringComparison.Ordinal) && scene.FocusKey() == NewsKey("dismiss"), "the focus goes on to the next notice");
        await Press(Key.Enter);
        Expect(!Has("news") && scene.FocusKey() == "speed-0", "the focus goes to Pause after the last notice");
        await Press(Key.Enter);
        Expect(IsOpen(), "Enter for a dismissed notice answers no letter");
        await Use("save");
        Convoy.Find<Act>(scene, NewsKey("dismiss"))!.GrabFocus();
        scene._Process(10);
        await Frames(2);
        await Press(Key.Enter);
        Expect(!Has("news") && IsOpen(), "Enter for a notice that ran out answers no letter");
        // The same letter is opened again from the inbox, and the inbox closed.
        Convoy.Find<Act>(scene, "answer-Explain")!.GrabFocus();
        await Press(Key.I);
        await Use($"item-{Letter}");
        Convoy.Find<Act>(scene, "close-inbox")!.GrabFocus();
        await Press(Key.Enter);
        await Press(Key.Enter);
        Expect(!Has("inbox") && !Says("Answer given"), "Enter pressed twice on Close answers no letter");
        while (Has("window") || Has("inbox") || Has("panel")) await Press(Key.Escape);
    }

    /// <summary>Each Close button closes its own sheet, long text scrolls by key, and a larger window is filled.</summary>
    private async Task Sheets()
    {
        await Use("calm");
        await Use("station-st-a2");
        await Press(Key.I);
        await Click("close-panel");
        Expect(Has("inbox") && !Has("panel"), "Close on the panel leaves the inbox open");
        await Press(Key.Escape);
        Expect(!Has("inbox") && !Has("panel"), "a closed panel does not come back");
        await Press(Key.J);
        await Press(Key.I);
        await Press(Key.J);
        await Click("close-inbox");
        Expect(Has("window") && !Has("inbox"), "Close on the inbox leaves the window open");
        while (Has("window") || Has("inbox")) await Press(Key.Escape);
        await Press(Key.I);
        await Press(Key.J);
        await Press(Key.I);
        Expect(!All().OfType<Act>().Any(x => x.Text == "Close (Esc)"), "names Esc only where it does the same as Close");
        await CloseTop();
        Expect(!Has("window") && !Has("inbox"), "Close brings back no earlier sheet");
        await Use("station-st-a2");
        await Press(Key.O);
        await Press(Key.I);
        await CloseTop();
        Expect(Has("panel") && !Has("window") && !Has("inbox"), "Close on the inbox leaves the panel");
        await Press(Key.Escape);
        Expect(!Has("panel") && !Has("window"), "Esc then closes the panel");
        await Use("station-st-a2");
        await Press(Key.I);
        Convoy.Find<Act>(scene, "close-inbox")!.GrabFocus();
        await Press(Key.O);
        await Click("close-window");
        Expect(scene.FocusKey() == "close-inbox", "the focus returns to the Close button it came from");
        await Press(Key.Enter);
        Expect(Has("panel") && !Has("inbox"), "Enter closes the sheet whose Close has the focus");
        await Press(Key.Escape);

        await Press(Key.I);
        await Use("item-decision");
        for (var i = 0; i < 40; i++)
        {
            await Press(Key.Tab);
            Expect(!FocusIn("inbox"), "Tab does not reach what the window covers");
        }
        var background = Convoy.Find<Scroll>(scene, "background")!;
        for (var i = 0; i < 40 && !background.HasFocus(); i++) await Press(Key.Tab);
        await Press(Key.Down);
        Expect(background.HasFocus() && background.ScrollVertical > 0, "an arrow key scrolls a long text");
        await Press(Key.Escape);
        await Press(Key.Escape);

        var window = scene.GetWindow();
        var (size, least) = (window.Size, window.MinSize);
        (window.MinSize, window.Size) = (Vector2I.Zero, size / 5);
        await Press(Key.Key1);
        await Frames(5);
        Expect(!scene.GetViewportRect().Encloses(Convoy.Find<Control>(scene, "question")!.GetGlobalRect()), "the question does not fit into a tiny window");
        scene.AcceptPlan();
        Expect(Has("question") && Desk.Question is not null, "a question outside the window cannot be accepted");
        (window.Size, window.MinSize) = (size, least);
        await Frames(5);
        await Use("wait");
        window.Size = size * 5 / 4;
        await Frames(5);
        var body = Convoy.Find<Control>(scene, "page")!.GetGlobalRect();
        Expect(scene.Size.X > 1500 && body.End.DistanceTo(scene.Size) < 2, "fills a larger window");
        await Press(Key.J);
        var room = Convoy.Find<Scroll>(scene, "window-scroll")!.Highest;
        window.Size = size;
        await Frames(5);
        Expect(Convoy.Find<Scroll>(scene, "window-scroll")!.Highest < room, "draws anew when the size changes");
        await Press(Key.Escape);
        await Leave();
    }

    private async Task Saves()
    {
        await Use("interrupted");
        await Use(Next);
        await Use("pick-convoy-0");
        await Use("confirm");
        await To(14900);
        await Use("save");
        await To(14950);
        await Press(Key.S, command: true);
        Expect(All().OfType<Label>().Any(x => x.Text == "Saved."), "says that it saved");
        // With a window open, the focus must not land in it.
        await Press(Key.J);
        Convoy.Find<Act>(scene, Next)!.GrabFocus();
        await To(17000);
        Expect(Has("window") && scene.FocusKey() == "speed-0", "the focus goes to Pause when its deadline has passed");
        await Press(Key.Escape);
        var expected = Desk.Checksum;
        await Leave();
        await Look("saves-1-start");
        await Use("resume");
        Expect(Desk.Now.Minutes == 14950, "resumes the last save");
        await To(17000);
        Expect(Desk.Checksum == expected, "goes on as before");
        await Leave();
        scene.Store.Write("convoy", [1]);
        scene.GoToStart();
        await Frames(2);
        Expect(IsOff("resume") && Says("This file is damaged"), "does not offer a damaged save, and says so");
        await Look("saves-2-damaged");
        await Use("resume-previous");
        Expect(Desk.Now.Minutes == 14950, "resumes the save before a damaged one");
        await Leave();
        // A run that ends while nothing can be stored is not thrown away without a word.
        await Use("calm");
        await Use("speed-1");
        await Use("let-stand");
        await Use("speed-0");
        var store = (CheckStore)scene.Store;
        store.IsBroken = true;
        scene.Step(43200);
        await Frames(2);
        await Use("again");
        Expect(Has("dialog") && Has("comparison") && Says("could not be stored"), "asks before an unstored run is played again");
        await Look("saves-3-again");
        for (var i = 0; i < 4; i++)
        {
            await Press(Key.Tab);
            Expect(FocusIn("dialog"), "Tab stays inside the question over the comparison");
        }
        await Press(Key.Escape);
        Expect(!Has("dialog") && Has("comparison") && scene.FocusKey() == "again", "Esc returns to the comparison");
        quits = 0;
        await CloseWindow();
        Expect(quits == 0 && Has("leave"), "asks before an unstored run is closed");
        await Press(Key.Escape);
        await Use("close");
        await Use("menu");
        Expect(Has("dialog") && Says("could not be stored"), "asks before an unstored run is lost");
        await Look("saves-3-unstored");
        store.IsBroken = false;
        await Use("leave");
        await Use("compare");
        await Look("saves-4-comparison");
        await Press(Key.Escape);
        Expect(Has("calm") && scene.FocusKey() == "title", "Esc returns to the start, with the focus on nothing that starts a run");
    }

    private async Task Leave()
    {
        await Use("menu");
        await Look("leave");
        await Use("leave");
        Expect(Has("calm") && scene.FocusKey() == "title", "leaves the run, with the focus on nothing that starts one");
        await Press(Key.Enter);
        Expect(Has("calm"), "Enter pressed twice does not start a run");
    }

    // The player's hands

    private Desk.Desk Desk => scene.Desk!;
    private string Next => Convoy.NextKey(Desk.Top.NextLink!);

    private async Task Use(string key)
    {
        if (!byKeyboard)
        {
            await Click(key);
            return;
        }
        for (var i = 0; scene.FocusKey() != key; i++)
        {
            // The ports of a large world come on top of what a screen has otherwise.
            Expect(i < 120 + (Convoy.Find<Sea>(scene, "sea")?.Names?.Ports.Count ?? 0), $"Tab reaches {key}");
            await Press(Key.Tab);
        }
        var focused = scene.GetViewport().GuiGetFocusOwner();
        Expect(IsInSight(focused), $"{key} is in sight when it has the focus");
        await Press(Key.Enter);
    }

    private async Task CloseTop()
    {
        if (byKeyboard) await Press(Key.Escape);
        else await Click(Has("window") ? "close-window" : Has("inbox") ? "close-inbox" : Has("panel") ? "close-panel" : "close-list");
    }

    private async Task Click(string key)
    {
        var control = Convoy.Find<Control>(scene, key) ?? throw new InvalidOperationException($"Failed: {key} is on the screen.");
        for (var parent = control.GetParent(); parent is not null; parent = parent.GetParent())
        {
            // A player turns the wheel until it is in sight.
            if (parent is not Scroll scroll) continue;
            for (var i = 0; !IsInSight(control) && i < 100; i++)
            {
                var up = control.GetGlobalRect().Position.Y < scroll.GetGlobalRect().Position.Y;
                foreach (var pressed in new[] { true, false })
                    Push(new InputEventMouseButton { Position = scroll.GetGlobalRect().GetCenter(), ButtonIndex = up ? MouseButton.WheelUp : MouseButton.WheelDown, Pressed = pressed, Factor = 1 });
                await Frames(1);
            }
        }
        Expect(IsInSight(control), $"{key} can be seen");
        var center = control.GetGlobalRect().GetCenter();
        Mouse(center, true);
        Mouse(center, false);
        await Frames(2);
    }

    private Vector2 Center(string key) => Convoy.Find<Control>(scene, key)!.GetGlobalRect().GetCenter();

    private void Mouse(Vector2 at, bool pressed)
    {
        Push(new InputEventMouseMotion { Position = at });
        Push(new InputEventMouseButton { Position = at, ButtonIndex = MouseButton.Left, Pressed = pressed, ButtonMask = pressed ? MouseButtonMask.Left : 0 });
    }

    private async Task Press(Key key, bool command = false, bool shift = false)
    {
        foreach (var pressed in new[] { true, false })
            Push(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = pressed, CommandOrControlAutoremap = command, ShiftPressed = shift });
        await Frames(2);
    }

    private void Push(InputEvent input) => scene.GetViewport().PushInput(input, inLocalCoords: true);

    private async Task To(long minute)
    {
        scene.Step(minute - Desk.Now.Minutes);
        await Frames(2);
        Expect(Desk.Now.Minutes == minute, $"reaches minute {minute}");
    }

    // What the player sees

    private IEnumerable<Control> All() => Convoy.All(scene).Where(x => x.IsVisibleInTree());
    private string TextOf(string button) => Convoy.Find<Act>(scene, button)!.Text;
    private bool Says(string text) => All().OfType<Label>().Any(x => x.Text.Contains(text, StringComparison.Ordinal));
    private string NewsText() => Convoy.All(Convoy.Find<Control>(scene, "news")!).OfType<Label>().First().Text;
    private string NewsKey(string button) => Convoy.All(Convoy.Find<Control>(scene, "news")!).Select(Patch.KeyOf).First(x => x?.StartsWith($"news-{button}", StringComparison.Ordinal) == true)!;
    /// <summary>The highlighted speed. Exactly one must be.</summary>
    private string? ChosenSpeed() => Patch.KeyOf(All().OfType<Act>().Single(x => Patch.KeyOf(x)?.StartsWith("speed-", StringComparison.Ordinal) == true && x.ThemeTypeVariation == "DarkChosen"));
    private bool Has(string key) => All().Any(x => Patch.KeyOf(x) == key);
    private bool IsOff(string key) => Convoy.Find<Act>(scene, key) is not { Disabled: false };
    private bool FocusIn(string key) => scene.GetViewport().GuiGetFocusOwner() is { } owner && Convoy.Find<Control>(scene, key) is { } parent && (owner == parent || parent.IsAncestorOf(owner));

    private static bool IsInSight(Control control)
    {
        var area = control.GetGlobalRect();
        for (var parent = control.GetParent() as Control; parent is not null; parent = parent.GetParent() as Control)
            if (parent is Scroll or Convoy && !parent.GetGlobalRect().Grow(1).Encloses(area)) return false;
        return true;
    }

    /// <summary>What takes a press around a sign is wider than the sign, and the convoy's text may stand on it. The unit tests see to the signs themselves.</summary>
    private static bool IsConvoyOn(Control one, Control other) => Patch.KeyOf(one) == "convoy" && IsBareSign(other);

    /// <summary>A port on a world, whose sign and name the map draws. Neighbours on a large world lie where they lie, until the player comes nearer.</summary>
    private static bool IsBareSign(Control control) => control is Act { Flat: true };

    private static Vector2 On(Sea sea, Maritime.Desk.ChartPoint share) => new Vector2((float)share.X, (float)share.Y) * sea.Size;

    private static readonly int[] TextSizes = [Desktop.Look.OnRail, Desktop.Look.Small, Desktop.Look.Body, Desktop.Look.HeadSize, Desktop.Look.TitleSize];
    /// <summary>Every panel is a sheet. The others are the bars, the note and the line of news on the map, the page before a run and the frame of a picture.</summary>
    private static readonly string[] Surfaces = ["Sheet", "Bar", "Rail", "Note", "News", "Page", "Frame"];

    /// <summary>Nothing may be cut off, too small, or lie over its neighbour.</summary>
    private async Task Look(string name)
    {
        await Frames(3);
        Expect(scene.Size == new Vector2(1280, 720), $"the check runs at 1280×720, not {scene.Size}");
        if (Has("you")) Expect((TextOf("you"), TextOf("here"), Convoy.Find<Act>(scene, "you")!.TooltipText) == (scene.Run!.Top.Nation, scene.Run.Top.Port, scene.Run.Top.You), $"{name}: the bar says who the player is and where");
        // The names of the sample are short.
        if (Desk is not null) foreach (var key in new[] { "you", "here" })
            if (Convoy.Find<Act>(scene, key) is { } act) Expect(act.Size.X >= scene.GetThemeDefaultFont().GetStringSize(act.Text, fontSize: Desktop.Look.Small).X, $"{name}: the bar has room for {act.Text}");
        foreach (var control in All())
        {
            measured++;
            var what = $"{name}: {Patch.KeyOf(control) ?? (control as Label)?.Text ?? control.GetType().Name}";
            var area = control.GetGlobalRect();
            var needs = control.GetCombinedMinimumSize();
            Expect(area.Size.X >= needs.X - 1 && area.Size.Y >= needs.Y - 1, $"{what} has the room it needs, {needs}, not {area.Size}");
            if (control is Label or Act) Expect(control.GetThemeFontSize("font_size") >= (control.ThemeTypeVariation == "RailButton" || control.ThemeTypeVariation == "RailChosen" ? Desktop.Look.OnRail : Desktop.Look.Small), $"{what} is large enough to read");
            if (control is Act) Expect(area.Size.X >= Desktop.Look.Target && area.Size.Y >= Desktop.Look.Target, $"{what} is large enough to click, not {area.Size}");
            if (control is Label or Act { Disabled: false }) Contrast(control, what);
            // Initials in place of a picture are as large as it allows.
            if (control is Label or Act && control.GetParent() is not PictureFrame && control.GetParent()?.GetParent() is not PictureFrame) Expect(TextSizes.Contains(control.GetThemeFontSize("font_size")), $"{what} has one of the sizes of text that the window uses, not {control.GetThemeFontSize("font_size")}");
            if (control is PanelContainer) Expect(Surfaces.Contains((string)control.ThemeTypeVariation) && !control.HasThemeStyleboxOverride("panel"), $"{what} has one of the window's surfaces, not {control.ThemeTypeVariation}");
            if (Patch.KeyOf(control) is "window" or "inbox" or "list" or "yours" or "panel" or "rail")
                Expect(Math.Abs(area.Size.X - (control.OffsetRight - control.OffsetLeft)) < 1, $"{what} keeps its width, not {area.Size.X}");
            // Up to the next scrolling part everything must fit. Beyond it, only the width must.
            for (var parent = control.GetParent() as Control; parent is not null; parent = parent.GetParent() as Control)
            {
                var room = parent.GetGlobalRect().Grow(1);
                if (parent is Scroll)
                {
                    Expect(area.Position.X >= room.Position.X && area.End.X <= room.End.X, $"{what} fits the width of its list");
                    break;
                }
                Expect(room.Encloses(area), $"{what} stays inside {Patch.KeyOf(parent) ?? parent.GetType().Name}, {area} in {room}");
            }
        }
        var signs = All().OfType<Sea>().SelectMany(x => x.GetChildren().OfType<Control>().Where(y => y is not (MapLayer or Ground))).ToList();
        foreach (var (one, other) in signs.SelectMany((x, i) => signs.Skip(i + 1).Select(y => (x, y))))
            Expect((IsBareSign(one) && IsBareSign(other)) || IsConvoyOn(one, other) || IsConvoyOn(other, one) || !one.GetGlobalRect().Intersects(other.GetGlobalRect()), $"{name}: {Patch.KeyOf(one)} and {Patch.KeyOf(other)} lie apart");
        foreach (var drawn in All().OfType<Sea>())
        {
            if (drawn.Ports.IsOnWorld) ExpectFrame(name, drawn);
            if (drawn.Map.Convoy is not { } way) continue;
            var ends = new[] { way.From, way.To }.Where(drawn.Ports.Ports.ContainsKey).Select(x => On(drawn, drawn.Ports.Ports[x])).ToList();
            Expect(drawn.Ports.IsOnWorld || ends.Count == 2, $"{name}: the sample has a place for both ends of the route");
            Expect(drawn.Drawn.Marked.Count == (way.IsAtSea && ends.Count == 2 ? 1 : 0) && drawn.Drawn.Marked.All(x => ends.Contains(x.From) && ends.Contains(x.To) && x.From != x.To), $"{name}: marks the convoy's route while it is at sea");
        }
        if (Desk is { } desk && Convoy.Find<Act>(scene, "convoy") is { } marker && desk.Map.Convoy is { IsAtSea: true } convoy && marker.GetParent() is Sea { Ports.IsOnWorld: false } sea)
        {
            var middle = sea.GetGlobalRect().Position + (On(sea, sea.Ports.Ports[convoy.From]) + On(sea, sea.Ports.Ports[convoy.To])) / 2;
            Expect(marker.GetGlobalRect().GetCenter().DistanceTo(middle) < 2, $"{name}: the convoy stands at the middle of its route");
        }
        // Whatever was opened last must lie on top. The pointer finds what covers it.
        var top = Convoy.Find<Control>(scene, "dialog") ?? Convoy.Find<Control>(scene, "window") ?? Convoy.Find<Control>(scene, "inbox") ?? Convoy.Find<Control>(scene, "list") ?? Convoy.Find<Control>(scene, "panel") ?? scene;
        foreach (var button in Convoy.All(top).OfType<Act>().Where(x => IsInSight(x) && !IsBareSign(x)).ToList())
        {
            Push(new InputEventMouseMotion { Position = button.GetGlobalRect().GetCenter() });
            Expect(scene.GetViewport().GuiGetHoveredControl() == button, $"{name}: nothing covers {Patch.KeyOf(button)}");
        }
        if (pictures is null || DisplayServer.GetName() == "headless") return;
        await scene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var saved = scene.GetViewport().GetTexture().GetImage().SavePng(Path.Combine(pictures, $"{(byKeyboard ? "k" : "m")}-{name}.png"));
        Expect(saved == Error.Ok, $"saves the picture {name}");
    }

    /// <summary>On a world the map is the window, and what counts as seen is not covered.</summary>
    private void ExpectFrame(string name, Sea sea)
    {
        Expect(sea.GetGlobalRect() == scene.GetGlobalRect(), $"{name}: the map fills the window whatever is open, not {sea.GetGlobalRect()}");
        var (upper, lower) = (sea.Ports.At(0, Convoy.BarHeight), sea.Ports.At(sea.Size.X, sea.Size.Y));
        Expect(upper.Y >= -1e-6 && lower.Y <= sea.Ports.World!.Height + 1e-6 && lower.X - upper.X <= Maritime.Desk.WorldChart.Turn + 1e-6, $"{name}: the world fills the map, and nothing is on it twice");
        if (Has("window")) return;
        var free = sea.View.Free;
        Expect(free.Size.X >= 500, $"{name}: {free.Size.X} of the map stay free");
        var sheets = All().Where(x => Patch.KeyOf(x) is "rail" or "bar" or "yours" or "list" or "inbox" or "panel" or "world-info" or "news").ToList();
        foreach (var sheet in sheets.Where(x => Patch.KeyOf(x) is not ("world-info" or "news")))
            Expect(!sheet.GetGlobalRect().Intersects(free), $"{name}: {Patch.KeyOf(sheet)} leaves the free part alone");
        if (Convoy.Find<Control>(scene, "map-note") is { } note) Expect(!sheets.Any(x => x.GetGlobalRect().Intersects(note.GetGlobalRect())), $"{name}: nothing covers the note");
        foreach (var port in sea.Names!.Ports)
        {
            var at = On(sea, sea.Ports.Ports[port.Station.Id]);
            var box = new Rect2((float)port.Box.X, (float)port.Box.Y, (float)port.Box.Width, (float)port.Box.Height);
            foreach (var sheet in sheets.Select(x => (Key: Patch.KeyOf(x), Area: x.GetGlobalRect().Grow(-0.5f))))
                Expect(!sheet.Area.HasPoint(at) && !sheet.Area.Intersects(box), $"{name}: {sheet.Key} does not cover {port.Station.Name}");
        }
    }

    /// <summary>Text needs 4.5 to 1 against what lies behind it, and the outline of the focus 3 to 1.</summary>
    private static void Contrast(Control control, string what)
    {
        var around = Behind(control.GetParent());
        var own = control is Act act ? ((StyleBoxFlat)act.GetThemeStylebox("normal")).BgColor : around;
        Expect(Desktop.Look.Ratio(control.GetThemeColor("font_color"), own) >= 4.5, $"{what} stands out from what is behind it");
        if (control.FocusMode != Control.FocusModeEnum.All) return;
        var focus = (StyleBoxFlat)control.GetThemeStylebox("focus");
        Expect(focus.BorderWidthTop >= 2 && focus.BorderColor.A == 1 && Desktop.Look.Ratio(focus.BorderColor, around) >= 3, $"{what} shows its focus");

        static Color Behind(Node? parent) => parent switch
        {
            Act row => ((StyleBoxFlat)row.GetThemeStylebox("normal")).BgColor,
            PanelContainer panel => ((StyleBoxFlat)panel.GetThemeStylebox("panel")).BgColor,
            Sea or null => Desktop.Look.Water,
            _ => Behind(parent.GetParent())
        };
    }

    private async Task Until(Func<bool> done)
    {
        while (!done()) await Frames(1);
    }

    private async Task Frames(int count)
    {
        for (var i = 0; i < count; i++) await scene.ToSignal(scene.GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void Expect(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException($"Failed: {what}.");
    }
}
