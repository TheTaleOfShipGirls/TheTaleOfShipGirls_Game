using System.Security.Cryptography;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.Unicode;

namespace Maritime.Simulation;

/// <summary>Converts state to and from canonical JSON. Property order is fixed and collections are sorted.</summary>
internal static partial class StateCodec
{
    private static readonly JsonSerializerOptions Options = new()
    {
        // Part of the save format. Everything outside ASCII is escaped, so the bytes do not depend
        // on which characters a runtime's Unicode version knows.
        Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin),
        AllowDuplicateProperties = false,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        RespectNullableAnnotations = true,
        RespectRequiredConstructorParameters = true,
        UnmappedMemberHandling = JsonUnmappedMemberHandling.Disallow,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    public static byte[] Encode(string scenario, CampaignState state) => JsonSerializer.SerializeToUtf8Bytes(
        new SavedState(
            scenario,
            state.Schedule.Now.Minutes,
            state.Schedule.LastSequence,
            state.Random.Seed,
            [.. state.Random.Positions.Select(pair => new SavedStream(pair.Key, pair.Value))],
            [.. state.Fleet.Escorts.Select(pair => new SavedEscort(pair.Key.Value, pair.Value.Station?.Value,
                pair.Value.Voyage is { } v ? new(v.From.Value, v.To.Value, v.Departed.Minutes, v.Arrives.Minutes) : null))],
            [.. state.Schedule.Pending.Select(pair => Save(pair.Key, pair.Value))],
            [.. state.LastOrders.Values.Select(Save)],
            [.. state.Log.Select(Save)]), Options);

    public static string Checksum(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>Identifies scenario content. The order of entries and the file's formatting do not matter.</summary>
    public static string Fingerprint(Scenario scenario) => Checksum(JsonSerializer.SerializeToUtf8Bytes(scenario with
    {
        Stations = [.. scenario.Stations.Order(StringComparer.Ordinal)],
        Routes = [.. scenario.Routes.OrderBy(route => route.From, StringComparer.Ordinal)
            .ThenBy(route => route.To, StringComparer.Ordinal)],
        Escorts = [.. scenario.Escorts.OrderBy(escort => escort.Id, StringComparer.Ordinal)]
    }, Options));

    private static SavedEvent Save(Kernel.EventKey key, CampaignEvent item) => item switch
    {
        OrderDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, Save(due.Order)),
        EscortDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, null, due.Escort.Value),
        _ => throw new NotSupportedException(item.GetType().Name)
    };

    private static SavedOrder Save(Order order) => order.Command switch
    {
        DispatchEscort dispatch => new(order.Issuer, order.Number, dispatch.Escort.Value, dispatch.Destination.Value),
        _ => throw new NotSupportedException(order.Command.GetType().Name)
    };

    private static SavedEntry Save(CampaignEntry entry) => entry switch
    {
        OrderCarriedOut done => new(entry.Time.Minutes, Save(done.Order), null, null, null),
        OrderRefused refused => new(entry.Time.Minutes, Save(refused.Order), refused.Code, null, null),
        EscortArrived arrived => new(entry.Time.Minutes, null, null, arrived.Escort.Value, arrived.Station.Value),
        _ => throw new NotSupportedException(entry.GetType().Name)
    };
}

internal sealed record SavedState(
    string Scenario, long Now, long LastSequence, ulong Seed, SavedStream[] Streams,
    SavedEscort[] Escorts, SavedEvent[] Pending, SavedOrder[] LastOrders, SavedEntry[] Log);
internal sealed record SavedStream(string Name, ulong Position);
internal sealed record SavedEscort(string Id, string? Station = null, SavedVoyage? Voyage = null);
internal sealed record SavedVoyage(string From, string To, long Departed, long Arrives);
internal sealed record SavedEvent(long Time, int Phase, string Source, long Sequence, SavedOrder? Order = null, string? Escort = null);
internal sealed record SavedOrder(string Issuer, long Number, string Escort, string Destination);
internal sealed record SavedEntry(long Time, SavedOrder? Order = null, string? Refusal = null, string? Escort = null, string? Station = null);
