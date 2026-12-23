using System.Text.Json;

namespace Maritime.Desk;

/// <summary>The last three different runs that were played to the end on this machine, newest first.</summary>
public static class FinishedRuns
{
    private const string Slot = "convoy-finished";
    private const int Most = 3;

    /// <exception cref="InvalidDataException">The file cannot be read. The message is a code.</exception>
    public static IReadOnlyList<Column> Read(ICampaignStore store)
    {
        byte[] bytes;
        try
        {
            bytes = store.Read(Slot);
        }
        catch (InvalidDataException error) when (error.Message == SaveCodes.Missing)
        {
            return [];
        }
        try
        {
            var columns = JsonSerializer.Deserialize<List<Column?>>(bytes);
            // Rows are compared one by one, so every column needs the same ones.
            if (columns is null || columns.Any(x => x?.Heading is null || x.Rows is null || x.Rows.Any(row => row?.Label is null || row.Text is null))
                || columns.Select(x => string.Join('\n', x!.Rows.Select(row => row.Label))).Distinct().Count() > 1) throw new InvalidDataException(RunCodes.Unreadable);
            return [.. columns.OfType<Column>().Take(Most)];
        }
        catch (JsonException)
        {
            throw new InvalidDataException(RunCodes.Unreadable);
        }
    }

    /// <summary>Put a run first. It replaces an earlier one with the same heading.</summary>
    internal static void Add(ICampaignStore store, Column column)
    {
        IReadOnlyList<Column> earlier;
        try
        {
            earlier = Read(store);
        }
        catch (InvalidDataException)
        {
            // The file is damaged. The store keeps it as the previous one.
            earlier = [];
        }
        store.Write(Slot, JsonSerializer.SerializeToUtf8Bytes(earlier.Where(x => x.Heading != column.Heading).Prepend(column).Take(Most)));
    }
}
