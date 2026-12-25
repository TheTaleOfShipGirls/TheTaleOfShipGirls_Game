using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maritime.Desk;

public static class RunCodes
{
    /// <summary>The file is damaged, was changed by hand or is something else.</summary>
    public const string Unreadable = "RUN_UNREADABLE";
}

/// <summary>What to tell a player about a file that is not used.</summary>
public static class FileProblems
{
    /// <param name="code">The message of the exception that refused it.</param>
    public static string Explain(string code) => code switch
    {
        SaveCodes.Missing => "There is no save yet.",
        SaveCodes.Format or SaveCodes.Rules => $"This save is from another version of the game and cannot be used here. ({code})",
        SaveCodes.Scenario => $"This save belongs to another scenario. ({code})",
        // A run file has no version of its own, so one of a later form looks damaged.
        _ => $"This file is damaged, was changed, or is from another version of the game. ({code})"
    };
}

/// <summary>How a run began. An interrupted run meets a scripted disruption, which the campaign's save does not mention.</summary>
public enum RunKind { Calm, Interrupted }

/// <summary>
/// One stored run: the campaign's save, and beside it in the same file what only the desk knows. The two kinds of run
/// have equal saves until the interruption, so a save in a file of its own could be taken for the other kind.
/// See ADR-0007.
/// </summary>
/// <param name="Read">The inbox items that were opened.</param>
/// <param name="Checksum">The SHA-256 of the same record without a checksum.</param>
internal sealed record RunFile([property: JsonRequired] string Kind, [property: JsonRequired] string[] Read,
    [property: JsonRequired] byte[] Save, [property: JsonRequired] string Checksum)
{
    private const string Slot = "convoy";

    public static void Write(ICampaignStore store, byte[] save, RunKind kind, IEnumerable<string> read) =>
        store.Write(Slot, Encode(new(kind.ToString(), [.. read], save, "")));

    /// <exception cref="InvalidDataException">The message is a code.</exception>
    public static (RunFile File, RunKind Kind) Load(ICampaignStore store, bool previous)
    {
        var bytes = store.Read(Slot, previous);
        RunFile? file;
        try
        {
            file = JsonSerializer.Deserialize<RunFile>(bytes);
        }
        catch (JsonException)
        {
            throw new InvalidDataException(RunCodes.Unreadable);
        }
        // Only the exact bytes that the desk itself would write are accepted, so nothing has to be checked value by value.
        if (file is not { Kind: not null, Read: not null, Save: not null } || file.Read.Contains(null)
            || !Encode(file with { Checksum = "" }).AsSpan().SequenceEqual(bytes)) throw new InvalidDataException(RunCodes.Unreadable);
        foreach (var kind in Enum.GetValues<RunKind>())
            if (kind.ToString() == file.Kind) return (file, kind);
        throw new InvalidDataException(RunCodes.Unreadable);
    }

    private static byte[] Encode(RunFile open) => JsonSerializer.SerializeToUtf8Bytes(
        open with { Checksum = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(open))) });
}
