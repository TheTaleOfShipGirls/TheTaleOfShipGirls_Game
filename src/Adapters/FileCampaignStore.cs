using System.Text.RegularExpressions;

namespace Maritime;

/// <summary>One JSON file per slot in a folder outside the checkout.</summary>
public sealed partial class FileCampaignStore(string folder) : ICampaignStore
{
    public void Write(string slot, ReadOnlySpan<byte> save)
    {
        var target = PathOf(slot, ".json");
        var fresh = PathOf(slot, ".tmp");
        Directory.CreateDirectory(folder);
        WriteToDisk(fresh, save);
        if (!File.ReadAllBytes(fresh).AsSpan().SequenceEqual(save)) throw new IOException("The save was not written correctly.");
        // Put the new save in place before touching the previous one. The slot may be damaged,
        // so until then the previous save could be the only good copy.
        var replaces = File.Exists(target);
        var copy = PathOf(slot, ".previous.tmp");
        if (replaces) WriteToDisk(copy, File.ReadAllBytes(target));
        File.Move(fresh, target, overwrite: true);
        if (replaces) File.Move(copy, PathOf(slot, ".previous.json"), overwrite: true);
    }

    public byte[] Read(string slot, bool previous = false)
    {
        var path = PathOf(slot, previous ? ".previous.json" : ".json");
        return File.Exists(path) ? File.ReadAllBytes(path) : throw new InvalidDataException(SaveCodes.Missing);
    }

    internal static void WriteToDisk(string path, ReadOnlySpan<byte> bytes)
    {
        using var file = new FileStream(path, FileMode.Create, FileAccess.Write);
        file.Write(bytes);
        file.Flush(flushToDisk: true);
    }

    private string PathOf(string slot, string ending) => SlotName().IsMatch(slot)
        ? Path.Combine(folder, slot + ending)
        : throw new ArgumentException("Use 1 to 40 lowercase letters, digits or hyphens.", nameof(slot));

    [GeneratedRegex(@"\A[a-z0-9-]{1,40}\z")]
    private static partial Regex SlotName();
}
