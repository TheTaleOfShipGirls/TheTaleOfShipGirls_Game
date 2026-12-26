using System.Collections.Immutable;
using Maritime.Simulation.Planning;
using Xunit;

namespace Maritime.Tests;

/// <summary>Invented places and figures. Nothing here is a figure of the game.</summary>
internal static class PlanningFixture
{
    public static PlanningRules Rules { get; } = new(LowPercent: 150, FillPercent: 300, LeastCargo: 100, MostCargo: 900, BeatPercent: 130, SightingDays: 4, StayDays: 7, LandingDays: 5);

    /// <summary>From the harbour to the two enemy stations, and between the own ones.</summary>
    public static Sea Map { get; } = new(["base", "east", "near", "port", "cape", "isle"],
        [("near", "base", 40), ("port", "base", 60), ("port", "east", 90), ("near", "east", 95), ("port", "cape", 200), ("port", "isle", 600), ("near", "cape", 210), ("near", "port", 30)]);

    /// <summary>Learned today. The clock shows day 12.</summary>
    public static OwnStation Station(string id, long fuel, long reserve) => new(id, $"post-{id}", fuel, reserve, 11);
    public static OwnShip Ship(string id, long strength, string? station = "port", int reach = 300, bool free = true, bool canEscort = true) => new(id, station, strength, reach, reach, canEscort, free);
    public static OwnFleet Fleet(string id, params OwnShip[] ships) => new(id, $"post-{id}", [.. ships]);
    public static ForeignStation Enemy(string id, long? guns, string government = "red", string? zone = null) => new(id, government, zone ?? $"{id}-waters", guns, 3);
    /// <param name="day">As the clock shows it.</param>
    public static Sighting Seen(string id, string zone, long strength, long day = 12, string government = "red") => new(id, government, zone, strength, day - 1);

    /// <summary>Blue, on the day the clock shows as 12, at war with red.</summary>
    public static Briefing Known(OwnStation[]? stations = null, OwnFleet[]? fleets = null, ForeignStation[]? foreign = null, Sighting[]? seen = null,
        ConvoyInFlight[]? convoys = null, AttackInFlight[]? attacks = null,
        HoldingFleet[]? holding = null, LandingInFlight[]? landings = null) =>
        new("blue", 11, ["red"], [.. stations ?? []], [.. fleets ?? []], [.. foreign ?? []], [.. seen ?? []], [.. convoys ?? []], [.. attacks ?? []], [.. holding ?? []], [.. landings ?? []]);

    public static ImmutableArray<Proposal> Decide(Briefing briefing, PlanningRules? rules = null)
    {
        var result = Planner.Decide(rules ?? Rules, briefing, Map);
        Assert.Equal([], result.Codes);
        return result.Proposals;
    }

    /// <summary>One line for each proposal, without its reason.</summary>
    public static string[] Lines(IEnumerable<Proposal> proposals) => [.. proposals.Select(proposal => $"{proposal.Office}: " + proposal switch
    {
        ProposeConvoy x => $"convoy {x.From} > {x.To} {x.Fuel} t with {x.Escort ?? "nobody"}",
        ProposeAttack x => $"attack {x.Station} with {x.Fleet} for {x.Days} days",
        ProposeReturn x => $"return of {x.Ship} to {x.Station}",
        ProposeLanding x => $"landing at {x.Station} by {x.Fleet}",
        _ => throw new InvalidOperationException(),
    })];
}

/// <summary>A map with the same distance both ways.</summary>
internal sealed class Sea(string[] stations, (string A, string B, int Miles)[] routes) : ISeaRoutes
{
    public bool Contains(StationId station) => stations.Contains(station.Value);
    public int? Distance(StationId from, StationId to) =>
        routes.Where(x => (x.A, x.B) == (from.Value, to.Value) || (x.B, x.A) == (from.Value, to.Value)).Select(x => (int?)x.Miles).FirstOrDefault();
}
