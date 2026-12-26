using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>What each screen looks like. The other half of the class decides what is open.</summary>
public partial class Convoy
{
    private Control StartPage() => new PanelContainer { ThemeTypeVariation = "Page" }.Keyed("page").At(0, 0, 1, 1).With(new VBoxContainer().With(
        // The first focus. Enter pressed once too often on the way here must not start a run.
        Say("World and convoy", "Title", wraps: false).Focusable("title").Narrow(),
        Row(Press("world-open", "World map", ShowWorld, isOff: globe is null), Say(worldProblem is null ? $"Look around. Nothing can be ordered there yet. {worldNote}" : $"The world file cannot be used. {worldProblem}")),
        Say("The convoy", "Heading"),
        Say(introduction),
        Say($"Start from {startClock}, paused", "Heading"),
        Row(Press("calm", "Calm passage", () => Begin(() => Maritime.Desk.Desk.Open(demonstration, Store, RunKind.Calm))),
            Press("interrupted", "Interrupted passage", () => Begin(() => Maritime.Desk.Desk.Open(demonstration, Store, RunKind.Interrupted)))),
        Say("Go on with a save", "Heading"),
        Row(Press("resume", "Resume the last save", () => Begin(() => Maritime.Desk.Desk.Resume(demonstration, Store)), isOff: !canResume), Say(resumeText ?? "")),
        canResumePrevious ? Press("resume-previous", "Resume the save before it", () => Begin(() => Maritime.Desk.Desk.Resume(demonstration, Store, previous: true))).Narrow() : null,
        Say("Finished runs", "Heading"),
        Row(Press("compare", "Compare finished runs", ShowComparison, isOff: finished.Count == 0), Say(finished.Count == 0 ? "None yet. Play a run to its end." : $"{finished.Count} of at most 3 are kept.")),
        message is null ? null : Say(message, "Warning")));

    private Control RunPage()
    {
        var body = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true }.Keyed("body");
        var hasNews = urgent.Count > 0 || news is not null;
        var top = hasNews ? NewsHeight + 4 : 0;
        var height = Size.Y - BarHeight - top;
        body.With(showsWorld ? WorldView() : MapView(), Rail(top), PanelView(top, height), view.HasInbox ? InboxView(top, height) : null, view.List is { } kind ? ListView(kind, top, height) : null, view.Window is { } window ? WindowView(window, top, height) : null, hasNews ? NewsLine() : null);
        var page = new VBoxContainer().Keyed("page").At(0, 0, 1, 1).With(Bar(), body);
        page.AddThemeConstantOverride("separation", 0);
        if (dialog != Dialog.None) page.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        return page;
    }

    /// <summary>Another target is another button, so that a held click cannot open what it was not meant for.</summary>
    internal static string NextKey(Link link) => $"next-{link.Place}-{link.Id}";

    private Control Bar()
    {
        var bar = Desk!.Top;
        var speeds = Enumerable.Range(0, Speeds.Length).Select(index => Press($"speed-{index}", $"{Speeds[index].Name} ({(index == 0 ? "P" : $"{index}")})",
            () => SetSpeed(index), index == speed ? "DarkChosen" : "Dark", isOff: index > 0 && Desk.IsFinished));
        return new PanelContainer { ThemeTypeVariation = "Bar", CustomMinimumSize = new(0, BarHeight) }.Keyed("bar").With(new VBoxContainer().With(
            Row([Press("you", bar.You, () => ToggleList(ListKind.Nation), "Dark"),
                Press("here", bar.Here, () => Follow(bar.HereLink!), "Dark", isOff: bar.HereLink is null),
                Fixed(Say(bar.Clock, "Clock", wraps: false), 170), Fixed(Say(speed == 0 ? "❚❚ PAUSED" : $"▶ {Speeds[speed].Name}", "OnDark", wraps: false), 100), .. speeds,
                new Control().Wide(),
                Press("save", OS.GetName() == "macOS" ? "Save (Cmd+S)" : "Save (Ctrl+S)", Save, "Dark")]),
            Row(Press("inbox-button", $"Inbox (I) · {bar.NewItems} new", ToggleInbox, view.HasInbox ? "DarkChosen" : "Dark"),
                Press("orders-button", $"Orders (O) · {bar.Orders}", () => Toggle(Window.Orders), Chosen(Window.Orders)),
                Press("promises-button", $"Promises (R) · {bar.OpenPromises}", () => Toggle(Window.Promises), Chosen(Window.Promises)),
                Press("journal-button", "Journal (J)", () => Toggle(Window.Journal), Chosen(Window.Journal)),
                Press("world-button", "World (M)", ToggleWorld, showsWorld ? "DarkChosen" : "Dark", isOff: globe is null),
                Desk.IsFinished ? Press("compare-now", "The run is finished. Compare runs", ShowComparison, "Dark")
                    : bar.Next is null ? null : Press(NextKey(bar.NextLink!), bar.Next, () => Follow(bar.NextLink!), "Dark"),
                new Control().Wide(),
                Press("menu", "Menu", LeaveRun, "Dark"))));

        string Chosen(Window window) => view.Window == window ? "DarkChosen" : "Dark";
    }

    /// <summary>The four lists. Always there, so that a list is one press away whatever else is open.</summary>
    private Control Rail(float top)
    {
        var rail = new VBoxContainer().With(new[] { (ListKind.Nation, "N"), (ListKind.Fleets, "F"), (ListKind.Ships, "H"), (ListKind.Stations, "T") }.Select(x =>
            Press($"list-{x.Item1}", $"{x.Item1} ({x.Item2})\n{Desk!.List(x.Item1).Count}", () => ToggleList(x.Item1), view.List == x.Item1 ? "DarkChosen" : "Dark").Sized(Look.Small)));
        return new PanelContainer { ThemeTypeVariation = "Rail" }.Keyed("rail").At(0, 0, 0, 1, 0, top, RailWidth, 0).With(rail);
    }

    private Control ListView(ListKind kind, float top, float height)
    {
        var list = new VBoxContainer().Wide();
        foreach (var row in Desk!.List(kind))
        {
            var isOpen = openRow == row.Id;
            list.AddChild(Item($"row-{row.Id}", () =>
            {
                openRow = isOpen ? null : row.Id;
                Refresh();
            }, $"{(isOpen ? "▾" : "▸")} {row.Title}", row.Text));
            if (!isOpen) continue;
            list.AddChild(new HFlowContainer().Keyed($"acts-{row.Id}").With(row.Actions.Select((x, index) =>
                Press($"act-{row.Id}-{index}", x.Label, () => Follow(x.Link!), isOff: x.Link is null))));
            foreach (var action in row.Actions.Where(x => x.Why is not null)) list.AddChild(Say(action.Why!, "Quiet"));
        }
        var sheet = Sheet("list", kind == ListKind.Nation ? "Nations" : kind.ToString(), height, list).At(0, 0, 0, 0, RailWidth, top, RailWidth + InboxWidth, top);
        // The instruction window lies over it.
        if (view.Window == Window.Decision) sheet.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        return sheet;
    }

    private Control MapView()
    {
        var map = Desk!.Map;
        var sea = new Sea().Keyed("sea").At(0, 0, 1, 1, RailWidth, toX: view.Panel is null ? 0 : -PanelWidth);
        sea.Show(map);
        // What lies under a window or the inbox cannot be reached with Tab.
        if (view.Window is not null || view.HasSide) sea.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        foreach (var station in map.Stations)
        {
            var place = Sea.PlaceOf(station.Id);
            var text = station.Name + (station.IsYours ? $"\n{station.Commander} · {station.Fuel} t fuel\n{station.ShipsInPort} in port" : $"\n{station.Government}");
            var button = Press($"station-{station.Id}", text, () => Follow(new(Place.Station, station.Id, station.Name)), "OnMap").At(place.X, place.Y, place.X, place.Y);
            // Beside or above the sign, where no route runs.
            if (station.Id == "st-b1") (button.GrowHorizontal, button.GrowVertical, button.OffsetLeft, button.OffsetRight) = (GrowDirection.Begin, GrowDirection.Both, -24, -24);
            else if (station.Id.StartsWith("st-c", StringComparison.Ordinal)) (button.GrowHorizontal, button.OffsetTop, button.OffsetBottom) = (GrowDirection.Both, 24, 24);
            else (button.GrowHorizontal, button.GrowVertical, button.OffsetTop, button.OffsetBottom) = (GrowDirection.Both, GrowDirection.Begin, -24, -24);
            sea.AddChild(button);
        }
        var convoy = map.Convoy;
        var (from, to) = (Sea.PlaceOf(convoy.From), Sea.PlaceOf(convoy.To));
        // At sea it stands at the middle of the route, because nobody has told the leader where it is.
        var at = convoy.Port is { } port ? Sea.PlaceOf(port) : (from + to) / 2;
        var marker = Press("convoy", $"{convoy.Name} · {convoy.Status}" + (convoy.Escorts > 0 ? $"\n{convoy.Escorts} escort{(convoy.Escorts == 1 ? "" : "s")}" : ""),
            () => Follow(new(Place.Convoy, convoy.Id, convoy.Name)), "Dark").At(at.X, at.Y, at.X, at.Y);
        if (convoy.IsAtSea) (marker.GrowHorizontal, marker.GrowVertical) = (GrowDirection.Both, GrowDirection.Both);
        else
        {
            // Below the station, towards the middle of the drawing.
            var side = at.X < 0.5f ? 22 : -22;
            marker.GrowHorizontal = side > 0 ? GrowDirection.End : GrowDirection.Begin;
            (marker.OffsetLeft, marker.OffsetRight, marker.OffsetTop, marker.OffsetBottom) = (side, side, 14, 14);
        }
        sea.AddChild(marker);
        var key = map.Stations.GroupBy(x => x.Mark).Select(x => $"{x.Key} {x.First().Government}{(x.First().IsYours ? ", yours" : "")}");
        sea.AddChild(Row(Say(string.Join("     ", key) + "    ", "OnDark", wraps: false), new RouteSign(), Say("route with your convoy", "OnDark", wraps: false))
            .Keyed("legend").At(0, 1, 0, 1, 12, -30, 12, -6));
        return sea;
    }

    private Control? PanelView(float top, float height)
    {
        if (view.Panel is not { } link || Desk!.Panel(link.Place, link.Id) is not { } panel) return null;
        var actions = new HFlowContainer().With(panel.Links.Select(x => Press($"panel-link-{x.Place}-{x.Id}", x.Text, () => Follow(x))));
        if (panel.CanInstruct) actions.AddChild(Press("instruct", "Instruct this office", OpenDecision));
        var sheet = Sheet("panel", panel.Title, height, panel.Portrait is { } portrait ? OfficerView(panel, portrait) : Fields(panel.Lines), actions).At(1, 0, 1, 0, -PanelWidth, top, 0, top);
        // Reachable only where no window lies over it.
        if (view.Window is Window.Decision || (view.Window is not null && view.HasSide)) sheet.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        return sheet;
    }

    private Control InboxView(float top, float height)
    {
        var list = new VBoxContainer().Wide();
        foreach (var group in Desk!.Inbox)
        {
            list.AddChild(Say(group.Title, "Heading").Keyed($"group-{group.Title}"));
            foreach (var item in group.Items)
            {
                var mark = item.Mark switch { "NEW" => "● NEW", "DONE" => "✓ DONE", "read" => "read", _ => $"! {item.Mark}" };
                list.AddChild(Item($"item-{item.Key}", () => Follow(item.Target), $"{mark}   {item.Subject}", $"From {item.From}", item.Times, item.Default));
            }
        }
        var sheet = Sheet("inbox", "Inbox", height, list).At(0, 0, 0, 0, RailWidth, top, RailWidth + InboxWidth, top);
        // The instruction window lies over it.
        if (view.Window == Window.Decision) sheet.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        return sheet;
    }

    private Control WindowView(Window window, float top, float height)
    {
        var (title, width, content) = window switch
        {
            Window.Decision => (Desk!.Decision.Title, 1000, DecisionView(height)),
            Window.Reading => ReadingView(Desk!.Read(view.Id)),
            Window.Journal => ReadingView(Desk!.Journal),
            Window.Orders => ("Orders", 760, OrdersView()),
            Window.Order => ("Order", 760, OrderView()),
            _ => ("Promises", 760, PromisesView())
        };
        // Beside the inbox or a list if one is open, else beside the side panel.
        var left = window == Window.Decision ? 140 : view.HasSide ? RailWidth + InboxWidth + 2 : RailWidth + 4;
        return Sheet("window", title, height - 8, [.. content]).At(0, 0, 0, 0, left, top + 4, left + width, top + 4);
    }

    private (string, int, List<Control>) ReadingView(Reading? reading)
    {
        if (reading is null) return ("Nothing to read", 760, [Say("This item is not in the inbox.")]);
        var content = new List<Control> { Say(reading.Times, "Quiet"), Say(reading.Body.TrimEnd(), "Mono", wraps: false).Keyed("body-text") };
        if (reading.Note is { } note) content.Add(Say(note, "Heading"));
        foreach (var answer in reading.Answers)
            content.Add(Row(Fixed(Press($"answer-{answer.Answer}", answer.Label, () => Reply(answer.Answer)), 110), Say(answer.Meaning)));
        content.Add(new HFlowContainer().With(reading.Links.Select(x => Press($"link-{x.Place}-{x.Id}", x.Text, () => Follow(x)))));
        return (reading.Title, 760, content);
    }

    private void Reply(LetterAnswer answer)
    {
        var result = Desk!.Answer(view.Id, answer);
        if (!result.IsQueued) Answer($"The answer was not taken. Nothing changed. ({result.Rejection})", isFailure: true);
        Refresh();
    }

    private List<Control> OrdersView()
    {
        var orders = Desk!.Orders;
        if (orders.Count == 0) return [Say("You have given no order yet."), InstructButton()];
        return [.. orders.Select(x => Item($"order-{x.Key}", () => Go(view with { Window = Window.Order, Id = x.Key }),
            $"{x.State}   {x.What}", $"Given {x.Given} through {x.Through} · {x.Since}", $"Decided by: {x.DecidedBy}")), InstructButton()];
    }

    private List<Control> OrderView()
    {
        if (Desk!.Orders.FirstOrDefault(x => x.Key == view.Id) is not { } order) return [Say("There is no such order.")];
        var lines = order.Refusal ?? [new("Ordered", order.What), new("Given", $"{order.Given}, through {order.Through}"), new("Since", order.Since), new("Decided by", order.DecidedBy)];
        return [Say(order.State, order.Refusal is null ? "Heading" : "Warning"), Fields(lines), InstructButton()];
    }

    private Act InstructButton() => Press("instruct-fleet", "Instruct the fleet", OpenDecision, isOff: Desk!.IsFinished).Narrow();

    private List<Control> PromisesView() => [.. Desk!.Promises.Select(x => Item($"promise-{x.Id}", () => Follow(x.Link),
        $"{x.State}   To {x.To}: {x.What}", $"Due {x.Due}{(x.Left == "" ? "" : $" ({x.Left})")}", x.Detail))];

    private List<Control> DecisionView(float height)
    {
        if (Desk!.IsFinished) return [Say("The run is over. Nothing can be ordered any more.", "Heading")];
        var decision = Desk.Decision;
        var isSingle = view.Id != "";
        var onlyShip = view.Id is "" or AnyShip ? null : view.Id;
        var singles = Desk.Ships.Where(x => onlyShip is null || x.Ship == onlyShip).SelectMany(ship => ship.Destinations.Select(to => (Key: $"{ship.Ship}:{to.Station}", ship.Ship, to.Station))).ToList();
        var sails = decision.Choices.Select((x, index) => (Key: $"convoy-{index}", Choice: x)).ToList();
        var kind = Row(Kind("Sail the convoy", false), Kind("Send one ship", true));
        var options = new VBoxContainer().Wide();
        Choice? chosen = null;
        Func<Submission>? give = null;
        if (!isSingle)
        {
            foreach (var (key, option) in sails)
            {
                options.AddChild(Pick(key, option.Title + (option.IsDefault ? "   DEFAULT" : "")));
                options.AddChild(Effects(option));
                if (key == choice) (chosen, give) = (option, () => Desk.InstructConvoy(option.Escorts));
            }
            if (sails.Count == 0) options.AddChild(Say(decision.When));
        }
        else
        {
            foreach (var (key, ship, station) in singles)
            {
                var option = Desk.Ship(ship, station)!;
                options.AddChild(Pick(key, option.Title));
                if (key != choice) continue;
                options.AddChild(Effects(option));
                (chosen, give) = (option, () => Desk.InstructShip(ship, station));
            }
            if (singles.Count == 0) options.AddChild(Say(onlyShip is null ? "No ship of the fleet is in port." : "The ship is not in port any more."));
        }
        var background = new VBoxContainer().Wide();
        foreach (var section in decision.Background) background.With(Say(section.Title, "Heading"), Fields(section.Lines, 72));
        var room = height - 218;
        var left = new VBoxContainer().With(Say("Background. This column scrolls.", "Quiet", wraps: false),
            new Scroll { Highest = room - 26, CustomMinimumSize = new(410, 0) }.Keyed("background").With(background));
        var right = new Scroll { Highest = room }.Keyed("options").Wide().With(options);
        return
        [
            Say(decision.When + (decision.Default is null ? "" : $"\n{decision.Default}")), kind,
            new HBoxContainer().With(left, right),
            Row(Say(decision.TakesEffect == "" ? $"Takes effect one minute after you confirm." : decision.TakesEffect).Wide(),
                Press("confirm", "Confirm the instruction", () => Confirm(chosen!, give!), isOff: chosen is null))
        ];

        Act Kind(string text, bool single) => Press(single ? "kind-ship" : "kind-convoy", $"{(isSingle == single ? "●" : "○")} {text}", () =>
        {
            (choice, view) = (null, view with { Id = single ? AnyShip : "" });
            Refresh();
        }, isSingle == single ? "Chosen" : "Button");

        Act Pick(string key, string text) => Press($"pick-{key}", $"{(key == choice ? "●" : "○")} {text}", () =>
        {
            choice = key;
            Refresh();
        }, key == choice ? "Chosen" : "Button", wraps: true);

        Control Effects(Choice option) => new VBoxContainer().With(option.Warning is null ? null : Say(option.Warning, "Warning"), Fields(option.Effects)).Wide();
    }

    private void Confirm(Choice chosen, Func<Submission> give)
    {
        var result = give();
        if (result.IsQueued) Answer("Instruction given. It takes effect in the next minute.");
        else Answer($"The instruction was not taken. {chosen.Warning ?? $"({result.Rejection})"}", isFailure: true);
        choice = null;
        Back();
    }

    private Control NewsLine()
    {
        var shown = Shown!;
        var waiting = urgent.Count(x => x != shown);
        var text = shown.Notice.Text + (shown.Others > 0 ? $". And {shown.Others} more in the inbox." : waiting > 0 ? $" ({waiting} more)" : "");
        var line = Say(text, wraps: false);
        line.TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis;
        return new PanelContainer { ThemeTypeVariation = "News" }.Keyed("news").At(0, 0, 1, 0, toY: NewsHeight).With(Row(line,
            shown.Notice.Link is { } link ? Press($"news-open-{shown.Number}", "Open", () =>
            {
                news = null;
                Follow(link);
                // Its target may be open already.
                Refresh();
            }) : null,
            Press($"news-dismiss-{shown.Number}", "Dismiss", () =>
            {
                if (!urgent.Remove(shown)) news = null;
                Refresh();
                // The player goes through them one by one.
                if (Shown is { } next) Focus($"news-dismiss-{next.Number}");
            })));
    }

    /// <summary>The open dialog over everything else, or nothing.</summary>
    private Control[] DialogPage()
    {
        if (dialog == Dialog.None) return [];
        var content = new VBoxContainer();
        if (dialog == Dialog.Question)
        {
            var text = new ProvenLabel { Text = question!.Text, AutowrapMode = TextServer.AutowrapMode.WordSmart }.Keyed("question");
            content.With(Say("Go on without an instruction?", "Title"), text, Row(Press("decide", "Decide now", () =>
            {
                EndDialog();
                OpenDecision();
            }), Press("let-stand", "Go on. This is my choice", AcceptPlan), Press("wait", "Stay paused (Esc)", EndDialog)));
        }
        else
            content.With(Say("Leave this run?", "Title"), Say(Desk!.IsFinished ? "This run is finished, but it could not be stored for later comparison. It is lost if you leave."
                    : "Your last save is kept. What happened since then is lost."),
                Row(Press("stay", "Stay (Esc)", EndDialog), Press("leave", "Leave without saving", () =>
                {
                    if (isQuitting) Quit();
                    else GoToStart();
                })));
        content.CustomMinimumSize = new(620, 0);
        var sheet = new PanelContainer { ThemeTypeVariation = "Sheet" }.Keyed("dialog").With(content);
        return [new ColorRect { Color = new(0, 0, 0, 0.55f) }.Keyed("shade").At(0, 0, 1, 1).With(new CenterContainer().At(0, 0, 1, 1).With(sheet))];
    }

    private Control ComparisonPage()
    {
        const int most = 3;
        var grid = new GridContainer { Columns = most + 1 }.Wide();
        grid.AddChild(Fixed(Say("", wraps: false), 150));
        for (var index = 0; index < most; index++)
            grid.AddChild(Say(index >= finished.Count ? "Not played" : (index == 0 ? Desk is null ? "Latest run: " : "This run: " : "Earlier run: ") + finished[index].Heading, "Heading"));
        for (var row = 0; row < finished[0].Rows.Count; row++)
        {
            var texts = finished.Select(x => x.Rows[row].Text).ToList();
            var differs = texts.Distinct().Count() > 1;
            grid.AddChild(Say((differs ? "≠ " : "") + finished[0].Rows[row].Label, differs ? "Label" : "Quiet", wraps: false));
            for (var index = 0; index < most; index++) grid.AddChild(Say(index < texts.Count ? texts[index] : ""));
        }
        var page = new PanelContainer { ThemeTypeVariation = "Page" }.Keyed("page").At(0, 0, 1, 1).With(new VBoxContainer().With(
            Say(Desk is null ? "Runs from the same save, at their end" : "The run is over", "Title"),
            message is null ? null : Say(message, "Warning"),
            Scrolled("comparison", Size.Y - 170, new VBoxContainer().Wide().With(EndingPart(), grid)),
            Say("≠ marks a line in which the runs differ.", "Quiet"),
            Row(Desk is null ? null : Press("reports", "Open this run's reports", () =>
            {
                screen = Screen.Run;
                view = Nothing;
                earlier.Clear();
                ToggleInbox();
            }), Press("again", "Play again from the save", LeaveRun), Press("close", "Close (Esc)", Close))));
        if (dialog != Dialog.None) page.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        return page;
    }

    /// <summary>The answer to "who decided, and what did it cost", before any table.</summary>
    private Control? EndingPart()
    {
        if (Desk?.Ending is not { } lines) return null;
        var rows = new GridContainer { Columns = 2 }.Keyed("ending").Wide();
        foreach (var line in lines)
        {
            rows.AddChild(Fixed(Say(line.Label, "Label", wraps: false), 150));
            rows.AddChild(Say(line.Text));
        }
        return new VBoxContainer().Wide().With(Say("What you decided, and what it cost", "Heading"), rows, new HSeparator(),
            Say("Runs from the same save, at their end", "Heading"));
    }

    // Parts

    private Control Sheet(string key, string title, float height, params Control[] content)
    {
        // Esc goes back, which is not always the same.
        var close = Press($"close-{key}", ClosesWithEsc(key) ? "Close (Esc)" : "Close", () => CloseSheet(key));
        var scroll = Scrolled($"{key}-scroll", height - 70, new VBoxContainer().Wide().With(content));
        // A scrolling part inside it follows the focus itself.
        scroll.FollowFocus = !All(scroll).OfType<Scroll>().Any();
        return new PanelContainer { ThemeTypeVariation = "Sheet" }.Keyed(key).With(new VBoxContainer().With(
            Row(Say(title, "Title"), close), scroll));
    }

    private static Scroll Scrolled(string key, float highest, Control content) => new Scroll { Highest = highest }.Keyed(key).Wide().With(content);

    private static HBoxContainer Row(params IEnumerable<Control?> children) => new HBoxContainer().With(children);

    private static T Fixed<T>(T control, float width) where T : Control
    {
        control.CustomMinimumSize = new(width, control.CustomMinimumSize.Y);
        control.SizeFlagsHorizontal = SizeFlags.Fill;
        return control;
    }
}

internal static class Parts
{
    public static T Narrow<T>(this T control) where T : Control
    {
        control.SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin;
        return control;
    }
}
