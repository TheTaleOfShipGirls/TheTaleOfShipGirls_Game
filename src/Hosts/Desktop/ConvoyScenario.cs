using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>A scenario of the player's own in the same window: how it is read and opened. It gives no order yet.</summary>
public partial class Convoy
{
    /// <summary>A scenario, by its full path, and who is led in it. The variables are for a program that is started without a command line.</summary>
    internal const string ScenarioOption = "--scenario", ScenarioVariable = "MARITIME_SCENARIO", GovernmentOption = "--government", GovernmentVariable = "MARITIME_GOVERNMENT";
    /// <summary>Beside <see cref="OwnWorld"/>.</summary>
    internal const string OwnScenario = "user://scenario.json";
    private Func<Watch>? openScenario;
    /// <summary>What the first page says of it. Null if there is none.</summary>
    private string? scenarioNote;

    internal Watch? Watch { get; private set; }

    /// <summary>What is drawn, whichever kind of run it is.</summary>
    internal IRun? Run => (IRun?)Desk ?? Watch;

    /// <summary>Whether it can be used is known before the button is pressed. Nothing takes the place of one that cannot.</summary>
    /// <param name="path">The scenario that was named at the start. Nothing takes its place.</param>
    /// <param name="own">Where the player can keep a scenario, so that no option is needed.</param>
    internal void LoadScenario(string? path, string? government, string? own = null)
    {
        (openScenario, scenarioNote) = (null, null);
        var from = "";
        if (path is null && Path.Exists(own)) (path, from) = (own, $" It is your own, from {own}.");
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
            (openScenario, scenarioNote) = (() => Watch.Open(scenario, government), first.Introduction + from);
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
            scenarioNote = $"The scenario cannot be used. {problem}{from}";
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
    private Control?[] ScenarioPart()
    {
        if (scenarioNote is null) return [];
        // A new text is first laid out one letter wide. With a long path in it, the page could keep that height.
        // So it has a width at once, and a key, without which the row of the world would be taken for this one.
        var note = Say(scenarioNote);
        note.CustomMinimumSize = new(600, 0);
        return [Row(Press("scenario-open", "Your scenario", BeginWatch, isOff: openScenario is null), note).Keyed("scenario-row")];
    }
}
