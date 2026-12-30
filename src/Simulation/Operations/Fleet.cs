using System.Collections.Immutable;

namespace Maritime.Simulation.Operations;

/// <param name="Pace">In knots, for a ship that sails with a slower one of her fleet.</param>
/// <param name="Stay">Null for a voyage from one port to another.</param>
public sealed record Voyage(StationId From, StationId To, SimTime Departed, SimTime Arrives, ConvoyId? Convoy = null, int? Pace = null, Stay? Stay = null)
{
    /// <summary>The next minute in which something happens to her: she is in the waters where she stays, leaves them, or lands.</summary>
    public SimTime Next(SimTime now) => Stay is { } stay && stay.Leaves > now ? stay.There > now ? stay.There : stay.Leaves : Arrives;
}

/// <summary>A voyage that ends where it began, with some days in the waters of a station between. Those of the port itself are 0 miles away.</summary>
/// <param name="There">When she is there.</param>
/// <param name="Leaves">Always the end of a day, unless she is called back.</param>
public sealed record Stay(StationId Waters, SimTime There, SimTime Leaves)
{
    public const int MostDays = 365;

    /// <summary>A day counts if she is there for the whole of it, so the first begins at the midnight after she arrives.</summary>
    public static SimTime EndOf(SimTime there, int days) => new((there.Minutes / SimTime.MinutesPerDay + 1 + days) * SimTime.MinutesPerDay);

    /// <summary>The whole days there.</summary>
    public long Days => Math.Max(0, Leaves.Minutes / SimTime.MinutesPerDay - There.Minutes / SimTime.MinutesPerDay - 1);
}

/// <summary>Where one escort is. Exactly one of Station and Voyage is present.</summary>
public sealed record EscortState
{
    private EscortState() { }

    public StationId? Station { get; private init; }
    public Voyage? Voyage { get; private init; }

    public static EscortState DockedAt(StationId station) => new() { Station = station };
    public static EscortState On(Voyage voyage) => new() { Voyage = voyage };
}

/// <summary>A ship that a yard finished. She has no character, and her identifier says where and when it was.</summary>
/// <param name="Day">The day whose close finished her.</param>
public sealed record BuiltShip(string Station, long Day, string Hull, string Fleet)
{
    /// <summary>A yard finishes one hull a day at most. A colon never appears in an identifier of a scenario.</summary>
    public static EscortId NameOf(string station, long day) => new($"ship:{station}:{day}");
}

/// <summary>Sole owner of the ships and their locations.</summary>
public sealed record Fleet
{
    private Fleet() { }

    public ImmutableSortedDictionary<EscortId, EscortState> Escorts { get; private init; } =
        ImmutableSortedDictionary<EscortId, EscortState>.Empty;
    private ImmutableSortedDictionary<EscortId, int> SpeedKnots { get; init; } =
        ImmutableSortedDictionary<EscortId, int>.Empty;

    private ImmutableSortedSet<FleetId> Fleets { get; init; } = [];

    /// <summary>Empty for a v1 world.</summary>
    private ImmutableSortedDictionary<EscortId, Ship> Ships { get; init; } = ImmutableSortedDictionary<EscortId, Ship>.Empty;

    /// <summary>Those of the ships that the scenario does not have.</summary>
    public ImmutableSortedDictionary<EscortId, BuiltShip> Built { get; private init; } = ImmutableSortedDictionary<EscortId, BuiltShip>.Empty;

    /// <summary>The hull points that damaged ships have left. A ship that is whole has no entry.</summary>
    public ImmutableSortedDictionary<EscortId, long> Damaged { get; private init; } = ImmutableSortedDictionary<EscortId, long>.Empty;

    /// <summary>They are nowhere any more. What they were stays known, and no yard gives a name again.</summary>
    public ImmutableSortedSet<EscortId> Sunk { get; private init; } = [];

    public static Fleet From(Scenario scenario) => new()
    {
        Fleets = [.. (scenario.Details?.Fleets ?? []).Select(fleet => new FleetId(fleet.Id))],
        Ships = (scenario.Details?.Escorts ?? []).ToImmutableSortedDictionary(ship => new EscortId(ship.Id), ship => ship),
        Escorts = scenario.Escorts.ToImmutableSortedDictionary(
            escort => new EscortId(escort.Id), escort => EscortState.DockedAt(new StationId(escort.Station))),
        SpeedKnots = scenario.Escorts.ToImmutableSortedDictionary(
            escort => new EscortId(escort.Id), escort => escort.SpeedKnots)
    };

    /// <exception cref="InvalidDataException">The saved locations do not fit the scenario or the clock.</exception>
    /// <param name="fighting">Ships in a battle. The end of their stay waits for it.</param>
    public static Fleet Restore(Scenario scenario, ISeaRoutes map, SimTime now, IEnumerable<KeyValuePair<EscortId, EscortState>> saved, IEnumerable<BuiltShip> built,
        IEnumerable<KeyValuePair<EscortId, long>> damaged, IEnumerable<EscortId> sunk, IReadOnlySet<EscortId> fighting)
    {
        var fleet = From(scenario);
        foreach (var ship in built)
        {
            if ((scenario.Details?.Economy?.Plan.Hulls ?? []).FirstOrDefault(x => x.Id == ship.Hull) is not { SpeedKnots: not null } hull
                || ship.Station is null || ship.Fleet is null || !fleet.HasFleet(new(ship.Fleet))) throw new InvalidDataException(SaveCodes.Invalid);
            fleet = fleet.With(ship, hull);
        }
        var escorts = saved.ToImmutableSortedDictionary();
        fleet = fleet with { Damaged = damaged.ToImmutableSortedDictionary(), Sunk = [.. sunk] };
        if (!fleet.Sunk.IsSubsetOf(fleet.Escorts.Keys) || !escorts.Keys.SequenceEqual(fleet.Escorts.Keys.Except(fleet.Sunk)) || !fleet.Damaged.Keys.All(escorts.ContainsKey) || !escorts.All(pair => Fits(pair.Key, pair.Value)))
            throw new InvalidDataException(SaveCodes.Invalid);
        // Whoever keeps the pace of a slower ship sails beside her.
        foreach (var (id, voyage) in escorts.Where(x => x.Value.Voyage?.Pace is not null).Select(x => (x.Key, x.Value.Voyage!)))
            if (voyage.Pace >= fleet.SpeedKnots[id] || !escorts.Any(x => x.Value.Voyage == voyage with { Pace = null } && fleet.SpeedKnots[x.Key] == voyage.Pace
                && fleet.FleetOf(x.Key) == fleet.FleetOf(id))
                // Or did so until she was sunk.
                && !(voyage.Stay is not null && fleet.Sunk.Any(x => fleet.SpeedKnots[x] == voyage.Pace && fleet.FleetOf(x) == fleet.FleetOf(id)))) throw new InvalidDataException(SaveCodes.Invalid);
        return fleet with { Escorts = escorts };

        bool Fits(EscortId id, EscortState escort) => escort.Voyage is { } voyage
            ? voyage.Departed.Minutes >= (fleet.Built.GetValueOrDefault(id)?.Day ?? 0) * SimTime.MinutesPerDay && (voyage.Stay is null ? map.Distance(voyage.From, voyage.To) : StayDistance(map, voyage.From, voyage.Stay.Waters)) is { } miles
                && voyage.Departed.Minutes >= 0 && voyage.Departed <= now && (voyage.Arrives > now || fighting.Contains(id) && voyage.Stay is not null)
                // The voyage of a convoy is checked with the convoy.
                && (voyage.Convoy is not null ? voyage.Pace is null : voyage.Pace is null or > 0 && TravelMinutes(miles, voyage.Pace ?? fleet.SpeedKnots[id]) is var travel
                    && (voyage.Stay is { } stay ? FitsStay(voyage, stay, travel, now) : voyage.Arrives == voyage.Departed.Plus(travel)))
            : escort.Station is { } station && map.Contains(station);
    }

    /// <summary>The code that prevents a dispatch, or null when it can proceed.</summary>
    public string? Refusal(ISeaRoutes map, EscortId id, StationId destination)
    {
        if (!Escorts.TryGetValue(id, out var escort)) return OrderCodes.UnknownEscort;
        if (!map.Contains(destination)) return OrderCodes.UnknownStation;
        if (escort.Station is not { } origin) return OrderCodes.UnderWay;
        if (origin == destination) return OrderCodes.AlreadyThere;
        return map.Distance(origin, destination) is null ? OrderCodes.NoRoute : null;
    }

    /// <summary>These ships of one port sail together, as fast as the slowest.</summary>
    public (Fleet Next, Voyage Voyage) Depart(ISeaRoutes map, ImmutableArray<EscortId> ships, StationId destination, SimTime now)
    {
        if (ships.Select(id => Refusal(map, id, destination)).FirstOrDefault(x => x is not null) is { } code) throw new InvalidOperationException(code);
        var origin = Escorts[ships[0]].Station!.Value;
        var voyage = new Voyage(origin, destination, now, now.Plus(TravelMinutes(map.Distance(origin, destination)!.Value, ships.Min(Speed))));
        return (Together(ships, voyage), voyage);
    }

    /// <summary>These ships of one port sail together to some waters, stay there for some days and come back.</summary>
    public (Fleet Next, Voyage Voyage) Depart(ISeaRoutes map, ImmutableArray<EscortId> ships, StationId waters, int days, SimTime now)
    {
        var origin = Escorts[ships[0]].Station!.Value;
        var travel = TravelMinutes(StayDistance(map, origin, waters)!.Value, ships.Min(Speed));
        var leaves = Stay.EndOf(now.Plus(travel), days);
        var voyage = new Voyage(origin, origin, now, leaves.Plus(travel), Stay: new(waters, now.Plus(travel), leaves));
        return (Together(ships, voyage), voyage);
    }

    private Fleet Together(ImmutableArray<EscortId> ships, Voyage voyage) => ships.Min(Speed) is var pace
        ? this with { Escorts = Escorts.SetItems(ships.Select(id => KeyValuePair.Create(id, EscortState.On(Speed(id) == pace ? voyage : voyage with { Pace = pace })))) } : this;

    /// <summary>Miles to the waters of a station. A port lies in its own.</summary>
    public static int? StayDistance(ISeaRoutes map, StationId from, StationId waters) => from == waters ? 0 : map.Distance(from, waters);

    /// <summary>A battle on the last day can hold a ship for another day.</summary>
    private const int BattleDays = 1;

    /// <summary>Whether a loaded stay could be one: as ordered, or with a recall that ended it already or will when she gets there.</summary>
    private static bool FitsStay(Voyage voyage, Stay stay, long travel, SimTime now) => voyage.From == voyage.To && stay.There == voyage.Departed.Plus(travel)
        && voyage.Arrives == stay.Leaves.Plus(travel) && stay.Leaves >= stay.There && stay.Leaves <= Stay.EndOf(stay.There, Stay.MostDays + BattleDays)
        && (stay.Leaves == stay.There || stay.Leaves <= now || stay.Days > 0 && stay.Leaves.Minutes % SimTime.MinutesPerDay == 0);

    /// <summary>The ships of a fleet that sailed to stay in these waters and are not home yet.</summary>
    public IEnumerable<EscortId> In(FleetId fleet, StationId waters) => Escorts.Where(x => x.Value.Voyage?.Stay?.Waters == waters && Ships[x.Key].Fleet == fleet.Value).Select(x => x.Key);

    /// <summary>The ships of a fleet that stay in these waters or are on their way to it, and have not been called back.</summary>
    public ImmutableArray<EscortId> Staying(FleetId fleet, StationId waters, SimTime now) =>
        [.. Escorts.Where(x => x.Value.Voyage?.Stay is { } stay && stay.Waters == waters && stay.Leaves > now && stay.Leaves > stay.There && Ships[x.Key].Fleet == fleet.Value).Select(x => x.Key)];

    /// <summary>These ships leave now, or as soon as they are there. In the waters of their port they dock at once.</summary>
    public Fleet Recall(ImmutableArray<EscortId> ships, SimTime now) => this with
    {
        Escorts = Escorts.SetItems(ships.Select(id =>
        {
            var (voyage, stay) = (Escorts[id].Voyage!, Escorts[id].Voyage!.Stay!);
            var leaves = stay.There > now ? stay.There : now;
            var home = leaves.Plus(stay.There.Minutes - voyage.Departed.Minutes);
            return KeyValuePair.Create(id, home > now ? EscortState.On(voyage with { Arrives = home, Stay = stay with { Leaves = leaves } }) : EscortState.DockedAt(voyage.To));
        }))
    };

    /// <summary>A yard has finished this ship, and she lies there.</summary>
    /// <param name="hull">Her class, which says how she sails.</param>
    public Fleet With(BuiltShip built, HullClass hull)
    {
        var (id, speed) = (BuiltShip.NameOf(built.Station, built.Day), hull.SpeedKnots!.Value);
        return this with
        {
            Built = Built.Add(id, built),
            Ships = Ships.Add(id, new(id.Value, built.Fleet, built.Station, speed, hull.BurnMilliPerNm!.Value, hull.Battle)),
            SpeedKnots = SpeedKnots.Add(id, speed),
            Escorts = Escorts.Add(id, EscortState.DockedAt(new(built.Station)))
        };
    }

    /// <summary>For the look-ahead of someone who has not heard that this ship was finished.</summary>
    public Fleet Without(EscortId id) => this with { Damaged = Damaged.Remove(id), Sunk = Sunk.Remove(id), Built = Built.Remove(id), Ships = Ships.Remove(id), SpeedKnots = SpeedKnots.Remove(id), Escorts = Escorts.Remove(id) };

    /// <summary>What a battle left of a ship.</summary>
    /// <param name="most">Undamaged.</param>
    public Fleet Hurt(EscortId id, long left, long most) => this with { Damaged = left == most ? Damaged.Remove(id) : Damaged.SetItem(id, left) };

    public Fleet Sink(EscortId id) => this with { Escorts = Escorts.Remove(id), Damaged = Damaged.Remove(id), Sunk = Sunk.Add(id) };

    /// <summary>For the look-ahead of someone who has not heard what a battle did to this ship.</summary>
    /// <param name="isHome">Whether the voyage has ended for all that they know.</param>
    public Fleet AsBelieved(EscortId id, Voyage voyage, bool isHome) => this with
    {
        Sunk = Sunk.Remove(id),
        Escorts = Escorts.SetItem(id, isHome ? EscortState.DockedAt(voyage.To) : EscortState.On(voyage))
    };

    /// <summary>The ships of a fleet that lie in a station.</summary>
    public ImmutableArray<EscortId> ShipsIn(StationId station, FleetId fleet) =>
        [.. Escorts.Where(x => x.Value.Station == station && Ships[x.Key].Fleet == fleet.Value).Select(x => x.Key)];

    /// <summary>Give ships a voyage that the convoy rules have checked.</summary>
    public Fleet PutToSea(IEnumerable<EscortId> ships, Voyage voyage) =>
        this with { Escorts = Escorts.SetItems(ships.Select(id => KeyValuePair.Create(id, EscortState.On(voyage)))) };

    /// <summary>For the look-ahead of someone who has not heard that this ship sailed.</summary>
    public Fleet PutBack(EscortId id, StationId station) => this with { Escorts = Escorts.SetItem(id, EscortState.DockedAt(station)) };

    /// <summary>Whether these are different ships of this fleet, in ordinal order, and at least one.</summary>
    public bool CanFormConvoy(FleetId fleet, ImmutableArray<EscortId> ships) => ships.Length > 0
        && ships.All(id => Ships.TryGetValue(id, out var ship) && ship.Fleet == fleet.Value)
        && ships.Zip(ships.Skip(1)).All(pair => pair.First.CompareTo(pair.Second) < 0);

    public bool HasFleet(FleetId fleet) => Fleets.Contains(fleet);
    public int Speed(EscortId id) => SpeedKnots[id];
    public int Burn(EscortId id) => Ships[id].BurnMilliPerNm;
    public string? ClassOf(EscortId id) => Ships[id].Class;
    public FleetId FleetOf(EscortId id) => new(Ships[id].Fleet);

    /// <summary>
    /// Whole tonnes, rounded up. Capped just above the largest possible stock, so that a sum cannot overflow.
    /// </summary>
    public long FuelFor(EscortId id, int miles) => FuelFor(Burn(id), miles);

    /// <param name="burnMilliPerNm">Thousandths of a tonne for each mile.</param>
    public static long FuelFor(int burnMilliPerNm, int miles) => Math.Min(int.MaxValue + 1L, ((long)miles * burnMilliPerNm + 999) / 1000);

    public Fleet Arrive(EscortId id, SimTime now)
    {
        if (Escorts[id].Voyage is not { } voyage || voyage.Arrives != now)
            throw new InvalidOperationException("No voyage ends at this time.");
        return this with { Escorts = Escorts.SetItem(id, EscortState.DockedAt(voyage.To)) };
    }

    /// <summary>A partial minute counts as a whole one.</summary>
    public static long TravelMinutes(int distanceNm, int speedKnots) => (distanceNm * 60L + speedKnots - 1) / speedKnots;
}
