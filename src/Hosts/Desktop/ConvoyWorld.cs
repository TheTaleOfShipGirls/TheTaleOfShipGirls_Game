using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>The world map in the convoy window: from the first page alone, and in a run in place of the sample's own map.</summary>
public partial class Convoy
{
    /// <summary>Another world, by its full path. The variable is for a program that is started without a command line.</summary>
    internal const string WorldOption = "--world", WorldVariable = "MARITIME_WORLD";
    /// <summary>In the folder where the program keeps its saves, outside of any checkout.</summary>
    internal const string OwnWorld = "user://world.json";
    private const float InfoWidth = 270;
    private Globe? globe;
    private string? worldProblem;
    /// <summary>Which world is loaded, and from where.</summary>
    private string worldNote = "";
    private bool showsWorld;
    /// <summary>On the map of a run that lies on the player's world: whether the box with the colours is open, and what was pressed there.</summary>
    private bool showsColours;
    private ChartPoint? chosen;
    private bool? liesOnWorld;

    internal Globe? World => globe;

    /// <summary>The world that the player loaded. The program's own sample has no say in where the ports of a run are drawn.</summary>
    private WorldChart? ownChart;

    /// <summary>
    /// A world that was asked for and cannot be used is never replaced by the sample without a word.
    /// </summary>
    /// <param name="path">The world that was named at the start. Nothing takes its place.</param>
    /// <param name="own">Where the player can keep a world. The sample takes its place, and the first page says so.</param>
    internal void LoadWorld(string? path, string? own = null)
    {
        (globe, ownChart, worldProblem, worldNote, showsWorld) = (null, null, null, "This is the invented sample.", false);
        if (path is not null)
        {
            worldNote = $"This is the world that was named at the start, {path}.";
            // The engine changes the working folder, so a relative path would mean another file.
            globe = Path.IsPathFullyQualified(path) ? Read(() => File.OpenRead(path)) : Refuse("WORLD_PATH The path must be a full one.");
            ownChart = globe?.Chart;
            return;
        }
        if (own is not null && Path.Exists(own))
        {
            worldNote = $"This is your own world, from {own}.";
            globe = Read(() => File.OpenRead(own));
            ownChart = globe?.Chart;
            if (globe is not null) return;
            worldNote = $"This is the invented sample, because your own world cannot be used: {own}. {worldProblem}";
            worldProblem = null;
        }
        else if (own is not null) worldNote = $"This is the invented sample. Your own world would be read from {own}, and there is none.";
        globe = Read(() => Resource("world.json"));
    }

    private Globe? Read(Func<Stream> open)
    {
        try
        {
            using var file = open();
            var read = new Globe(new(JsonWorldSource.Load(file)));
            GD.Print($"WORLD_OK {read.Chart.Summary}");
            return read;
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            return Refuse(error is InvalidDataException ? error.Message : "WORLD_MISSING The file could not be read.");
        }
    }

    private Globe? Refuse(string problem)
    {
        worldProblem = problem;
        GD.Print($"WORLD_REFUSED {problem}");
        return null;
    }

    private void ShowWorld()
    {
        screen = Screen.World;
        Refresh();
        Focus("world");
    }

    /// <summary>The run's own map has the world under it, so there is no second one to turn to.</summary>
    private bool LiesOnWorld => liesOnWorld ??= ownChart is { } chart && Run!.Map.Stations.Any(x => chart.HasStation(x.Id));

    /// <summary>Only the convoy sample has a second map, because its ports lie in no world.</summary>
    private Act WorldButton() => Press("world-button", "World (M)", ShowWhole, showsWorld ? "ToolChosen" : "Tool", isOff: globe is null);

    private void ToggleColours()
    {
        if (showsColours) (showsColours, chosen) = (false, null);
        else ShowColours(null);
        Refresh();
    }

    /// <summary>The colours and a page take the same place, because both together would leave too little of the map.</summary>
    private void ShowColours(ChartPoint? place)
    {
        var focus = FocusKey();
        if (view.Panel is not null) CloseSheet("panel");
        (chosen, showsColours) = (place, true);
        Focus(focus);
    }

    /// <summary>The whole world: on the map itself, or in place of the sample's drawing.</summary>
    private void ShowWhole()
    {
        if (LiesOnWorld)
        {
            LookAt(shownPorts?.Whole);
            return;
        }
        if (globe is null) return;
        showsWorld = !showsWorld;
        if (showsWorld && Pin() is { } pin) globe.GoTo(pin.At);
        Refresh();
        if (showsWorld) Focus("world");
    }

    /// <summary>The convoy, if this world has both its stations.</summary>
    private ConvoyPin? Pin()
    {
        if (globe is null || Desk?.Map.Convoy is not { } convoy) return null;
        return globe.Chart.Along(convoy.From, convoy.To, convoy.Share) is { } at
            ? new($"{convoy.Name} · {convoy.Status}", globe.Chart.Way(convoy.From, convoy.To)!, at) : null;
    }

    private Control WorldPage()
    {
        var bar = new PanelContainer { ThemeTypeVariation = "Bar" }.Keyed("bar").With(Row(
            Say("World map", "Clock", wraps: false).Wide(), Press("world-back", "Back (Esc)", GoToStart, "Dark")));
        var body = new Control { SizeFlagsVertical = SizeFlags.ExpandFill, ClipContents = true }.Keyed("body").With(WorldView());
        var page = new VBoxContainer().Keyed("page").At(0, 0, 1, 1).With(bar, body);
        page.AddThemeConstantOverride("separation", 0);
        return page;
    }

    private Control WorldView()
    {
        var pin = Pin();
        var map = new WorldMap { Globe = globe!, Convoy = pin, Changed = Refresh }.Keyed("world").At(0, 0, 1, 1);
        if (pin is not null) map.OpenConvoy = () => Follow(new(Place.Convoy, Desk!.Map.Convoy!.Id, Desk.Map.Convoy.Name));
        var tools = Row(
            Run is null ? null : WorldButton(),
            Press("world-in", "+", () => View(x => x.Zoom(1.5f, x.Size / 2)), "Tool"),
            Press("world-out", "−", () => View(x => x.Zoom(1 / 1.5f, x.Size / 2)), "Tool"),
            Press("world-all", "Whole world", () => View(x => x.ShowAll()), "Tool"),
            Press("world-next", "Next station", () => View(x => x.Next()), "Tool"),
            pin is null ? null : Press("world-convoy", "Show the convoy", () => View(x => x.GoTo(pin.At)), "Tool")).Keyed("world-tools").At(0, 1, 0, 1, 12, -12, 12, -12);
        tools.GrowVertical = GrowDirection.Begin;
        var box = InfoBox(globe!.Station, globe.Zone, globe.IsLand, globe.Owner, -2 * Gap - Target, pin is null ? "This world does not have the convoy's stations." : null);
        var whole = new Control { MouseFilter = MouseFilterEnum.Pass }.Keyed("sea").At(0, 0, 1, 1).With(map, tools, box);
        if (Run is not null) whole.At(0, 0, 0, 0, Region.Position.X, Region.Position.Y, Region.End.X, Region.End.Y);
        if (view.Window is not null) whole.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        return whole;

        void View(Action<Globe> change)
        {
            change(globe!);
            Refresh();
        }
    }

    private void Choose(ChartPoint place)
    {
        ShowColours(place);
        Refresh();
    }

    /// <summary>Over the map of a run: what was pressed there, and which colour is whose.</summary>
    private Control ColoursBox()
    {
        var chart = ownChart!;
        var box = InfoBox(null, chosen is { } at ? chart.ZoneAt(at) : null, chosen is { } on && chart.IsLand(on), chosen is { } place ? chart.Holders.LandAt(place) : null, -2 * Gap - Target, null);
        (box.OffsetLeft, box.OffsetRight) = (FreePart.End.X - Size.X - InfoWidth, FreePart.End.X - Size.X);
        if (view.Window is not null) box.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        return box;
    }

    /// <summary>What is selected, and the colours of all nations.</summary>
    private PanelContainer InfoBox(ChartStation? station, ChartZone? zone, bool isLand, ChartStation? owner, float bottom, string? note)
    {
        var info = new VBoxContainer();
        if (station is not null)
            info.With(Say(station.Name, "Heading"), Fields([new("Holder", globe!.Chart.Nations[station.Nation]), new("Waters", station.Zone)], 60));
        else if (zone is not null) info.With(Say(zone.Name, "Heading"), Say(globe!.Chart.Holders.HomeOf(zone.Id) is { } home
            ? $"Home waters of {globe.Chart.Nations[home]}. No other nation has stations here." : "A sea zone. Home waters of nobody."), Say("Nobody has reported who controls it.", "Quiet"));
        else if (owner is not null) info.With(Say($"Land of {globe!.Chart.Nations[owner.Nation]}", "Heading"), Say($"It goes with {owner.Name}."));
        else if (isLand) info.With(Say(globe!.Chart.Holders.HasLand ? "Land of nobody" : "Land", "Heading"), Say(globe.Chart.Holders.HasLand ? "It goes with no station." : "This file does not say whose it is."));
        else info.AddChild(Say("Press a station, land or a sea zone. Drag the map to move it, and use the wheel or + and − to zoom."));
        if (Desk is not null && note is not null) info.AddChild(Say(note, "Quiet"));
        var nations = new VBoxContainer().Wide();
        nations.AddThemeConstantOverride("separation", 0);
        for (var index = 0; index < globe!.Chart.Nations.Count; index++)
            nations.AddChild(Row(new NationSign { Nation = index }, Say(globe.Chart.Nations[index], wraps: false)));
        info.With(Say(globe.Chart.Holders.HasLand ? "Station, land and home waters by holder" : "Station and home waters by holder. This file does not say whose the land is.", "Quiet"), new Scroll { Highest = 250 }.Keyed("world-nations").Wide().With(nations));
        var box = new PanelContainer { ThemeTypeVariation = "Sheet" }.Keyed("world-info").With(info).At(1, 1, 1, 1, -InfoWidth - 12, bottom, -12, bottom);
        box.GrowVertical = GrowDirection.Begin;
        return box;
    }
}
