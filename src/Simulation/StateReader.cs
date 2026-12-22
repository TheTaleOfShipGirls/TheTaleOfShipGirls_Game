using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.World;

namespace Maritime.Simulation;

internal static partial class StateCodec
{
    private const int FormatVersion = 1;
    private const int RulesVersion = 1;

    /// <summary>Far beyond any real campaign, with ample room to keep counting.</summary>
    private const long LargestCounter = long.MaxValue / 2;

    public static byte[] Write(byte[] state)
    {
        using var output = new MemoryStream(state.Length + 128);
        using (var json = new Utf8JsonWriter(output))
        {
            json.WriteStartObject();
            json.WriteNumber("format", FormatVersion);
            json.WriteNumber("rules", RulesVersion);
            json.WriteString("checksum", Checksum(state));
            json.WritePropertyName("state");
            json.WriteRawValue(state);
            json.WriteEndObject();
        }
        return output.ToArray();
    }

    public static CampaignState Read(ReadOnlyMemory<byte> save, Scenario scenario, string fingerprint, WorldMap map)
    {
        var bytes = Unwrap(save);
        try
        {
            var saved = JsonSerializer.Deserialize<SavedState>(bytes, Options) ?? throw Invalid();
            if (saved.Scenario != fingerprint) throw new InvalidDataException(SaveCodes.Scenario);
            var state = Restore(saved, scenario, map);
            // Anything unsorted, repeated or otherwise unusual fails here.
            return Encode(fingerprint, state).AsSpan().SequenceEqual(bytes) ? state : throw Invalid();
        }
        catch (Exception error) when (error is JsonException or ArgumentException or OverflowException)
        {
            throw new InvalidDataException(SaveCodes.Invalid, error);
        }
    }

    private static byte[] Unwrap(ReadOnlyMemory<byte> save)
    {
        try
        {
            using var document = JsonDocument.Parse(save, new() { AllowDuplicateProperties = false });
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object || !root.TryGetProperty("format", out var format)
                || !format.TryGetInt32(out var formatVersion)) throw new InvalidDataException(SaveCodes.Unreadable);
            if (formatVersion != FormatVersion) throw new InvalidDataException(SaveCodes.Format);
            if (root.GetProperty("rules").GetInt32() != RulesVersion) throw new InvalidDataException(SaveCodes.Rules);
            var state = JsonMarshal.GetRawUtf8Value(root.GetProperty("state")).ToArray();
            return root.GetProperty("checksum").GetString() == Checksum(state)
                ? state : throw new InvalidDataException(SaveCodes.Corrupt);
        }
        catch (Exception error) when (error is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            throw new InvalidDataException(SaveCodes.Unreadable, error);
        }
    }

    private static CampaignState Restore(SavedState saved, Scenario scenario, WorldMap map)
    {
        if (Array.Exists(saved.Streams, item => item is null) || Array.Exists(saved.Escorts, item => item is null)
            || Array.Exists(saved.Pending, item => item is null) || Array.Exists(saved.LastOrders, item => item is null)
            || Array.Exists(saved.Log, item => item is null)) throw Invalid();

        var now = new SimTime(saved.Now);
        var fleet = Fleet.Restore(scenario, map, now, saved.Escorts.Select(
            escort => KeyValuePair.Create(new EscortId(escort.Id), Location(escort))));
        var schedule = Schedule<CampaignEvent>.Restore(now, saved.LastSequence, saved.Pending.Select(item => KeyValuePair.Create(
            new EventKey(new(item.Time), (Phase)item.Phase, item.Source, item.Sequence), Event(item))));
        var lastOrders = saved.LastOrders.ToImmutableSortedDictionary(order => order.Issuer, Order, StringComparer.Ordinal);

        // Each voyage has exactly one arrival, and each waiting order is due in the next minute.
        var arrivals = fleet.Escorts.Where(pair => pair.Value.Voyage is not null)
            .Select(pair => (pair.Key, pair.Value.Voyage!.Arrives)).ToHashSet();
        foreach (var (key, item) in schedule.Pending)
        {
            var fits = item switch
            {
                EscortDue due => key.Phase == Phase.Completion && key.Source == due.Escort.Value && arrivals.Remove((due.Escort, key.Time)),
                OrderDue due => key.Phase == Phase.Command && key.Source == due.Order.Issuer && key.Time == now.Plus(1)
                    && lastOrders.TryGetValue(key.Source, out var last) && (due.Order.Number < last.Number || due.Order == last),
                _ => false
            };
            if (!fits) throw Invalid();
        }
        var log = saved.Log.Select(Entry).ToImmutableList();
        if (arrivals.Count > 0 || lastOrders.Values.Any(order => order.Number is < 1 or > LargestCounter)
            || saved.LastSequence > LargestCounter || log.Any(entry => entry.Time.Minutes < 0 || entry.Time > now)
            || log.Zip(log.Skip(1)).Any(pair => pair.First.Time > pair.Second.Time)) throw Invalid();
        return new(schedule, RandomStreams.Restore(saved.Seed, saved.Streams.Select(
            stream => KeyValuePair.Create(stream.Name, stream.Position))), fleet, lastOrders, log);
    }

    private static EscortState Location(SavedEscort escort) => escort switch
    {
        { Station: { } station, Voyage: null } => EscortState.DockedAt(new(station)),
        { Station: null, Voyage: { } v } => EscortState.On(new(new(v.From), new(v.To), new(v.Departed), new(v.Arrives))),
        _ => throw Invalid()
    };

    private static CampaignEvent Event(SavedEvent item) => item switch
    {
        { Order: { } order, Escort: null } => new OrderDue(Order(order)),
        { Order: null, Escort: { } escort } => new EscortDue(new(escort)),
        _ => throw Invalid()
    };

    private static Order Order(SavedOrder order) =>
        new(order.Issuer, order.Number, new DispatchEscort(new(order.Escort), new(order.Destination)));

    private static CampaignEntry Entry(SavedEntry entry)
    {
        var time = new SimTime(entry.Time);
        return entry switch
        {
            { Order: { } order, Refusal: null, Escort: null, Station: null } => new OrderCarriedOut(time, Order(order)),
            { Order: { } order, Refusal: { } code, Escort: null, Station: null } => new OrderRefused(time, Order(order), code),
            { Order: null, Refusal: null, Escort: { } escort, Station: { } station } => new EscortArrived(time, new(escort), new(station)),
            _ => throw Invalid()
        };
    }

    private static InvalidDataException Invalid() => new(SaveCodes.Invalid);
}
