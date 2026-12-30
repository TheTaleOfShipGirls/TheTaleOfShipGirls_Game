using System.Collections.Immutable;

namespace Maritime.Simulation.Economy;

/// <summary>What a station holds and keeps back, with an entry for every good of the plan.</summary>
public sealed record StationStores(ImmutableSortedDictionary<string, long> Stock, ImmutableSortedDictionary<string, long> Reserve, YardJob? Job)
{
    /// <summary>What may leave. The reserve can exceed the stock, and then nothing may.</summary>
    public long Free(string good) => Math.Max(0, Stock[good] - Reserve[good]);

    internal StationStores Add(string good, long amount) => this with { Stock = Stock.SetItem(good, checked(Stock[good] + amount)) };
}

/// <summary>A hull being built, on the terms of the day she was laid down.</summary>
/// <param name="Order">What the campaign wants to know of it. The module only carries it.</param>
public sealed record YardJob(string Hull, int DaysDone, int Days, long PerDay, YardOrder? Order = null);

/// <param name="Fleet">The one that the hull will join.</param>
/// <param name="Since">The minute in which she was laid down.</param>
public sealed record YardOrder(string Fleet, long Since);

/// <summary>What each cargo ship of a convoy still has aboard. A ship can be empty if there was too little to go round.</summary>
/// <param name="Voyage">Of merchant ships that sail by themselves. They count as one ship. Null for a convoy.</param>
public sealed record Cargo(StationId To, ImmutableSortedDictionary<string, ImmutableSortedDictionary<string, long>> Ships, CargoVoyage? Voyage = null)
{
    public GoodAmounts Goods => new(Ships.Values.SelectMany(x => x).GroupBy(x => x.Key).Select(x => KeyValuePair.Create(x.Key, x.Sum(share => share.Value))));

    public long Total(string good) => Ships.Values.Sum(share => share.GetValueOrDefault(good));
}

/// <summary>What the campaign wants to know of a sailing. The module only carries it.</summary>
/// <param name="Event">The number of its record.</param>
public sealed record CargoVoyage(StationId From, SimTime Departed, SimTime Arrives, long Event);

/// <summary>What left one station for another on the day that is open.</summary>
/// <param name="Amount">Of all goods together.</param>
public sealed record CargoSent(long Amount, long Event);

/// <summary>A project that has ended stays here with all its days done.</summary>
public sealed record Project(StationId Receiver, int DaysDone);

/// <summary>
/// Sole owner of stocks, reserves, cargo aboard, hulls being built and projects. It does not know who holds a station or when a
/// convoy arrives: the caller says so. Every order has a refusal, a code or null, and changes nothing when it is refused.
/// </summary>
public sealed record Stores
{
    private Stores(EconomyRules rules) => Rules = rules;

    internal const long MostOfOneGood = 1_000_000_000_000_000_000;

    internal EconomyRules Rules { get; private init; }

    /// <summary>The last day that was closed.</summary>
    public long Day { get; private init; }
    public ImmutableSortedDictionary<StationId, StationStores> Stations { get; private init; } = ImmutableSortedDictionary<StationId, StationStores>.Empty;
    public ImmutableSortedDictionary<ConvoyId, Cargo> Cargo { get; private init; } = ImmutableSortedDictionary<ConvoyId, Cargo>.Empty;

    /// <summary>Of the day that is open. The next one begins empty.</summary>
    public ImmutableSortedDictionary<(StationId From, StationId To), CargoSent> Sent { get; private init; } = ImmutableSortedDictionary<(StationId, StationId), CargoSent>.Empty;

    /// <summary>What a station sends every day, in the order of their turns. A station that sends nothing so is left out.</summary>
    public ImmutableSortedDictionary<StationId, ImmutableList<Shipment>> Shipments { get; private init; } = ImmutableSortedDictionary<StationId, ImmutableList<Shipment>>.Empty;

    /// <summary>One for each government that ever began one.</summary>
    public ImmutableSortedDictionary<string, Project> Projects { get; private init; } = ImmutableSortedDictionary.Create<string, Project>(StringComparer.Ordinal);

    /// <summary>Those of a scenario at its start. Empty for a v1 world.</summary>
    /// <exception cref="InvalidDataException">The economy does not fit together.</exception>
    public static Stores From(Scenario scenario) => Open(RulesOf(scenario)) with { Shipments = Sorted(scenario.Details?.Economy?.Shipments ?? []) };

    private static EconomyRules RulesOf(Scenario scenario) => scenario.Details is { Economy: { } economy } ? EconomyRules.From(economy.Plan, economy.Stations)
        : EconomyRules.FuelOnly(scenario.Details?.Stations ?? []);

    /// <exception cref="InvalidDataException">The plan or the stations do not fit together.</exception>
    public static Stores Open(EconomyPlan plan, IEnumerable<EconomyStation> stations)
    {
        return Open(EconomyRules.From(plan, stations));
    }

    private static Stores Open(EconomyRules rules)
    {
        return new(rules) { Stations = rules.Stations.ToImmutableSortedDictionary(pair => pair.Key, pair => new StationStores(pair.Value.Opening, pair.Value.Reserve, null)) };
    }

    /// <exception cref="InvalidDataException">The plan does not fit together, or the saved parts contradict it or each other.</exception>
    public static Stores Restore(EconomyPlan plan, IEnumerable<EconomyStation> stations, long day, IEnumerable<KeyValuePair<StationId, StationStores>> stores,
        IEnumerable<KeyValuePair<ConvoyId, Cargo>> cargo, IEnumerable<KeyValuePair<string, Project>> projects) =>
        Restore(EconomyRules.From(plan, stations), day, stores, cargo, projects);

    /// <exception cref="InvalidDataException">The saved stocks do not fit the scenario.</exception>
    public static Stores Restore(Scenario scenario, long day, IEnumerable<KeyValuePair<StationId, StationStores>> stores, IEnumerable<KeyValuePair<string, Project>> projects,
        IEnumerable<Cargo> cargo, IEnumerable<KeyValuePair<(StationId, StationId), CargoSent>> sent, IEnumerable<Shipment> shipments)
    {
        var restored = Restore(RulesOf(scenario), day, stores, cargo.Select(x => KeyValuePair.Create(NameOf(x.Voyage!.From, x.To, x.Voyage.Departed), x)), projects) with { Sent = sent.ToImmutableSortedDictionary(), Shipments = Sorted(shipments) };
        // Nothing refills a station without an economy.
        return restored.Rules.ClosesDays || restored.Stations.All(x => x.Value.Stock.All(stock => stock.Value <= restored.Rules.Stations[x.Key].Opening[stock.Key]))
            ? restored : throw new InvalidDataException(SaveCodes.Invalid);
    }

    private static Stores Restore(EconomyRules rules, long day, IEnumerable<KeyValuePair<StationId, StationStores>> stores,
        IEnumerable<KeyValuePair<ConvoyId, Cargo>> cargo, IEnumerable<KeyValuePair<string, Project>> projects)
    {
        (stores, cargo, projects) = ([.. stores], [.. cargo], [.. projects]);
        if (stores.Any(x => x.Value is not { Stock: not null, Reserve: not null }) || cargo.Any(x => x.Value is not { Ships: not null } || x.Value.Ships.Values.Any(share => share is null)) || projects.Any(x => x.Value is null))
            throw new InvalidDataException(SaveCodes.Invalid);
        try
        {
            var restored = new Stores(rules)
            {
                Day = day,
                Stations = stores.ToImmutableSortedDictionary(pair => pair.Key, pair => pair.Value with { Stock = Sorted(pair.Value.Stock), Reserve = Sorted(pair.Value.Reserve) }),
                Cargo = cargo.ToImmutableSortedDictionary(pair => pair.Key, pair => pair.Value with { Ships = pair.Value.Ships.ToImmutableSortedDictionary(ship => ship.Key, ship => Sorted(ship.Value), StringComparer.Ordinal) }),
                Projects = projects.ToImmutableSortedDictionary(StringComparer.Ordinal)
            };
            if (restored.IsConsistent()) return restored;
        }
        // One key with two values.
        catch (ArgumentException) { }
        throw new InvalidDataException(SaveCodes.Invalid);
    }

    private static ImmutableSortedDictionary<StationId, ImmutableList<Shipment>> Sorted(IEnumerable<Shipment> shipments) =>
        shipments.GroupBy(x => x?.From ?? throw new InvalidDataException(SaveCodes.Invalid)).ToImmutableSortedDictionary(x => new StationId(x.Key), x => x.ToImmutableList());
    private static ImmutableSortedDictionary<string, long> Sorted(IEnumerable<KeyValuePair<string, long>> goods) => goods.ToImmutableSortedDictionary(StringComparer.Ordinal);

    private bool IsConsistent()
    {
        return Day >= 0 && Day <= SimTime.Limit.Minutes / SimTime.MinutesPerDay && Stations.Keys.SequenceEqual(Rules.Stations.Keys) && Stations.All(pair => Holds(pair.Value) && Builds(pair.Key, pair.Value.Job))
            && !Cargo.Keys.Any(convoy => IsBlank(convoy.Value)) && !Projects.Keys.Any(IsBlank)
            && Cargo.Values.SelectMany(cargo => cargo.Ships.Keys).CountBy(ship => ship, StringComparer.Ordinal).All(ship => ship.Value == 1)
            && Cargo.Values.All(cargo => Rules.Stations.ContainsKey(cargo.To) && AreShips(cargo.Ships.Keys) && Rules.Goods.All(good => IsEven(cargo, good))
                && cargo.Ships.Values.All(share => share.All(x => Rules.Goods.Contains(x.Key) && x.Value > 0)))
            && Projects.Values.All(project => Rules.Project is { } terms && Rules.Stations.ContainsKey(project.Receiver) && project.DaysDone >= 0
                && project.DaysDone <= Math.Min(Day, terms.Days))
            && Rules.Goods.All(IsWithinLimit);

        bool Holds(StationStores station) => new[] { station.Stock, station.Reserve }.All(x => x.Keys.SequenceEqual(Rules.Goods) && x.Values.All(amount => amount >= 0));

        bool Builds(StationId id, YardJob? job) => job is null || (Rules.Stations[id].HasYard && Rules.Hulls.TryGetValue(job.Hull, out var hull)
            && job.DaysDone >= 0 && job.DaysDone < job.Days && job.DaysDone <= Day
            && (new BuildTerms(job.Days, job.PerDay) is var terms && (terms == hull.Terms || (terms == hull.AfterProject && Projects.Values.Any(IsEnded) && job.DaysDone <= Day - Rules.Project!.Days))));
    }

    private static bool IsBlank(string? name) => string.IsNullOrWhiteSpace(name);

    private static bool AreShips(IEnumerable<string> ships) => ships.Any() && !ships.Any(IsBlank) && ships.Distinct(StringComparer.Ordinal).Count() == ships.Count();

    /// <summary>Shares differ by one unit at most, and the first ships have it. That stays so when ships are lost.</summary>
    private static bool IsEven(Cargo cargo, string good)
    {
        long[] shares = [.. cargo.Ships.Values.Select(share => share.GetValueOrDefault(good))];
        return shares[0] - shares[^1] <= 1 && shares.Zip(shares.Skip(1)).All(pair => pair.First >= pair.Second);
    }

    /// <summary>All of one good, on land and at sea. The rest of the longest campaign then cannot overflow a stock. A reserve may be anything.</summary>
    private bool IsWithinLimit(string good) =>
        IsWithinLimit(Stations.Values.Select(x => x.Stock[good]).Concat(Cargo.Values.SelectMany(x => x.Ships.Values).Select(x => x.GetValueOrDefault(good))));

    internal static bool IsWithinLimit(IEnumerable<long> amounts)
    {
        var room = MostOfOneGood;
        foreach (var amount in amounts)
        {
            if (amount > room) return false;
            room -= amount;
        }
        return true;
    }

    private bool IsEnded(Project project) => project.DaysDone == Rules.Project!.Days;

    // Orders, which act during a day.

    public string? LoadRefusal(ConvoyId convoy, StationId from, StationId to, IReadOnlyDictionary<string, long> cargo,
        IReadOnlyCollection<string> cargoShips, long escortFuel)
    {
        if (!Stations.TryGetValue(from, out var station) || !Stations.ContainsKey(to)) return OrderCodes.UnknownStation;
        if (from == to) return OrderCodes.AlreadyThere;
        if (IsBlank(convoy.Value)) return OrderCodes.UnknownConvoy;
        if (Cargo.ContainsKey(convoy)) return EconomyCodes.CargoAboard;
        if (!AreShips(cargoShips)) return EconomyCodes.CargoShips;
        if (Cargo.Values.Any(other => cargoShips.Any(other.Ships.ContainsKey))) return OrderCodes.Committed;
        if (cargo.Keys.Any(good => !Rules.Goods.Contains(good))) return EconomyCodes.UnknownGood;
        if (cargo.Count == 0 || escortFuel < 0 || cargo.Values.Any(amount => amount <= 0)) return OrderCodes.Amount;
        if (escortFuel > station.Free(Rules.ShipGood)) return OrderCodes.FuelReserve;
        return cargo.Any(x => x.Value > station.Free(x.Key) - (x.Key == Rules.ShipGood ? escortFuel : 0)) ? EconomyCodes.CargoReserve : null;
    }

    /// <summary>
    /// Take the cargo and the escorts' fuel from the station. The fuel is burnt. Each good is split evenly over the cargo ships in
    /// whole units, and what is left over goes one unit each to the first ships by identifier.
    /// </summary>
    public Stores Load(ConvoyId convoy, StationId from, StationId to, IReadOnlyDictionary<string, long> cargo,
        IReadOnlyCollection<string> cargoShips, long escortFuel)
    {
        Allow(LoadRefusal(convoy, from, to, cargo, cargoShips, escortFuel));
        var station = Stations[from].Add(Rules.ShipGood, -escortFuel);
        foreach (var (good, amount) in cargo) station = station.Add(good, -amount);
        var shares = cargoShips.Order(StringComparer.Ordinal).Select((ship, place) => KeyValuePair.Create(ship,
            Sorted(cargo.Select(x => KeyValuePair.Create(x.Key, x.Value / cargoShips.Count + (place < x.Value % cargoShips.Count ? 1 : 0))).Where(x => x.Value > 0))));
        return this with { Stations = Stations.SetItem(from, station), Cargo = Cargo.Add(convoy, new(to, shares.ToImmutableSortedDictionary(StringComparer.Ordinal))) };
    }

    /// <summary>The convoy has arrived. What is still aboard is credited whole, even above the full mark.</summary>
    /// <param name="day">The day that is open, which is the next to close. The same holds for a loss.</param>
    public (Stores Next, ImmutableArray<EconomyEntry> Entries) Unload(ConvoyId convoy, long day)
    {
        var (next, cargo) = Take(convoy, day);
        var station = Stations[cargo.To];
        var entries = Entries(EconomyCodes.CargoReceived, convoy, cargo, day);
        foreach (var entry in entries) station = station.Add(entry.Good!, entry.Amount);
        return (next with { Stations = Stations.SetItem(cargo.To, station) }, entries);
    }

    /// <summary>The convoy and all its cargo are lost.</summary>
    public (Stores Next, ImmutableArray<EconomyEntry> Entries) Lose(ConvoyId convoy, long day)
    {
        var (next, cargo) = Take(convoy, day);
        return (next, Entries(EconomyCodes.CargoLost, convoy, cargo, day));
    }

    /// <summary>One cargo ship sinks with her share. The others sail on, and after the last of them nothing arrives.</summary>
    public (Stores Next, ImmutableArray<EconomyEntry> Entries) LoseShip(ConvoyId convoy, string ship, long day)
    {
        var (next, cargo) = Take(convoy, day);
        if (ship is null || !cargo.Ships.TryGetValue(ship, out var share)) throw new InvalidOperationException(EconomyCodes.CargoShips);
        var left = cargo.Ships.Remove(ship);
        return (left.IsEmpty ? next : this with { Cargo = Cargo.SetItem(convoy, cargo with { Ships = left }) },
            [.. share.Select(x => new EconomyEntry(day, EconomyCodes.CargoLost, convoy.Value, x.Key, x.Value, Ship: ship))]);
    }

    /// <summary>A colon never appears in an identifier. To each station there is one sailing a day, so this names it and tells of no other.</summary>
    internal static ConvoyId NameOf(StationId from, StationId to, SimTime departed) => new($"cargo:{from}:{to}:{departed.Minutes / SimTime.MinutesPerDay + 1}");

    /// <summary>Both stations exist, and there is a way between them.</summary>
    /// <param name="fuel">What the sailing burns.</param>
    /// <param name="loading">What may leave in a day.</param>
    internal string? SendRefusal(StationId from, StationId to, IReadOnlyDictionary<string, long> goods, long fuel, long loading)
    {
        if (goods.Keys.Any(good => !Rules.Goods.Contains(good))) return EconomyCodes.UnknownGood;
        if (goods.Count == 0 || goods.Values.Any(amount => amount <= 0)) return OrderCodes.Amount;
        var room = loading - Sent.Where(x => x.Key.From == from).Sum(x => x.Value.Amount);
        foreach (var amount in goods.Values)
        {
            if (amount > room) return EconomyCodes.ShippingCapacity;
            room -= amount;
        }
        if (Sent.ContainsKey((from, to))) return EconomyCodes.ShippingBusy;
        return fuel > Stations[from].Free(ShipGood) ? OrderCodes.FuelReserve
            : goods.Any(x => x.Value > Stations[from].Free(x.Key) - (x.Key == ShipGood ? fuel : 0)) ? EconomyCodes.CargoReserve : null;
    }

    /// <summary>Merchant ships leave with these goods. The fuel for the whole way is burnt.</summary>
    internal (Stores Next, ConvoyId Name) Send(StationId to, IReadOnlyDictionary<string, long> goods, long fuel, long loading, CargoVoyage voyage)
    {
        Allow(SendRefusal(voyage.From, to, goods, fuel, loading));
        var name = NameOf(voyage.From, to, voyage.Departed);
        var next = Load(name, voyage.From, to, goods, [name.Value], fuel);
        return (next with { Cargo = next.Cargo.SetItem(name, next.Cargo[name] with { Voyage = voyage }), Sent = Sent.Add((voyage.From, to), new(goods.Values.Sum(), voyage.Event)) }, name);
    }

    // Standing shipments

    public ImmutableList<Shipment> ShipmentsFrom(StationId station) => Shipments.GetValueOrDefault(station, []);

    public string? ShipmentRefusal(string good, long amount) => good is null || !Rules.Goods.Contains(good) ? EconomyCodes.UnknownGood : amount < 0 ? OrderCodes.Amount : null;

    /// <summary>A new amount keeps the turn, 0 ends the shipment, and a new one comes last.</summary>
    internal static ImmutableList<Shipment> With(ImmutableList<Shipment> shipments, Shipment set)
    {
        var place = shipments.FindIndex(x => (x.To, x.Good) == (set.To, set.Good));
        return set.Amount == 0 ? place < 0 ? shipments : shipments.RemoveAt(place) : place < 0 ? shipments.Add(set) : shipments.SetItem(place, set);
    }

    /// <summary>For a look-ahead of whoever does not know how much this station can load in a day.</summary>
    internal Stores WithUnbounded(StationId station) => this with { Rules = Rules.WithUnbounded(station) };

    internal Stores WithShipments(StationId station, ImmutableList<Shipment> shipments) =>
        this with { Shipments = shipments.IsEmpty ? Shipments.Remove(station) : Shipments.SetItem(station, shipments) };

    /// <summary>What the shipments to one station can take now, after those that had their turn before. Goods are null if nothing sails.</summary>
    /// <param name="fuel">What the sailing burns. It is taken before any goods.</param>
    /// <param name="loading">What may leave in a day.</param>
    /// <returns>With the shipments of which less sails than was set, each with the code that would refuse an order for one unit more.</returns>
    internal (GoodAmounts? Goods, ImmutableArray<(Shipment Set, long? Sent, string Code)> Left) Due(StationId from, StationId to, long fuel, long loading)
    {
        var room = loading - Sent.Where(x => x.Key.From == from).Sum(x => x.Value.Amount);
        var stop = Sent.ContainsKey((from, to)) ? EconomyCodes.ShippingBusy : Stations[from].Free(ShipGood) < fuel ? OrderCodes.FuelReserve : null;
        var goods = new Dictionary<string, long>();
        var left = ImmutableArray.CreateBuilder<(Shipment, long?, string)>();
        foreach (var shipment in ShipmentsFrom(from).Where(x => x.To == to.Value))
        {
            var free = Stations[from].Free(shipment.Good) - (shipment.Good == ShipGood ? fuel : 0);
            var amount = Math.Min(Math.Min(shipment.Amount, room), free);
            if (room <= 0 || stop is not null || amount <= 0)
            {
                left.Add((shipment, null, room <= 0 ? EconomyCodes.ShippingCapacity : stop ?? EconomyCodes.CargoReserve));
                continue;
            }
            goods.Add(shipment.Good, amount);
            if (amount < shipment.Amount) left.Add((shipment, amount, room <= free ? EconomyCodes.ShippingCapacity : EconomyCodes.CargoReserve));
            room -= amount;
        }
        return (goods.Count == 0 ? null : new(goods), left.ToImmutable());
    }

    private (Stores Next, Cargo Cargo) Take(ConvoyId convoy, long day)
    {
        Expect(day);
        if (!Cargo.TryGetValue(convoy, out var cargo)) throw new InvalidOperationException(OrderCodes.UnknownConvoy);
        return (this with { Cargo = Cargo.Remove(convoy) }, cargo);
    }

    private ImmutableArray<EconomyEntry> Entries(string code, ConvoyId convoy, Cargo cargo, long day) =>
        [.. Rules.Goods.Select(good => new EconomyEntry(day, code, convoy.Value, good, cargo.Total(good))).Where(entry => entry.Amount > 0)];

    public string? ReleaseRefusal(StationId station, long amount) => !Stations.TryGetValue(station, out var stores) ? OrderCodes.UnknownStation
        : amount < 0 ? OrderCodes.Amount
        : amount > stores.Free(Rules.ShipGood) ? OrderCodes.FuelReserve : null;

    public bool CanRelease(StationId station, long amount) => ReleaseRefusal(station, amount) is null;

    /// <summary>Whether a warship of another government may take this much. She leaves the higher of the reserve and what the port keeps for its own fleets.</summary>
    public bool CanReleaseToGuest(StationId station, long amount) =>
        CanRelease(station, amount) && Stations[station].Stock[ShipGood] - amount >= Rules.Stations[station].FuelForOwnFleets;

    /// <summary>What ships burn.</summary>
    public string ShipGood => Rules.ShipGood;

    /// <summary>With the stocks and the yards of an earlier day, or those of the start. Projects do not count.</summary>
    internal Stores AsAt(long day, ImmutableSortedDictionary<StationId, ImmutableSortedDictionary<string, long>>? stock, ImmutableSortedDictionary<StationId, YardJob>? jobs) => this with
    {
        Day = day,
        Projects = Projects.Clear(),
        Stations = Stations.ToImmutableSortedDictionary(x => x.Key, x => x.Value with { Stock = stock is null ? Rules.Stations[x.Key].Opening : stock[x.Key], Job = jobs?.GetValueOrDefault(x.Key) })
    };

    /// <summary>For a look-ahead of someone who has not heard of everything.</summary>
    internal Stores WithStock(StationId station, ImmutableSortedDictionary<string, long> stock) =>
        this with { Stations = Stations.SetItem(station, Stations[station] with { Stock = stock }) };

    internal Stores WithStation(StationId station, StationStores stores) => this with { Stations = Stations.SetItem(station, stores) };

    /// <summary>For a look-ahead of someone who has not heard what the station keeps back now.</summary>
    internal Stores WithReserves(StationId station, ImmutableSortedDictionary<string, long> reserve) =>
        this with { Stations = Stations.SetItem(station, Stations[station] with { Reserve = reserve }) };

    /// <summary>For a look-ahead of someone who has not heard what the yard builds now.</summary>
    internal Stores WithJob(StationId station, YardJob? job) =>
        this with { Stations = Stations.SetItem(station, Stations[station] with { Job = job }) };

    /// <summary>For a look-ahead of someone who has not heard of every sailing.</summary>
    internal Stores WithCargo(IEnumerable<ConvoyId> hidden, Func<StationId, CargoSent, bool> isSent) => this with
    {
        Cargo = Cargo.RemoveRange(hidden),
        Sent = Sent.RemoveRange(Sent.Where(x => !isSent(x.Key.From, x.Value)).Select(x => x.Key))
    };

    /// <summary>For a count of days. Which cargo is at sea, the caller says.</summary>
    internal Stores WithoutCargo() => this with { Cargo = Cargo.Clear(), Sent = Sent.Clear(), Projects = Projects.Clear() };

    /// <summary>For a look at stations that depend on no other.</summary>
    internal Stores Only(IReadOnlySet<StationId> stations) => this with { Stations = Stations.Where(x => stations.Contains(x.Key)).ToImmutableSortedDictionary() };

    /// <summary>For a count of days that knows of these sailings of the day that is open.</summary>
    internal Stores WithSent(IEnumerable<KeyValuePair<(StationId, StationId), CargoSent>> sent) => this with { Sent = Sent.SetItems(sent) };

    /// <summary>For a look-ahead of someone who expects this cargo.</summary>
    internal Stores WithCargo(IEnumerable<KeyValuePair<ConvoyId, Cargo>> cargo) => this with { Cargo = Cargo.SetItems(cargo) };

    /// <summary>Fuel for ships that sail without cargo. How much they burn is for the caller to say.</summary>
    public Stores Release(StationId station, long amount)
    {
        Allow(ReleaseRefusal(station, amount));
        return this with { Stations = Stations.SetItem(station, Stations[station].Add(Rules.ShipGood, -amount)) };
    }

    public string? ReserveRefusal(StationId station, string good, long amount) => !Stations.ContainsKey(station) ? OrderCodes.UnknownStation
        : good is null || !Rules.Goods.Contains(good) ? EconomyCodes.UnknownGood
        : amount < 0 ? OrderCodes.Amount : null;

    public Stores WithReserve(StationId station, string good, long amount)
    {
        Allow(ReserveRefusal(station, good, amount));
        var stores = Stations[station];
        return this with { Stations = Stations.SetItem(station, stores with { Reserve = stores.Reserve.SetItem(good, amount) }) };
    }

    public string? LayDownRefusal(StationId station, string hull) => !Stations.TryGetValue(station, out var stores) ? OrderCodes.UnknownStation
        : hull is null || !Rules.Hulls.ContainsKey(hull) ? EconomyCodes.UnknownHullClass
        : !Rules.Stations[station].HasYard ? EconomyCodes.NoYard
        : stores.Job is not null ? EconomyCodes.YardBusy : null;

    /// <param name="government">Who orders it. Its project decides the terms, and they stay for this hull.</param>
    public Stores LayDown(StationId station, string hull, string government, YardOrder? order = null)
    {
        Allow(LayDownRefusal(station, hull) ?? (IsBlank(government) ? EconomyCodes.NoGovernment : null));
        var terms = Projects.TryGetValue(government, out var project) && IsEnded(project) ? Rules.Hulls[hull].AfterProject : Rules.Hulls[hull].Terms;
        return this with { Stations = Stations.SetItem(station, Stations[station] with { Job = new(hull, 0, terms.Days, terms.PerDay, order) }) };
    }

    public string? ResearchRefusal(string government, StationId receiver) => Rules.Project is null ? EconomyCodes.NoProject
        : !Stations.ContainsKey(receiver) ? OrderCodes.UnknownStation
        : IsBlank(government) ? EconomyCodes.NoGovernment
        : Projects.ContainsKey(government) ? EconomyCodes.ProjectTaken : null;

    public Stores Research(string government, StationId receiver)
    {
        Allow(ResearchRefusal(government, receiver));
        return this with { Projects = Projects.Add(government, new(receiver, 0)) };
    }

    public string? AwakenRefusal(StationId station) => Rules.Awakening is not { } price ? EconomyCodes.NoAwakening
        : !Stations.TryGetValue(station, out var stores) ? OrderCodes.UnknownStation
        : stores.Stock[price.Good] < price.Amount ? EconomyCodes.MaterialShort : null;

    /// <summary>Pay for one awakening. Whether the ship may be awakened at all is not asked here.</summary>
    public Stores Awaken(StationId station)
    {
        Allow(AwakenRefusal(station));
        return this with { Stations = Stations.SetItem(station, Stations[station].Add(Rules.Awakening!.Good, -Rules.Awakening.Amount)) };
    }

    private static void Allow(string? refusal)
    {
        if (refusal is not null) throw new InvalidOperationException(refusal);
    }

    private void Expect(long day)
    {
        if (day != Day + 1) throw new InvalidOperationException($"Day {Day + 1} is open, not {day}.");
    }

    /// <summary>Every station uses, makes and builds, in the order of their identifiers. Then the projects go on.</summary>
    /// <param name="day">The day after the last closed one.</param>
    public (Stores Next, ImmutableArray<EconomyEntry> Entries) CloseDay(long day)
    {
        Expect(day);
        var entries = ImmutableArray.CreateBuilder<EconomyEntry>();
        var stations = Stations.ToBuilder();
        foreach (var (id, station) in Stations) stations[id] = Work(id, station, day, entries);
        var projects = Projects.ToBuilder();
        foreach (var (government, project) in Projects.Where(x => !IsEnded(x.Value)))
        {
            var next = project with { DaysDone = project.DaysDone + 1 };
            projects[government] = next;
            if (!IsEnded(next)) continue;
            stations[next.Receiver] = stations[next.Receiver].Add(Rules.Project!.Good, Rules.Project.Amount);
            entries.Add(new(day, EconomyCodes.ProjectComplete, government));
        }
        return (this with { Day = day, Sent = Sent.Clear(), Stations = stations.ToImmutable(), Projects = projects.ToImmutable() }, entries.ToImmutable());
    }

    private StationStores Work(StationId id, StationStores station, long day, ImmutableArray<EconomyEntry>.Builder entries)
    {
        long[] stock = [.. station.Stock.Values];
        var (job, notes) = (station.Job, new List<DayNote>());
        Rules.Work[id].Do(stock, ref job, notes);
        foreach (var note in notes) entries.Add(new(day, note.Code, id.Value, note.Good, note.Amount, note.Hull));
        return station with { Stock = station.Stock.SetItems(station.Stock.Keys.Zip(stock, KeyValuePair.Create)), Job = job };
    }
}
