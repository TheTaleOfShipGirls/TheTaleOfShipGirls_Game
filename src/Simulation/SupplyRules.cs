using System.Collections.Immutable;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;

namespace Maritime.Simulation;

/// <summary>Closes the days of the economy, says who hears of it, and what an office may read of a station.</summary>
internal sealed class SupplyRules(Scenario scenario, Offices offices, PeopleRules people, NewsRules news, CargoRules cargo)
{
    private const int DaysAhead = 365;
    private readonly bool closesDays = scenario.Details?.Economy is not null;

    public CampaignState Begin(CampaignState state) => !closesDays ? state : Remember(state) with
    {
        Schedule = state.Schedule.Add(new(SimTime.MinutesPerDay), Phase.DayEnd, "", new DayDue())
    };

    /// <summary>What an order finds that acts in this minute, which is the next one: cargo that is due has landed, and then a day that ends has closed.</summary>
    public CampaignState At(CampaignState state, SimTime next)
    {
        var landed = state.Stores.Cargo.Where(x => x.Value.Voyage!.Arrives == next).Aggregate(state.Stores, (stores, x) => stores.Unload(x.Key, stores.Day + 1).Next);
        if (!closesDays || next.Minutes % SimTime.MinutesPerDay != 0) return state with { Stores = landed };
        var (stores, entries) = landed.CloseDay(History.DayOf(next));
        return state with { Stores = stores, Fleet = entries.Select(x => ShipOf(landed, x)).OfType<BuiltShip>().Aggregate(state.Fleet, (fleet, x) => Launch(fleet, landed, x)) };
    }

    /// <summary>The ship that comes of a finished hull. Null for any other entry, and for a class that does not say how it sails.</summary>
    private static BuiltShip? ShipOf(Stores before, EconomyEntry entry) => entry.Code == EconomyCodes.HullComplete && before.Rules.Hulls[entry.Hull!].SpeedKnots is not null
        ? new(entry.Of, entry.Day, entry.Hull!, before.Stations[new(entry.Of)].Job!.Order!.Fleet) : null;

    private static Fleet Launch(Fleet fleet, Stores stores, BuiltShip ship) => fleet.With(ship, stores.Rules.Hulls[ship.Hull]);

    /// <summary>After arrivals and losses and before orders, in the first minute of the next day.</summary>
    public CampaignState Close(CampaignState state, SimTime now)
    {
        var day = History.DayOf(now);
        var before = state.Stores;
        var (stores, entries) = before.CloseDay(day);
        var (daybook, begun, over) = state.Daybook.After(day, entries, stores.Rules.WorkGood);
        state = Remember(state with { Stores = stores, Daybook = daybook, Schedule = state.Schedule.Add(now.Plus(SimTime.MinutesPerDay), Phase.DayEnd, "", new DayDue()) });
        state = state with { Daybook = state.Daybook with { Unsent = news.Delay == 0 ? [] : state.Daybook.Unsent.RemoveAll(x => x.Day < day - 1) } };
        // They sail after the orders of this minute, and one of those can set the first.
        if (!stores.Shipments.IsEmpty || state.Waiting.Any(x => x.Command is SetShipment)) state = SailToday(state, now);
        foreach (var (trouble, missing) in begun)
            state = Tell(state, now, EventKind.ShortageBegan, trouble, new() { Station = trouble.Station, Good = trouble.Good, Missing = missing == 0 ? null : missing });
        foreach (var trouble in over)
            state = Tell(state, now, EventKind.ShortageEnded, trouble, new() { Station = trouble.Station, Good = trouble.Good, Days = day - trouble.Since });
        foreach (var built in entries.Where(x => x.Code == EconomyCodes.HullComplete))
        {
            var fleet = before.Stations[new(built.Of)].Job!.Order!.Fleet;
            var ship = ShipOf(before, built);
            if (ship is not null) state = state with { Fleet = Launch(state.Fleet, before, ship) };
            // Her fleet can sail her from now on, so its office hears of her too.
            state = people.Record(state, now, EventKind.HullFinished, null, null, new() { Station = built.Of, Fleet = fleet, Subject = built.Hull!, Ship = ship is null ? null : BuiltShip.NameOf(ship.Station, ship.Day).Value },
                ship is null ? ThoseOf(state, built.Of, built.Code) : ThoseOf(state, built.Of, built.Code, offices.PostOf(fleet)));
        }
        foreach (var ended in entries.Where(x => x.Code == EconomyCodes.ProjectComplete))
            state = Tell(state, now, EventKind.ProjectEnded, null, ended.Code, null, stores.Projects[ended.Of].Receiver.Value, ended.Of);
        return state;
    }

    /// <summary>The standing shipments sail later in this minute, in which a day has closed. Asked twice, they sail once.</summary>
    public CampaignState SailToday(CampaignState state, SimTime now) => state.Schedule.Pending.Values.Any(x => x is ShipmentsDue) ? state
        : state with { Schedule = state.Schedule.Add(now, Phase.Shipment, "", new ShipmentsDue()) };

    public CampaignState LayDown(CampaignState state, SimTime now, Order order, LayDownHull lay) => Tell(state with
    {
        Stores = state.Stores.LayDown(lay.Station, lay.Hull, offices.GovernmentOf(lay.Station), new(lay.Fleet.Value, now.Minutes))
    }, now, EventKind.HullLaidDown, order, PeopleRules.ByWhom(order), lay.Fleet.Value, lay.Station.Value, lay.Hull);

    public CampaignState BeginProject(CampaignState state, SimTime now, Order order, StationId station)
    {
        var government = offices.GovernmentOf(station);
        return Tell(state with { Stores = state.Stores.Research(government, station) }, now, EventKind.ProjectBegun, order, PeopleRules.ByWhom(order), null, station.Value, government);
    }

    private CampaignState Tell(CampaignState state, SimTime now, EventKind kind, Order? order, string reason, string? fleet, string station, string subject) =>
        people.Record(state, now, kind, order, null, new() { Station = station, Fleet = fleet, Subject = subject }, ThoseOf(state, station, reason));

    private CampaignState Tell(CampaignState state, SimTime now, EventKind kind, Trouble trouble, EventFacts facts) => people.Record(state, now, kind, null, null, facts, ThoseOf(state, trouble.Station, trouble.Code));

    /// <summary>The station's office and the leader's, and these others, with whoever holds them.</summary>
    private Observer[] ThoseOf(CampaignState state, string station, string reason, params string[] others) =>
        [.. people.Desks(state, reason, [offices.PostOf(station), Offices.LeaderOf(offices.GovernmentOf(new StationId(station))), .. others])];

    /// <summary>Only news that take time need a closing.</summary>
    private CampaignState Remember(CampaignState state) => news.Delay == 0 ? state : state with
    {
        Daybook = state.Daybook.With(new(state.Stores.Day, state.Stores.Stations.ToImmutableSortedDictionary(x => x.Key, x => x.Value.Stock), state.Daybook.Troubles, JobsOf(state.Stores)))
    };

    private static ImmutableSortedDictionary<StationId, YardJob> JobsOf(Stores stores) => stores.Stations.Where(x => x.Value.Job is not null).ToImmutableSortedDictionary(x => x.Key, x => x.Value.Job!);

    /// <summary>The station keeps back this much from now on. The others hear of it later, but not the office that decided it.</summary>
    public CampaignState KeepBack(CampaignState state, SimTime now, StationId station, string good, long amount, string by)
    {
        var before = state.Stores.Stations[station].Reserve[good];
        state = state with { Stores = state.Stores.WithReserve(station, good, amount) };
        // Even the same amount is worth keeping while an earlier change is on its way: whoever decided it knows it now.
        var isNews = before != amount || state.Daybook.ReserveChanges.Any(x => x.Station == station.Value && x.Good == good && IsUnheard(x.Time, now));
        return news.Delay == 0 || !isNews ? state : state with
        {
            Daybook = state.Daybook with { ReserveChanges = [.. state.Daybook.ReserveChanges.Where(x => IsUnheard(x.Time, now)), new(station.Value, good, now.Minutes, before, by)] }
        };
    }

    /// <summary>What the station sends every day changes from now on. As for what it keeps back, the others hear of it later.</summary>
    public CampaignState SetShipment(CampaignState state, SimTime now, SetShipment order, string by)
    {
        var (before, set) = (state.Stores.ShipmentsFrom(order.From), new Shipment(order.From.Value, order.To.Value, order.Good, order.Amount));
        state = state with { Stores = state.Stores.WithShipments(order.From, Stores.With(before, set)) };
        return news.Delay == 0 ? state : state with
        {
            Daybook = state.Daybook with { ShipmentChanges = [.. state.Daybook.ShipmentChanges.Where(x => IsUnheard(x.Time, now)), new(set, now.Minutes, [.. before], by)] }
        };
    }

    // Asking

    /// <summary>What a station sends every day, for all that these readers have heard elsewhere: the changes that one of them decided or was told of.</summary>
    /// <param name="until">Only the changes up to this minute.</param>
    private ImmutableList<Shipment> ShipmentsAsTold(CampaignState state, StationId station, IReadOnlyCollection<string> readers, long until = long.MaxValue)
    {
        var changes = state.Daybook.ShipmentChanges.Where(x => x.Set.From == station.Value).ToList();
        return changes.Count == 0 ? state.Stores.ShipmentsFrom(station) : changes.Where(x => x.Time <= until && (!IsUnheard(x.Time, state.Schedule.Now) || readers.Contains(x.By)))
            .Aggregate(changes[0].Before.ToImmutableList(), (all, x) => Stores.With(all, x.Set));
    }

    /// <summary>The same for whoever serves this government: of a station abroad she hears only what is sent to her own.</summary>
    private ImmutableList<Shipment> ShipmentsAsTold(CampaignState state, string government, StationId station, IReadOnlyCollection<string> readers, long until = long.MaxValue)
    {
        var told = ShipmentsAsTold(state, station, readers, until);
        return IsOf(government, station) ? told : told.RemoveAll(x => !IsOf(government, new(x.To)));
    }

    private bool IsOf(string government, StationId station) => offices.GovernmentOf(station) == government;

    /// <summary>The stations abroad that send to this government every day, for all that these readers have heard.</summary>
    private IEnumerable<StationId> SendersAbroad(CampaignState state, string government, IReadOnlyCollection<string> readers) =>
        state.Stores.Shipments.Keys.Union(state.Daybook.ShipmentChanges.Select(x => new StationId(x.Set.From)))
            .Where(x => !IsOf(government, x) && !ShipmentsAsTold(state, government, x, readers).IsEmpty).Order();

    private bool IsUnheard(long time, SimTime now) => time + news.Delay > now.Minutes;

    /// <summary>What a station keeps back, for all that these readers have heard elsewhere: the newest amount that one of them decided or was told of.</summary>
    private ImmutableSortedDictionary<string, long> ReserveAsTold(CampaignState state, StationId station, IReadOnlyCollection<string> readers, long until = long.MaxValue)
    {
        var (told, now) = (state.Stores.Stations[station].Reserve, state.Stores.Stations[station].Reserve);
        foreach (var changes in state.Daybook.ReserveChanges.Where(x => x.Station == station.Value).GroupBy(x => x.Good))
        {
            // Each change ends what the one before it began.
            var amounts = changes.Skip(1).Select(x => x.Before).Append(now[changes.Key]).Prepend(changes.First().Before).ToList();
            var last = changes.Select((x, index) => x.Time <= until && (!IsUnheard(x.Time, state.Schedule.Now) || readers.Contains(x.By)) ? index + 1 : 0).Max();
            told = told.SetItem(changes.Key, amounts[last]);
        }
        return told;
    }

    /// <summary>
    /// A hull that was laid down since this closing, if one of these readers has the report. Whoever gave or decided the order has it at
    /// once, and so has who was in the port, who keeps it after leaving. No day's work on her has been told yet.
    /// </summary>
    private static YardJob? LaidSince(CampaignState state, StationId station, Closing? closing, params IReadOnlyCollection<string> readers) =>
        state.Stores.Stations[station].Job is { Order: { } order } job && order.Since >= (closing?.Day ?? 0) * SimTime.MinutesPerDay
            && HasReport(state, station, EventKind.HullLaidDown, order.Since, readers) ? job with { DaysDone = 0 } : null;

    /// <summary>Whether one of these has read that the yard did this since a minute.</summary>
    private static bool HasReport(CampaignState state, StationId station, EventKind kind, long since, IReadOnlyCollection<string> readers) =>
        readers.SelectMany(reader => RecentlyTold(state.Knowledge.Of(reader), since)).Select(x => state.Events[x.Event])
            .Any(x => x.Kind == kind && x.Facts.Station == station.Value && x.Time.Minutes >= since);

    private static long FirstWork(YardJob job) => History.DayOf(new(job.Order!.Since)) + 1;

    /// <summary>Yards begin to work on a hull with the close of the day in which she was laid down.</summary>
    private static Stores Begin(Stores stores, IEnumerable<KeyValuePair<StationId, YardJob>> laid, long day) => laid
        .Where(x => FirstWork(x.Value) == day).Aggregate(stores, (all, x) => all.WithJob(x.Key, x.Value));

    /// <summary>
    /// What a government has done of its project. Only its leader's office reads it. It reads the present, because that office begins
    /// the project and nothing holds it up, so she can count the days.
    /// </summary>
    public ProjectReading? Project(CampaignState state, string reader) => offices.Find(reader) is { Kind: OfficeKind.Leader } office
        && state.Stores.Projects.GetValueOrDefault(office.Government) is { } project && state.Stores.Rules.Project is { } terms
            ? new(project.Receiver, project.DaysDone, terms.Days, terms.Good, terms.Amount) : null;

    /// <summary>Only the leader's office and the station's own read of a station, and only of one of their government.</summary>
    private Office? Reader(CampaignState state, string reader, StationId station) =>
        state.Stores.Stations.ContainsKey(station) && offices.Find(reader) is { } office && offices.GovernmentOf(station) == office.Government
            && (office.Kind == OfficeKind.Leader || office.Kind == OfficeKind.Station && office.Of == station.Value) ? office : null;

    private bool ReadsPresent(CampaignState state, Office office, string reader, StationId station) =>
        news.Delay == 0 || office.Kind == OfficeKind.Station || people.HolderOf(state, reader) is { } person && IsThere(state, person, station);

    /// <summary>The first day on which each good will be short, or since when it is, if that comes within a year. Null for whoever may not read of the station.</summary>
    public IReadOnlyList<ShortDay>? ShortDays(CampaignState state, string reader, StationId station) =>
        Reader(state, reader, station) is null ? null : ShortDays(state, reader)[station];

    /// <summary>
    /// The same for every station of which this office may read. All are counted at once, because what a station gets hangs on what its
    /// senders get, and so on.
    /// </summary>
    public IReadOnlyDictionary<StationId, IReadOnlyList<ShortDay>> ShortDays(CampaignState state, string reader)
    {
        if (offices.Find(reader) is not { Kind: OfficeKind.Leader or OfficeKind.Station } office) return new Dictionary<StationId, IReadOnlyList<ShortDay>>();
        if (!closesDays) return OwnOf(office).ToDictionary(x => x, _ => (IReadOnlyList<ShortDay>)[]);
        var (ahead, days) = (LookAhead(state, reader, office, []), new Dictionary<(StationId Station, string Good), long>());
        ahead.Start(cargo, DaysAhead).Play(ahead.Laid, (day, at, good) => days.TryAdd((at, good), day));
        return ahead.Own.ToDictionary(x => x, x => (IReadOnlyList<ShortDay>)[.. ahead.Short.Where(y => y.Key.Station == x).Concat(days.Where(y => y.Key.Station == x && !ahead.Short.ContainsKey(y.Key)))
            .Select(y => new ShortDay(y.Key.Good, y.Value)).OrderBy(y => y.Day).ThenBy(y => y.Good, StringComparer.Ordinal)]);
    }

    private List<StationId> OwnOf(Office office) => office.Kind == OfficeKind.Leader ? [.. StationsOf(office.Government)] : [new(office.Of)];

    /// <summary>What an office counts on when it looks ahead: the stocks and shipments it has heard of, and what is at sea. Only where days close.</summary>
    /// <param name="besides">Stations that have to be there although nothing goes to them.</param>
    public Ahead LookAhead(CampaignState state, string reader, Office office, IEnumerable<StationId> besides)
    {
        var isLeader = office.Kind == OfficeKind.Leader;
        var own = OwnOf(office);
        string[] readers = [reader];
        var seen = own.Where(x => ReadsPresent(state, office, reader, x)).ToHashSet();
        var shipments = StationsOf(office.Government).Concat(SendersAbroad(state, office.Government, readers))
            .ToDictionary(x => x, x => (seen.Contains(x) ? state.Stores.ShipmentsFrom(x) : ShipmentsAsTold(state, office.Government, x, readers))
                // Those to an enemy wait for as long as anybody can look ahead.
                .RemoveAll(y => cargo.AreEnemies(state.Wars, x, new(y.To))));
        // An office of a station does not know what others have, so its senders are all that counts besides.
        List<StationId> stations = isLeader ? [.. shipments.Keys] : [.. shipments.Where(x => x.Key == own[0] || x.Value.Any(y => y.To == own[0].Value)).Select(x => x.Key)];
        List<StationId> unseen = [.. stations.Where(x => !seen.Contains(x))];

        // The other receivers of these senders take their share. What those send themselves is nothing that this office may know.
        List<StationId> receivers = [.. stations.SelectMany(x => shipments[x]).Select(x => new StationId(x.To)).Concat(besides).Except(stations)];
        var present = receivers.Aggregate(state.Stores.WithoutCargo().Only(stations.Concat(receivers).ToHashSet()), (all, x) => all.WithShipments(x, []));
        var closing = unseen.Count == 0 ? null : LastHeard(state);
        var days = own.SelectMany(x => (seen.Contains(x) ? state.Daybook.Troubles : closing?.Troubles ?? [])
            .Where(y => y.Station == x.Value && y.Code == EconomyCodes.Short).Select(y => KeyValuePair.Create((x, y.Good), y.Since))).ToDictionary();
        var laid = new Dictionary<StationId, YardJob>();
        var stores = present;
        // Without a delay everything that has sailed is known, and nothing is expected of a day that has closed.
        if (unseen.Count > 0 && news.Delay > 0)
        {
            if (isLeader)
                foreach (var x in unseen)
                    if (LaidSince(state, x, closing, readers) is { } job) laid.Add(x, job);
            stores = Replay(state, present, closing, office.Government, readers, unseen, isLeader, laid, entries =>
            {
                foreach (var entry in entries.Where(x => x.Code == EconomyCodes.Short)) if (!seen.Contains(new(entry.Of)) && own.Contains(new(entry.Of))) days.TryAdd((new(entry.Of), entry.Good!), entry.Day);
            });
            stores = stations.Where(seen.Contains).Aggregate(stores, (all, x) => all.WithStation(x, present.Stations[x]));
        }
        // Of the others an office of a station counts only what comes to it, and so does a leader of those abroad.
        stores = stations.Aggregate(stores, (all, x) => (own.Contains(x) ? all : IsOf(office.Government, x) ? Plenty(all, x) : Plenty(all, x).WithUnbounded(x)).WithShipments(x, shipments[x]));
        return new(own, stations, stores, days, [.. laid.Select(x => (x.Key, FirstWork(x.Value), x.Value))], [.. AtSea(state, readers).Where(x => stations.Contains(x.To))], PostsFor(state, reader));
    }

    /// <param name="Own">Those whose stocks the office may read.</param>
    /// <param name="Senders">These, and all whose shipments it knows of.</param>
    /// <param name="Stores">With those that receive something as well.</param>
    /// <param name="Short">What is short already, as far as the office knows or can count, and since when.</param>
    /// <param name="Laid">Hulls of which work has not begun, with the first day of it.</param>
    /// <param name="Posts">Who commands, as far as the office was told. Nobody new is expected.</param>
    internal sealed record Ahead(List<StationId> Own, List<StationId> Senders, Stores Stores, IReadOnlyDictionary<(StationId Station, string Good), long> Short,
        IReadOnlyList<(StationId Station, long Day, YardJob Job)> Laid, IReadOnlyList<Cargo> AtSea, Posts Posts)
    {
        /// <summary>Ready to play so many days.</summary>
        public Outlook Start(CargoRules cargo, int days)
        {
            var outlook = new Outlook(Stores, Stores.Day + days, x => cargo.Ways(Stores, x), x => cargo.LoadingFrom(Stores, Posts, x));
            foreach (var x in AtSea) outlook.Expect(Stores, x.To, x.Goods, x.Voyage!.Arrives);
            return outlook;
        }
    }

    private IEnumerable<StationId> StationsOf(string government) => scenario.Details!.Stations.Where(x => x.Government == government).Select(x => new StationId(x.Id));

    /// <summary>For whoever does not know what a station has.</summary>
    private static Stores Plenty(Stores stores, StationId station)
    {
        var goods = stores.Rules.Goods.ToImmutableSortedDictionary(x => x, _ => EconomyRules.Most * EconomyRules.Most, StringComparer.Ordinal);
        return stores.WithStock(station, goods).WithReserves(station, goods.ToImmutableSortedDictionary(x => x.Key, _ => 0L, StringComparer.Ordinal)).WithJob(station, null);
    }

    /// <summary>
    /// The stocks of the present, counted from the last closing that has been told: with all that these have read of, with the days that
    /// have closed since, and with the standing shipments that these stations will have sent then. Cargo that is only expected lies in the stores.
    /// </summary>
    /// <param name="government">Whom the readers serve.</param>
    /// <param name="senders">Whose shipments are expected. Nobody has to expect what she sees.</param>
    /// <param name="knowsStocks">Whether the readers may know what the senders of their government have. Of those abroad nobody does.</param>
    private Stores Replay(CampaignState state, Stores present, Closing? closing, string government, IReadOnlyCollection<string> readers, IReadOnlyCollection<StationId> senders, bool knowsStocks,
        IReadOnlyDictionary<StationId, YardJob> laid, Action<IEnumerable<EconomyEntry>> note)
    {
        var stores = present.AsAt(closing?.Day ?? 0, closing?.Stock, closing?.Jobs);
        var moves = new Queue<StockMove>(Moves(state, readers, closing).Where(x => stores.Stations.ContainsKey(x.Station)));
        for (var day = stores.Day + 1; day <= state.Stores.Day; day++)
        {
            var midnight = day * SimTime.MinutesPerDay;
            (stores, var entries) = Begin(Until(stores, moves, midnight), laid, day).CloseDay(day);
            note(entries);
            // What sailed in this minute and is known comes first, and nothing more goes to the same station on that day.
            stores = Until(stores, moves, midnight + 1).WithSent(SentSince(state, readers, midnight));
            var posts = cargo.CommandersCount ? news.PostsAsTold(state, readers, midnight) : state.Posts;
            foreach (var from in senders)
            {
                stores = knowsStocks && IsOf(government, from) ? stores.WithReserves(from, ReserveAsTold(state, from, readers, midnight)) : Plenty(stores, from);
                if (!IsOf(government, from)) stores = stores.WithUnbounded(from);
                stores = cargo.Expect(stores.WithShipments(from, ShipmentsAsTold(state, government, from, readers, midnight)), posts, state.Wars, new(midnight), from);
            }
        }
        stores = Until(stores, moves, long.MaxValue, state.Schedule.Now.Minutes);
        return knowsStocks ? senders.Aggregate(stores, (all, x) => all.WithReserves(x, ReserveAsTold(state, x, readers))) : stores;
    }

    /// <summary>Carry out what happened before the close that comes in this minute, and land what was only expected.</summary>
    /// <param name="landed">Expected cargo lands up to here.</param>
    private static Stores Until(Stores stores, Queue<StockMove> moves, long close, long? landed = null)
    {
        foreach (var (name, x) in stores.Cargo.Where(x => x.Value.Voyage!.Arrives.Minutes <= (landed ?? close)).OrderBy(x => x.Value.Voyage!.Arrives))
            stores = StockMove.Until(stores, moves, x.Voyage!.Arrives.Minutes).Unload(name, stores.Day + 1).Next;
        return StockMove.Until(stores, moves, close);
    }

    /// <summary>What these know to have sailed since the first minute of the day that is open. What left later took nothing from the shipments of that minute, but it shows that none went there.</summary>
    private IEnumerable<KeyValuePair<(StationId, StationId), CargoSent>> SentSince(CampaignState state, IReadOnlyCollection<string> readers, long midnight)
    {
        foreach (var item in Heard(state, readers, midnight).Where(x => x.Kind is EventKind.CargoSailed or EventKind.CargoArrived))
        {
            var (from, to) = (new StationId(item.Facts.From!), new StationId(item.Facts.To ?? item.Facts.Station!));
            var departed = item.Kind == EventKind.CargoSailed ? item.Time : cargo.Departure(state.Stores, from, to, item.Time);
            if (departed.Minutes >= midnight) yield return KeyValuePair.Create((from, to), new CargoSent(departed.Minutes == midnight ? item.Facts.Goods!.Amounts.Values.Sum() : 0, item.Id));
        }
    }

    /// <summary>Who commands, as this office has to take it. It takes a walk through the record, so ask once for many stations.</summary>
    public Posts PostsFor(CampaignState state, string reader) => cargo.CommandersCount ? news.PostsAsTold(state, reader) : state.Posts;

    /// <summary>What the leader's office or the station's own reads. Null for anyone else.</summary>
    /// <param name="posts">What <see cref="PostsFor"/> says, for whoever reads many stations.</param>
    public StationReading? Read(CampaignState state, string reader, StationId station, Posts? posts = null)
    {
        if (Reader(state, reader, station) is not { } office) return null;
        var present = state.Stores.Stations[station];
        var isPresent = ReadsPresent(state, office, reader, station);
        var (stock, day, troubles, reserve, job) = (present.Stock, state.Stores.Day, state.Daybook.Troubles, present.Reserve, present.Job);
        // What a report counted later than the day of the reading.
        var counted = new Dictionary<string, long>(StringComparer.Ordinal);
        if (!isPresent)
        {
            var closing = LastHeard(state);
            (stock, reserve) = (closing?.Stock[station] ?? state.Stores.Rules.Stations[station].Opening, ReserveAsTold(state, station, [reader]));
            if (closing is not null) (day, troubles) = (closing.Day, closing.Troubles);
            foreach (var move in Moves(state, [reader], closing, station).Where(x => x.IsTotal))
            {
                stock = stock.SetItems(move.Goods.Amounts);
                foreach (var good in move.Goods.Amounts.Keys) counted[good] = move.Day;
            }
            job = LaidSince(state, station, closing, reader)
                ?? (HasReport(state, station, EventKind.HullFinished, (closing?.Day ?? 0) * SimTime.MinutesPerDay + 1, [reader]) ? null : closing?.Jobs.GetValueOrDefault(station));
        }
        var rules = state.Stores.Rules;
        var figures = rules.Stations[station];
        var shipments = isPresent ? state.Stores.ShipmentsFrom(station) : ShipmentsAsTold(state, station, [reader]);
        return new(station, closesDays ? day : null, isPresent,
            [.. stock.Select(x => new GoodReading(x.Key, rules.NameOf(x.Key), rules.UnitOf(x.Key), x.Value, !closesDays ? null : counted.GetValueOrDefault(x.Key, day),
                reserve[x.Key], closesDays ? figures.Full[x.Key] : null, figures.Makes.GetValueOrDefault(x.Key), figures.Uses.GetValueOrDefault(x.Key),
                rules.WorksOn(station, x.Key).Take, rules.WorksOn(station, x.Key).Put, x.Key == rules.ShipGood))],
            [.. troubles.Where(x => x.Station == station.Value).Select(x => new TroubleReading(x.Code, x.Good, x.Since))], figures.HasYard, job is null ? null : new(job.Hull, job.Order!.Fleet, job.DaysDone, job.Days),
            cargo.LoadingFrom(state.Stores, posts ?? PostsFor(state, reader), station), state.Stores.Sent.Where(x => x.Key.From == station && (isPresent || Know(state, [reader], x.Value.Event) || HasLanded(state, [reader], x.Value.Event))).Sum(x => x.Value.Amount), [.. AtSea(state, [reader], station).Select(x => new CargoReading(x.Voyage!.From, x.Goods, x.Voyage.Arrives))
                .Concat(isPresent ? [] : Overdue(state, [reader], station).Select(x => new CargoReading(new(x.Facts.From!), x.Facts.Goods!, x.Time))).OrderBy(x => x.Due).ThenBy(x => x.From)],
            [.. shipments, .. StationsOf(office.Government).Concat(SendersAbroad(state, office.Government, [reader])).Where(x => x != station).Order()
                .SelectMany(x => office.Kind == OfficeKind.Leader && ReadsPresent(state, office, reader, x) ? state.Stores.ShipmentsFrom(x) : ShipmentsAsTold(state, office.Government, x, [reader])).Where(x => x.To == station.Value)],
            // The reason why less sailed says what this station has, so it is never read at the other end.
            [.. state.Daybook.Unsent.Where(x => x.From == station.Value && x.Day == day && shipments.Exists(y => (y.To, y.Good) == (x.To, x.Good))).Select(x => new UnsentReading(new(x.To), x.Good, x.Day, x.Code, x.Amount, x.Sent ?? 0))]);
    }

    /// <summary>
    /// The stocks as this person has to take them, or a look-ahead would show her a sailing that is still news to come. Where she
    /// is not herself, she counts from the last closing that has been told: with the sailings that she or an office of hers has
    /// read of, and with the days that have closed since, because she knows what a station makes and uses.
    /// </summary>
    public CampaignState AsKnownTo(CampaignState state, string? person)
    {
        if (news.Delay == 0 || person is null) return state;
        var (government, closing) = (offices.Find(person)!.Government, LastHeard(state));
        string[] hers = [person, .. state.Posts.Holders.Where(x => x.Value == person).Select(x => x.Key), .. offices.LeaderIn(government) == person ? [Offices.LeaderOf(government)] : Array.Empty<string>()];
        var laid = StationsOf(government).Select(x => KeyValuePair.Create(x, LaidSince(state, x, closing, hers))).Where(x => x.Value is not null).ToDictionary(x => x.Key, x => x.Value!);
        List<StationId> unseen = [.. StationsOf(government).Where(x => !IsThere(state, person, x))];
        var stores = Begin(Replay(state, state.Stores.WithoutCargo(), closing, government, hers, [.. unseen, .. SendersAbroad(state, government, hers)], true, laid, _ => { }), laid, state.Stores.Day + 1);
        // Cargo that she has not heard of is not at sea for her, and has taken nothing of the day's capacity.
        var isHidden = state.Stores.Cargo.Where(x => (IsOf(government, x.Value.To) || IsOf(government, x.Value.Voyage!.From)) && !Know(state, hers, x.Value.Voyage!.Event)).Select(x => x.Key).ToList();
        // What she only expects is at sea for her, and has had its share of the day.
        return state with
        {
            Schedule = stores.Cargo.Aggregate(isHidden.Aggregate(state.Schedule, (schedule, x) => schedule.Cancel(new CargoDue(x))),
                (schedule, x) => schedule.Add(x.Value.Voyage!.Arrives, Phase.Completion, x.Key.Value, new CargoDue(x.Key))),
            Stores = unseen.Aggregate(state.Stores.WithCargo(isHidden, (from, sent) => offices.GovernmentOf(from) != government || IsThere(state, person, from) || Know(state, hers, sent.Event) || HasLanded(state, hers, sent.Event))
                    .WithCargo(stores.Cargo).WithSent(stores.Sent.Where(x => x.Value.Event == CargoRules.Expected)),
                (all, x) => all.WithStation(x, stores.Stations[x]).WithShipments(x, ShipmentsAsTold(state, x, hers)))
        };
    }

    /// <summary>
    /// For the trial of an order of this government: a port of another one does not tell how much fuel it has. So where her ships lie or
    /// will land abroad there is enough, and only the order itself finds out.
    /// </summary>
    public CampaignState WithoutStocksAbroad(CampaignState state, string government) => state with
    {
        Stores = state.Fleet.Escorts.Where(x => offices.GovernmentOf(state.Fleet.FleetOf(x.Key)) == government).Select(x => x.Value.Station ?? x.Value.Voyage!.To)
            .Where(x => !IsOf(government, x)).Distinct().Aggregate(state.Stores, (stores, x) => stores.Stations[x] is var port
                ? stores.WithStation(x, port with { Stock = port.Stock.SetItem(stores.ShipGood, EconomyRules.Most * EconomyRules.Most), Reserve = port.Reserve.SetItem(stores.ShipGood, 0) }) : stores)
    };

    /// <summary>She sees the stock, or holds the office that keeps it.</summary>
    private bool IsThere(CampaignState state, string person, StationId station) =>
        news.StationOf(state, person) == station.Value || state.Posts.HolderOf(offices, offices.PostOf(station.Value)) == person;

    /// <summary>The newest closing whose news have arrived everywhere.</summary>
    private Closing? LastHeard(CampaignState state) =>
        state.Daybook.Closings.LastOrDefault(x => x.Day == 0 || x.Day * SimTime.MinutesPerDay + news.Delay <= state.Schedule.Now.Minutes);

    /// <summary>
    /// How stocks changed since a closing, in the order in which it happened, for all that these have read. Cargo that they know to have
    /// sailed lands when it is due, although the word of that is still on its way.
    /// </summary>
    /// <param name="only">Null for every station.</param>
    private IEnumerable<StockMove> Moves(CampaignState state, IReadOnlyCollection<string> readers, Closing? closing, StationId? only = null)
    {
        var since = (closing?.Day ?? 0) * SimTime.MinutesPerDay;
        // Everyone learned in the order of time, and of nothing before it happened. So only the end of a long list is looked at.
        var heard = Heard(state, readers, since).Where(x => only is not { } one || x.Facts.From == one.Value || x.Facts.Station == one.Value).ToList();
        return heard.Select(x => (x.Id, Move: StockMove.Of(x, state.Stores.ShipGood)!))
            // The word of a landing says what its sender gave. Who has the report of the sailing knows what was left there. A sailing is not cut before all have it.
            .Concat(heard.Where(x => x.Kind == EventKind.CargoArrived && state.Events.Find(x.Cause!.Value) is not null && !Know(state, readers, x.Cause.Value)).Select(x => (Id: x.Cause!.Value, Move: cargo.Given(state.Stores, x))))
            .Concat(Overdue(state, readers, only).Select(x => (x.Id, Move: new StockMove(x.Time.Minutes, true, new(x.Facts.Station!), x.Facts.Goods!, false))))
            .Where(x => x.Move is { } move && (only is null || move.Station == only) && (move.IsArrival ? move.Minute > since : move.Minute >= since)).OrderBy(x => x.Id).Select(x => x.Move);
    }

    /// <summary>Cargo that has landed unheard, and of which these know that it sailed.</summary>
    private IEnumerable<EventRecord> Overdue(CampaignState state, IReadOnlyCollection<string> readers, StationId? to = null) => state.Knowledge.OnTheWay.Keys.Select(x => state.Events[x])
        .Where(x => x.Kind == EventKind.CargoArrived && (to is null || x.Facts.Station == to.Value.Value) && Know(state, readers, x.Cause!.Value) && !Know(state, readers, x.Id));

    /// <summary>Cargo at sea of which these know that it sailed.</summary>
    private IEnumerable<Cargo> AtSea(CampaignState state, IReadOnlyCollection<string> readers, StationId? to = null) =>
        state.Stores.Cargo.Values.Where(x => (to is null || x.To == to) && Know(state, readers, x.Voyage!.Event));

    /// <summary>On a short way the word of a landing can be there before that of the sailing, and it tells of both. Of today's sailings.</summary>
    private static bool HasLanded(CampaignState state, IEnumerable<string> readers, long sailing) => readers
        .SelectMany(reader => RecentlyTold(state.Knowledge.Of(reader), state.Stores.Day * SimTime.MinutesPerDay)).Select(x => state.Events[x.Event]).Any(x => x.Kind == EventKind.CargoArrived && x.Cause == sailing);

    private bool Know(CampaignState state, IEnumerable<string> readers, long item) => readers.Any(reader => news.Knows(state, reader, item))
        || state.Events[item] is { Kind: EventKind.CargoSailed } sailing && sailing.Time.Minutes >= state.Stores.Day * SimTime.MinutesPerDay && readers.Any(x => Sees(state, x, new(sailing.Facts.From!)));

    /// <summary>What these were told of since a minute, and what they can see: whoever is in a port learns there which cargo has left it today.</summary>
    private IEnumerable<EventRecord> Heard(CampaignState state, IReadOnlyCollection<string> readers, long since) => readers.SelectMany(reader => RecentlyTold(state.Knowledge.Of(reader), since)).Select(x => x.Event)
        .Concat(state.Stores.Sent.Where(x => x.Value.Event != CargoRules.Expected && readers.Any(reader => Sees(state, reader, x.Key.From))).Select(x => x.Value.Event)).Distinct().Select(x => state.Events[x]);

    /// <summary>Whether this person, or whoever holds this office, is in that port.</summary>
    private bool Sees(CampaignState state, string reader, StationId station) =>
        (offices.Find(reader) is { Kind: OfficeKind.Person } ? reader : people.HolderOf(state, reader)) is { } person && news.StationOf(state, person) == station.Value;

    /// <summary>By index, because a copy of a long list takes longer than the search.</summary>
    private static IEnumerable<Known> RecentlyTold(ImmutableList<Known> known, long since)
    {
        for (var index = known.Count - 1; index >= 0 && known[index].Told.Minutes >= since; index--) yield return known[index];
    }

    // Loading

    /// <summary>Whether a loaded state is one that the days could have left.</summary>
    public bool Fits(CampaignState state, SimTime now)
    {
        var (today, daybook, rules) = (History.DayOf(now), state.Daybook, state.Stores.Rules);
        var due = state.Schedule.Pending.Where(x => x.Value is DayDue).Select(x => x.Key.Time.Minutes).ToList();
        var shortages = state.Events.All.Where(x => x.Kind is EventKind.ShortageBegan or EventKind.ShortageEnded).ToList();
        var changes = daybook.ReserveChanges;
        if (!(news.Delay == 0 ? changes.IsEmpty : changes.All(x => x is { Before: >= 0, Time: >= 0, By: not null } && x.Time <= now.Minutes && rules.Stations.ContainsKey(new(x.Station)) && (x.By == offices.PostOf(x.Station) || x.By == Offices.LeaderOf(offices.GovernmentOf(new StationId(x.Station)))) && rules.Goods.Contains(x.Good))
            && changes.Zip(changes.Skip(1)).All(pair => pair.First.Time <= pair.Second.Time))) return false;
        var shipments = daybook.ShipmentChanges;
        if (!(news.Delay == 0 ? shipments.IsEmpty : shipments.All(x => x is { Set: { From: not null, To: not null, Amount: >= 0 } set, Time: >= 0, Before: { } before, By: not null } && x.Time <= now.Minutes
                && cargo.AreShipments(state.Stores, new(set.From), before) && (set.Amount == 0 ? rules.Goods.Contains(set.Good) : cargo.AreShipments(state.Stores, new(set.From), [set]))
                && (x.By == offices.PostOf(set.From) || x.By == Offices.LeaderOf(offices.GovernmentOf(new StationId(set.From)))))
            && shipments.Zip(shipments.Skip(1)).All(pair => pair.First.Time <= pair.Second.Time)
            // Each change leads to the next one, and the last to what stands now.
            && shipments.GroupBy(x => x.Set.From).All(changed => changed.Skip(1).Select(x => x.Before).Append([.. state.Stores.ShipmentsFrom(new(changed.Key))])
                .Zip(changed).All(pair => pair.First.SequenceEqual(Stores.With([.. pair.Second.Before], pair.Second.Set)))))) return false;
        var unsent = daybook.Unsent;
        if (!cargo.AreUnsent(state, unsent) || !unsent.All(x => x.Day >= 1 && (x.Day == today || news.Delay > 0 && x.Day == today - 1))
            || unsent.DistinctBy(x => (x.Day, x.From, x.To, x.Good)).Count() != unsent.Count
            || !unsent.Zip(unsent.Skip(1)).All(x => (x.First.Day, new StationId(x.First.From)).CompareTo((x.Second.Day, new StationId(x.Second.From))) <= 0)) return false;
        // What a sailing left is what everyone who hears of it counts from.
        if (state.Events.All.Any(x => x.Kind == EventKind.Departed && x.Facts.FuelLeft is not (>= 0 and <= Stores.MostOfOneGood))) return false;
        // A yard knows what it builds and for whom, and so does each closing that is still remembered.
        if (!state.Stores.Projects.All(x => offices.Find(Offices.LeaderOf(x.Key)) is not null && offices.GovernmentOf(x.Value.Receiver) == x.Key)
            || !AreJobs(JobsOf(state.Stores), state.Stores.Day, now.Minutes) || !daybook.Closings.All(x => AreJobs(x.Jobs, x.Day, x.Day * SimTime.MinutesPerDay - 1))
            // Since the last close a yard can only have begun.
            || daybook.Closings.LastOrDefault() is { } last && !JobsOf(state.Stores).Where(x => x.Value.Order!.Since < last.Day * SimTime.MinutesPerDay).SequenceEqual(last.Jobs)) return false;
        if (!AreShips(state, rules)) return false;
        if (!closesDays) return state.Stores.Day == 0 && due.Count == 0 && daybook is { Troubles.IsEmpty: true, Closings.IsEmpty: true } && shortages.Count == 0;
        return state.Stores.Day == today && due.SequenceEqual([(today + 1) * SimTime.MinutesPerDay])
            && AreTroubles(daybook.Troubles, today, JobsOf(state.Stores)) && daybook.IsInOrder
            && daybook.Closings.Select(x => x.Day).SequenceEqual(news.Delay == 0 ? [] : today == 0 ? [0L] : [today - 1, today])
            && daybook.Closings.All(x => x.Stock.Keys.SequenceEqual(rules.Stations.Keys) && x.Stock.Values.All(stock => stock.Keys.SequenceEqual(rules.Goods) && stock.Values.All(amount => amount >= 0))
                && rules.Goods.All(good => Stores.IsWithinLimit(x.Stock.Values.Select(stock => stock[good]))) && AreTroubles(x.Troubles, x.Day, x.Jobs))
            && (daybook.Closings.IsEmpty || daybook.Closings[^1].Troubles.SequenceEqual(daybook.Troubles))
            && shortages.All(x => x.Facts is { Station: { } station, Good: { } good } && rules.Stations.ContainsKey(new(station)) && rules.Goods.Contains(good) && x.Time.Minutes % SimTime.MinutesPerDay == 0)
            // As far as the record is kept, what began and has not ended is what is open. The end of a shortage says when it began.
            && InOrder(shortages.Where(x => x.Kind == EventKind.ShortageBegan).Select(x => (x.Facts.Station!, x.Facts.Good!, History.DayOf(x.Time))))
                .SequenceEqual(InOrder(shortages.Where(x => x.Kind == EventKind.ShortageEnded).Select(x => (x.Facts.Station!, x.Facts.Good!, History.DayOf(x.Time) - (x.Facts.Days ?? 0)))
                    .Concat(daybook.Troubles.Select(x => (x.Station, x.Good, x.Since)))));

        // Every finished hull of the record is a ship if her class sails, and a yard needs its days for each.
        bool AreShips(CampaignState state, EconomyRules rules) => state.Fleet.Built is var built
            && built.Values.All(x => rules.Stations.TryGetValue(new(x.Station), out var yard) && yard.HasYard
                && offices.GovernmentOf(new FleetId(x.Fleet)) == offices.GovernmentOf(new StationId(x.Station)))
            && built.Values.GroupBy(x => x.Station, StringComparer.Ordinal).All(yard => yard.OrderBy(x => x.Day).Aggregate((Day: 0L, IsRight: true), (last, x) => (x.Day, last.IsRight && x.Day - last.Day >= FewestDays(x.Hull)))
                is var last && last.IsRight && !(state.Stores.Stations[new(yard.Key)].Job?.Order?.Since < last.Day * SimTime.MinutesPerDay))
            && state.Events.All.Where(x => x.Kind == EventKind.HullFinished).ToList() is var finished
            && finished.All(x => x.Facts is { Station: { } station, Subject: { } hull, Fleet: { } fleet } && x.Time.Minutes % SimTime.MinutesPerDay == 0 && rules.Hulls.TryGetValue(hull, out var kind)
                && (kind.SpeedKnots is null ? x.Facts.Ship is null : BuiltShip.NameOf(station, History.DayOf(x.Time)) is var ship && x.Facts.Ship == ship.Value
                    && built.GetValueOrDefault(ship) == new BuiltShip(station, History.DayOf(x.Time), hull, fleet)))
            && finished.Select(x => x.Facts.Ship).OfType<string>().ToHashSet() is var told && built.All(x => x.Value.Day < state.Events.Since || told.Contains(x.Key.Value));

        long FewestDays(string hull) => Math.Min(rules.Hulls[hull].Terms.Days, rules.Hulls[hull].AfterProject.Days);

        IEnumerable<(string, string, long)> InOrder(IEnumerable<(string Station, string Good, long Since)> began) => began.Where(x => x.Since >= state.Events.Since)
            .OrderBy(x => x.Station, StringComparer.Ordinal).ThenBy(x => x.Good, StringComparer.Ordinal).ThenBy(x => x.Since);

        bool AreJobs(ImmutableSortedDictionary<StationId, YardJob> jobs, long day, long until) => jobs.All(x => x.Value is { Order: { } order } job
            && rules.Stations.TryGetValue(x.Key, out var station) && station.HasYard && rules.Hulls.TryGetValue(job.Hull, out var hull)
            && (new BuildTerms(job.Days, job.PerDay) is var terms && (terms == hull.Terms || terms == hull.AfterProject))
            // Every day since then was one of work at most.
            && order.Since >= 1 && order.Since <= until && job.DaysDone >= 0 && job.DaysDone < job.Days && job.DaysDone <= day - History.DayOf(new(order.Since))
            && order.Fleet is not null && state.Fleet.HasFleet(new(order.Fleet)) && offices.GovernmentOf(new FleetId(order.Fleet)) == offices.GovernmentOf(x.Key));

        bool AreTroubles(ImmutableList<Trouble> troubles, long day, ImmutableSortedDictionary<StationId, YardJob> jobs) => troubles.All(x => Daybook.IsTrouble(x.Code) && x.Since >= 1 && x.Since <= day
            && rules.Stations.TryGetValue(new(x.Station), out var station) && (x.Code switch
            {
                EconomyCodes.Short => station.Uses.ContainsKey(x.Good),
                EconomyCodes.WorksWaiting => station.WorksPerDay > 0 && x.Good == rules.Works!.Input,
                _ => jobs.GetValueOrDefault(new(x.Station)) is { } job && rules.Hulls[job.Hull].Material == x.Good
            }));
    }
}

/// <summary>One change of a stock during a day, as whoever counts a stock from the news has to take it.</summary>
/// <param name="IsArrival">In the minute in which a day closes, cargo lands before the close. Everything else leaves after it.</param>
/// <param name="IsTotal">The goods are what the station then held of each. Otherwise they are added to it, or taken from it if they are below 0.</param>
internal sealed record StockMove(long Minute, bool IsArrival, StationId Station, GoodAmounts Goods, bool IsTotal)
{
    /// <summary>What the record of an event tells of a stock, or null.</summary>
    public static StockMove? Of(EventRecord item, string shipGood) => item.Kind switch
    {
        EventKind.Departed => new(item.Time.Minutes, false, new(item.Facts.From!), new([KeyValuePair.Create(shipGood, item.Facts.FuelLeft!.Value)]), true),
        EventKind.CargoSailed => new(item.Time.Minutes, false, new(item.Facts.From!), item.Facts.Left!, true),
        EventKind.CargoArrived => new(item.Time.Minutes, true, new(item.Facts.Station!), item.Facts.Left!, true),
        _ => null
    };

    /// <summary>The last closed day that such a stock contains. Someone who saw a landing in the minute of a close and left has not heard of that close.</summary>
    public long Day => History.DayOf(new(IsArrival ? Minute - 1 : Minute));

    /// <summary>Carry out what happened before the close that comes in this minute.</summary>
    public static Stores Until(Stores stores, Queue<StockMove> moves, long close)
    {
        while (moves.TryPeek(out var next) && (next.Minute < close || next.Minute == close && next.IsArrival))
        {
            var stock = stores.Stations[moves.Dequeue().Station].Stock;
            stores = stores.WithStock(next.Station, stock.SetItems(next.Goods.Amounts.Select(x => KeyValuePair.Create(x.Key, next.IsTotal ? x.Value : Math.Max(0, stock[x.Key] + x.Value)))));
        }
        return stores;
    }
}
