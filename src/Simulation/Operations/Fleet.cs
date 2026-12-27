using System.Collections.Immutable;

namespace Maritime.Simulation.Operations;

public sealed record Voyage(StationId From, StationId To, SimTime Departed, SimTime Arrives, ConvoyId? Convoy = null);

/// <summary>Where one escort is. Exactly one of Station and Voyage is present.</summary>
public sealed record EscortState
{
    private EscortState() { }

    public StationId? Station { get; private init; }
    public Voyage? Voyage { get; private init; }

    public static EscortState DockedAt(StationId station) => new() { Station = station };
    public static EscortState On(Voyage voyage) => new() { Voyage = voyage };
}

/// <summary>Sole owner of escort locations.</summary>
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
    public static Fleet Restore(Scenario scenario, ISeaRoutes map, SimTime now, IEnumerable<KeyValuePair<EscortId, EscortState>> saved)
    {
        var fleet = From(scenario);
        var escorts = saved.ToImmutableSortedDictionary();
        if (!escorts.Keys.SequenceEqual(fleet.Escorts.Keys) || !escorts.All(pair => Fits(pair.Key, pair.Value)))
            throw new InvalidDataException(SaveCodes.Invalid);
        return fleet with { Escorts = escorts };

        bool Fits(EscortId id, EscortState escort) => escort.Voyage is { } voyage
            ? map.Distance(voyage.From, voyage.To) is { } miles
                && voyage.Departed.Minutes >= 0 && voyage.Departed <= now && voyage.Arrives > now
                // The voyage of a convoy is checked with the convoy.
                && (voyage.Convoy is not null || voyage.Arrives == voyage.Departed.Plus(TravelMinutes(miles, fleet.SpeedKnots[id])))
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

    public (Fleet Next, Voyage Voyage) Depart(ISeaRoutes map, EscortId id, StationId destination, SimTime now)
    {
        if (Refusal(map, id, destination) is { } code) throw new InvalidOperationException(code);
        var origin = Escorts[id].Station!.Value;
        var minutes = TravelMinutes(map.Distance(origin, destination)!.Value, SpeedKnots[id]);
        var voyage = new Voyage(origin, destination, now, now.Plus(minutes));
        return (this with { Escorts = Escorts.SetItem(id, EscortState.On(voyage)) }, voyage);
    }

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
    public FleetId FleetOf(EscortId id) => new(Ships[id].Fleet);

    /// <summary>
    /// Whole tonnes, rounded up. Capped just above the largest possible stock, so that a sum cannot overflow.
    /// </summary>
    public long FuelFor(EscortId id, int miles) => Math.Min(int.MaxValue + 1L, ((long)miles * Ships[id].BurnMilliPerNm + 999) / 1000);

    public Fleet Arrive(EscortId id, SimTime now)
    {
        if (Escorts[id].Voyage is not { } voyage || voyage.Arrives != now)
            throw new InvalidOperationException("No voyage ends at this time.");
        return this with { Escorts = Escorts.SetItem(id, EscortState.DockedAt(voyage.To)) };
    }

    /// <summary>A partial minute counts as a whole one.</summary>
    public static long TravelMinutes(int distanceNm, int speedKnots) => (distanceNm * 60L + speedKnots - 1) / speedKnots;
}
