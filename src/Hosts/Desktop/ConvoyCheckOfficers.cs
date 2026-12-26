using Godot;

namespace Maritime.Desktop;

/// <summary>Opens officers' pages, with pictures that it draws itself.</summary>
internal sealed partial class ConvoyCheck
{
    private PictureFrame Frame => Convoy.Find<PictureFrame>(scene, "picture")!;

    private async Task Officers()
    {
        var folder = Directory.CreateTempSubdirectory("picture-check-").FullName;
        var inner = Directory.CreateDirectory(Path.Combine(folder, "inner")).FullName;
        // Wide and tall, with green edges that must be cut off. A stretched picture would show them.
        Paint(Path.Combine(inner, "officer-a2.png"), new(600, 250), new(200, 0, 200, 250));
        Paint(Path.Combine(inner, "officer-a4.png"), new(80, 300), new(0, 100, 80, 100));
        File.WriteAllText(Path.Combine(inner, "officer-a1.png"), "This is no picture.");
        Paint(Path.Combine(folder, "outside.png"), new(120, 150), new(0, 0, 120, 150));
        // The sample names no pictures. A name changes no result, so the run is the same.
        var named = 0;
        scene.LoadSample(sample => System.Text.RegularExpressions.Regex.Replace(sample, "\"id\": \"ch-(a[1-4])\",", x =>
        {
            named++;
            return $"{x.Value} \"picture\": \"officer-{x.Groups[1].Value}\",";
        }));
        Expect(named == 4, "names a picture for each officer");
        foreach (var keyboard in new[] { false, true })
        {
            byKeyboard = keyboard;
            scene.Pictures = new(null);
            await Use("calm");
            await Use("station-st-a1");
            await Use("panel-link-Person-ch-a2");
            foreach (var text in new[] { "Marrow", "Commands Amber Quay", "Amber Quay, since before the run", "Unchanged", "Nothing by your office yet", "None between you", "Of 20: tactics 7, logistics 13, administration 16" })
                Expect(Says(text), $"her page says \"{text}\"");
            ExpectInitials("M", "Marrow");
            var place = Frame.GetGlobalRect();
            Expect(place.Size == new Vector2(PictureFrame.Wide, PictureFrame.High), $"the frame has its size, not {place.Size}");
            await Look("officer-1-initials");
            // The same page with a folder of pictures.
            scene.Pictures = new(inner);
            scene.Refresh();
            await Look("officer-2-picture");
            Expect(Frame.Picture is not null && Frame.GetGlobalRect() == place && Frame.AccessibilityName == "Picture of Marrow" && !Says("no picture"), "her picture takes the place of her initials, and nothing moves");
            await ExpectCut();
            // Straight from one officer to the next, so that the same frame is used again.
            scene.Follow(new(Maritime.Desk.Place.Person, "ch-a1", ""));
            await Frames(2);
            ExpectInitials("T", "Teal");
            scene.Follow(new(Maritime.Desk.Place.Person, "ch-a4", ""));
            await Frames(2);
            Expect(Frame.Picture!.GetSize() == new Vector2(80, 300) && Frame.AccessibilityName == "Picture of Fulmar", "the next officer has a picture of her own");
            scene.Follow(new(Maritime.Desk.Place.Person, "ch-a2", ""));
            await Frames(2);
            // From one officer to another: the picture must not stay.
            await Use("panel-link-Station-st-a1");
            await Use("panel-link-Person-ch-a1");
            ExpectInitials("T", "Teal");
            Expect(Says("Meeting with Teal at Amber Quay"), "her page says what she was promised");
            await Look("officer-3-broken-picture");
            await Use("panel-link-Fleet-fl-a");
            await Use("panel-link-Person-ch-a4");
            Expect(Frame.Picture is not null && Says("Commands First Flotilla"), "a tall picture is shown too");
            await Look("officer-4-tall-picture");
            await ExpectCut();
            await Use("panel-link-Fleet-fl-a");
            await Use("panel-link-Person-ch-a3");
            ExpectInitials("L", "Lark");
            while (Has("panel")) await CloseTop();
            await Leave();
        }
        Paint(Path.Combine(inner, "officer-huge.png"), new(5000, 10), new(0, 0, 5000, 10));
        Expect(new Pictures(inner).Of("officer-huge") is null, "a huge picture is refused");
        await LongPage();
        Expect(new Pictures(inner).Of("officer-a2") is not null, "a picture is found by its name");
        foreach (var name in new[] { "../outside", "..", "", "officer-a2.png", "officer-a2\n", "inner/officer-a2" }) Expect(new Pictures(inner).Of(name) is null, $"'{name}' is no name of a picture");
        Expect(new Pictures("inner").Of("officer-a2") is null && new Pictures(Path.Combine(folder, "none")).Of("officer-a2") is null, "a folder that is not there has no pictures");
        scene.Pictures = new(null);
        scene.LoadSample();
        Directory.Delete(folder, recursive: true);
    }

    /// <summary>The page with the most text does not fit under a notice. What has the focus must still be seen.</summary>
    private async Task LongPage()
    {
        await Use("calm");
        Desk.InstructConvoy(["sh-a1", "sh-a2"]);
        await To(15841);
        Desk.InstructShip("sh-a1", "st-a1");
        await To(17300);
        Desk.InstructShip("sh-a1", "st-a2");
        await To(17301);
        foreach (var link in new[] { new Maritime.Desk.Link(Maritime.Desk.Place.Fleet, "fl-a", ""), new(Maritime.Desk.Place.Person, "ch-a1", "") })
        {
            scene.Follow(link);
            await Frames(5);
        }
        await Look("officer-5-long");
        var focused = scene.GetViewport().GuiGetFocusOwner();
        Control seen = focused;
        while (seen is not Scroll) seen = seen.GetParent<Control>();
        Expect(FocusIn("panel") && seen.GetGlobalRect().Encloses(focused.GetGlobalRect()), "what has the focus on a long page is seen");
        while (Has("panel")) await CloseTop();
        await Leave();
    }

    private void ExpectInitials(string initials, string name) => Expect(Frame.Picture is null && Frame.AccessibilityName == $"No picture of {name}"
        && Convoy.All(Frame).OfType<Label>().Select(x => x.Text).SequenceEqual([initials, "no picture"]), $"the frame of {name} says {initials} and no picture");

    /// <summary>Only the red middle is seen. Without a window nothing is drawn, so then only the figures are checked.</summary>
    private async Task ExpectCut()
    {
        var size = Frame.Picture!.GetSize();
        var cut = PictureFrame.Cut(size, Frame.Size);
        Expect(cut.GetCenter().IsEqualApprox(size / 2) && Math.Abs(cut.Size.Aspect() - Frame.Size.Aspect()) < 0.001f && new Rect2(Vector2.Zero, size).Grow(0.01f).Encloses(cut)
            && (Math.Abs(cut.Size.X - size.X) < 0.01f || Math.Abs(cut.Size.Y - size.Y) < 0.01f), $"the picture is cut about its middle, not {cut} of {size}");
        if (DisplayServer.GetName() == "headless") return;
        await scene.ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        var image = scene.GetViewport().GetTexture().GetImage();
        var area = Frame.GetGlobalRect().Grow(-6);
        foreach (var at in new[] { area.Position, area.End, area.GetCenter(), new(area.Position.X, area.End.Y), new(area.End.X, area.Position.Y) })
        {
            var pixel = image.GetPixelv((Vector2I)(at * image.GetWidth() / scene.Size.X));
            Expect(pixel.R > 0.8f && pixel.G < 0.2f, $"the middle of the picture fills the frame, not {pixel} at {at}");
        }
    }

    private static void Paint(string path, Vector2I size, Rect2I middle)
    {
        var image = Image.CreateEmpty(size.X, size.Y, false, Image.Format.Rgb8);
        image.Fill(Colors.Green);
        image.FillRect(middle, Colors.Red);
        Expect(image.SavePng(path) == Error.Ok, "draws a picture for the check");
    }
}
