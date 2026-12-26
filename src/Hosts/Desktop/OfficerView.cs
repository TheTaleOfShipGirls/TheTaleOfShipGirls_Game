using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>An officer's page: her picture, who she is beside it, and the rest below.</summary>
public partial class Convoy
{
    private const int BesidePicture = 3;

    private Control OfficerView(Desk.Panel page, Portrait portrait)
    {
        var beside = new VBoxContainer().Wide();
        beside.AddThemeConstantOverride("separation", 0);
        foreach (var line in page.Lines.Take(BesidePicture)) beside.With(Say(line.Label, "Quiet"), Say(line.Text));
        // A label that repeats stands once.
        var rest = page.Lines.Skip(BesidePicture).ToList();
        var below = rest.Select((x, index) => index > 0 && rest[index - 1].Label == x.Label ? x with { Label = "" } : x);
        return new VBoxContainer().Keyed("officer").With(Row(PictureFrame.Of(page.Title, portrait, Pictures.Of(portrait.Picture)).Keyed("picture"), beside), Fields(below));
    }
}
