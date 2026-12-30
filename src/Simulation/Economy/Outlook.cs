using System.Collections.Immutable;

namespace Maritime.Simulation.Economy;

/// <summary>A way that standing shipments take: what a sailing burns, and how long it is under way.</summary>
internal readonly record struct ShippingWay(StationId To, long Fuel, long Minutes);

/// <summary>
/// Plays many days ahead for several stations at once and says only what runs short. Nothing is recorded. A day does the same as
/// a close and the shipments after it, see <see cref="Stores.CloseDay"/> and <see cref="Stores.Due"/>, but in plain numbers,
/// because every page of a station asks for a whole year.
/// </summary>
internal sealed class Outlook
{
    private sealed class Place(DayWork work, StationStores stores, long shippingPerDay)
    {
        public readonly DayWork Work = work;
        public readonly long[] Stock = [.. stores.Stock.Values], Reserve = [.. stores.Reserve.Values];
        public readonly long ShippingPerDay = shippingPerDay;
        public YardJob? Job = stores.Job;
        public Turn[] Turns = [];

        public long Free(int good) => Math.Max(0, Stock[good] - Reserve[good]);
    }

    /// <summary>All goods for one station sail together.</summary>
    private sealed record Turn(int To, long Fuel, long Minutes, (int Good, long Amount)[] Goods);

    private readonly StationId[] ids;
    private readonly Place[] places;
    private readonly long first;
    private readonly int shipGood;
    private readonly List<(int Place, int Good, long Amount)>[] landings;
    private readonly ImmutableArray<string> goods;
    private (Place From, Turn Sent)? ordered;

    /// <param name="stores">The stations that count, their shipments, and the cargo that lands there.</param>
    /// <param name="last">The last day to play.</param>
    /// <param name="loading">What may leave a station in a day.</param>
    public Outlook(Stores stores, long last, Func<StationId, IEnumerable<ShippingWay>> ways, Func<StationId, long> loading)
    {
        var rules = stores.Rules;
        (ids, first, shipGood, goods) = ([.. stores.Stations.Keys], stores.Day + 1, rules.Goods.IndexOf(rules.ShipGood), [.. rules.Goods]);
        places = [.. stores.Stations.Select(x => new Place(rules.Work[x.Key], x.Value, loading(x.Key)))];
        landings = [.. Enumerable.Range(0, (int)(last - first + 1)).Select(_ => new List<(int, int, long)>())];
        for (var index = 0; index < ids.Length; index++)
        {
            var shipments = stores.ShipmentsFrom(ids[index]);
            if (!shipments.IsEmpty)
                places[index].Turns = [.. ways(ids[index]).Select(way => new Turn(NumberOf(way.To), way.Fuel, way.Minutes,
                    [.. shipments.Where(x => x.To == way.To.Value).Select(x => (rules.Goods.IndexOf(x.Good), x.Amount))]))];
        }
        foreach (var cargo in stores.Cargo.Values) Expect(stores, cargo.To, cargo.Goods, cargo.Voyage!.Arrives);
    }

    private int NumberOf(StationId station) => Array.BinarySearch(ids, station);

    /// <summary>This cargo is at sea.</summary>
    public void Expect(Stores stores, StationId to, GoodAmounts goods, SimTime arrives)
    {
        foreach (var (good, amount) in goods.Amounts) Land(arrives.Minutes, NumberOf(to), stores.Rules.Goods.IndexOf(good), amount);
    }

    /// <summary>An order sends this cargo. In the first minute of a day it acts after the close and before the shipments, and has its share of the loading.</summary>
    public void Send(Stores stores, StationId from, ShippingWay way, GoodAmounts goods, SimTime now)
    {
        var sent = new Turn(NumberOf(way.To), way.Fuel, way.Minutes, [.. goods.Amounts.Select(x => (stores.Rules.Goods.IndexOf(x.Key), x.Value))]);
        if (now.Minutes == first * SimTime.MinutesPerDay) ordered = (places[NumberOf(from)], sent);
        else Take(places[NumberOf(from)], sent, now.Minutes);
    }

    /// <summary>It can take what lands later on the same day. See <see cref="Settle"/>.</summary>
    private void Take(Place from, Turn sent, long minute)
    {
        from.Stock[shipGood] -= sent.Fuel;
        foreach (var (good, amount) in sent.Goods)
        {
            from.Stock[good] -= amount;
            Land(minute + sent.Minutes, sent.To, good, amount);
        }
    }

    /// <summary>Whoever has not heard everything can count on less than an order takes. Then there is nothing left, and not less.</summary>
    private static void Settle(Place place)
    {
        for (var good = 0; good < place.Stock.Length; good++) place.Stock[good] = Math.Max(0, place.Stock[good]);
    }

    /// <summary>What lands in the minute of a close comes before it.</summary>
    private void Land(long minute, int place, int good, long amount)
    {
        var day = Math.Max(first, (minute + SimTime.MinutesPerDay - 1) / SimTime.MinutesPerDay) - first;
        if (day < landings.Length) landings[day].Add((place, good, amount));
    }

    /// <param name="laid">Hulls, and the day whose close is the first to work on each.</param>
    /// <param name="onShort">The day, the station and the good that it lacks.</param>
    /// <param name="onStop">The day after whose close a shipment did not sail in full, from where, where to, the good, and why. The codes are those of <see cref="Stores.Due"/>.</param>
    /// <param name="onSail">The day after whose close some of a shipment sails, from where, where to, and the good.</param>
    public void Play(IReadOnlyCollection<(StationId Station, long Day, YardJob Job)> laid, Action<long, StationId, string> onShort, Action<long, StationId, StationId, string, string>? onStop = null,
        Action<long, StationId, StationId, string>? onSail = null)
    {
        var notes = new List<DayNote>();
        for (var index = 0; index < landings.Length; index++)
        {
            var day = first + index;
            foreach (var (place, good, amount) in landings[index]) places[place].Stock[good] += amount;
            if (index == 0) foreach (var place in places) Settle(place);
            foreach (var (station, _, job) in laid.Where(x => x.Day == day)) places[NumberOf(station)].Job = job;
            for (var place = 0; place < places.Length; place++)
            {
                notes.Clear();
                places[place].Work.Do(places[place].Stock, ref places[place].Job, notes);
                foreach (var note in notes) if (note.Code == EconomyCodes.Short) onShort(day, ids[place], note.Good!);
            }
            if (index == 0 && ordered is { } order)
            {
                Take(order.From, order.Sent, day * SimTime.MinutesPerDay);
                Settle(order.From);
            }
            for (var place = 0; place < places.Length; place++) Send(place, day, onStop, onSail);
        }
    }

    private void Send(int number, long day, Action<long, StationId, StationId, string, string>? onStop, Action<long, StationId, StationId, string>? onSail)
    {
        var (from, midnight) = (places[number], day * SimTime.MinutesPerDay);
        var served = day == first && ordered is { } order && order.From == from ? order.Sent : null;
        var room = from.ShippingPerDay - (served?.Goods.Sum(x => x.Amount) ?? 0);
        foreach (var turn in from.Turns)
        {
            if ((served?.To == turn.To ? EconomyCodes.ShippingBusy : from.Free(shipGood) < turn.Fuel ? OrderCodes.FuelReserve : null) is { } stop)
            {
                if (onStop is not null) foreach (var (good, _) in turn.Goods) onStop(day, ids[number], ids[turn.To], goods[good], room <= 0 ? EconomyCodes.ShippingCapacity : stop);
                continue;
            }
            var (before, fuel) = (room, turn.Fuel);
            foreach (var (good, wanted) in turn.Goods)
            {
                var free = from.Free(good) - (good == shipGood ? fuel : 0);
                var amount = Math.Min(Math.Min(wanted, room), free);
                if (amount < wanted && onStop is not null) onStop(day, ids[number], ids[turn.To], goods[good], room <= 0 || room <= free ? EconomyCodes.ShippingCapacity : EconomyCodes.CargoReserve);
                if (amount <= 0) continue;
                onSail?.Invoke(day, ids[number], ids[turn.To], goods[good]);
                from.Stock[good] -= amount;
                room -= amount;
                Land(midnight + turn.Minutes, turn.To, good, amount);
            }
            if (room < before) from.Stock[shipGood] -= fuel;
        }
    }
}
