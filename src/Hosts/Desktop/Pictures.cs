using System.Buffers.Binary;
using System.Text.RegularExpressions;
using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>
/// Pictures of officers from a folder of the player's, each read once. Without a folder, a file or a readable file there
/// is none, and nothing waits for it. No log names a file or the folder. See docs/plans/screens.md.
/// </summary>
internal sealed partial class Pictures
{
    /// <summary>The folder, by its full path. The variable is for a program that is started without a command line.</summary>
    internal const string Option = "--pictures", Variable = "MARITIME_PICTURES";
    private const int Longest = 4096;
    private static readonly byte[] Png = [0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a];
    private readonly Dictionary<string, Texture2D?> known = [];
    private readonly string? folder;

    public Pictures(string? folder)
    {
        // The engine changes the working folder, so a relative path would mean another one.
        if (folder is null || (Path.IsPathFullyQualified(folder) && Directory.Exists(folder))) this.folder = folder;
        else GD.Print("PICTURES_REFUSED The folder of pictures must exist and be named by its full path. Initials take the place of all pictures.");
    }

    /// <returns>Null if there is no picture of that name.</returns>
    public Texture2D? Of(string? name)
    {
        // Such a name cannot leave the folder.
        if (folder is null || name is null || !Name().IsMatch(name)) return null;
        if (!known.TryGetValue(name, out var picture)) known[name] = picture = Read(Path.Combine(folder, name + ".png"));
        return picture;
    }

    private static ImageTexture? Read(string path)
    {
        try
        {
            if (!Path.Exists(path)) return null;
            var bytes = File.ReadAllBytes(path);
            using var image = new Image();
            // The engine reports an error of its own for what is no PNG at all, and a huge one would stop the game.
            if (IsPngToShow(bytes) && image.LoadPngFromBuffer(bytes) == Error.Ok && !image.IsEmpty())
            {
                image.GenerateMipmaps();
                return ImageTexture.CreateFromImage(image);
            }
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
        }
        GD.Print("PICTURE_UNREADABLE A picture could not be read. The initials take its place.");
        return null;
    }

    /// <summary>A PNG begins with its mark, and its width and height stand at 16 and 20.</summary>
    private static bool IsPngToShow(ReadOnlySpan<byte> bytes) => bytes.Length > 24 && bytes.StartsWith(Png)
        && BinaryPrimitives.ReadUInt32BigEndian(bytes[16..]) <= Longest && BinaryPrimitives.ReadUInt32BigEndian(bytes[20..]) <= Longest;

    [GeneratedRegex(@"\A[A-Za-z0-9-]+\z")]
    private static partial Regex Name();
}

/// <summary>An officer's picture, cut to the frame about its middle and never stretched, or her initials in the same frame.</summary>
public partial class PictureFrame : PanelContainer
{
    internal const float Wide = 120, High = 150;
    private const int Edge = 2;
    internal Texture2D? Picture { get; private set; }

    public PictureFrame() => (ThemeTypeVariation, CustomMinimumSize, SizeFlagsVertical, TextureFilter) = ("Frame", new(Wide, High), SizeFlags.ShrinkBegin, TextureFilterEnum.LinearWithMipmaps);

    internal static PictureFrame Of(string name, Portrait portrait, Texture2D? picture)
    {
        var frame = new PictureFrame { Picture = picture, AccessibilityName = picture is null ? $"No picture of {name}" : $"Picture of {name}" };
        if (picture is not null) return frame;
        var (initials, none) = (Look.Say(portrait.Initials, "Initials", wraps: false), Look.Say("no picture", "Quiet", wraps: false));
        initials.HorizontalAlignment = none.HorizontalAlignment = HorizontalAlignment.Center;
        var middle = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center }.With(initials, none);
        return frame.With(middle);
    }

    internal void Take(PictureFrame wanted)
    {
        AccessibilityName = wanted.AccessibilityName;
        if (Picture == wanted.Picture) return;
        Picture = wanted.Picture;
        QueueRedraw();
    }

    /// <summary>The largest part of a picture about its middle that has the shape of the frame.</summary>
    internal static Rect2 Cut(Vector2 picture, Vector2 frame)
    {
        var size = frame * Math.Min(picture.X / frame.X, picture.Y / frame.Y);
        return new((picture - size) / 2, size);
    }

    public override void _Draw()
    {
        if (Picture is null) return;
        var inside = new Rect2(Vector2.Zero, Size).Grow(-Edge);
        DrawTextureRectRegion(Picture, inside, Cut(Picture.GetSize(), inside.Size));
    }
}
