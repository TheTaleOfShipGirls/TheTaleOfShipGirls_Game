using System.Collections.Immutable;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.People;
using Maritime.Simulation.World;

namespace Maritime.Simulation;

/// <summary>Sends cargo from one station to another and lands it. The merchant ships are figures and have no names. See docs/plans/cargo.md.</summary>
internal sealed class CargoRules(WorldMap map, Offices offices, PeopleRules people, DutyRules duty)
{
    /// <summary>In place of the number of a record: this sailing is only expected. It never gets into a save.</summary>
    public const long Expected = 0;

    /// <summary>Both stations exist.</summary>
    public string? Refusal(CampaignState state, SendCargo send) => WayRefusal(state.Stores, send.From, send.To) ?? (AreEnemies(state.Wars, send.From, send.To) ? OrderCodes.ForeignDestination : null)
        ?? state.Stores.SendRefusal(send.From, send.To, send.Goods.Amounts, FuelFor(state.Stores, Miles(send.From, send.To)), LoadingFrom(state.Stores, state.Posts, send.From));

    /// <summary>Whether there is enough is asked anew at each sailing. Both stations exist.</summary>
    public string? Refusal(CampaignState state, SetShipment set) => WayRefusal(state.Stores, set.From, set.To)
        // One from before the war can be ended.
        ?? (set.Amount > 0 && AreEnemies(state.Wars, set.From, set.To) ? OrderCodes.ForeignDestination : null) ?? state.Stores.ShipmentRefusal(set.Good, set.Amount)
        // As in a scenario. A save from before may hold more.
        ?? (set.Amount > EconomyRules.Most ? OrderCodes.Amount : null);

    private string? WayRefusal(Stores stores, StationId from, StationId to) => stores.Rules.ShippingFrom(from) == 0 ? EconomyCodes.NoShipping
        : from == to ? OrderCodes.AlreadyThere
        : map.Distance(from, to) is null ? OrderCodes.NoRoute : null;

    /// <summary>Whether the stations belong to governments at war. No cargo leaves for an enemy, and a shipment waits.</summary>
    public bool AreEnemies(Wars wars, StationId from, StationId to, SimTime? then = null) => !wars.Since.IsEmpty
        && wars.AreEnemies(offices.GovernmentOf(from), offices.GovernmentOf(to), then ?? SimTime.Limit);

    /// <summary>Whether that depends on who commands.</summary>
    public bool CommandersCount => duty.Counts;

    /// <summary>What may leave a station in a day with whoever commands it. The only place that says it, for orders, shipments, readings and look-aheads.</summary>
    public long LoadingFrom(Stores stores, Posts posts, StationId from) => duty.Loading(posts, from, stores.Rules.ShippingFrom(from));

    private int Miles(StationId from, StationId to) => map.Distance(from, to)!.Value;

    /// <summary>Every station sends what its standing shipments can take.</summary>
    public CampaignState SendShipments(CampaignState state, SimTime now)
    {
        var unsent = state.Daybook.Unsent.ToBuilder();
        foreach (var (from, shipments) in state.Stores.Shipments)
            foreach (var to in Turns(shipments))
            {
                if (AreEnemies(state.Wars, from, to))
                {
                    unsent.AddRange(shipments.Where(x => x.To == to.Value).Select(x => new UnsentShipment(from.Value, to.Value, x.Good, state.Stores.Day, OrderCodes.ForeignDestination, x.Amount, null)));
                    continue;
                }
                var (goods, left) = state.Stores.Due(from, to, FuelFor(state.Stores, Miles(from, to)), LoadingFrom(state.Stores, state.Posts, from));
                unsent.AddRange(left.Select(x => new UnsentShipment(from.Value, to.Value, x.Set.Good, state.Stores.Day, x.Code, x.Set.Amount, x.Sent)));
                if (goods is not null) state = Send(state, now, null, new(from, to, goods));
            }
        return state with { Daybook = state.Daybook with { Unsent = unsent.ToImmutable() } };
    }

    /// <summary>The same for whoever counts ahead: nothing is recorded, and what sails lies in the stores with its arrival.</summary>
    /// <param name="posts">Who held them then.</param>
    /// <param name="wars">Those of today. News take at most a day, so no day before a war is counted once it has begun.</param>
    public Stores Expect(Stores stores, Posts posts, Wars wars, SimTime now, StationId from)
    {
        var loading = LoadingFrom(stores, posts, from);
        foreach (var to in Turns(stores.ShipmentsFrom(from)))
        {
            if (AreEnemies(wars, from, to)) continue;
            var fuel = FuelFor(stores, Miles(from, to));
            if (stores.Due(from, to, fuel, loading).Goods is { } goods) stores = stores.Send(to, goods.Amounts, fuel, loading, new(from, now, Arrival(stores, now, Miles(from, to)), Expected)).Next;
        }
        return stores;
    }

    /// <summary>The ways of the standing shipments from here, in their turns.</summary>
    public IEnumerable<ShippingWay> Ways(Stores stores, StationId from) => Turns(stores.ShipmentsFrom(from))
        .Select(to => WayTo(stores, from, to));

    /// <summary>A route leads there.</summary>
    public ShippingWay WayTo(Stores stores, StationId from, StationId to) => new(to, FuelFor(stores, Miles(from, to)), Arrival(stores, new(0), Miles(from, to)).Minutes);

    /// <summary>All goods for one station sail together, at the turn of the first.</summary>
    private static IEnumerable<StationId> Turns(ImmutableList<Shipment> shipments) => shipments.Select(x => new StationId(x.To)).Distinct();

    /// <summary>When a cargo left that landed at this time. Nothing delays it.</summary>
    public SimTime Departure(Stores stores, StationId from, StationId to, SimTime landed) => landed.Plus(-Fleet.TravelMinutes(Miles(from, to), stores.Rules.Shipping!.SpeedKnots));

    /// <summary>What the sender of a cargo that landed no longer has: the goods and the fuel for the way.</summary>
    public StockMove Given(Stores stores, EventRecord landing)
    {
        var (from, to) = (new StationId(landing.Facts.From!), new StationId(landing.Facts.Station!));
        var goods = landing.Facts.Goods!.Amounts.Select(x => KeyValuePair.Create(x.Key, x.Value)).Append(KeyValuePair.Create(stores.ShipGood, FuelFor(stores, Miles(from, to))));
        return new(Departure(stores, from, to, landing.Time).Minutes, false, from, new(goods.GroupBy(x => x.Key).Select(x => KeyValuePair.Create(x.Key, -x.Sum(y => y.Value)))), false);
    }

    /// <summary>What it would take to send these goods from one station to each other one now, and what would refuse the order.</summary>
    /// <param name="refusal">Of an order as a whole, with who may give it.</param>
    public IReadOnlyList<MoveOffer> Offers(CampaignState state, StationId from, GoodAmounts? goods, Func<SendCargo, string?> refusal)
    {
        var stores = state.Stores;
        return [.. stores.Stations.Keys.Where(to => to != from).Select(to => new MoveOffer(to, map.Way(from, to) is { } way && FuelFor(stores, way.Miles) is var fuel
            ? new(way.Past, way.Miles, Fleet.TravelMinutes(way.Miles, stores.Rules.Shipping!.SpeedKnots), fuel,
                stores.Stations[from].Stock[stores.ShipGood] - fuel - Math.Clamp(goods?.Amounts.GetValueOrDefault(stores.ShipGood) ?? 0, 0, Stores.MostOfOneGood)) : null, Refusal(to)))
            .OrderBy(x => x.Way?.Miles ?? int.MaxValue).ThenBy(x => x.To)];

        // Without goods it is what stops one unit of every good. All of them are stopped by the same, or by their reserves.
        string? Refusal(StationId to) => goods is not null ? refusal(new(from, to, goods))
            : stores.Rules.Goods.Select(good => refusal(new(from, to, new([KeyValuePair.Create(good, 1L)])))).Aggregate((one, other) => one is null || other is null ? null : one);
    }

    /// <summary>Whether shipments could have been left behind like this. The record says what sailed at the last close, and the one before may have been cut.</summary>
    public bool AreUnsent(CampaignState state, IReadOnlyCollection<UnsentShipment> unsent)
    {
        if (unsent.Count == 0) return true;
        // Looked up once for all of them: a large world has thousands of records and hundreds of shipments that wait.
        // The records are checked later, and one without goods is refused there.
        var midnight = state.Stores.Day * SimTime.MinutesPerDay;
        var sailings = state.Events.All.Where(x => x is { Kind: EventKind.CargoSailed, Facts.Goods: not null } && x.Time.Minutes == midnight).ToLookup(x => (x.Facts.From, x.Facts.To));
        return unsent.All(x => x is { From: not null, To: not null, Code: not null }
            && AreShipments(state.Stores, new(x.From), [new(x.From, x.To, x.Good, x.Amount ?? 1)]) && x.Sent is null or >= 1 && (x.Sent is null || x.Sent < x.Amount)
            && (x.Day == state.Stores.Day ? sailings[(x.From, x.To)].FirstOrDefault() : null) is var sailed
            // Fuel and a turn that is taken stop a whole sailing, so only the other two leave a part behind.
            && (x.Sent is { } sent ? x.Code is EconomyCodes.ShippingCapacity or EconomyCodes.CargoReserve
                    && (x.Day < state.Stores.Day || sailed is { Order: null } && sailed.Facts.Goods!.Amounts.GetValueOrDefault(x.Good) == sent)
                : x.Code switch
                {
                    EconomyCodes.ShippingBusy => x.Day < state.Stores.Day || sailed?.Order is not null,
                    EconomyCodes.ShippingCapacity => sailed is null || sailed.Order is not null || !sailed.Facts.Goods!.Amounts.ContainsKey(x.Good),
                    EconomyCodes.CargoReserve => sailed is null || sailed.Order is null && !sailed.Facts.Goods!.Amounts.ContainsKey(x.Good),
                    OrderCodes.FuelReserve => sailed is null,
                    OrderCodes.ForeignDestination => sailed is null && AreEnemies(state.Wars, new(x.From), new(x.To), new(x.Day * SimTime.MinutesPerDay)),
                    _ => false
                }));
    }

    /// <param name="order">Null for a standing shipment.</param>
    public CampaignState Send(CampaignState state, SimTime now, Order? order, SendCargo send)
    {
        var miles = Miles(send.From, send.To);
        var fuel = FuelFor(state.Stores, miles);
        var voyage = new CargoVoyage(send.From, now, Arrival(state.Stores, now, miles), state.Events.Last + 1);
        var (stores, id) = state.Stores.Send(send.To, send.Goods.Amounts, fuel, LoadingFrom(state.Stores, state.Posts, send.From), voyage);
        return people.Record(state with { Stores = stores, Schedule = state.Schedule.Add(voyage.Arrives, Phase.Completion, id.Value, new CargoDue(id)) },
            now, EventKind.CargoSailed, order, null, new()
            {
                From = send.From.Value,
                To = send.To.Value,
                Subject = id.Value,
                Planned = voyage.Arrives,
                Goods = send.Goods,
                Fuel = fuel,
                Left = Left(stores, send.From, send.Goods.Amounts.Keys.Append(stores.ShipGood))
            }, [.. people.Desks(state, order is null ? Reasons.Shipment : PeopleRules.ByWhom(order), offices.PostOf(send.From.Value), LeaderOf(send.From)),
                .. people.Desks(state, Reasons.CargoSailed, [offices.PostOf(send.To.Value), .. LeaderAbroad(send.From, send.To)])]);
    }

    public CampaignState Arrive(CampaignState state, SimTime now, ConvoyId id)
    {
        var (to, voyage) = (state.Stores.Cargo[id].To, state.Stores.Cargo[id].Voyage!);
        var (stores, landed) = state.Stores.Unload(id, state.Stores.Day + 1);
        var goods = new GoodAmounts(landed.Select(x => KeyValuePair.Create(x.Good!, x.Amount)));
        return people.Record(state with { Stores = stores }, now, EventKind.CargoArrived, null, voyage.Event, new()
        {
            From = voyage.From.Value,
            Station = to.Value,
            Subject = id.Value,
            Goods = goods,
            Left = Left(stores, to, goods.Amounts.Keys)
        }, [.. people.Desks(state, EconomyCodes.CargoReceived, [offices.PostOf(to.Value), LeaderOf(to), .. LeaderAbroad(to, voyage.From)])]);
    }

    private string LeaderOf(StationId station) => Offices.LeaderOf(offices.GovernmentOf(station));

    /// <summary>The leader's office of the other station, if that has another government.</summary>
    private string[] LeaderAbroad(StationId here, StationId there) => LeaderOf(here) == LeaderOf(there) ? [] : [LeaderOf(there)];

    private static GoodAmounts Left(Stores stores, StationId station, IEnumerable<string> goods) => new(goods.Distinct().Select(x => KeyValuePair.Create(x, stores.Stations[station].Stock[x])));

    /// <summary>For the whole sailing, rounded up as for a warship.</summary>
    private static long FuelFor(Stores stores, int miles) => ((long)miles * stores.Rules.Shipping!.BurnMilliPerNm + 999) / 1000;

    private static SimTime Arrival(Stores stores, SimTime departed, int miles) => departed.Plus(Fleet.TravelMinutes(miles, stores.Rules.Shipping!.SpeedKnots));

    /// <summary>Whether orders of this station could have left it with these.</summary>
    public bool AreShipments(Stores stores, StationId from, IReadOnlyList<Shipment> shipments) => stores.Rules.Stations.ContainsKey(from)
        && shipments.All(x => x is { To: not null, Amount: > 0 } && x.From == from.Value && stores.Rules.Stations.ContainsKey(new(x.To))
            && WayRefusal(stores, from, new(x.To)) is null && stores.ShipmentRefusal(x.Good, x.Amount) is null)
        && shipments.DistinctBy(x => (x.To, x.Good)).Count() == shipments.Count;

    /// <summary>Whether a loaded state is one that these orders could have left. The record says what sailed, and the stores what is still at sea.</summary>
    public bool Fits(CampaignState state, SimTime now)
    {
        var (stores, rules) = (state.Stores, state.Stores.Rules);
        var records = state.Events.All.Where(x => x.Kind is EventKind.CargoSailed or EventKind.CargoArrived).ToList();
        if (!records.All(IsRecord) || !stores.Shipments.All(x => AreShipments(stores, x.Key, x.Value))) return false;
        var sailed = records.Where(x => x.Kind == EventKind.CargoSailed).ToList();
        if (sailed.GroupBy(x => (x.Facts.From, History.DayOf(x.Time))).Any(day => day.Sum(x => x.Facts.Goods!.Amounts.Values.Sum()) > duty.MostLoading(rules.ShippingFrom(new(day.Key.From!))))) return false;
        var due = state.Schedule.Pending.Where(x => x.Value is CargoDue).Select(x => (Id: ((CargoDue)x.Value).Cargo, x.Key.Time.Minutes)).Order();
        // The day that is open is always kept, and so is what sailed on it.
        return due.SequenceEqual(stores.Cargo.Select(x => (x.Key, x.Value.Voyage!.Arrives.Minutes)))
            && stores.Sent.SequenceEqual(sailed.Where(x => x.Time.Minutes >= stores.Day * SimTime.MinutesPerDay)
                .Select(x => KeyValuePair.Create((new StationId(x.Facts.From!), new StationId(x.Facts.To!)), new CargoSent(x.Facts.Goods!.Amounts.Values.Sum(), x.Id))).OrderBy(x => x.Key))
            && sailed.Where(x => x.Facts.Planned > now).Select(x => x.Id).SequenceEqual(stores.Cargo.Values.Select(x => x.Voyage!.Event).Order())
            && stores.Cargo.All(x => x.Value is { Voyage: { } voyage } cargo && sailed.Single(item => item.Id == voyage.Event) is var item
                && (x.Key.Value, voyage.From.Value, cargo.To.Value, voyage.Departed, voyage.Arrives) == (item.Facts.Subject, item.Facts.From, item.Facts.To, item.Time, item.Facts.Planned)
                && cargo.Goods.Equals(item.Facts.Goods))
            // Whatever is due by now has arrived once, as far as the record is kept.
            && sailed.Where(x => x.Id >= state.Events.First && x.Facts.Planned <= now).Select(x => (long?)x.Id)
                .SequenceEqual(records.Where(x => x.Kind == EventKind.CargoArrived && x.Cause >= state.Events.First).Select(x => x.Cause).Order());

        bool IsRecord(EventRecord item) => item.Facts is { From: { } from, Goods: { } goods, Left: { } left } facts
            && duty.MostLoading(rules.ShippingFrom(new(from))) is > 0 and var most && goods.Amounts.Count > 0 && goods.Amounts.All(x => rules.Goods.Contains(x.Key) && x.Value > 0 && x.Value <= most)
            && left.Amounts.All(x => rules.Goods.Contains(x.Key) && x.Value is >= 0 and <= Stores.MostOfOneGood)
            && (item.Kind == EventKind.CargoSailed ? facts.To : facts.Station) is { } to && rules.Stations.ContainsKey(new(to))
            && map.Distance(new(from), new(to)) is { } miles
            && (item.Kind == EventKind.CargoSailed
                ? facts.Subject == Stores.NameOf(new(from), new(to), item.Time).Value && facts.Planned == Arrival(stores, item.Time, miles) && facts.Fuel == FuelFor(stores, miles)
                    && left.Amounts.Keys.SequenceEqual(goods.Amounts.Keys.Append(stores.ShipGood).Distinct().Order(StringComparer.Ordinal))
                : facts.Subject?.StartsWith($"cargo:{from}:{to}:", StringComparison.Ordinal) == true && left.Amounts.Keys.SequenceEqual(goods.Amounts.Keys) && item.Cause is { } cause && (cause < state.Events.First || cause < item.Id)
                    && (state.Events.Find(cause) is not { } start || start.Kind == EventKind.CargoSailed && start.Facts.Subject == facts.Subject && start.Facts.Planned == item.Time && goods.Equals(start.Facts.Goods)));
    }
}
