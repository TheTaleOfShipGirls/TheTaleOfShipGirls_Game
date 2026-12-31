using System.Text.RegularExpressions;

namespace Maritime;

/// <summary>One file for each closed day in a folder, which all saves share. A file never changes, because its name is the checksum of what is in it.</summary>
public sealed partial class FileHistoryArchive(string folder) : IHistoryArchive
{
    public void Write(string name, ReadOnlySpan<byte> part)
    {
        var target = PathOf(name) ?? throw new ArgumentException("The name of a part is a checksum.", nameof(name));
        // Two saves can lead to the same days. A damaged file is replaced.
        if (Read(name) is { } there && there.AsSpan().SequenceEqual(part)) return;
        Directory.CreateDirectory(folder);
        // Two programs can save the same days at the same moment.
        var fresh = $"{target}.{Guid.NewGuid():N}.tmp";
        try
        {
            FileCampaignStore.WriteToDisk(fresh, part);
            if (!File.ReadAllBytes(fresh).AsSpan().SequenceEqual(part)) throw new IOException("The part was not written correctly.");
            File.Move(fresh, target, overwrite: true);
            Tidy();
        }
        catch
        {
            try { File.Delete(fresh); } catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    /// <summary>Delete what a program that was killed while it wrote has left. Another one may be writing now, so only what is an hour old. That it fails is no reason to fail a save.</summary>
    private void Tidy()
    {
        try
        {
            foreach (var left in Directory.EnumerateFiles(folder, "*.tmp").Where(x => LeftName().IsMatch(Path.GetFileName(x)) && File.GetLastWriteTimeUtc(x) < DateTime.UtcNow.AddHours(-1)))
                File.Delete(left);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    public byte[]? Read(string name)
    {
        // The name comes out of a file, so it could be anything.
        if (PathOf(name) is not { } path) return null;
        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private string? PathOf(string name) => PartName().IsMatch(name) ? Path.Combine(folder, name + ".json") : null;

    [GeneratedRegex(@"\A[0-9a-f]{64}\z")]
    private static partial Regex PartName();

    [GeneratedRegex(@"\A[0-9a-f]{64}\.json\.[0-9a-f]{32}\.tmp\z")]
    private static partial Regex LeftName();
}
