using Godot;

namespace Maritime.Desktop;

/// <summary>Presses the real controls and compares the result. Run by tools/check.sh.</summary>
internal static class UiCheck
{
    public static void Fail(Harbor scene, string message)
    {
        GD.PushError(message);
        scene.GetTree().Quit(1);
    }

    public static async void Run(Harbor scene)
    {
        // A new folder each time, so an old save can neither help nor be overwritten.
        var folder = Directory.CreateTempSubdirectory("harbor-check-");
        string? failure = null;
        try
        {
            scene.Store = new FileCampaignStore(folder.FullName);
            await Play(scene);
        }
        catch (Exception error)
        {
            failure = error.Message;
        }
        folder.Delete(recursive: true);
        if (failure is not null)
        {
            Fail(scene, failure);
            return;
        }
        GD.Print("UI_CHECK_OK");
        scene.GetTree().Quit();
    }

    private static async Task Play(Harbor scene)
    {
        await Frames(scene, 5);
        Expect(scene.Campaign.Now.Minutes == 0, "starts paused");
        var start = scene.Clock;

        scene.Choose("Kestrel", "Driftbank");
        Expect(scene.Dispatch.Disabled, "cannot dispatch to the current station");
        scene.Choose("Kestrel", "Lantern Bay");
        Press(scene.Dispatch);
        Expect(scene.Status.Contains("Waiting: player") && scene.Status.Contains("in port"), "shows the order as waiting while paused");
        Expect(scene.Dispatch.Disabled && scene.Notice != "", "does not offer the same order twice");

        await EachSpeed(scene, index => Press(scene.SpeedButton(index)));
        await EachSpeed(scene, index => Key(scene, index == 0 ? Godot.Key.P : Godot.Key.Key0 + index));
        Expect(scene.Clock != start && scene.Clock == scene.Campaign.Now.ToString(), "shows the time");
        Expect(scene.Status.Contains("at sea") && scene.Dispatch.Disabled && scene.Notice == "", "shows the voyage");
        Expect(scene.Log.Contains("Kestrel sails for Lantern Bay"), "shows the log");

        var saved = scene.Campaign.Checksum();
        Press(scene.Load);
        Expect(scene.Notice == "There is no save yet." && scene.Campaign.Checksum() == saved, "a missing save changes nothing");
        Press(scene.Save);
        Expect(scene.Notice == "Saved.", "saves");
        var first = await Finish(scene);

        Press(scene.SpeedButton(3));
        Press(scene.Load);
        Expect(scene.Notice == "Loaded and paused." && scene.Campaign.Checksum() == saved && scene.Pacer.Rate == 0, "loads the saved campaign and pauses");
        scene.Store.Write(Harbor.Slot, [1]);
        Press(scene.Load);
        Expect(scene.Notice.Contains(SaveCodes.Unreadable) && scene.Campaign.Checksum() == saved, "a damaged save changes nothing");
        Press(scene.SpeedButton(1));
        Expect(scene.Notice == "", "an old notice goes away");
        Expect(await Finish(scene) == first, "ends the same after loading");

        scene.Campaign.AdvanceTo(new(60 * SimTime.MinutesPerDay));
        var old = Harbor.Recent(scene.Campaign.View());
        Expect(scene.Campaign.View().Log.Count == 0 && old.StartsWith("Older days are not kept. Kept from Day ") && !old.Contains("Nothing yet"), "says that older days are not kept");

        Press(scene.SpeedButton(3));
        Press(scene.Restart);
        Expect(scene.Campaign.Now.Minutes == 0 && scene.Pacer.Rate == 0 && scene.Status.Contains("in port at Driftbank"), "starts again");
        Expect(scene.Log == "Nothing yet.", "has no entries at the start");
    }

    /// <summary>Choose every speed, then pause. Each must be faster than the one before.</summary>
    private static async Task EachSpeed(Harbor scene, Action<int> choose)
    {
        var slower = 0;
        for (var index = 1; index <= 3; index++)
        {
            choose(index);
            await Frames(scene, 1); // Keys arrive with the next frame.
            Expect(scene.Pacer.Rate > slower && scene.SpeedButton(index).ButtonPressed, $"speed {index} is faster and shown");
            slower = scene.Pacer.Rate;
            var before = scene.Campaign.Now;
            await Until(scene, () => scene.Campaign.Now > before);
        }
        choose(0);
        await Frames(scene, 2);
        var paused = scene.Campaign.Now;
        await Frames(scene, 10);
        Expect(scene.Campaign.Now == paused && scene.Pacer.Rate == 0 && scene.SpeedButton(0).ButtonPressed, "stays paused");
    }

    /// <summary>Run past the arrival, then to a fixed minute, and return the checksum.</summary>
    private static async Task<string> Finish(Harbor scene)
    {
        scene.Pacer.Rate = 2000;
        await Until(scene, () => scene.Campaign.Now.Minutes >= 400);
        scene.Pacer.Rate = 0;
        Expect(scene.Status.Contains("in port at Lantern Bay"), "arrives");
        scene.Campaign.AdvanceTo(new(5000));
        return scene.Campaign.Checksum();
    }

    private static void Press(Button button)
    {
        Expect(!button.Disabled, $"{button.Text} is enabled");
        button.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private static void Key(Harbor scene, Key key) => scene.GetViewport().PushInput(new InputEventKey { Keycode = key, Pressed = true });

    private static async Task Until(Harbor scene, Func<bool> done)
    {
        while (!done()) await Frames(scene, 1);
    }

    private static async Task Frames(Harbor scene, int count)
    {
        for (var i = 0; i < count; i++) await scene.ToSignal(scene.GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private static void Expect(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException($"Failed: {what}.");
    }
}
