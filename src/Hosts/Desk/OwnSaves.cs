using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Maritime.Desk;

/// <summary>
/// Where the runs of one scenario of the player's own are kept: one save for each nation that is led, with the one before it. The name of
/// a save comes from the scenario file, so playing another file never overwrites it. See docs/plans/first-order.md.
/// </summary>
/// <param name="archive">Takes the days that a save no longer holds.</param>
/// <param name="scenario">The bytes of the scenario file. One that was changed is another scenario.</param>
public sealed class OwnSaves(ICampaignStore store, IHistoryArchive archive, ReadOnlySpan<byte> scenario)
{
    private readonly string scenario = Convert.ToHexStringLower(SHA256.HashData(scenario));

    internal IHistoryArchive Archive => archive;

    internal void Write(string government, SimTime at, byte[] save) => store.Write(SlotOf(government), Encode(new(government, at.Minutes, save, "")));

    /// <exception cref="InvalidDataException">The message is a code.</exception>
    internal (SimTime At, byte[] Save) Read(string government, bool previous)
    {
        var bytes = store.Read(SlotOf(government), previous);
        OwnRunFile? file;
        try
        {
            file = JsonSerializer.Deserialize<OwnRunFile>(bytes);
        }
        catch (JsonException)
        {
            throw new InvalidDataException(RunCodes.Unreadable);
        }
        // Only the exact bytes that were written are accepted, as for the convoy.
        return file is { Government: not null, Save: not null } && file.Government == government && Encode(file with { Checksum = "" }).AsSpan().SequenceEqual(bytes)
            ? (new(file.Minute), file.Save) : throw new InvalidDataException(RunCodes.Unreadable);
    }

    /// <summary>A slot takes 40 letters at most, and identifiers of a player's file can be longer.</summary>
    private string SlotOf(string government) => $"own-{Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes($"{scenario} {government}")))[..32]}";

    private static byte[] Encode(OwnRunFile open) => JsonSerializer.SerializeToUtf8Bytes(
        open with { Checksum = Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(open))) });

    /// <param name="Minute">When it was saved, so that it can be told without loading the campaign.</param>
    /// <param name="Checksum">The SHA-256 of the same record without a checksum.</param>
    private sealed record OwnRunFile([property: JsonRequired] string Government, [property: JsonRequired] long Minute, [property: JsonRequired] byte[] Save, [property: JsonRequired] string Checksum);
}
