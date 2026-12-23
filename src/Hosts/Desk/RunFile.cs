using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maritime.Desk;

public static class RunCodes
{
    public const string Missing = "RUN_MISSING";
    public const string Unreadable = "RUN_UNREADABLE";
    public const string Mismatch = "RUN_MISMATCH";
}

/// <summary>How a run began. An interrupted run meets a scripted disruption, which its save does not mention.</summary>
public enum RunKind { Calm, Interrupted }

/// <summary>What the desk remembers about one save.</summary>
/// <param name="Save">The SHA-256 of the save.</param>
/// <param name="Read">The inbox items that were opened.</param>
internal sealed record RunEntry(
    [property: JsonRequired] string Save, [property: JsonRequired] RunKind Kind, [property: JsonRequired] string[] Read);

/// <summary>
/// The file beside a save. It also names the last save and the one before it and is written first, so whichever
/// save remains after a crash has its entry. See ADR-0007.
/// </summary>
internal static class RunFile
{
    private const string Slot = "convoy", Companion = "convoy-run";
    private static readonly JsonSerializerOptions Json = new()
    {
        Converters = { new JsonStringEnumConverter(namingPolicy: null, allowIntegerValues: false) },
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow
    };

    public static void Write(ICampaignStore store, byte[] save, RunKind kind, IEnumerable<string> read)
    {
        var entries = new List<RunEntry> { new(Hash(save), kind, [.. read]) };
        foreach (var previous in new[] { false, true })
        {
            try
            {
                var entry = EntryOf(store, ReadSave(store, previous));
                if (entries.TrueForAll(x => x.Save != entry.Save)) entries.Add(entry);
            }
            catch (InvalidDataException)
            {
                // There is no usable pair to keep.
            }
        }
        store.Write(Companion, JsonSerializer.SerializeToUtf8Bytes(entries, Json));
        store.Write(Slot, save);
    }

    public static byte[] ReadSave(ICampaignStore store, bool previous = false) => store.Read(Slot, previous);

    /// <exception cref="InvalidDataException">The message is a code of <see cref="RunCodes"/>.</exception>
    public static RunEntry EntryOf(ICampaignStore store, byte[] save)
    {
        byte[] bytes;
        try
        {
            bytes = store.Read(Companion);
        }
        catch (InvalidDataException)
        {
            throw new InvalidDataException(RunCodes.Missing);
        }
        List<RunEntry?>? entries;
        try
        {
            entries = JsonSerializer.Deserialize<List<RunEntry?>>(bytes, Json);
        }
        catch (JsonException)
        {
            throw new InvalidDataException(RunCodes.Unreadable);
        }
        if (entries is null || entries.Any(entry => entry is null || entry.Save is null || entry.Read is null || entry.Read.Contains(null)))
            throw new InvalidDataException(RunCodes.Unreadable);
        var hash = Hash(save);
        return entries.FirstOrDefault(entry => entry!.Save == hash) ?? throw new InvalidDataException(RunCodes.Mismatch);
    }

    private static string Hash(byte[] save) => Convert.ToHexStringLower(SHA256.HashData(save));
}
