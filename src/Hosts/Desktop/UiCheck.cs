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
        try
        {
            await Play(scene);
            GD.Print("UI_CHECK_OK");
            scene.GetTree().Quit();
        }
        catch (Exception error)
        {
            Fail(scene, error.Message);
        }
    }

    private static async Task Play(Harbor scene)
    {
        scene.Slot = "ui-check";
        await Frames(scene, 5);
        Expect(scene.Campaign.Now.Minutes == 0, "starts paused");

        scene.Choose("Kestrel", "Driftbank");
        Expect(scene.Dispatch.Disabled, "cannot dispatch to the current station");
        scene.Choose("Kestrel", "Lantern Bay");
        Press(scene.Dispatch);
        Expect(scene.Status.Contains("Waiting: player") && scene.Status.Contains("in port"), "shows the order as waiting while paused");

        Expect(scene.Dispatch.Disabled && scene.Notice != "", "does not offer the same order twice");

        Press(scene.SpeedButton(3));
        await Until(scene, () => scene.Campaign.Now.Minutes >= 20);
        Expect(scene.Status.Contains("at sea") && scene.Dispatch.Disabled && scene.Notice == "", "shows the voyage");
        Key(scene, Godot.Key.P);
        await Frames(scene, 2);
        var paused = scene.Campaign.Now;
        await Frames(scene, 10);
        Expect(scene.Campaign.Now == paused && scene.Pacer.Rate == 0, "stays paused");

        Press(scene.Save);
        Expect(scene.Notice == "Saved.", "saves");
        var saved = scene.Campaign.Checksum();
        var first = await Finish(scene);
        Press(scene.Load);
        Expect(scene.Campaign.Checksum() == saved && scene.Pacer.Rate == 0, "loads the saved campaign and pauses");
        Expect(await Finish(scene) == first, "ends the same after loading");

        Press(scene.Restart);
        Expect(scene.Campaign.Now.Minutes == 0 && scene.Status.Contains("Driftbank"), "starts again");
        scene.Slot = "ui-check-empty";
        Press(scene.Load);
        Expect(scene.Notice == "There is no save yet." && scene.Campaign.Now.Minutes == 0, "explains a missing save");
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
