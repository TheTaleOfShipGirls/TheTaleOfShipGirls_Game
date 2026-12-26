using Godot;
using Maritime.Simulation;

namespace Maritime.Desktop;

/// <summary>Shows one campaign and turns input into orders. It holds no rules.</summary>
public partial class Harbor : Control
{
    private const string Player = "player";
    internal const string Slot = "harbor", Argument = "--harbor";
    private const string OrderGiven = "Order given. It takes effect in the next minute.";
    private static readonly (string Name, int Rate)[] Speeds = [("Pause", 0), ("Slow", 5), ("Normal", 30), ("Fast", 120)];
    private readonly Dictionary<int, Button> speedButtons = [];
    private Scenario scenario = null!;
    private Campaign campaign = null!;
    private Replay? replay;
    private Label clock = null!, status = null!, log = null!, hint = null!, notice = null!;
    private OptionButton escorts = null!, stations = null!;

    internal Pacer Pacer { get; } = new();
    internal ICampaignStore Store { get; set; } = null!;
    internal Campaign Campaign => campaign;
    internal string Clock => clock.Text;
    internal string Log => log.Text;
    internal string Status => status.Text;
    internal string Notice => notice.Text;
    internal Button Dispatch { get; private set; } = null!;
    internal Button Save { get; private set; } = null!;
    internal Button Load { get; private set; } = null!;
    internal Button Restart { get; private set; } = null!;

    public override void _Ready()
    {
        var args = OS.GetCmdlineUserArgs().SkipWhile(x => x == Argument).ToArray();
        using (var input = args is ["--replay", var path, ..] ? File.OpenRead(path)
            : typeof(Harbor).Assembly.GetManifestResourceStream("harbor.json") ?? throw new InvalidDataException("MISSING_SAMPLE"))
            scenario = new JsonScenarioSource().Load(input);
        campaign = Campaign.Start(scenario, seed: 1);
        Store = new FileCampaignStore(ProjectSettings.GlobalizePath("user://saves"));
        FitToScreen();
        Build();
        Refresh();
        GD.Print("SCENARIO_OK ", ScenarioCheck.Inspect(scenario));
        RunCheckIfAsked(args);
    }

    public override void _Process(double delta)
    {
        var minutes = Pacer.Take(delta);
        if (minutes == 0) return;
        if (replay is null) campaign.AdvanceTo(campaign.Now.Plus(minutes));
        else replay.StepTo(campaign.Now.Plus(minutes).Minutes);
        Refresh();
        if (replay is not { IsFinished: true }) return;
        GD.Print($"CHECKSUM {campaign.Checksum()} at minute {campaign.Now.Minutes}");
        GetTree().Quit();
        SetProcess(false);
    }

    public override void _UnhandledKeyInput(InputEvent input)
    {
        if (input is not InputEventKey { Pressed: true, Echo: false } key) return;
        switch (key.Keycode)
        {
            case Key.P: SetSpeed(0); break;
            case Key.Key1: SetSpeed(1); break;
            case Key.Key2: SetSpeed(2); break;
            case Key.Key3: SetSpeed(3); break;
        }
    }

    internal Button SpeedButton(int index) => speedButtons[index];

    internal void Choose(string escort, string station)
    {
        Pick(escorts, escort);
        Pick(stations, station);
    }

    private void SetSpeed(int index)
    {
        Pacer.Rate = Speeds[index].Rate;
        notice.Text = ""; // It may describe the state before this change.
        Refresh();
    }

    private DispatchEscort Chosen() => new(new(escorts.GetItemText(escorts.Selected)), new(stations.GetItemText(stations.Selected)));

    private void GiveOrder()
    {
        var result = campaign.Submit(new(Player, campaign.NextNumber(Player), Chosen()));
        notice.Text = result.IsQueued ? OrderGiven : $"Order not accepted ({result.Rejection}).";
        Refresh();
    }

    private void SaveCampaign() => Try("Saved.", () => Store.Write(Slot, campaign.Save()));

    private void LoadCampaign() => Try("Loaded and paused.", () => Replace(Campaign.Load(scenario, Store.Read(Slot))));

    private void Replace(Campaign next)
    {
        campaign = next;
        SetSpeed(0);
    }

    /// <summary>A failed save or load explains itself and leaves the running campaign alone.</summary>
    private void Try(string success, Action action)
    {
        try
        {
            action();
            notice.Text = success;
        }
        catch (InvalidDataException error)
        {
            notice.Text = error.Message == SaveCodes.Missing ? "There is no save yet." : $"This save cannot be used ({error.Message}).";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            notice.Text = "The save file could not be read or written.";
        }
        Refresh();
    }

    /// <summary>The last ten entries. If there are fewer because older days were cut, it says so.</summary>
    internal static string Recent(CampaignView view)
    {
        var entries = view.Log.TakeLast(10).Reverse().Select(Describe.Entry).ToList();
        if (entries.Count < 10 && Describe.History(view) is { } kept) entries.Add($"Older days are not kept. {kept}");
        return entries.Count == 0 ? "Nothing yet." : string.Join('\n', entries);
    }

    private void Refresh()
    {
        var view = campaign.View();
        clock.Text = view.Now.ToString();
        foreach (var (index, button) in speedButtons) button.SetPressedNoSignal(Speeds[index].Rate == Pacer.Rate);
        status.Text = string.Join('\n', view.Escorts.Select(Line).Concat(view.Pending.Select(
            order => $"Waiting: {order.Issuer} orders {(order.Command as DispatchEscort)?.Escort} to {(order.Command as DispatchEscort)?.Destination}")));
        log.Text = Recent(view);
        if (view.Pending.Count == 0 && notice.Text == OrderGiven) notice.Text = "";
        var chosen = Chosen();
        var waiting = view.Pending.Any(order => order.Command is DispatchEscort other && other.Escort == chosen.Escort);
        var refusal = waiting ? "An order for this escort is waiting." : campaign.Preview(chosen);
        Dispatch.Disabled = refusal is not null;
        hint.Text = refusal switch
        {
            null => "Ready to sail.",
            OrderCodes.UnderWay => "This escort is already at sea.",
            OrderCodes.AlreadyThere => "This escort is already there.",
            OrderCodes.NoRoute => "No direct route leads there.",
            _ => refusal
        };
    }

    private static string Line(EscortView escort) => escort.Voyage is { } voyage
        ? $"{escort.Id}: at sea, {voyage.From} to {voyage.To}, arrives {voyage.Arrives}"
        : $"{escort.Id}: in port at {escort.Station}";

    private void Build()
    {
        var margin = new MarginContainer();
        margin.SetAnchorsPreset(LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride($"margin_{side}", 24);
        AddChild(margin);
        var page = new VBoxContainer();
        page.AddThemeConstantOverride("separation", 12);
        margin.AddChild(page);

        clock = AddLabel(page, 28);
        var time = AddRow(page);
        for (var index = 0; index < Speeds.Length; index++)
        {
            var chosen = index;
            var key = index == 0 ? "P" : $"{index}";
            var button = AddButton(time, $"{Speeds[index].Name} ({key})", () => SetSpeed(chosen));
            button.ToggleMode = true;
            speedButtons.Add(index, button);
        }

        AddLabel(page, 20).Text = "Escorts";
        status = AddLabel(page);
        var order = AddRow(page);
        escorts = AddChoice(order, scenario.Escorts.Select(escort => escort.Id));
        stations = AddChoice(order, scenario.Stations);
        stations.Select(scenario.Stations.Length - 1);
        Dispatch = AddButton(order, "Dispatch", GiveOrder);
        hint = AddLabel(order);

        var files = AddRow(page);
        Save = AddButton(files, "Save", SaveCampaign);
        Load = AddButton(files, "Load", LoadCampaign);
        Restart = AddButton(files, "Start again", () =>
        {
            Replace(Campaign.Start(scenario, seed: 1));
            notice.Text = "Started again. Your save is unchanged.";
        });
        notice = AddLabel(files);

        AddLabel(page, 20).Text = "Log, newest first";
        log = AddLabel(page);
    }

    private static HBoxContainer AddRow(Container parent)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        parent.AddChild(row);
        return row;
    }

    private static Label AddLabel(Container parent, int size = 16)
    {
        var label = new Label();
        label.AddThemeFontSizeOverride("font_size", size);
        parent.AddChild(label);
        return label;
    }

    private static Button AddButton(Container parent, string text, Action pressed)
    {
        var button = new Button { Text = text };
        button.Pressed += pressed;
        parent.AddChild(button);
        return button;
    }

    private OptionButton AddChoice(Container parent, IEnumerable<string> items)
    {
        var choice = new OptionButton();
        foreach (var item in items) choice.AddItem(item);
        choice.ItemSelected += _ => Refresh();
        parent.AddChild(choice);
        return choice;
    }

    /// <summary>Select an item the way a player does. Selecting it from code alone sends no signal.</summary>
    private static void Pick(OptionButton choice, string text)
    {
        var index = Enumerable.Range(0, choice.ItemCount).First(item => choice.GetItemText(item) == text);
        choice.Select(index);
        choice.EmitSignal(OptionButton.SignalName.ItemSelected, index);
    }

    /// <summary>Keep text readable on high-density displays.</summary>
    private void FitToScreen()
    {
        var scale = DisplayServer.ScreenGetScale();
        if (DisplayServer.GetName() == "headless" || scale <= 1) return;
        GetWindow().ContentScaleFactor = scale;
        GetWindow().Size = (Vector2I)((Vector2)GetWindow().Size * scale);
        GetWindow().MoveToCenter();
    }

    private void RunCheckIfAsked(string[] args)
    {
        if (args.Length == 0) return;
        switch (args)
        {
            case ["--replay", _, var path, var rate]:
                using (var input = File.OpenRead(path))
                {
                    var script = JsonReplaySource.Load(input);
                    campaign = Campaign.Start(scenario, script.Seed);
                    replay = new(campaign, script);
                }
                Pacer.Rate = int.Parse(rate);
                break;
            case ["--ui-check"]:
                UiCheck.Run(this);
                break;
            default:
                UiCheck.Fail(this, "Unknown arguments.");
                break;
        }
    }
}
