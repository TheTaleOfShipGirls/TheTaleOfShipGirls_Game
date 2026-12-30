using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>A scenario of the player's own in the same window: how it is read and opened. Its orders are in ConvoyCargo.cs.</summary>
public partial class Convoy
{
    /// <summary>A scenario, by its full path, and who is led in it. The variables are for a program that is started without a command line.</summary>
    internal const string ScenarioOption = "--scenario", ScenarioVariable = "MARITIME_SCENARIO", GovernmentOption = "--government", GovernmentVariable = "MARITIME_GOVERNMENT";
    private Func<Watch>? openScenario;
    /// <summary>Goes on with a save of it. True for the save before the last one.</summary>
    private Func<bool, Watch>? resumeScenario;
    /// <summary>When it was saved, or a problem with the save. True for the save before the last one.</summary>
    private Func<bool, string>? savedAt;
    private string? savedText;
    private bool hasSave, isEarlierSave;
    /// <summary>What the first page says of it. Null if none was named.</summary>
    private string? scenarioNote;

    internal Watch? Watch { get; private set; }

    /// <summary>What is drawn, whichever kind of run it is.</summary>
    internal IRun? Run => (IRun?)Desk ?? Watch;

    /// <summary>Whether it can be used is known before the button is pressed. Nothing takes the place of one that cannot.</summary>
    internal void LoadScenario(string? path, string? government)
    {
        (openScenario, resumeScenario, savedAt, scenarioNote) = (null, null, null, null);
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
            var bytes = File.ReadAllBytes(path);
            var scenario = new JsonScenarioSource().Load(new MemoryStream(bytes));
            OwnSaves Saves() => new(Store, Archive, bytes);
            var first = Watch.Open(scenario, government, Saves());
            (openScenario, scenarioNote) = (() => Watch.Open(scenario, government, Saves()), first.Introduction);
            resumeScenario = previous => Watch.Resume(scenario, government, Saves(), previous);
            savedAt = first.SavedAt;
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

    /// <summary>The last save, or the one before it if the last one cannot be read. The first page says which day it holds.</summary>
    private void FindOwnSave()
    {
        (hasSave, isEarlierSave, savedText) = (false, false, null);
        if (savedAt is null) return;
        try
        {
            (savedText, hasSave) = ($"Saved at {savedAt(false)}.", true);
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            savedText = Explain(error);
            if (error.Message != SaveCodes.Missing) FindEarlierSave();
        }
    }

    private void FindEarlierSave()
    {
        hasSave = false;
        try
        {
            (savedText, hasSave, isEarlierSave) = ($"{savedText} The save before it is from {savedAt!(true)}.", true, true);
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            // Then there is nothing to go on with, and the text says what is wrong with the last one.
        }
    }

    private void ResumeWatch()
    {
        try
        {
            Watch = resumeScenario!(isEarlierSave);
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            // It is whole, but from another version of the game.
            savedText = Explain(error);
            if (isEarlierSave) hasSave = false;
            else FindEarlierSave();
            Refresh();
            FocusFirst();
            return;
        }
        ShowWatch();
    }

    private void BeginWatch()
    {
        Watch = openScenario!();
        ShowWatch();
    }

    private void ShowWatch()
    {
        (screen, view, message, openRow) = (Screen.Run, Nothing, null, null);
        SetSpeed(0);
        Focus("speed-0");
    }

    /// <summary>On the first page, above everything else.</summary>
    private Control?[] ScenarioPart() => scenarioNote is null ? [] :
    [
        Row(Press("scenario-open", "Your scenario", BeginWatch, isOff: openScenario is null), Say(hasSave ? $"{scenarioNote} This starts anew, and saving it takes the place of your save." : scenarioNote)),
        resumeScenario is null ? null : Row(Press("scenario-resume", isEarlierSave ? "Resume the save before it" : "Resume your scenario", ResumeWatch, isOff: !hasSave), Say(savedText ?? ""))
    ];
}
