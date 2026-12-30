using System.Text;
using Godot;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>The notices that go with the engine and the .NET runtime in every copy of the app.</summary>
public partial class Convoy
{
    /// <summary>In the engine's program for the Mac, and missing in its own list. Look again when the engine is updated.</summary>
    private const string Unlisted = """
        MoltenVK
            © 2015-2026, The Brenwill Workshop Ltd.
            Licence: Apache-2.0

        SPIRV-Tools, in MoltenVK
            © The Khronos Group Inc., Google Inc. and others
            Licence: Apache-2.0

        cereal, in MoltenVK
            © 2013-2022, Randolph Voorhies, Shane Grant
            Licence: BSD-3-clause
        """;
    /// <summary>Writes the same texts to a new file and ends. The package script puts it into the app, for a person who does not start it.</summary>
    private const string NoticesOption = "--notices";
    private string? notices;

    private void WriteNotices(string file)
    {
        try
        {
            using var writer = new StreamWriter(new FileStream(file, FileMode.CreateNew));
            writer.Write(Notices());
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException)
        {
            ConvoyCheck.Fail(this, "The notices could not be written.");
            return;
        }
        GetTree().Quit();
    }

    private void ShowNotices()
    {
        screen = Screen.Notices;
        Refresh();
        Focus("notices");
    }

    private PanelContainer NoticesPage()
    {
        // Kept as it is when the window changes its size, because laying out so long a text takes a moment.
        Control text = Find<TextEdit>(this, "notices") is not null ? new Kept().Keyed("notices") : new TextEdit { Text = notices ??= Notices(), Editable = false, WrapMode = TextEdit.LineWrappingMode.Boundary, TabInputMode = false, SizeFlagsVertical = SizeFlags.ExpandFill }.Keyed("notices").Wide();
        return new PanelContainer { ThemeTypeVariation = "Page" }.Keyed("page").At(0, 0, 1, 1).With(new VBoxContainer().With(
            Say("Licences", "Title"),
            Say("This program is built with the Godot Engine and .NET. Their licences ask that these texts go with every copy."),
            text,
            Row(Press("close", "Close (Esc)", GoToStart))));
    }

    /// <summary>The engine knows its own notices. Those of .NET are built into an exported app, because only that holds the runtime.</summary>
    internal static string Notices()
    {
        var text = new StringBuilder();
        void Part(string title, string body) => text.Append(title).Append("\n\n").Append(body.ReplaceLineEndings("\n").Trim()).Append("\n\n\n");

        Part("GODOT ENGINE", Engine.GetLicenseText());
        var parts = Engine.GetCopyrightInfo().SelectMany(component => component["parts"].AsGodotArray<Godot.Collections.Dictionary>()
            .Select(part => $"{component["name"]}\n{string.Join('\n', part["copyright"].AsStringArray().Select(x => $"    © {x}"))}\n    Licence: {part["license"]}"));
        Part("PARTS OF THE GODOT ENGINE", string.Join("\n\n", parts));
        Part("MORE PARTS OF THE GODOT ENGINE ON A MAC", Unlisted);
        foreach (var (name, licence) in Engine.GetLicenseInfo()) Part($"LICENCE: {name}", licence.AsString());
        if (Embedded("dotnet-licence.txt") is { } own && Embedded("dotnet-parts.txt") is { } others)
        {
            Part(".NET", own);
            Part("PARTS OF .NET", others);
        }
        else Part(".NET", "This copy uses the .NET that is installed on this computer. Its notices are in the folder of that installation.");
        return text.ToString();
    }

    private static string? Embedded(string name)
    {
        using var stream = typeof(Convoy).Assembly.GetManifestResourceStream(name);
        return stream is null ? null : new StreamReader(stream).ReadToEnd();
    }
}
