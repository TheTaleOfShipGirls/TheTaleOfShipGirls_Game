namespace Maritime;

/// <summary>Stores encoded saves by slot name. It does not interpret them.</summary>
public interface ICampaignStore
{
    /// <summary>Replace a slot safely and keep the save it held as the previous one.</summary>
    /// <remarks>If this throws, a complete save remains. It can already be the new one.</remarks>
    void Write(string slot, ReadOnlySpan<byte> save);

    /// <exception cref="InvalidDataException">SAVE_MISSING when there is nothing to read.</exception>
    byte[] Read(string slot, bool previous = false);
}

/// <summary>Keeps the days that a campaign no longer has in its state, for as long as a save can lead to them. It does not interpret them.</summary>
public interface IHistoryArchive
{
    /// <summary>Keep a part for good. Writing one again changes nothing, but it repairs one that is damaged.</summary>
    /// <param name="name">The checksum of the part, which no other part has.</param>
    void Write(string name, ReadOnlySpan<byte> part);

    /// <returns>Null if there is none or it cannot be read. Whether it is damaged is for the caller to see.</returns>
    byte[]? Read(string name);
}

public static class SaveCodes
{
    public const string Missing = "SAVE_MISSING";
    public const string Unreadable = "SAVE_UNREADABLE";
    public const string Format = "SAVE_FORMAT";
    public const string Rules = "SAVE_RULES";
    public const string Corrupt = "SAVE_CORRUPT";
    public const string Scenario = "SAVE_SCENARIO";
    public const string Invalid = "SAVE_INVALID";
}
