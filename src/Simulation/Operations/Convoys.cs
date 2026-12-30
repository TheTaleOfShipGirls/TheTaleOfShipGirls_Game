using System.Collections.Immutable;

namespace Maritime.Simulation.Operations;

/// <summary>The one voyage of a convoy. It is kept after the arrival.</summary>
/// <param name="By">The person who decided the order.</param>
public sealed record ConvoyVoyage(ImmutableArray<EscortId> Escorts, SimTime Departed, SimTime Arrives, long Delay, string By);

/// <summary>Owner of convoy voyages. The fleet owns where each ship is.</summary>
public sealed record Convoys
{
    private Convoys() { }

    public ImmutableSortedDictionary<ConvoyId, Convoy> Plans { get; private init; } =
        ImmutableSortedDictionary<ConvoyId, Convoy>.Empty;
    public ImmutableSortedDictionary<ConvoyId, ConvoyVoyage> Voyages { get; private init; } =
        ImmutableSortedDictionary<ConvoyId, ConvoyVoyage>.Empty;

    public static Convoys From(Scenario scenario) => new()
    {
        Plans = (scenario.Details?.Fixture?.Convoys ?? []).ToImmutableSortedDictionary(x => new ConvoyId(x.Id), x => x)
    };

    /// <exception cref="InvalidDataException">A saved voyage does not fit its convoy, its ships or the clock.</exception>
    public static Convoys Restore(Scenario scenario, ISeaRoutes map, Fleet fleet, SimTime now,
        IEnumerable<KeyValuePair<ConvoyId, ConvoyVoyage>> saved)
    {
        var convoys = From(scenario) with { Voyages = saved.ToImmutableSortedDictionary() };
        var atSea = 0;
        foreach (var (id, voyage) in convoys.Voyages)
        {
            if (!convoys.Plans.TryGetValue(id, out var plan) || !fleet.CanFormConvoy(new(plan.Fleet), voyage.Escorts)
                || voyage.Departed.Minutes < 1 || voyage.Delay < 0
                || voyage.Arrives != voyage.Departed.Plus(checked(Minutes(map, fleet, plan, voyage.Escorts) + voyage.Delay)))
                throw new InvalidDataException(SaveCodes.Invalid);
            if (voyage.Arrives <= now) continue;
            atSea += voyage.Escorts.Length;
            if (!voyage.Escorts.All(ship => fleet.Escorts[ship].Voyage == ShipVoyage(id, plan, voyage)))
                throw new InvalidDataException(SaveCodes.Invalid);
        }
        // No ship claims to sail in a convoy that is not at sea.
        return fleet.Escorts.Values.Count(ship => ship.Voyage?.Convoy is not null) == atSea
            ? convoys : throw new InvalidDataException(SaveCodes.Invalid);
    }

    public string? Refusal(Fleet fleet, ConvoyId id, ImmutableArray<EscortId> escorts)
    {
        if (!Plans.TryGetValue(id, out var plan)) return OrderCodes.UnknownConvoy;
        if (Voyages.ContainsKey(id)) return OrderCodes.ConvoySailed;
        if (!fleet.CanFormConvoy(new(plan.Fleet), escorts) || !escorts.All(fleet.Escorts.ContainsKey)) return OrderCodes.ConvoyEscorts;
        if (escorts.Any(ship => fleet.Escorts[ship].Voyage is not null)) return OrderCodes.UnderWay;
        return escorts.All(ship => fleet.Escorts[ship].Station == new StationId(plan.From)) ? null : OrderCodes.Elsewhere;
    }

    public (Convoys Next, Fleet Fleet, ConvoyVoyage Voyage) Sail(
        ISeaRoutes map, Fleet fleet, ConvoyId id, ImmutableArray<EscortId> escorts, SimTime now, string by)
    {
        if (Refusal(fleet, id, escorts) is { } code) throw new InvalidOperationException(code);
        var plan = Plans[id];
        var voyage = new ConvoyVoyage(escorts, now, now.Plus(Minutes(map, fleet, plan, escorts)), 0, by);
        return (this with { Voyages = Voyages.Add(id, voyage) }, fleet.PutToSea(escorts, ShipVoyage(id, plan, voyage)), voyage);
    }

    public bool IsAtSea(ConvoyId id, SimTime now) => Voyages.TryGetValue(id, out var voyage) && voyage.Arrives > now;

    /// <summary>Move the arrival of a convoy at sea. Its departure and planned arrival stay.</summary>
    public (Convoys Next, Fleet Fleet, SimTime Arrives) Postpone(Fleet fleet, ConvoyId id, long minutes, SimTime now)
    {
        if (!IsAtSea(id, now) || minutes <= 0) throw new InvalidOperationException("Only a convoy at sea can be delayed.");
        var voyage = Voyages[id];
        voyage = voyage with { Arrives = voyage.Arrives.Plus(minutes), Delay = voyage.Delay + minutes };
        return (this with { Voyages = Voyages.SetItem(id, voyage) },
            fleet.PutToSea(voyage.Escorts, ShipVoyage(id, Plans[id], voyage)), voyage.Arrives);
    }

    /// <summary>For a forecast by someone who has not heard of the delay.</summary>
    public (Convoys Next, Fleet Fleet) AsPlanned(Fleet fleet, ConvoyId id, SimTime arrives)
    {
        var voyage = Voyages[id] with { Arrives = arrives, Delay = 0 };
        // A ship that this person believes to be elsewhere stays there. Then she has not heard either that the convoy sailed.
        ImmutableArray<EscortId> there = [.. voyage.Escorts.Where(ship => fleet.Escorts.GetValueOrDefault(ship)?.Voyage?.Convoy == id)];
        return (this with { Voyages = Voyages.SetItem(id, voyage) }, fleet.PutToSea(there, ShipVoyage(id, Plans[id], voyage)));
    }

    /// <summary>For the look-ahead of someone who has not heard that this convoy sailed.</summary>
    public Convoys Without(ConvoyId id) => this with { Voyages = Voyages.Remove(id) };

    /// <summary>For the look-ahead of someone who has not heard that this ship exists. A convoy that has no other did not sail.</summary>
    public Convoys Without(EscortId ship) => Voyages.Where(x => x.Value.Escorts.Contains(ship)).Aggregate(this, (all, x) =>
        x.Value.Escorts.Length == 1 ? all.Without(x.Key) : all with { Voyages = all.Voyages.SetItem(x.Key, x.Value with { Escorts = x.Value.Escorts.Remove(ship) }) });

    private static Voyage ShipVoyage(ConvoyId id, Convoy plan, ConvoyVoyage voyage) =>
        new(new(plan.From), new(plan.To), voyage.Departed, voyage.Arrives, id);

    /// <summary>A convoy keeps the pace of its slowest ship.</summary>
    private static long Minutes(ISeaRoutes map, Fleet fleet, Convoy plan, ImmutableArray<EscortId> escorts) =>
        Fleet.TravelMinutes(map.Distance(new(plan.From), new(plan.To))!.Value, escorts.Min(fleet.Speed));
}
