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
        using (var file = new FileStream(fresh, FileMode.Create, FileAccess.Write))
        {
            file.Write(save);
            file.Flush(flushToDisk: true);
        }
        if (!File.ReadAllBytes(fresh).AsSpan().SequenceEqual(save)) throw new IOException("The save was not written correctly.");
        if (File.Exists(target))
        {
            // Copy, then rename, so the slot itself always holds a complete save.
            var copy = PathOf(slot, ".previous.tmp");
            File.Copy(target, copy, overwrite: true);
            File.Move(copy, PathOf(slot, ".previous.json"), overwrite: true);
        }
        File.Move(fresh, target, overwrite: true);
    }

    public byte[] Read(string slot, bool previous = false)
    {
        var path = PathOf(slot, previous ? ".previous.json" : ".json");
        return File.Exists(path) ? File.ReadAllBytes(path) : throw new InvalidDataException(SaveCodes.Missing);
    }

    private string PathOf(string slot, string ending) => SlotName().IsMatch(slot)
        ? Path.Combine(folder, slot + ending)
        : throw new ArgumentException("Use 1 to 40 lowercase letters, digits or hyphens.", nameof(slot));

    [GeneratedRegex(@"\A[a-z0-9-]{1,40}\z")]
    private static partial Regex SlotName();
}
