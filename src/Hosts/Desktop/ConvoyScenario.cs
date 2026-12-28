using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>A scenario of the player's own in the same window: its map, clock, lists and pages, and nothing that gives an order.</summary>
public partial class Convoy
{
    /// <summary>A scenario, by its full path, and who is led in it. The variables are for a program that is started without a command line.</summary>
    internal const string ScenarioOption = "--scenario", ScenarioVariable = "MARITIME_SCENARIO", GovernmentOption = "--government", GovernmentVariable = "MARITIME_GOVERNMENT";
    private Func<Watch>? openScenario;
    /// <summary>What the first page says of it. Null if none was named.</summary>
    private string? scenarioNote;

    internal Watch? Watch { get; private set; }

    /// <summary>What is drawn, whichever kind of run it is.</summary>
    internal IRun? Run => (IRun?)Desk ?? Watch;

    /// <summary>Whether it can be used is known before the button is pressed. Nothing takes the place of one that cannot.</summary>
    internal void LoadScenario(string? path, string? government)
    {
        (openScenario, scenarioNote) = (null, null);
        if (path is null)
        {
            if (government is not null) Refuse("NO_FILE", "A government was named at the start, but no scenario.");
            return;
        }
        // The engine changes the working folder, so a relative path would mean another file.
        if (!Path.IsPathFullyQualified(path))
        {
            Refuse("PATH", "The path must be a full one.");
            return;
        }
        try
        {
            using var file = File.OpenRead(path);
            var scenario = new JsonScenarioSource().Load(file);
            var first = Watch.Open(scenario, government);
            (openScenario, scenarioNote) = (() => Watch.Open(scenario, government), first.Introduction);
            // Counts, as for a world. The names of a player's own file do not belong in a log.
            GD.Print($"SCENARIO_OK {first.Summary}");
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            if (error is InvalidDataException) Refuse(WatchCodes.CodeOf(error.Message), WatchCodes.Explain(error.Message));
            else Refuse("MISSING", "The file could not be read.");
        }

        void Refuse(string code, string problem)
        {
            scenarioNote = $"The scenario cannot be used. {problem}";
            GD.Print($"SCENARIO_REFUSED {code}");
        }
    }

    private void BeginWatch()
    {
        Watch = openScenario!();
        (screen, view, message, openRow) = (Screen.Run, Nothing, null, null);
        SetSpeed(0);
        Focus("speed-0");
    }

    /// <summary>On the first page, above everything else.</summary>
    private Control?[] ScenarioPart() => scenarioNote is null ? [] :
    [
        Row(Press("scenario-open", "Your scenario", BeginWatch, isOff: openScenario is null), Say(scenarioNote))
    ];

    private Control WatchBar()
    {
        var bar = Watch!.Top;
        return new PanelContainer { ThemeTypeVariation = "Bar", CustomMinimumSize = new(0, BarHeight) }.Keyed("bar").With(new VBoxContainer().With(
            Row([.. ClockPart(bar), new Control().Wide()]),
            Row(Press("world-button", "World (M)", ToggleWorld, showsWorld ? "DarkChosen" : "Dark", isOff: globe is null),
                Say("You look on. Nothing can be ordered in this run, and it is not saved.", "OnDark", wraps: false),
                Press("menu", "Menu", LeaveRun, "Dark"))));
    }
}
