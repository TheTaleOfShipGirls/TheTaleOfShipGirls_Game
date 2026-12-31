using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>
/// The convoy sample as its leader plays it. It draws what the desk hands out and sends input back. It knows the
/// speed and what is open, and nothing about the campaign. See ADR-0008.
/// </summary>
public partial class Convoy : Control
{
    internal const float NewsHeight = 38;
    private const double NewsSeconds = 6;
    private static readonly (string Name, int Rate)[] Speeds = [("Pause", 0), ("Slow", 5), ("Normal", 30), ("Fast", 120), ("Fastest", 2 * (int)SimTime.MinutesPerDay)];

    /// <summary>The last one is for a scenario that is only looked at. It would pass over the decision and the letters of the convoy.</summary>
    private int SpeedCount => Watch is null ? Speeds.Length - 1 : Speeds.Length;

    private enum Screen { Start, Run, Comparison, World, Notices }
    internal enum Window { Decision, Reading, Orders, Order, Promises, Journal }
    private enum Dialog { None, Question, Leave, Replace }

    /// <summary>What is open beside the map.</summary>
    /// <param name="Id">What the window is about. For an instruction: a ship, any one ship, or nothing for the convoy.</param>
    /// <param name="List">Opens where the inbox does, so only one of them is open.</param>
    private sealed record View(Link? Panel, bool HasInbox, Window? Window, string Id, ListKind? List = null)
    {
        public bool HasSide => HasInbox || List is not null;
    }

    private const string AnyShip = "*";
    private static readonly View Nothing = new(null, false, null, "");
    private readonly Stack<(View View, string? Focus)> earlier = [];
    /// <summary>One line below the bar. The number tells two lines with the same text apart.</summary>
    private sealed record News(int Number, Notice Notice, int Others = 0, bool IsAnswer = false);

    private readonly List<News> urgent = [];
    private Demonstration demonstration = null!;
    private Screen screen;
    private View view = Nothing;
    private Dialog dialog;
    private string? beforeDialog;
    /// <summary>What follows the save that the player is asked about.</summary>
    private Action? afterSave;
    private Question? question;
    private int speed, lastSpeed = 2;
    /// <summary>The row of a list that shows its actions.</summary>
    private string? openRow;
    private string? choice, message, resumeText;
    private string introduction = "", startClock = "";
    private bool isQuitting, isStored, canResume, canResumePrevious;
    private IReadOnlyList<Column> finished = [];
    private News? news;
    private int told;
    private string? panelOpener;
    private double newsLeft;
    private int unsettled;

    internal ICampaignStore Store { get; set; } = null!;
    /// <summary>The older days of saves of a player's own scenario.</summary>
    internal IHistoryArchive Archive { get; set; } = null!;
    internal Desk.Desk? Desk { get; private set; }
    internal Pacer Pacer { get; } = new();
    internal Pictures Pictures { get; set; } = new(null);

    /// <summary>Longer than a double click takes, so its second half does not answer a question nobody could read.</summary>
    internal const double QuestionTime = 0.6;

    /// <summary>For how many seconds the question before closing has been open.</summary>
    internal double AskedFor { get; set; }

    /// <summary>The check counts here in place of ending the program, because it has to go on.</summary>
    internal Action? QuitInstead { get; set; }

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs();
        if (args is [Harbor.Argument, ..])
        {
            // An exported app takes no scene on its command line.
            SetProcess(false);
            GetTree().CallDeferred(SceneTree.MethodName.ChangeSceneToFile, "res://Harbor.tscn");
            return;
        }
        // Options come last, so that a check can be given another world or folder too.
        var options = new Dictionary<string, string>();
        while (args is [.., (WorldOption or Pictures.Option or ScenarioOption or GovernmentOption) and var option, var value] && options.TryAdd(option, value)) args = args[..^2];
        string? Named(string option, string variable) => options.GetValueOrDefault(option) ?? (System.Environment.GetEnvironmentVariable(variable) is { Length: > 0 } set ? set : null);
        var path = Named(WorldOption, WorldVariable);
        Pictures = new(Named(Pictures.Option, Pictures.Variable));
        // A check has a world and a scenario of its own.
        string? Own(string file) => args.Length == 0 ? ProjectSettings.GlobalizePath(file) : null;
        LoadWorld(path, Own(OwnWorld));
        // A scenario looks for its save, so the store comes first.
        Store = new FileCampaignStore(ProjectSettings.GlobalizePath("user://saves"));
        Archive = new FileHistoryArchive(ProjectSettings.GlobalizePath("user://saves/history"));
        LoadScenario(Named(ScenarioOption, ScenarioVariable), Named(GovernmentOption, GovernmentVariable), Own(OwnScenario));
        using (var input = Resource("convoy.json")) demonstration = Demonstration.Convoy(new JsonScenarioSource(allowFixture: true).Load(input), Bytes("convoy-start.json"));
        var first = Maritime.Desk.Desk.Open(demonstration, Store, RunKind.Calm);
        (introduction, startClock) = (first.Introduction, first.Top.Clock);
        Theme = Look.Theme();
        RenderingServer.SetDefaultClearColor(Water);
        GetTree().AutoAcceptQuit = false;
        FitToScreen();
        Resized += Refresh;
        GoToStart();
        GD.Print("CONVOY_SCENE_OK");
        if (args is ["--convoy-check", ..]) ConvoyCheck.Run(this, args.ElementAtOrDefault(1));
        else if (args is ["--world-check", ..]) ConvoyCheck.Run(this, args.ElementAtOrDefault(1), world: true);
        else if (args is [NoticesOption, var file]) WriteNotices(file);
        else if (args.Length > 0) ConvoyCheck.Fail(this, "Unknown arguments.");
    }

    public override void _Process(double delta)
    {
        ShowLoaded();
        if (unsettled > 0)
        {
            unsettled--;
            ShowFocus();
        }
        AskedFor += delta;
        if (screen != Screen.Run || Run is null) return;
        if (HasNewCovers()) Refresh();
        if (news is not null && (newsLeft -= delta) <= 0)
        {
            news = null;
            Refresh();
        }
        // The pacer stands while a dialog is open.
        var minutes = Pacer.Take(delta);
        if (minutes > 0) Step(minutes);
    }

    /// <summary>
    /// Closing the window ends a run like the menu does, so it asks first. Closing it again goes through once the
    /// question could be seen.
    /// </summary>
    public override void _Notification(int what)
    {
        if (what != NotificationWMCloseRequest || !IsNodeReady()) return;
        var isAsked = dialog == Dialog.Leave && isQuitting;
        if (HasNothingToLose || (isAsked && AskedFor >= QuestionTime))
        {
            Quit();
            return;
        }
        if (isAsked) return;
        (isQuitting, AskedFor) = (true, 0);
        Ask(Dialog.Leave);
    }

    private void Quit()
    {
        if (QuitInstead is null) GetTree().Quit();
        else QuitInstead();
    }

    /// <summary>Nothing is lost by leaving a finished run that was stored.</summary>
    private bool HasNothingToLose => Desk is not null ? Desk.IsFinished && isStored : Watch is not { CanSave: true, HasUnsaved: true };

    private bool CanSave => Desk is not null || Watch is { CanSave: true };

    private void LeaveRun()
    {
        if (HasNothingToLose) GoToStart();
        else Ask(Dialog.Leave);
    }

    internal void Step(long minutes)
    {
        Tell(Run!.Advance(minutes));
        if (Desk is { IsFinished: true }) Finish();
        else if (Pacer.Rate > 0 && Desk?.Question is not null) AskFirst();
        else Refresh();
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false } key) return;
        if (key.Keycode == Key.Escape)
        {
            Back();
            GetViewport().SetInputAsHandled();
            return;
        }
        if (screen != Screen.Run || dialog != Dialog.None) return;
        if (key.IsCommandOrControlPressed())
        {
            if (key.Keycode == Key.S && CanSave) SaveThen();
            return;
        }
        if (key.AltPressed || key.CtrlPressed || key.MetaPressed) return;
        // By position, because the digit row gives other signs on some keyboards. Some keyboards on a screen give no position.
        var digit = (key.PhysicalKeycode == Key.None ? key.Keycode : key.PhysicalKeycode) switch { Key.Key1 or Key.Kp1 => 1, Key.Key2 or Key.Kp2 => 2, Key.Key3 or Key.Kp3 => 3, Key.Key4 or Key.Kp4 => 4, _ => 0 };
        if (digit > 0)
        {
            SetSpeed(digit);
            return;
        }
        switch (key.Keycode)
        {
            case Key.P: SetSpeed((goesOnAt ?? speed) == 0 ? lastSpeed : 0); break;
            case Key.I when Desk is not null: ToggleInbox(); break;
            case Key.O when Desk is not null || Run!.HasCargo: Toggle(Window.Orders); break;
            case Key.R when Desk is not null: Toggle(Window.Promises); break;
            case Key.J when Desk is not null: Toggle(Window.Journal); break;
            case Key.N: ToggleList(ListKind.Nation); break;
            case Key.Q: ToggleYours(); break;
            case Key.F or Key.H or Key.T: OpenYours(key.Keycode switch { Key.F => ListKind.Fleets, Key.H => ListKind.Ships, _ => ListKind.Stations }); break;
            case Key.C when Run!.HasCargo: ToggleList(ListKind.Cargo); break;
            case Key.M: ShowWhole(); break;
            case Key.V when LiesOnWorld: ToggleColours(); break;
            case Key.G: OpenNews(); break;
            case Key.B: OrderCargo(Place.BringCargo); break;
            case Key.S: OrderCargo(Place.SendCargo); break;
            case Key.Plus or Key.Equal or Key.KpAdd when IsOrdering && view.Window is null: Change(Step10); break;
            case Key.Minus or Key.KpSubtract when IsOrdering && view.Window is null: Change(-Step10); break;
        }
    }

    internal void GoToStart()
    {
        // The next run may not have this speed.
        if (Watch is not null) lastSpeed = Math.Min(lastSpeed, SpeedCount - 2);
        (showsWorld, showsColours, showsYours, chosen, liesOnWorld, look, opened, yours) = (false, false, true, null, null, null, null, null);
        (screen, Desk, Watch, view, dialog, news, speed, Pacer.Rate) = (Screen.Start, null, null, Nothing, Dialog.None, null, 0, 0);
        earlier.Clear();
        urgent.Clear();
        (message, canResume, canResumePrevious, cargo, picking, goesOnAt) = (null, false, false, null, null, null);
        FindOwnSave();
        try
        {
            var saved = Maritime.Desk.Desk.Resume(demonstration, Store);
            (canResume, resumeText) = (true, $"Saved at {saved.Top.Clock}.");
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            resumeText = Explain(error);
            canResumePrevious = error.Message != SaveCodes.Missing && CanReadPrevious();
        }
        finished = [];
        try
        {
            finished = FinishedRuns.Read(Store);
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            message = "The list of finished runs cannot be read. " + Explain(error);
        }
        Refresh();
        FocusFirst();
    }

    private bool CanReadPrevious()
    {
        try
        {
            Maritime.Desk.Desk.Resume(demonstration, Store, previous: true);
            return true;
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            return false;
        }
    }

    private void Begin(Func<Desk.Desk> open)
    {
        try
        {
            Desk = open();
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            message = Explain(error);
            Refresh();
            return;
        }
        (screen, view, choice, message, openRow) = (Screen.Run, Nothing, null, null, null);
        SetSpeed(0);
        if (Desk.IsFinished) Finish();
        else Focus("speed-0");
    }

    private void Finish()
    {
        SetSpeed(0);
        (message, isStored) = (null, false);
        finished = [Desk!.Column!];
        try
        {
            Desk.Remember();
            isStored = true;
            finished = FinishedRuns.Read(Store);
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            message = "This run could not be stored for later comparison. " + Explain(error);
        }
        ShowComparison();
    }

    internal void SetSpeed(int index)
    {
        if (index >= SpeedCount) return;
        if (index > 0) lastSpeed = index;
        if (IsOrdering)
        {
            goesOnAt = index;
            Answer(index == 0 ? "The clock stays paused when this order is closed." : $"The clock goes on when this order is closed: {Speeds[index].Name}.");
            Refresh();
            return;
        }
        if (index > 0 && Run!.IsFinished) return;
        if (index > 0 && Desk?.Question is not null)
        {
            AskFirst();
            return;
        }
        speed = index;
        Pacer.Rate = Speeds[index].Rate;
        Refresh();
    }

    private void AskFirst()
    {
        question = Desk!.Question;
        Ask(Dialog.Question);
    }

    private void Ask(Dialog which)
    {
        // One dialog can follow another.
        if (dialog == Dialog.None) beforeDialog = FocusKey();
        (dialog, speed, Pacer.Rate) = (which, 0, 0);
        Refresh();
        FocusFirst();
    }

    private void EndDialog()
    {
        (dialog, isQuitting) = (Dialog.None, false);
        Refresh();
        Focus(beforeDialog);
    }

    /// <summary>The desk takes this as the leader's own choice, so the question must have been on the screen.</summary>
    internal void AcceptPlan()
    {
        if (Find<ProvenLabel>(this, "question") is not { WasDrawn: true }) return;
        if (!question!.Accept())
        {
            // The text has changed. Show the new one.
            Refresh();
            return;
        }
        EndDialog();
        // The decision is made. An instruction chosen before must not follow it by accident.
        choice = null;
        if (view.Window == Window.Decision) CloseSheet("window");
        SetSpeed(lastSpeed);
    }

    /// <summary>The line on the screen.</summary>
    private News? Shown => news is { IsAnswer: true } ? news : urgent.FirstOrDefault() ?? news;

    private void Tell(IReadOnlyList<Notice> notices)
    {
        var refused = notices.Where(x => x.IsUrgent).Select(x => new News(++told, x)).ToList();
        var routine = notices.Where(x => !x.IsUrgent).ToList();
        urgent.AddRange(refused);
        if (routine.Count > 0) (news, newsLeft) = (new(++told, routine[^1], routine.Count - 1), NewsSeconds);
        else if (refused.Count > 0) news = null;
    }

    /// <summary>What became of the player's last action stands before everything else. A failure stays until it is dismissed.</summary>
    private void Answer(string text, bool isFailure = false)
    {
        var answer = new News(++told, new(text, isFailure, null), IsAnswer: true);
        if (isFailure) urgent.Insert(0, answer);
        (news, newsLeft) = (isFailure ? null : answer, NewsSeconds);
    }

    private bool Save()
    {
        var isSaved = false;
        try
        {
            if (Desk is not null) Desk.Save();
            else
            {
                Watch!.Save();
                (hasSave, isOtherSave) = (true, false);
            }
            isSaved = true;
            Answer("Saved.");
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            Answer("Not saved. " + Explain(error), isFailure: true);
        }
        Refresh();
        return isSaved;
    }

    /// <summary>A new run asks once before it takes the place of the save of another one.</summary>
    private void SaveThen(Action? next = null)
    {
        if (Watch is not null && isOtherSave && !mayReplace)
        {
            afterSave = next;
            Ask(Dialog.Replace);
        }
        else if (Save()) next?.Invoke();
    }

    private void ReplaceSave()
    {
        mayReplace = true;
        EndDialog();
        SaveThen(afterSave);
    }

    private void EndDialogAndSave()
    {
        Action next = isQuitting ? Quit : GoToStart;
        EndDialog();
        SaveThen(next);
    }

    private static bool IsFileProblem(Exception error) => error is InvalidDataException or IOException or UnauthorizedAccessException;

    private static string Explain(Exception error) => error switch
    {
        InvalidDataException => FileProblems.Explain(error.Message),
        _ => "The file could not be read or written."
    };

    // Moving around

    private void ToggleInbox()
    {
        if (view is { HasInbox: true, Window: null }) CloseSheet("inbox");
        else Go(view with { HasInbox = true, List = null, Window = null, Id = "" });
    }

    private void ToggleList(ListKind kind)
    {
        openRow = null;
        if (view.List == kind && view.Window is null) CloseSheet("list");
        else Go(view with { HasInbox = false, List = kind, Window = null, Id = "" });
    }

    private void Toggle(Window window, string id = "")
    {
        if (view.Window == window) CloseSheet("window");
        else Go(view with { Window = window, Id = id });
    }

    internal void Follow(Link link)
    {
        switch (link.Place)
        {
            case Place.Decision:
                OpenDecision(link.Id == "" ? null : link.Id);
                break;
            case Place.Reading:
                Go(view with { Window = Window.Reading, Id = link.Id });
                break;
            case Place.Promises:
                Go(view with { Window = Window.Promises, Id = "" });
                break;
            case Place.Journal:
                Go(view with { Window = Window.Journal, Id = "" });
                break;
            default:
                // The same place under another text is the same panel.
                opened = link with { Text = "" };
                var next = new View(opened, false, null, "", view.List);
                // It is open already, but the map may have been moved away from it.
                if (next == view) Refresh();
                else Go(next);
                break;
        }
    }

    private void OpenDecision() => OpenDecision(null);

    /// <param name="ship">To send this one alone.</param>
    private void OpenDecision(string? ship)
    {
        var id = ship ?? (Desk!.Decision.Choices.Count == 0 ? AnyShip : "");
        if (view.Window == Window.Decision && view.Id == id) return;
        choice = null;
        Go(view with { Window = Window.Decision, Id = id });
        // A choice only marks what Confirm would order.
        if (ship is not null && All(this).Select(Patch.KeyOf).FirstOrDefault(x => x?.StartsWith("pick-", StringComparison.Ordinal) == true) is { } first) Focus(first);
    }

    private void Go(View next)
    {
        if (next == view) return;
        // From one panel to the next there is nothing to come back to.
        if (earlier.Count > 0 || view.HasSide || view.Window is not null || next.HasSide || next.Window is not null || next.Panel?.Place is Place.BringCargo or Place.SendCargo or Place.CargoOrder) earlier.Push((view, FocusKey()));
        else if (view.Panel is null || (GetViewport().GuiGetFocusOwner() is { } from && Find<Control>(this, "sea")!.IsAncestorOf(from))) panelOpener = FocusKey();
        // A panel that opens beside a list is what was opened last.
        var isBeside = next is { List: not null, Panel: not null, Window: null } && next.Panel != view.Panel;
        view = next;
        if (view.Panel is not null) (showsColours, chosen) = (false, null);
        if (next.Window == Window.Reading) Desk!.Read(next.Id);
        Refresh();
        FocusFirst(isBeside ? "panel" : null);
    }

    private void Back()
    {
        if (dialog != Dialog.None)
        {
            EndDialog();
            return;
        }
        if (screen == Screen.Comparison)
        {
            Close();
            return;
        }
        if (screen is Screen.World or Screen.Notices)
        {
            GoToStart();
            return;
        }
        if (screen != Screen.Run) return;
        if (view == Nothing && (showsColours || showsWorld || earlier.Count == 0))
        {
            // What is seen goes before what was open earlier.
            if (showsColours) ToggleColours();
            else if (showsWorld) ShowWhole();
            return;
        }
        if (!earlier.TryPop(out var before)) before = (Nothing, panelOpener);
        // What was chosen in an instruction window that is left does not follow into another one.
        if (view.Window == Window.Decision && (before.View.Window, before.View.Id) != (view.Window, view.Id)) choice = null;
        view = before.View;
        if (view.Panel is not null) (showsColours, chosen) = (false, null);
        // The convoy can have sailed meanwhile.
        if (view is { Window: Window.Decision, Id: "" } && Desk!.Decision.Choices.Count == 0) view = view with { Id = AnyShip };
        Refresh();
        Focus(before.Focus);
    }

    /// <summary>
    /// Close this sheet and no other. Only Esc goes back to what was open before, and it never brings back a sheet
    /// that was closed.
    /// </summary>
    private void CloseSheet(string sheet)
    {
        var before = earlier.Reverse().ToList();
        view = Without(sheet, view);
        var opener = before.Find(x => x.View == view).Focus ?? (view == Nothing ? panelOpener : null);
        earlier.Clear();
        foreach (var (old, focus) in before)
        {
            var left = Without(sheet, old);
            if (left == view || view == Nothing) break;
            if (earlier.Count == 0 || earlier.Peek().View != left) earlier.Push((left, focus));
        }
        Refresh();
        Focus(opener);
    }

    private static View Without(string sheet, View open) => sheet switch
    {
        "window" => open with { Window = null, Id = "" },
        "inbox" => open with { HasInbox = false },
        "list" => open with { List = null },
        _ => open with { Panel = null }
    };

    private bool ClosesWithEsc(string sheet) => (earlier.TryPeek(out var before) ? before.View : Nothing) == Without(sheet, view);

    private void ShowComparison()
    {
        screen = Screen.Comparison;
        Refresh();
        FocusFirst();
    }

    private void Close()
    {
        if (Desk is null)
        {
            GoToStart();
            return;
        }
        screen = Screen.Run;
        Refresh();
        Focus("speed-0");
    }

    // Focus

    internal string? FocusKey() => GetViewport().GuiGetFocusOwner() is { } owner ? Patch.KeyOf(owner) : null;

    /// <summary>Never to a button that decides something: Enter pressed once too often would press it.</summary>
    private void Focus(string? key)
    {
        if (key is not null && !Decides(key) && Find<Control>(this, key) is { } control && CanFocus(control))
        {
            control.GrabFocus();
            unsettled = 2;
        }
        // A port or the convoy that has gone out of sight leaves the focus on the map.
        else if ((key == "convoy" || key?.StartsWith("station-", StringComparison.Ordinal) == true) && Find<Sea>(this, "sea") is { } sea && CanFocus(sea)) sea.GrabFocus();
        else FocusFirst();
    }

    /// <summary>A sheet scrolls to what gets the focus, but by its old places. The new ones take up to two frames.</summary>
    private void ShowFocus()
    {
        if (GetViewport().GuiGetFocusOwner() is not { } focused) return;
        for (var parent = focused.GetParent(); parent is not null; parent = parent.GetParent())
            if (parent is Scroll { FollowFocus: true } scroll) scroll.EnsureControlVisible(focused);
    }

    /// <summary>Move the focus into what was opened last.</summary>
    private void FocusFirst(string? sheet = null)
    {
        // With nothing open in a run it goes to Pause.
        if (screen == Screen.Run && dialog == Dialog.None && view == Nothing && Find<Control>(this, "speed-0") is { } pause)
        {
            pause.GrabFocus();
            return;
        }
        var top = Find<Control>(this, sheet ?? (dialog != Dialog.None ? "dialog" : view.Window is not null ? "window" : view.HasInbox ? "inbox" : view.List is not null ? "list" : view.Panel is not null ? "panel" : "page")) ?? this;
        var all = All(top).Where(CanFocus).ToList();
        var first = all.Find(x => Patch.KeyOf(x)?.StartsWith("close", StringComparison.Ordinal) != true);
        // A page is read from its top, and its first button can lie far below.
        if (first is null || Decides(Patch.KeyOf(first)) || Patch.KeyOf(top) == "panel") first = all.FirstOrDefault();
        first?.GrabFocus();
        unsettled = 2;
    }

    private static bool Decides(string? key) => key is "confirm" or "let-stand" or "cargo-give" || key?.StartsWith("answer-", StringComparison.Ordinal) == true;

    private static bool CanFocus(Control control) => control.IsVisibleInTree() && control.GetFocusModeWithOverride() == FocusModeEnum.All && control is not Act { Disabled: true };

    internal static IEnumerable<Control> All(Node from) => from.GetChildren().OfType<Control>().SelectMany(x => All(x).Prepend(x));

    internal static T? Find<T>(Node from, string key) where T : Control => All(from).OfType<T>().FirstOrDefault(x => Patch.KeyOf(x) == key);

    internal void Refresh()
    {
        if (demonstration is null) return;
        HoldClock();
        var focus = FocusKey();
        var had = GetViewport().GuiGetFocusOwner() is not null;
        Patch.Children(this, screen switch
        {
            Screen.Start => [StartPage()],
            Screen.World => [WorldPage()],
            Screen.Notices => [NoticesPage()],
            Screen.Comparison => [ComparisonPage(), .. DialogPage()],
            _ => [RunPage(), .. DialogPage()]
        });
        if (!had || GetViewport().GuiGetFocusOwner() is not null) return;
        // The control that had the focus is gone, and the player did not ask for that. The next Enter may be meant
        // for it, so it must meet something that decides nothing.
        if (focus is not null && (focus.StartsWith("news-", StringComparison.Ordinal) || focus.StartsWith("next-", StringComparison.Ordinal)) && dialog == Dialog.None) Focus("speed-0");
        else Focus(focus);
    }

    /// <summary>Keep text readable on high-density displays.</summary>
    private void FitToScreen()
    {
        var window = GetWindow();
        var scale = DisplayServer.GetName() == "headless" ? 1 : Math.Max(1, DisplayServer.ScreenGetScale());
        window.ContentScaleFactor = scale;
        window.MinSize = (Vector2I)(new Vector2(1280, 720) * scale);
        if (scale <= 1) return;
        window.Size = window.MinSize;
        window.MoveToCenter();
    }

    private static Stream Resource(string name) => typeof(Convoy).Assembly.GetManifestResourceStream(name) ?? throw new InvalidDataException("MISSING_SAMPLE");

    private static byte[] Bytes(string name)
    {
        using var stream = Resource(name);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        return copy.ToArray();
    }
}
