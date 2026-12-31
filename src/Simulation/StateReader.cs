using System.Collections.Immutable;
using System.Runtime.InteropServices;
using System.Text.Json;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.Government;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.People;
using Maritime.Simulation.World;

namespace Maritime.Simulation;

internal static partial class StateCodec
{
    private const int FormatVersion = 6;
    private const int RulesVersion = 7;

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
            || Array.Exists(saved.Log, item => item is null) || HasGap(saved.Waiting) || HasGap(saved.Convoys)
            || HasGap(saved.Stocks) || HasGap(saved.Troubles) || HasGap(saved.Closings) || (saved.Closings ?? []).Any(x => HasGap(x.Stock) || HasGap(x.Troubles) || HasGap(x.Jobs)) || HasGap(saved.Projects) || HasGap(saved.Cargo) || HasGap(saved.Sent) || HasGap(saved.BuiltShips) || HasGap(saved.Agreements) || HasGap(saved.Unsent) || HasGap(saved.Sunk) || HasGap(saved.Battles) || HasGap(saved.Guns) || HasGap(saved.Holders) || (saved.Battles ?? []).Any(x => HasGap(x.Ships)) || HasGap(saved.Written) || HasGap(saved.Priorities) || HasGap(saved.Delegated) || HasGap(saved.Disruptions)
            || HasGap(saved.Posts) || HasGap(saved.Commitments) || HasGap(saved.Letters) || HasGap(saved.Promises)
            || HasGap(saved.Trusts) || HasGap(saved.Events) || HasGap(saved.Held) || HasGap(saved.Refused) || HasGap(saved.ConvoyOrders) || HasGap(saved.Passages) || HasGap(saved.ConvoyPassages) || HasGap(saved.Readers) || HasGap(saved.News)
            || (saved.Readers ?? []).Any(x => HasGap(x.Reasons) || HasGap(x.Silences) || x.Reasons.Length != x.Events.Length || x.As.Length != x.Events.Length)
            || (saved.News ?? []).Any(x => HasGap(x.Readers) || HasGap(x.Reasons) || x.Reasons.Length != x.Readers.Length)) throw Invalid();

        var now = new SimTime(saved.Now);
        var events = new History
        {
            First = saved.FirstEvent ?? 1,
            Kept = [.. saved.Events ?? []],
            Held = (saved.Held ?? []).ToImmutableSortedDictionary(x => x.Id, x => x),
            Since = saved.Since ?? 0,
            Part = saved.Part,
            EffectsPart = saved.EffectsPart,
            Refused = (saved.Refused ?? []).ToImmutableSortedDictionary(x => x.Office, x => x.Count, StringComparer.Ordinal),
            ConvoyOrders = (saved.ConvoyOrders ?? []).Select(Entry).ToImmutableSortedDictionary(x => HistoryRules.KeyOf(x) ?? throw Invalid(), x => x, StringComparer.Ordinal)
        };
        if (events.First is < 1 or > LargestCounter) throw Invalid();
        var fighting = (saved.Battles ?? []).SelectMany(x => x.Ships).Select(x => new EscortId(x)).ToHashSet();
        var fleet = Fleet.Restore(scenario, map, now, saved.Escorts.Select(
            escort => KeyValuePair.Create(new EscortId(escort.Id), Location(escort))), saved.BuiltShips ?? [],
            saved.Escorts.Where(x => x.HullPoints is not null).Select(x => KeyValuePair.Create(new EscortId(x.Id), x.HullPoints!.Value)), (saved.Sunk ?? []).Select(x => new EscortId(x)), fighting);
        var schedule = Schedule<CampaignEvent>.Restore(now, saved.LastSequence, saved.Pending.Select(item => KeyValuePair.Create(
            new EventKey(new(item.Time), (Phase)item.Phase, item.Source, item.Sequence), Event(item))));
        var lastOrders = saved.LastOrders.ToImmutableSortedDictionary(order => order.Issuer, Order, StringComparer.Ordinal);

        var convoys = Convoys.Restore(scenario, map, fleet, now, (saved.Convoys ?? []).Select(item => KeyValuePair.Create(
            new ConvoyId(item.Id), new ConvoyVoyage([.. item.Escorts.Select(ship => new EscortId(ship))],
                new(item.Departed), new(item.Arrives), item.Delay, item.By))));
        var goods = Stores.From(scenario).Rules.Goods;
        var stores = Stores.Restore(scenario, scenario.Details?.Economy is null ? 0 : History.DayOf(now), (saved.Stocks ?? []).Select(
            item => KeyValuePair.Create(new StationId(item.Station), new StationStores(Amounts(item.Stock), Amounts(item.Reserve), item.Job))),
            (saved.Projects ?? []).Select(item => KeyValuePair.Create(item.Government, new Project(new(item.Station), item.DaysDone))),
            (saved.Cargo ?? []).Select(item => new Cargo(new(item.To), ImmutableSortedDictionary<string, ImmutableSortedDictionary<string, long>>.Empty.Add(Stores.NameOf(new(item.From), new(item.To), new(item.Departed)).Value, item.Goods.Amounts),
                new(new(item.From), new(item.Departed), new(item.Arrives), item.Event))),
            (saved.Sent ?? []).Select(item => KeyValuePair.Create((new StationId(item.From), new StationId(item.To)), new CargoSent(item.Amount, item.Event))), saved.Shipments ?? []);
        var daybook = new Daybook
        {
            Troubles = [.. saved.Troubles ?? []],
            ReserveChanges = [.. saved.ReserveChanges ?? []],
            ShipmentChanges = [.. saved.ShipmentChanges ?? []],
            Unsent = [.. saved.Unsent ?? []],
            Closings = [.. (saved.Closings ?? []).Select(x => new Closing(x.Day, x.Stock.Length != stores.Stations.Count ? throw Invalid()
                : stores.Stations.Keys.Zip(x.Stock).ToImmutableSortedDictionary(pair => pair.First, pair => Amounts(pair.Second)), [.. x.Troubles ?? []],
                (x.Jobs ?? []).ToImmutableSortedDictionary(job => new StationId(job.Station), job => job.Job)))]
        };
        var priorities = (saved.Priorities ?? []).ToImmutableSortedDictionary(item => item.Fleet, item => item.Priority, StringComparer.Ordinal);
        var delegated = (saved.Delegated ?? []).ToImmutableSortedSet(StringComparer.Ordinal);
        var disruptions = (saved.Disruptions ?? []).ToImmutableSortedSet(StringComparer.Ordinal);
        var strikes = schedule.Pending.Values.OfType<DisruptionDue>().Select(due => due.Disruption).ToList();
        var struck = disruptions.Except(strikes);
        var known = (scenario.Details?.Fixture?.Disruptions ?? []).ToDictionary(item => item.Id, StringComparer.Ordinal);
        if (!disruptions.All(known.ContainsKey) || strikes.Distinct().Count() != strikes.Count
            || priorities.Any(item => item.Value == 0 || !fleet.HasFleet(new(item.Key)))
            || delegated.Any(id => !fleet.HasFleet(new(id)))
            // A delay needs a cause that has struck.
            || convoys.Voyages.Any(pair => pair.Value.Delay > struck.Where(id => known[id].Convoy == pair.Key.Value).Sum(id => (long)known[id].Delay)))
            throw Invalid();
        var waiting = (saved.Waiting ?? []).Select(Order).ToImmutableList();
        if (!waiting.All(order => lastOrders.TryGetValue(order.Issuer, out var last) && order.Number >= 1
                && (order.Number < last.Number || order == last))
            // Orders of one issuer wait without a gap up to the last one given.
            || waiting.GroupBy(order => order.Issuer).Any(group => group.Zip(group.Skip(1)).Any(pair => pair.First.Number + 1 != pair.Second.Number)
                || group.Last().Number != lastOrders[group.Key].Number))
            throw Invalid();

        var offices = new Offices(scenario.Details);
        var news = new NewsRules(scenario, offices);
        var people = new PeopleRules(scenario, offices, news);
        var duty = new DutyRules(scenario, offices);
        var cargo = new CargoRules(map, offices, people, duty);
        var supply = new SupplyRules(scenario, offices, people, news, cargo);
        var stays = new StayRules(scenario, people);
        var rules = new OrderRules(map, offices, people, supply, cargo, stays, duty);
        var sea = new ZoneRules(scenario, offices, people, stays, rules);
        if (waiting.Concat(lastOrders.Values).Any(order => rules.Unacceptable(order) is not null)) throw Invalid();

        // Each voyage has exactly one next step, and waiting orders are due in the next minute.
        var arrivals = fleet.Escorts.Where(pair => pair.Value.Voyage is { Convoy: null } && !fighting.Contains(pair.Key))
            .Select(pair => (pair.Key.Value, pair.Value.Voyage!.Next(now)))
            .Concat(convoys.Voyages.Where(pair => pair.Value.Arrives > now).Select(pair => (pair.Key.Value, pair.Value.Arrives))).ToHashSet();
        var orders = waiting.IsEmpty ? 0 : 1;
        var battles = (saved.Battles ?? []).Select(x => Battle.Muster.NameOf(x.Zone, new(x.Since))).ToHashSet(StringComparer.Ordinal);
        foreach (var (key, item) in schedule.Pending)
        {
            var fits = item switch
            {
                EscortDue due => key.Phase == Phase.Completion && key.Source == due.Escort.Value
                    && !convoys.Voyages.ContainsKey(new(key.Source)) && arrivals.Remove((key.Source, key.Time)),
                ConvoyDue due => key.Phase == Phase.Completion && key.Source == due.Convoy.Value
                    && convoys.Voyages.ContainsKey(due.Convoy) && arrivals.Remove((key.Source, key.Time)),
                DisruptionDue due => key.Phase == Phase.Loss && key.Source == due.Disruption && key.Time == now.Plus(1)
                    && disruptions.Contains(due.Disruption),
                PromiseDue or CommitmentDue or LetterDue => key.Phase == Phase.Deadline,
                // It goes on minute by minute.
                BattleDue due => key.Phase == Phase.Battle && key.Source == due.Battle && key.Time == now.Plus(1) && battles.Remove(due.Battle),
                CargoDue due => key.Phase == Phase.Completion && key.Source == due.Cargo.Value,
                DayDue => key.Phase == Phase.DayEnd && key.Source == "",
                NewsDue => key.Phase == Phase.Report && key.Source == "",
                OrdersDue => key.Phase == Phase.Command && key.Source == "" && key.Time == now.Plus(1) && orders-- == 1,
                _ => false
            };
            if (!fits) throw Invalid();
        }
        var log = saved.Log.Select(Entry).ToImmutableList();
        // An order in the log has been handled and cannot wait again.
        var firstWaiting = waiting.GroupBy(order => order.Issuer).ToDictionary(group => group.Key, group => group.First().Number);
        if (log.Concat(events.ConvoyOrders.Values).Any(entry => entry switch
        {
            OrderCarriedOut done => done.Order,
            OrderRefused refused => refused.Order,
            OrderReplaced replaced => replaced.Order,
            _ => null
        } is { } order && (rules.Unacceptable(order) is not null
            || firstWaiting.TryGetValue(order.Issuer, out var first) && order.Number >= first))) throw Invalid();
        if (arrivals.Count > 0 || orders > 0 || battles.Count > 0 || lastOrders.Values.Any(order => order.Number is < 1 or > LargestCounter)
            || saved.LastSequence > LargestCounter || log.Any(entry => entry.Time.Minutes < 0 || entry.Time > now)
            || log.Zip(log.Skip(1)).Any(pair => pair.First.Time > pair.Second.Time)) throw Invalid();
        var state = new CampaignState(schedule, RandomStreams.Restore(saved.Seed, saved.Streams.Select(
            stream => KeyValuePair.Create(stream.Name, stream.Position))), fleet, lastOrders, log,
            waiting, convoys, stores, daybook, priorities, delegated, Agreements.Of(saved.Agreements ?? []), disruptions, new Posts
            {
                Holders = (saved.Posts ?? []).Where(post => post.Holder is not null)
                    .ToImmutableSortedDictionary(post => post.Id, post => post.Holder!, StringComparer.Ordinal),
                Appointed = (saved.Posts ?? []).Where(post => post.Appointed is not null)
                    .ToImmutableSortedDictionary(post => post.Id, post => new Appointment(post.Appointed!, post.Appointment ?? 0), StringComparer.Ordinal)
            }, new Society
            {
                Commitments = Society.Sorted(saved.Commitments ?? [], x => x.Id),
                Letters = Society.Sorted(saved.Letters ?? [], x => x.Id),
                Promises = Society.Sorted(saved.Promises ?? [], x => x.Id),
                Trusts = Society.Sorted(saved.Trusts ?? [], Society.Key)
            }, events, new Passages
            {
                Ships = Society.Sorted(saved.Passages ?? [], x => x.Ship),
                Convoys = Society.Sorted(saved.ConvoyPassages ?? [], x => x.Convoy)
            }, new Knowledge
            {
                Readers = Society.Sorted((saved.Readers ?? []).Select(x => new Reader(x.Id, x.Count ?? x.Events.Length,
                    [.. x.Events.Select((number, index) => Known.From(x.Numbers is { } numbers && index < numbers.Length ? numbers[index] : (x.Count ?? x.Events.Length) - x.Events.Length + index + 1,
                        number, (events.Find(number) ?? throw Invalid()).Time, x.Reasons[index], x.As[index], news.Delay))],
                    (x.Silences ?? []).ToImmutableSortedSet(StringComparer.Ordinal))), x => x.Id),
                OnTheWay = (saved.News ?? []).ToImmutableSortedDictionary(x => x.Event, x => new News(x.Event, x.Order,
                    [.. x.Readers.Select((id, index) => new Observer(id, x.Reasons[index]))]))
            }, (saved.Written ?? []).ToImmutableSortedSet(StringComparer.Ordinal), Wars.At(scenario.Details, now), null,
            (saved.Guns ?? []).ToImmutableSortedDictionary(x => new StationId(x.Station), x => x.HullPoints),
            (saved.Holders ?? []).ToImmutableSortedDictionary(x => x.Zone, x => x.Government, StringComparer.Ordinal));
        state = state with { Battles = sea.Restore(state, now, saved.Battles ?? []) };
        return new HistoryRules(scenario, offices).Fits(state, now) && new PeopleCheck(scenario, offices, people, news).IsConsistent(state, now)
            && supply.Fits(state, now) && cargo.Fits(state, now) && new WrittenOrders(scenario, offices, rules, supply).Fits(state, now)
            && new WarRules(scenario, offices, people, rules).Fits(state, now) && sea.Fits(state, now) ? state : throw Invalid();

        ImmutableSortedDictionary<string, long> Amounts(long[] amounts) => amounts.Length != goods.Count ? throw Invalid()
            : goods.Zip(amounts).ToImmutableSortedDictionary(x => x.First, x => x.Second, StringComparer.Ordinal);
    }

    private static bool HasGap<T>(T[]? items) => items is not null && Array.Exists(items, item => item is null);

    private static EscortState Location(SavedEscort escort) => escort switch
    {
        { Station: { } station, Voyage: null } => EscortState.DockedAt(new(station)),
        { Station: null, Voyage: { } v } => EscortState.On(new(new(v.From), new(v.To), new(v.Departed), new(v.Arrives),
            v.Convoy is null ? null : new ConvoyId(v.Convoy), v.Pace, v is { Waters: { } waters, There: { } there, Leaves: { } leaves } ? new(new(waters), new(there), new(leaves)) : null)),
        _ => throw Invalid()
    };

    private static CampaignEvent Event(SavedEvent item) => item switch
    {
        { Escort: { } escort } => new EscortDue(new(escort)),
        { Convoy: { } convoy } => new ConvoyDue(new(convoy)),
        { Disruption: { } disruption } => new DisruptionDue(disruption),
        { Promise: { } promise } => new PromiseDue(promise),
        { Commitment: { } commitment } => new CommitmentDue(commitment),
        { Letter: { } letter } => new LetterDue(letter),
        { News: { } news } => new NewsDue(news),
        { Battle: { } battle } => new BattleDue(battle),
        { Cargo: { } cargo } => new CargoDue(new(cargo)),
        { DayEnd: true } => new DayDue(),
        _ => new OrdersDue()
    };

    // Fields that do not belong together are lost here. The comparison with the original bytes notices.
    private static Order Order(SavedOrder order) => new(order.Issuer, order.Number, order switch
    {
        { Station: { } from, Waters: { } waters, Days: { } days, Fleet: { } fleet } => new StayAt(new(fleet), new(from), new(waters), days),
        { Waters: { } waters, Fleet: { } fleet } => new RecallFleet(new(fleet), new(waters)),
        { Escort: { } escort, Destination: { } destination } => new DispatchEscort(new(escort), new(destination)),
        { Convoy: { } convoy, Escorts: { } escorts } => new SailConvoy(new(convoy), escorts.Select(ship => new EscortId(ship))),
        { Station: { } from, Destination: { } to, Goods: { } goods } => new SendCargo(new(from), new(to), goods),
        { Station: { } from, Destination: { } to, Fleet: { } fleet } => new MoveFleet(new(fleet), new(from), new(to)),
        { Station: { } station, Reserve: { } reserve } => new SetFuelReserve(new(station), reserve),
        { Station: { } from, Destination: { } to, Good: { } good, Amount: { } amount } => new SetShipment(new(from), new(to), good, amount),
        { Station: { } station, Good: { } good, Amount: { } amount } => new SetReserve(new(station), good, amount),
        { Station: { } station, Hull: { } hull, Fleet: { } fleet } => new LayDownHull(new(station), hull, new(fleet)),
        { Project: { } station } => new BeginProject(new(station)),
        { Fleet: { } fleet, Priority: { } priority } => new SetFleetPriority(new(fleet), priority),
        { Fleet: { } fleet, Delegated: { } isDelegated } => new SetFleetDelegation(new(fleet), isDelegated),
        { Guest: { } guest, Access: { } isAllowed } => new SetAccess(guest, isAllowed),
        { Officer: { } officer, Post: { } post } => new AppointOfficer(officer, post),
        { Letter: { } letter, Answer: { } answer } => new AnswerLetter(letter, (LetterAnswer)answer),
        _ => throw Invalid()
    })
    {
        InstructedBy = order.InstructedBy,
        AskedLeader = order.AskedLeader,
        DecidedBy = order.DecidedBy is { } decider ? Enum.IsDefined((Decider)decider) ? (Decider)decider : throw Invalid() : default
    };

    private static CampaignEntry Entry(SavedEntry entry)
    {
        var time = new SimTime(entry.Time);
        return entry switch
        {
            { Order: { } order, Refusal: { } code } => new OrderRefused(time, Order(order), code),
            { Order: { } order, By: { } by } => new OrderReplaced(time, Order(order), by),
            { Order: { } order } => new OrderCarriedOut(time, Order(order)),
            { Escort: { } escort, Station: { } from, To: { } to, Arrives: { } planned, Fuel: { } fuel } => new EscortDeparted(
                time, new(escort), new(from), new(to), new(planned), fuel, entry.Convoy is null ? null : new ConvoyId(entry.Convoy), entry.Waters is null ? null : new StationId(entry.Waters)),
            { Escort: { } escort, Station: { } station } => new EscortArrived(time, new(escort), new(station)),
            { Convoy: { } convoy, Disruption: { } disruption, Arrives: { } arrives } => new ConvoyDelayed(time, new(convoy), disruption, new(arrives)),
            { Disruption: { } disruption } => new DisruptionIgnored(time, disruption),
            { Lots: { } lots } => new LotsDrawn(time, [.. lots]),
            _ => throw Invalid()
        };
    }

    private static InvalidDataException Invalid() => new(SaveCodes.Invalid);
}
