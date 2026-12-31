using System.Collections.Immutable;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;

namespace Maritime.Simulation;

/// <summary>What happens when a war begins. What it forbids from then on, the rules for orders and cargo say. See docs/plans/war.md.</summary>
internal sealed class WarRules(Scenario scenario, Offices offices, PeopleRules people, OrderRules orders)
{
    private readonly ImmutableArray<(string One, string Other, long Since)> wars = Wars.Of(scenario.Details);

    /// <summary>
    /// The wars of the day that begins in this minute. Agreements between the two end, and their warships leave each other's ports. What
    /// is owed stays owed. Everyone hears of it at once.
    /// </summary>
    public CampaignState Begin(CampaignState state, SimTime now)
    {
        var begun = wars.Where(x => x.Since == now.Minutes).ToList();
        if (begun.Count == 0) return state;
        foreach (var (one, other, since) in begun)
            state = people.Record(state with
            {
                Wars = state.Wars.With(one, other, since),
                Agreements = state.Agreements.Allow(one, other, false).Allow(other, one, false)
            }, now, EventKind.WarBegan, null, null, new() { Subject = one, Against = other }, [.. people.Desks(state, Reasons.WarBegan, [.. offices.Posts])]);
        return orders.LeaveEnemies(state, now, state.Fleet.Escorts.Keys);
    }

    /// <summary>
    /// Whether the record tells of each war that has begun, as far as it is kept, and of no other. No ship lies in an enemy's port from
    /// which a way leads home, and no cargo at sea left for an enemy.
    /// </summary>
    public bool Fits(CampaignState state, SimTime now)
    {
        var told = state.Events.All.Where(x => x.Kind == EventKind.WarBegan).Select(x => (x.Facts.Subject, x.Facts.Against, x.Time.Minutes)).ToList();
        var begun = wars.Where(x => x.Since <= now.Minutes).Select(x => ((string?)x.One, (string?)x.Other, x.Since)).ToList();
        return told.Distinct().Count() == told.Count && told.TrueForAll(begun.Contains)
            && begun.TrueForAll(x => History.DayOf(new(x.Since)) < state.Events.Since || told.Contains(x))
            && !state.Fleet.Escorts.Any(x => x.Value.Station is { } port && orders.LeavesAtOnce(state, x.Key, port))
            && !state.Stores.Cargo.Values.Any(x => x.Voyage is { } voyage && state.Wars.AreEnemies(offices.GovernmentOf(voyage.From), offices.GovernmentOf(x.To), voyage.Departed));
    }
}
