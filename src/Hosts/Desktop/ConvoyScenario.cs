using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>A scenario of the player's own in the same window: how it is read and opened. Its orders are in ConvoyCargo.cs.</summary>
public partial class Convoy
{
    /// <summary>A scenario, by its full path, and who is led in it. The variables are for a program that is started without a command line.</summary>
    internal const string ScenarioOption = "--scenario", ScenarioVariable = "MARITIME_SCENARIO", GovernmentOption = "--government", GovernmentVariable = "MARITIME_GOVERNMENT";
    /// <summary>Beside <see cref="OwnWorld"/>.</summary>
    internal const string OwnScenario = "user://scenario.json";
    private Func<Watch>? openScenario;
    /// <summary>Goes on with a save of it. True for the save before the last one.</summary>
    private Func<bool, Watch>? resumeScenario;
    /// <summary>When it was saved, or a problem with the save. True for the save before the last one.</summary>
    private Func<bool, string>? savedAt;
    private string? savedText, savedTime;
    private bool hasSave, isEarlierSave;
    /// <summary>Also one that cannot be opened. Another version of the game may still open it.</summary>
    private bool isSaveThere;
    /// <summary>The save on the disk is of another run than the open one, and whether the player agreed that it goes.</summary>
    private bool isOtherSave, mayReplace;
    /// <summary>What the first page says of it. Null if there is none.</summary>
    private string? scenarioNote;

    internal Watch? Watch { get; private set; }

    /// <summary>A save that was loaded and is shown in a moment.</summary>
    private Watch? loaded;

    /// <summary>What is drawn, whichever kind of run it is.</summary>
    internal IRun? Run => (IRun?)Desk ?? Watch;

    /// <summary>Whether it can be used is known before the button is pressed. Nothing takes the place of one that cannot.</summary>
    /// <param name="path">The scenario that was named at the start. Nothing takes its place.</param>
    /// <param name="own">Where the player can keep a scenario, so that no option is needed.</param>
    internal void LoadScenario(string? path, string? government, string? own = null)
    {
        (openScenario, resumeScenario, savedAt, scenarioNote) = (null, null, null, null);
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
            var bytes = File.ReadAllBytes(path);
            var scenario = new JsonScenarioSource().Load(new MemoryStream(bytes));
            OwnSaves Saves() => new(Store, Archive, bytes);
            var first = Watch.Open(scenario, government, Saves());
            (openScenario, scenarioNote) = (() => Watch.Open(scenario, government, Saves()), first.Introduction + from);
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
            scenarioNote = $"The scenario cannot be used. {problem}{from}";
            GD.Print($"SCENARIO_REFUSED {code}");
        }
    }

    /// <summary>The last save, or the one before it if the last one cannot be read. The first page says which day it holds.</summary>
    private void FindOwnSave()
    {
        (hasSave, isEarlierSave, isSaveThere, savedText) = (false, false, false, null);
        if (savedAt is null) return;
        try
        {
            savedTime = savedAt(false);
            (savedText, hasSave, isSaveThere) = ($"Saved at {savedTime}.", true, true);
        }
        catch (Exception error) when (IsFileProblem(error))
        {
            savedText = error.Message == SaveCodes.Missing ? "There is no save of it yet. If you changed the file, saves from before no longer fit it." : Explain(error);
            isSaveThere = error.Message != SaveCodes.Missing;
            if (isSaveThere) FindEarlierSave();
        }
    }

    private void FindEarlierSave()
    {
        hasSave = false;
        try
        {
            savedTime = savedAt!(true);
            (savedText, hasSave, isEarlierSave) = ($"{savedText} The save before it is from {savedTime}.", true, true);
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
            loaded = resumeScenario!(isEarlierSave);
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
    }

    /// <summary>
    /// Shows the run that was loaded. Loading takes up to 100 MB, so it is not drawn in the same go: the <see cref="Cleaner"/> comes
    /// first in each frame and has its turn between the two.
    /// </summary>
    private void ShowLoaded()
    {
        if (loaded is not { } run) return;
        loaded = null;
        if (screen != Screen.Start) return;
        (Watch, isOtherSave, mayReplace) = (run, false, false);
        ShowWatch();
    }

    private void BeginWatch()
    {
        (isOtherSave, mayReplace) = (isSaveThere, false);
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
    private Control?[] ScenarioPart()
    {
        if (scenarioNote is null) return [];
        // A new text is first laid out one letter wide. With a long path in it, the page could keep that height.
        // So it has a width at once, and a key, without which the row of the world would be taken for this one.
        static Label Note(string text)
        {
            var note = Say(text);
            note.CustomMinimumSize = new(600, 0);
            return note;
        }
        return
        [
            Row(Press("scenario-open", hasSave ? "Start your scenario anew" : "Your scenario", BeginWatch, isOff: openScenario is null), Note(scenarioNote)).Keyed("scenario-row"),
            resumeScenario is null ? null : Row(Press("scenario-resume", isEarlierSave ? "Resume the save before it" : "Resume your scenario", ResumeWatch, isOff: !hasSave), Note(savedText ?? "")).Keyed("resume-row")
        ];
    }
}
