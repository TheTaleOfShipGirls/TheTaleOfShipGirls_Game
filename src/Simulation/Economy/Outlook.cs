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

    /// <param name="stores">The stations that count, their shipments, and the cargo that lands there.</param>
    /// <param name="last">The last day to play.</param>
    public Outlook(Stores stores, long last, Func<StationId, IEnumerable<ShippingWay>> ways)
    {
        var rules = stores.Rules;
        (ids, first, shipGood) = ([.. stores.Stations.Keys], stores.Day + 1, rules.Goods.IndexOf(rules.ShipGood));
        places = [.. stores.Stations.Select(x => new Place(rules.Work[x.Key], x.Value, rules.ShippingFrom(x.Key)))];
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

    /// <summary>What lands in the minute of a close comes before it.</summary>
    private void Land(long minute, int place, int good, long amount)
    {
        var day = Math.Max(first, (minute + SimTime.MinutesPerDay - 1) / SimTime.MinutesPerDay) - first;
        if (day < landings.Length) landings[day].Add((place, good, amount));
    }

    /// <param name="laid">Hulls, and the day whose close is the first to work on each.</param>
    /// <param name="onShort">The day, the station and the good that it lacks.</param>
    public void Play(IReadOnlyCollection<(StationId Station, long Day, YardJob Job)> laid, Action<long, StationId, string> onShort)
    {
        var notes = new List<DayNote>();
        for (var index = 0; index < landings.Length; index++)
        {
            var day = first + index;
            foreach (var (place, good, amount) in landings[index]) places[place].Stock[good] += amount;
            foreach (var (station, _, job) in laid.Where(x => x.Day == day)) places[NumberOf(station)].Job = job;
            for (var place = 0; place < places.Length; place++)
            {
                notes.Clear();
                places[place].Work.Do(places[place].Stock, ref places[place].Job, notes);
                foreach (var note in notes) if (note.Code == EconomyCodes.Short) onShort(day, ids[place], note.Good!);
            }
            foreach (var place in places) Send(place, day * SimTime.MinutesPerDay);
        }
    }

    private void Send(Place from, long midnight)
    {
        var room = from.ShippingPerDay;
        foreach (var turn in from.Turns)
        {
            if (from.Free(shipGood) < turn.Fuel) continue;
            var (before, fuel) = (room, turn.Fuel);
            foreach (var (good, wanted) in turn.Goods)
            {
                var amount = Math.Min(Math.Min(wanted, room), from.Free(good) - (good == shipGood ? fuel : 0));
                if (amount <= 0) continue;
                from.Stock[good] -= amount;
                room -= amount;
                Land(midnight + turn.Minutes, turn.To, good, amount);
            }
            if (room < before) from.Stock[shipGood] -= fuel;
        }
    }
}
