using System.Collections.Immutable;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.World;

namespace Maritime.Simulation;

/// <summary>Sends cargo from one station to another and lands it. The merchant ships are figures and have no names. See docs/plans/cargo.md.</summary>
internal sealed class CargoRules(WorldMap map, Offices offices, PeopleRules people)
{
    /// <summary>Both stations exist.</summary>
    public string? Refusal(CampaignState state, SendCargo send) => state.Stores.Rules.ShippingFrom(send.From) == 0 ? EconomyCodes.NoShipping
        : send.From == send.To ? OrderCodes.AlreadyThere
        : offices.GovernmentOf(send.From) != offices.GovernmentOf(send.To) ? OrderCodes.ForeignDestination
        : map.Distance(send.From, send.To) is not { } miles ? OrderCodes.NoRoute
        : state.Stores.SendRefusal(send.From, send.To, send.Goods.Amounts, FuelFor(state.Stores, miles));

    public CampaignState Send(CampaignState state, SimTime now, Order order, SendCargo send)
    {
        var miles = map.Distance(send.From, send.To)!.Value;
        var fuel = FuelFor(state.Stores, miles);
        var voyage = new CargoVoyage(send.From, now, Arrival(state.Stores, now, miles), state.Events.Last + 1);
        var (stores, id) = state.Stores.Send(send.To, send.Goods.Amounts, fuel, voyage);
        var leader = Offices.LeaderOf(offices.GovernmentOf(send.From));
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
            }, [.. people.Desks(state, PeopleRules.ByWhom(order), offices.PostOf(send.From.Value), leader), .. people.Desks(state, Reasons.CargoSailed, offices.PostOf(send.To.Value))]);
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
        }, [.. people.Desks(state, EconomyCodes.CargoReceived, offices.PostOf(to.Value), Offices.LeaderOf(offices.GovernmentOf(to)))]);
    }

    private static GoodAmounts Left(Stores stores, StationId station, IEnumerable<string> goods) => new(goods.Distinct().Select(x => KeyValuePair.Create(x, stores.Stations[station].Stock[x])));

    /// <summary>For the whole sailing, rounded up as for a warship.</summary>
    private static long FuelFor(Stores stores, int miles) => ((long)miles * stores.Rules.Shipping!.BurnMilliPerNm + 999) / 1000;

    private static SimTime Arrival(Stores stores, SimTime departed, int miles) => departed.Plus(Fleet.TravelMinutes(miles, stores.Rules.Shipping!.SpeedKnots));

    /// <summary>Whether a loaded state is one that these orders could have left. The record says what sailed, and the stores what is still at sea.</summary>
    public bool Fits(CampaignState state, SimTime now)
    {
        var (stores, rules) = (state.Stores, state.Stores.Rules);
        var records = state.Events.All.Where(x => x.Kind is EventKind.CargoSailed or EventKind.CargoArrived).ToList();
        if (!records.All(IsRecord)) return false;
        var sailed = records.Where(x => x.Kind == EventKind.CargoSailed).ToList();
        if (sailed.GroupBy(x => (x.Facts.From, History.DayOf(x.Time))).Any(day => day.Sum(x => x.Facts.Goods!.Amounts.Values.Sum()) > rules.ShippingFrom(new(day.Key.From!)))) return false;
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
            && rules.ShippingFrom(new(from)) is > 0 and var most && goods.Amounts.Count > 0 && goods.Amounts.All(x => rules.Goods.Contains(x.Key) && x.Value > 0 && x.Value <= most)
            && left.Amounts.All(x => rules.Goods.Contains(x.Key) && x.Value >= 0)
            && (item.Kind == EventKind.CargoSailed ? facts.To : facts.Station) is { } to && rules.Stations.ContainsKey(new(to))
            && offices.GovernmentOf(new StationId(from)) == offices.GovernmentOf(new StationId(to)) && map.Distance(new(from), new(to)) is { } miles
            && (item.Kind == EventKind.CargoSailed
                ? facts.Subject == Stores.NameOf(new(from), new(to), item.Time).Value && facts.Planned == Arrival(stores, item.Time, miles) && facts.Fuel == FuelFor(stores, miles)
                    && left.Amounts.Keys.SequenceEqual(goods.Amounts.Keys.Append(stores.ShipGood).Distinct().Order(StringComparer.Ordinal))
                : left.Amounts.Keys.SequenceEqual(goods.Amounts.Keys) && item.Cause is { } cause && (cause < state.Events.First || cause < item.Id)
                    && (state.Events.Find(cause) is not { } start || start.Kind == EventKind.CargoSailed && start.Facts.Subject == facts.Subject && start.Facts.Planned == item.Time && goods.Equals(start.Facts.Goods)));
    }
}
