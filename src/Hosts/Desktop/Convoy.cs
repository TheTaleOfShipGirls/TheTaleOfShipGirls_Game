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
    internal const float BarHeight = 76, PanelWidth = 380, InboxWidth = 430, NewsHeight = 38;
    private const double NewsSeconds = 6;
    private static readonly (string Name, int Rate)[] Speeds = [("Pause", 0), ("Slow", 5), ("Normal", 30), ("Fast", 120)];

    private enum Screen { Start, Run, Comparison }
    internal enum Window { Decision, Reading, Orders, Order, Promises, Journal }
    private enum Dialog { None, Question, Leave }

    /// <summary>What is open beside the map.</summary>
    private sealed record View(Link? Panel, bool HasInbox, Window? Window, string Id);

    private static readonly View Nothing = new(null, false, null, "");
    private readonly Stack<(View View, string? Focus)> earlier = [];
    private readonly List<Notice> urgent = [];
    private Demonstration demonstration = null!;
    private Screen screen;
    private View view = Nothing;
    private Dialog dialog;
    private string? beforeDialog;
    private Question? question;
    private int speed, lastSpeed = 2;
    private string? choice, message, resumeText;
    private string government = "", startClock = "";
    private bool isSingle, canResume, canResumePrevious;
    private IReadOnlyList<Column> finished = [];
    private Notice? news;
    private int more;
    private double newsLeft;

    internal ICampaignStore Store { get; set; } = null!;
    internal Desk.Desk? Desk { get; private set; }
    internal Pacer Pacer { get; } = new();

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
        // First, so that a check that fails to start also ends.
        if (args.Length > 0) GetTree().CreateTimer(150).Timeout += () => ConvoyCheck.Fail(this, "The check took too long.");
        using (var input = Resource("convoy.json")) demonstration = Demonstration.Convoy(new JsonScenarioSource(allowFixture: true).Load(input), Bytes("convoy-start.json"));
        Store = new FileCampaignStore(ProjectSettings.GlobalizePath("user://saves"));
        var first = Maritime.Desk.Desk.Open(demonstration, Store, RunKind.Calm);
        (government, startClock) = (first.Map.Stations.First(x => x.IsYours).Government, first.Top.Clock);
        Theme = Look.Theme();
        RenderingServer.SetDefaultClearColor(Water);
        FitToScreen();
        Resized += Refresh;
        GoToStart();
        GD.Print("CONVOY_SCENE_OK");
        if (args is ["--convoy-check", ..]) ConvoyCheck.Run(this, args.ElementAtOrDefault(1));
        else if (args.Length > 0) ConvoyCheck.Fail(this, "Unknown arguments.");
    }

    public override void _Process(double delta)
    {
        if (screen != Screen.Run || Desk is null) return;
        if (news is not null && (newsLeft -= delta) <= 0)
        {
            news = null;
            Refresh();
        }
        if (dialog != Dialog.None) return;
        var minutes = Pacer.Take(delta);
        if (minutes > 0) Step(minutes);
    }

    internal void Step(long minutes)
    {
        Tell(Desk!.Advance(minutes));
        if (Desk.IsFinished) Finish();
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
            if (key.Keycode == Key.S) Save();
            return;
        }
        if (key.AltPressed || key.CtrlPressed || key.MetaPressed) return;
        switch (key.Keycode)
        {
            case Key.P: SetSpeed(speed == 0 ? lastSpeed : 0); break;
            case Key.Key1: SetSpeed(1); break;
            case Key.Key2: SetSpeed(2); break;
            case Key.Key3: SetSpeed(3); break;
            case Key.I: ToggleInbox(); break;
            case Key.O: Toggle(Window.Orders); break;
            case Key.R: Toggle(Window.Promises); break;
            case Key.J: Toggle(Window.Journal); break;
        }
    }

    internal void GoToStart()
    {
        (screen, Desk, view, dialog, news, speed, Pacer.Rate) = (Screen.Start, null, Nothing, Dialog.None, null, 0, 0);
        earlier.Clear();
        urgent.Clear();
        (message, canResume, canResumePrevious) = (null, false, false);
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
        (screen, view, choice, isSingle, message) = (Screen.Run, Nothing, null, false, null);
        SetSpeed(0);
        if (Desk.IsFinished) Finish();
        else Focus("speed-0");
    }

    private void Finish()
    {
        SetSpeed(0);
        message = null;
        finished = [Desk!.Column!];
        try
        {
            Desk.Remember();
            finished = FinishedRuns.Read(Store);
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            message = "This run could not be stored for later comparison. " + Explain(error);
        }
        screen = Screen.Comparison;
        Refresh();
        FocusFirst();
    }

    internal void SetSpeed(int index)
    {
        if (index > 0) lastSpeed = index;
        if (index > 0 && Desk!.IsFinished) return;
        if (index > 0 && Desk!.Question is { } open)
        {
            question = open;
            Ask(Dialog.Question);
            return;
        }
        speed = index;
        Pacer.Rate = Speeds[index].Rate;
        Refresh();
    }

    private void Ask(Dialog which)
    {
        beforeDialog = FocusKey();
        (dialog, speed, Pacer.Rate) = (which, 0, 0);
        Refresh();
        FocusFirst();
    }

    private void EndDialog()
    {
        dialog = Dialog.None;
        Refresh();
        Focus(beforeDialog);
    }

    /// <summary>The desk takes this as the leader's own choice, so the question must have been on the screen.</summary>
    internal void AcceptPlan()
    {
        if (Find<ProvenLabel>(this, "question") is not { WasDrawn: true }) return;
        question!.Accept();
        EndDialog();
        SetSpeed(lastSpeed);
    }

    private void Tell(IReadOnlyList<Notice> notices)
    {
        urgent.AddRange(notices.Where(x => x.IsUrgent));
        var routine = notices.Where(x => !x.IsUrgent).ToList();
        if (routine.Count > 0) News(routine[^1], routine.Count - 1);
    }

    private void News(Notice notice, int others = 0) => (news, more, newsLeft) = (notice, others, NewsSeconds);

    private void Save()
    {
        try
        {
            Desk!.Save();
            News(new("Saved.", false, null));
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            urgent.Add(new("Not saved. " + Explain(error), true, null));
        }
        Refresh();
    }

    private static bool IsFileProblem(Exception error) => error is InvalidDataException or IOException or UnauthorizedAccessException;

    private static string Explain(Exception error) => error switch
    {
        InvalidDataException { Message: SaveCodes.Missing } => "There is no save yet.",
        InvalidDataException { Message: RunCodes.Missing or RunCodes.Mismatch } => $"The save lacks the file that says how its run began. ({error.Message})",
        InvalidDataException => $"The file cannot be used. ({error.Message})",
        _ => "The file could not be read or written."
    };

    // Moving around

    private void ToggleInbox()
    {
        if (view is { HasInbox: true, Window: null }) Back();
        else Go(view with { HasInbox = true, Window = null });
    }

    private void Toggle(Window window, string id = "")
    {
        if (view.Window == window) Back();
        else Go(view with { Window = window, Id = id });
    }

    internal void Follow(Link link)
    {
        switch (link.Place)
        {
            case Place.Decision:
                OpenDecision();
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
                Go(new(link, false, null, ""));
                break;
        }
    }

    private void OpenDecision()
    {
        (choice, isSingle) = (null, Desk!.Decision.Choices.Count == 0);
        Go(view with { Window = Window.Decision, Id = "" });
    }

    private void Go(View next)
    {
        if (next == view) return;
        // From one panel to the next there is nothing to come back to.
        if (view.HasInbox || view.Window is not null || next.HasInbox || next.Window is not null) earlier.Push((view, FocusKey()));
        view = next;
        if (next.Window == Window.Reading) Desk!.Read(next.Id);
        Refresh();
        FocusFirst();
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
        if (screen != Screen.Run) return;
        if (earlier.TryPop(out var before)) view = before.View;
        else view = Nothing;
        Refresh();
        Focus(before.Focus);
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

    private void Focus(string? key)
    {
        if (key is not null && Find<Control>(this, key) is { } control && CanFocus(control)) control.GrabFocus();
        else FocusFirst();
    }

    /// <summary>Move the focus into what was opened last.</summary>
    private void FocusFirst()
    {
        var top = Find<Control>(this, dialog != Dialog.None ? "dialog" : view.Window is not null ? "window" : view.HasInbox ? "inbox" : view.Panel is not null ? "panel" : "page") ?? this;
        var all = All(top).Where(CanFocus).ToList();
        (all.FirstOrDefault(x => Patch.KeyOf(x) != "close") ?? all.FirstOrDefault())?.GrabFocus();
    }

    private static bool CanFocus(Control control) => control.IsVisibleInTree() && control.GetFocusModeWithOverride() == FocusModeEnum.All && control is not Act { Disabled: true };

    internal static IEnumerable<Control> All(Node from) => from.GetChildren().OfType<Control>().SelectMany(x => All(x).Prepend(x));

    internal static T? Find<T>(Node from, string key) where T : Control => All(from).OfType<T>().FirstOrDefault(x => Patch.KeyOf(x) == key);

    internal void Refresh()
    {
        if (demonstration is null) return;
        var focus = FocusKey();
        var had = GetViewport().GuiGetFocusOwner() is not null;
        Patch.Children(this, screen switch
        {
            Screen.Start => [StartPage()],
            Screen.Comparison => [ComparisonPage()],
            _ => [RunPage(), .. dialog == Dialog.None ? Array.Empty<Control>() : [DialogPage()]]
        });
        // The control that had the focus is gone. Its successor has the same key.
        if (had && GetViewport().GuiGetFocusOwner() is null) Focus(focus);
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
