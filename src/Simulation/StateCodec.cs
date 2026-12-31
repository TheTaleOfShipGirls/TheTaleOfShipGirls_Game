using System.Collections.Immutable;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.People;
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
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new Minutes(), new Goods() }
    };

    public static byte[] Encode(string scenario, CampaignState state) => JsonSerializer.SerializeToUtf8Bytes(
        new SavedState(
            scenario,
            state.Schedule.Now.Minutes,
            state.Schedule.LastSequence,
            state.Random.Seed,
            [.. state.Random.Positions.Select(pair => new SavedStream(pair.Key, pair.Value))],
            [.. state.Fleet.Escorts.Select(pair => new SavedEscort(pair.Key.Value, pair.Value.Station?.Value,
                pair.Value.Voyage is { } v ? new(v.From.Value, v.To.Value, v.Departed.Minutes, v.Arrives.Minutes, v.Convoy?.Value, v.Pace, v.Stay?.Waters.Value, v.Stay?.There.Minutes, v.Stay?.Leaves.Minutes) : null, state.Fleet.Damaged.TryGetValue(pair.Key, out var left) ? left : null))],
            [.. state.Schedule.Pending.Select(pair => Save(pair.Key, pair.Value))],
            [.. state.LastOrders.Values.Select(Save)],
            [.. state.Log.Select(Save)],
            // Left out when empty, so a v1 world is written as before.
            List(state.Waiting.Select(Save)),
            List(state.Convoys.Voyages.Select(pair => new SavedConvoy(pair.Key.Value, [.. pair.Value.Escorts.Select(ship => ship.Value)],
                pair.Value.Departed.Minutes, pair.Value.Arrives.Minutes, pair.Value.Delay, pair.Value.By))),
            List(state.Stores.Stations.Select(pair => new SavedStock(pair.Key.Value, [.. pair.Value.Stock.Values], [.. pair.Value.Reserve.Values], pair.Value.Job))),
            List(state.Priorities.Select(pair => new SavedPriority(pair.Key, pair.Value))),
            List(state.Delegated),
            List(state.Disruptions),
            List(state.Posts.Holders.Keys.Union(state.Posts.Appointed.Keys).Order(StringComparer.Ordinal).Select(post => new SavedPost(
                post, state.Posts.Holders.GetValueOrDefault(post), state.Posts.Appointed.GetValueOrDefault(post)?.Officer, state.Posts.Appointed.GetValueOrDefault(post)?.Event))),
            List(state.Society.Commitments.Values),
            List(state.Society.Letters.Values),
            List(state.Society.Promises.Values),
            List(state.Society.Trusts.Values),
            List(state.Events.Kept),
            List(state.Passages.Ships.Values),
            List(state.Passages.Convoys.Values),
            // Side by side, because a name for each value would make up most of a long save.
            List(state.Knowledge.Readers.Values.Select(Save)),
            List(state.Knowledge.OnTheWay.Values.Select(x => new SavedNews(x.Event, [.. x.Readers.Select(reader => reader.Id)], [.. x.Readers.Select(reader => reader.Reason)], x.Order))),
            state.Events.First == 1 ? null : state.Events.First,
            List(state.Events.Held.Values),
            state.Events.Since == 0 ? null : state.Events.Since,
            state.Events.Part,
            state.Events.EffectsPart,
            List(state.Events.Refused.Select(x => new SavedCount(x.Key, x.Value))),
            List(state.Events.ConvoyOrders.Values.Select(Save)),
            List(state.Daybook.Troubles),
            List(state.Daybook.Closings.Select(x => new SavedClosing(x.Day, [.. x.Stock.Values.Select(stock => stock.Values.ToArray())], List(x.Troubles), List(x.Jobs.Select(job => new SavedJob(job.Key.Value, job.Value)))))),
            List(state.Daybook.ReserveChanges),
            List(state.Stores.Projects.Select(pair => new SavedProject(pair.Key, pair.Value.Receiver.Value, pair.Value.DaysDone))),
            List(state.Stores.Cargo.Values.Select(x => new SavedCargo(x.Voyage!.From.Value, x.To.Value, x.Voyage.Departed.Minutes, x.Voyage.Arrives.Minutes, x.Voyage.Event, x.Goods))),
            List(state.Stores.Sent.Select(x => new SavedSent(x.Key.From.Value, x.Key.To.Value, x.Value.Amount, x.Value.Event))),
            List(state.Stores.Shipments.SelectMany(x => x.Value)),
            List(state.Daybook.ShipmentChanges),
            List(state.Fleet.Built.Values),
            List(state.Agreements.All.Values),
            List(state.Daybook.Unsent),
            List(state.Written),
            List(state.Fleet.Sunk.Select(x => x.Value)),
            List(state.Battles is { } battles ? ZoneRules.Save(battles) : []),
            List(state.Guns.Select(x => new SavedGuns(x.Key.Value, x.Value))),
            List(state.Holders.Select(x => new SavedHolder(x.Key, x.Value)))), Options);

    /// <summary>One day for the archive, with the name of the part before it. Its own name is the checksum of these bytes.</summary>
    public static byte[] Close(long day, string? previous, IEnumerable<EventRecord> events, IEnumerable<CampaignEntry> log, IEnumerable<Reader> learned, bool withDeciders) =>
        JsonSerializer.SerializeToUtf8Bytes(new SavedDay(day, previous, List(events.Select(x => withDeciders ? x : Clear(x))),
            List(log.Select(x => Save(withDeciders ? x : Clear(x)))),
            List(learned.Select(x => Save(x) with { Count = null, Silences = null, Numbers = [.. x.Known.Select(known => known.Number)] }))), Options);

    /// <returns>Null if these bytes are no such day.</returns>
    public static SavedDay? ReadDay(byte[] part)
    {
        try
        {
            return JsonSerializer.Deserialize<SavedDay>(part, Options) is { } day && Array.TrueForAll(day.Events ?? [], x => x is not null) && Array.TrueForAll(day.Learned ?? [],
                x => x is { Events: { } events, Reasons: { } reasons, As: { } flags, Numbers: { } numbers }
                    && numbers.Length == events.Length && reasons.Length == events.Length && flags.Length == events.Length) ? day : null;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static SavedReader Save(Reader reader)
    {
        // The last ones are numbered without a gap up to the count, so only those before the last gap need a number.
        var (known, before) = (reader.Known, reader.Known.Count);
        while (before > 0 && known[before - 1].Number == reader.Count - known.Count + before) before--;
        return new(reader.Id, [.. known.Select(x => x.Event)], [.. known.Select(x => x.Reason)],
            [.. known.Select(x => x.Flags)], List(reader.Silences),
            List(known.Take(before).Select(x => x.Number)), reader.Count == known.Count ? null : reader.Count);
    }

    /// <summary>For comparisons only. A save always says who decided.</summary>
    public static CampaignState WithoutDeciders(CampaignState state)
    {
        return state with
        {
            LastOrders = state.LastOrders.SetItems(state.LastOrders.Select(pair => KeyValuePair.Create(pair.Key, Clear(pair.Value)))),
            Waiting = [.. state.Waiting.Select(Clear)],
            Log = [.. state.Log.Select(Clear)],
            // The second name covers what was cut, and leaves out who decided it.
            Events = state.Events with
            {
                Kept = [.. state.Events.Kept.Select(Clear)],
                Held = state.Events.Held.SetItems(state.Events.Held.Select(x => KeyValuePair.Create(x.Key, Clear(x.Value)))),
                ConvoyOrders = state.Events.ConvoyOrders.SetItems(state.Events.ConvoyOrders.Select(x => KeyValuePair.Create(x.Key, Clear(x.Value)))),
                Part = null
            },
            Passages = state.Passages with { Ships = state.Passages.Ships.SetItems(state.Passages.Ships.Select(x => KeyValuePair.Create(x.Key, x.Value with { DecidedBy = default }))) }
        };
    }

    private static Order Clear(Order order) => order with { DecidedBy = default };
    private static EventRecord Clear(EventRecord item) => item with { DecidedBy = default };
    private static CampaignEntry Clear(CampaignEntry entry) => entry switch
    {
        OrderCarriedOut x => x with { Order = Clear(x.Order) },
        OrderRefused x => x with { Order = Clear(x.Order) },
        OrderReplaced x => x with { Order = Clear(x.Order) },
        _ => entry
    };

    private sealed class Minutes : JsonConverter<SimTime>
    {
        public override SimTime Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => new(reader.GetInt64());
        public override void Write(Utf8JsonWriter writer, SimTime value, JsonSerializerOptions options) => writer.WriteNumberValue(value.Minutes);
    }

    private sealed class Goods : JsonConverter<GoodAmounts>
    {
        public override GoodAmounts Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options) => new(JsonSerializer.Deserialize<Dictionary<string, long>>(ref reader, options) ?? throw new JsonException());
        public override void Write(Utf8JsonWriter writer, GoodAmounts value, JsonSerializerOptions options)
        {
            writer.WriteStartObject();
            foreach (var (good, amount) in value.Amounts) writer.WriteNumber(good, amount);
            writer.WriteEndObject();
        }
    }

    private static T[]? List<T>(IEnumerable<T> items) => items.ToArray() is { Length: > 0 } list ? list : null;

    public static string Checksum(ReadOnlySpan<byte> bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    /// <summary>
    /// Identifies everything in a scenario that can change a result. The order of entries, the file's
    /// formatting and display names do not matter.
    /// </summary>
    public static string Fingerprint(Scenario scenario) =>
        Checksum(scenario.Details is { } file ? Canonical(file) : Canonical(scenario));

    private static byte[] Canonical(ScenarioV2 file) => JsonSerializer.SerializeToUtf8Bytes(file with
    {
        Names = ImmutableDictionary<string, string>.Empty,
        // Without an effect no rule reads the weights, so they may be tuned under a saved campaign.
        Fitness = file.Fitness?.Effect is null ? null : file.Fitness,
        // Names of ships are names like all others.
        Governments = Sorted(file.Governments.Select(x => x with { ShipNames = null }), x => x.Id),
        Factions = Sorted(file.Factions, x => x.Id),
        Stations = Sorted(file.Stations, x => x.Id),
        Routes = Sorted(file.Routes),
        Fleets = Sorted(file.Fleets, x => x.Id),
        Escorts = Sorted(file.Escorts, x => x.Id),
        Characters = Sorted(file.Characters.Select(x => x with { Factions = Sorted(x.Factions, id => id), Picture = null }), x => x.Id),
        Posts = Sorted(file.Posts, x => x.Id),
        Economy = file.Economy is not { Plan: var plan } economy ? null : new(plan with
        {
            Goods = Sorted(plan.Goods, x => x),
            Classes = Sorted(plan.Classes.Select(x => x with { Makes = Sorted(x.Makes), Uses = Sorted(x.Uses), Opening = Sorted(x.Opening), Reserve = Sorted(x.Reserve), Full = Sorted(x.Full) }), x => x.Id),
            Hulls = Sorted(plan.Hulls, x => x.Id),
            Labels = null
        }, Sorted(economy.Stations.Select(x => x with { Makes = x.Makes is { } own ? Sorted(own) : null, Opening = x.Opening is { } first ? Sorted(first) : null }), x => x.Id),
            // The order of one station's own is the order of their turns. Between stations it means nothing.
            economy.Shipments is not { Length: > 0 } shipments ? null : Sorted(shipments, x => x.From)),
        Fixture = file.Fixture is not { } script ? null : new(
            Sorted(script.Convoys.Select(x => x with { Escorts = Sorted(x.Escorts, id => id) }), x => x.Id),
            Sorted(script.Promises, x => x.Id),
            Sorted(script.Meetings, x => x.Id),
            Sorted(script.Disruptions, x => x.Id)),
        Wars = file.Wars is not { Length: > 0 } ? null : [.. Government.Wars.Of(file).Select(x => new War([x.One, x.Other], (int)(x.Since / SimTime.MinutesPerDay) + 1))],
        Battle = file.Battle is not { } battle ? null : battle with
        {
            Rules = battle.Rules with { AircraftLayers = Sorted(battle.Rules.AircraftLayers, x => x) },
            Weapons = battle.Weapons.ToImmutableSortedDictionary(StringComparer.Ordinal),
            Classes = battle.Classes.ToImmutableSortedDictionary(x => x.Key, x => x.Value with { Weapons = x.Value.Weapons.ToImmutableSortedDictionary(StringComparer.Ordinal) }, StringComparer.Ordinal),
            Guns = battle.Guns is not { } guns ? null : guns with { StationClasses = Sorted(guns.StationClasses, x => x), Weapons = guns.Weapons.ToImmutableSortedDictionary(StringComparer.Ordinal) }
        },
        Orders = file.Orders is not { Length: > 0 } orders ? null : Sorted(orders.Select(x => x with { Effect = x.Effect with { Values = x.Effect.Values.ToImmutableSortedDictionary(StringComparer.Ordinal) } }), x => x.Id)
    }, Options);

    private static ImmutableSortedDictionary<string, long> Sorted(IReadOnlyDictionary<string, long> amounts) => amounts.ToImmutableSortedDictionary(StringComparer.Ordinal);
    private static T[] Sorted<T>(IEnumerable<T> items, Func<T, string> id) => [.. items.OrderBy(id, StringComparer.Ordinal)];
    private static Route[] Sorted(Route[] routes) => [.. routes.OrderBy(route => route.From, StringComparer.Ordinal)
        .ThenBy(route => route.To, StringComparer.Ordinal)];

    private static byte[] Canonical(Scenario scenario) => JsonSerializer.SerializeToUtf8Bytes(scenario with
    {
        Stations = [.. scenario.Stations.Order(StringComparer.Ordinal)],
        Routes = Sorted(scenario.Routes),
        Escorts = [.. scenario.Escorts.OrderBy(escort => escort.Id, StringComparer.Ordinal)]
    }, Options);

    private static SavedEvent Save(Kernel.EventKey key, CampaignEvent item) => item switch
    {
        OrdersDue => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence),
        DayDue => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, DayEnd: true),
        CargoDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, Cargo: due.Cargo.Value),
        EscortDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, due.Escort.Value),
        NewsDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, News: due.Event),
        ConvoyDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, Convoy: due.Convoy.Value),
        DisruptionDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, Disruption: due.Disruption),
        PromiseDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, Promise: due.Promise),
        CommitmentDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, Commitment: due.Commitment),
        BattleDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, Battle: due.Battle),
        LetterDue due => new(key.Time.Minutes, (int)key.Phase, key.Source, key.Sequence, Letter: due.Letter),
        _ => throw new NotSupportedException(item.GetType().Name)
    };

    private static SavedOrder Save(Order order) => order.Command switch
    {
        DispatchEscort dispatch => new SavedOrder(order.Issuer, order.Number, dispatch.Escort.Value, dispatch.Destination.Value),
        SailConvoy sail => new(order.Issuer, order.Number, Convoy: sail.Convoy.Value, Escorts: [.. sail.Escorts.Select(ship => ship.Value)]),
        MoveFleet move => new(order.Issuer, order.Number, Destination: move.To.Value, Station: move.From.Value, Fleet: move.Fleet.Value),
        StayAt stay => new(order.Issuer, order.Number, Station: stay.From.Value, Fleet: stay.Fleet.Value, Waters: stay.Waters.Value, Days: stay.Days),
        RecallFleet recall => new(order.Issuer, order.Number, Fleet: recall.Fleet.Value, Waters: recall.Waters.Value),
        SetFuelReserve reserve => new(order.Issuer, order.Number, Station: reserve.Station.Value, Reserve: reserve.Tonnes),
        SetReserve reserve => new(order.Issuer, order.Number, Station: reserve.Station.Value, Good: reserve.Good, Amount: reserve.Amount),
        LayDownHull lay => new(order.Issuer, order.Number, Station: lay.Station.Value, Hull: lay.Hull, Fleet: lay.Fleet.Value),
        BeginProject begin => new(order.Issuer, order.Number, Project: begin.Station.Value),
        SendCargo send => new(order.Issuer, order.Number, Destination: send.To.Value, Station: send.From.Value, Goods: send.Goods),
        SetShipment set => new(order.Issuer, order.Number, Destination: set.To.Value, Station: set.From.Value, Good: set.Good, Amount: set.Amount),
        SetFleetPriority priority => new(order.Issuer, order.Number, Fleet: priority.Fleet.Value, Priority: priority.Priority),
        SetFleetDelegation delegation => new(order.Issuer, order.Number, Fleet: delegation.Fleet.Value, Delegated: delegation.IsDelegated),
        SetAccess access => new(order.Issuer, order.Number, Guest: access.Guest, Access: access.IsAllowed),
        AppointOfficer appoint => new(order.Issuer, order.Number, Officer: appoint.Officer, Post: appoint.Post),
        AnswerLetter answer => new(order.Issuer, order.Number, Letter: answer.Letter, Answer: (int)answer.Answer),
        _ => throw new NotSupportedException(order.Command.GetType().Name)
    } with
    {
        InstructedBy = order.InstructedBy,
        AskedLeader = order.AskedLeader,
        DecidedBy = order.DecidedBy == Decider.Unstated ? null : (int)order.DecidedBy
    };

    private static SavedEntry Save(CampaignEntry entry) => entry switch
    {
        OrderCarriedOut done => new(entry.Time.Minutes, Save(done.Order)),
        OrderRefused refused => new(entry.Time.Minutes, Save(refused.Order), refused.Code),
        OrderReplaced replaced => new(entry.Time.Minutes, Save(replaced.Order), By: replaced.By),
        EscortArrived arrived => new(entry.Time.Minutes, Escort: arrived.Escort.Value, Station: arrived.Station.Value),
        EscortDeparted gone => new(entry.Time.Minutes, Escort: gone.Escort.Value, Station: gone.From.Value, To: gone.To.Value,
            Arrives: gone.Planned.Minutes, Fuel: gone.Fuel, Convoy: gone.Convoy?.Value, Waters: gone.Waters?.Value),
        ConvoyDelayed delayed => new(entry.Time.Minutes, Arrives: delayed.Arrives.Minutes, Convoy: delayed.Convoy.Value, Disruption: delayed.Disruption),
        DisruptionIgnored ignored => new(entry.Time.Minutes, Disruption: ignored.Disruption),
        LotsDrawn lots => new(entry.Time.Minutes, Lots: [.. lots.Offices]),
        _ => throw new NotSupportedException(entry.GetType().Name)
    };
}

internal sealed record SavedState(
    string Scenario, long Now, long LastSequence, ulong Seed, SavedStream[] Streams,
    SavedEscort[] Escorts, SavedEvent[] Pending, SavedOrder[] LastOrders, SavedEntry[] Log,
    SavedOrder[]? Waiting = null, SavedConvoy[]? Convoys = null, SavedStock[]? Stocks = null,
    SavedPriority[]? Priorities = null, string[]? Delegated = null, string[]? Disruptions = null,
    SavedPost[]? Posts = null, Commitment[]? Commitments = null, Letter[]? Letters = null,
    PromiseResult[]? Promises = null, Trust[]? Trusts = null, EventRecord[]? Events = null,
    Passage[]? Passages = null, ConvoyPassage[]? ConvoyPassages = null, SavedReader[]? Readers = null, SavedNews[]? News = null,
    long? FirstEvent = null, EventRecord[]? Held = null, long? Since = null, string? Part = null, string? EffectsPart = null,
    SavedCount[]? Refused = null, SavedEntry[]? ConvoyOrders = null,
    Trouble[]? Troubles = null, SavedClosing[]? Closings = null, ReserveChange[]? ReserveChanges = null,
    SavedProject[]? Projects = null, SavedCargo[]? Cargo = null, SavedSent[]? Sent = null,
    Shipment[]? Shipments = null, ShipmentChange[]? ShipmentChanges = null, BuiltShip[]? BuiltShips = null, Access[]? Agreements = null, UnsentShipment[]? Unsent = null, string[]? Written = null,
    string[]? Sunk = null, SavedBattle[]? Battles = null, SavedGuns[]? Guns = null, SavedHolder[]? Holders = null);
/// <summary>One that lasts. What the ships and guns in it have left does not change before its end, so the rest follows from the scenario and the state.</summary>
internal sealed record SavedBattle(string Zone, long Since, string One, string Other, string[] Ships);
/// <summary>Damaged guns ashore. 0 if they are silent.</summary>
internal sealed record SavedGuns(string Station, long HullPoints);
internal sealed record SavedHolder(string Zone, string Government);
/// <summary>Orders of one office that were refused on days that were cut.</summary>
internal sealed record SavedCount(string Office, long Count);
/// <summary>A day that was cut. What it has none of is left out, and the oldest has none before it.</summary>
internal sealed record SavedDay(long Day, string? Previous = null, EventRecord[]? Events = null, SavedEntry[]? Log = null, SavedReader[]? Learned = null);
internal sealed record SavedStream(string Name, ulong Position);
/// <param name="HullPoints">What a damaged ship has left.</param>
internal sealed record SavedEscort(string Id, string? Station = null, SavedVoyage? Voyage = null, long? HullPoints = null);
internal sealed record SavedVoyage(string From, string To, long Departed, long Arrives, string? Convoy = null, int? Pace = null, string? Waters = null, long? There = null, long? Leaves = null);
internal sealed record SavedConvoy(string Id, string[] Escorts, long Departed, long Arrives, long Delay, string By);
internal sealed record SavedPost(string Id, string? Holder = null, string? Appointed = null, long? Appointment = null);
/// <summary>One entry of the first three for each event. Numbers are those of the first reports, up to the last gap. Count is of all reports, if some were cut. As adds 1 for the office that gave the order and 2 for a leader's office.</summary>
internal sealed record SavedReader(string Id, long[] Events, string[] Reasons, int[] As, string[]? Silences = null, long[]? Numbers = null, long? Count = null);
internal sealed record SavedNews(long Event, string[] Readers, string[] Reasons, string? Order = null);
/// <summary>One amount for each good of the scenario, in the order of their names.</summary>
internal sealed record SavedStock(string Station, long[] Stock, long[] Reserve, YardJob? Job = null);
internal sealed record SavedJob(string Station, YardJob Job);
internal sealed record SavedProject(string Government, string Station, int DaysDone);
/// <summary>At sea.</summary>
internal sealed record SavedCargo(string From, string To, long Departed, long Arrives, long Event, GoodAmounts Goods);
/// <summary>On the day that is open.</summary>
internal sealed record SavedSent(string From, string To, long Amount, long Event);
/// <summary>One row for each station, in the order of their identifiers.</summary>
internal sealed record SavedClosing(long Day, long[][] Stock, Trouble[]? Troubles = null, SavedJob[]? Jobs = null);
internal sealed record SavedPriority(string Fleet, int Priority);
internal sealed record SavedEvent(long Time, int Phase, string Source, long Sequence,
    string? Escort = null, string? Convoy = null, string? Disruption = null,
    string? Promise = null, string? Commitment = null, string? Letter = null, long? News = null, bool? DayEnd = null, string? Cargo = null, string? Battle = null);
internal sealed record SavedOrder(string Issuer, long Number, string? Escort = null, string? Destination = null,
    string? Convoy = null, string[]? Escorts = null, string? Station = null, int? Reserve = null,
    string? Fleet = null, int? Priority = null, string? Officer = null, string? Post = null,
    string? Letter = null, int? Answer = null, string? InstructedBy = null, int? DecidedBy = null, string? AskedLeader = null, bool? Delegated = null,
    string? Good = null, long? Amount = null, string? Hull = null, string? Project = null, GoodAmounts? Goods = null, string? Guest = null, bool? Access = null, string? Waters = null, int? Days = null);
internal sealed record SavedEntry(long Time, SavedOrder? Order = null, string? Refusal = null, string? Escort = null, string? Station = null,
    long? By = null, string? To = null, long? Arrives = null, long? Fuel = null, string? Convoy = null,
    string? Disruption = null, string[]? Lots = null, string? Waters = null);
