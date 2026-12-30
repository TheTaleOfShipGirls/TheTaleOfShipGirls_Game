using Godot;

namespace Maritime.Desktop;

/// <summary>Opens the licences. In an exported app this proves that the package holds the notices of all it contains.</summary>
internal sealed partial class ConvoyCheck
{
    private async Task Licences()
    {
        foreach (var keyboard in new[] { false, true })
        {
            byKeyboard = keyboard;
            await Use("notices-open");
            Expect(scene.FocusKey() == "notices", "the licences can be read with keys at once");
            await Look("licences");
            var shown = Convoy.Find<TextEdit>(scene, "notices")!;
            Expect(!shown.Editable && shown.GetThemeColor("font_readonly_color") == Desktop.Look.Ink, "they are to be read, and nothing else");
            var edge = ((StyleBoxFlat)scene.Theme.GetStylebox("panel", "Sheet")).BorderColor;
            Expect(Convoy.Find<PanelContainer>(scene, "page")!.ThemeTypeVariation == "Page" && ((StyleBoxFlat)shown.GetThemeStylebox("read_only")).BorderColor == edge, "they have the paper and the edge of the other panels");
            await Press(Key.Pagedown);
            Expect(shown.GetCaretLine() > 0, "Page Down goes on");
            var place = shown.GetCaretLine();
            scene.Refresh();
            await Frames(1);
            Expect(Convoy.Find<TextEdit>(scene, "notices") == shown && shown.GetCaretLine() == place && scene.FocusKey() == "notices", "a window of another size keeps the text, the place and the focus");
            await Press(Key.Tab);
            Expect(scene.FocusKey() == "close", "Tab leaves the text");
            await Press(Key.Escape);
            Expect(scene.FocusKey() == "title" && !Has("notices"), "Esc leads back to the first page");
        }

        var text = Convoy.Notices();
        // One sentence of each, so that a text that was cut or is empty fails too.
        string[] engine = ["Godot Engine contributors", "FreeType", "development of collaborative font projects", "Mbed TLS", "MoltenVK", "SPIRV-Tools", "cereal"];
        string[] runtime = ["Copyright (c) .NET Foundation and Contributors", "License notice for Slicing-by-8", "License notice for Brotli"];
        var isPackaged = !OS.HasFeature("editor");
        foreach (var words in isPackaged ? engine.Concat(runtime) : engine) Expect(text.Contains(words, StringComparison.Ordinal), $"the licences name {words}");
        Expect(isPackaged != text.Contains("installed on this computer", StringComparison.Ordinal), "and say whose .NET this is");
        foreach (var (name, _) in Engine.GetLicenseInfo()) Expect(text.Contains($"LICENCE: {name}", StringComparison.Ordinal), $"the licences hold {name}");
        // Beside the program, so that they can be read without starting it.
        if (isPackaged) Expect(File.ReadAllText(Path.Combine(OS.GetExecutablePath().GetBaseDir(), "../Resources/Licences.txt")) == text, "the file in the app says the same as the page");
        GD.Print($"NOTICES_OK {(isPackaged ? "Godot and .NET" : "Godot")}, {text.Length} characters");
    }
}
