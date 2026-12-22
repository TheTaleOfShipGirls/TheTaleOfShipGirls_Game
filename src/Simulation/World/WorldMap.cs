using System.Collections.Immutable;

namespace Maritime.Simulation.World;

/// <summary>Fixed facts about stations and directed routes.</summary>
public sealed class WorldMap(Scenario scenario)
{
    private readonly ImmutableSortedSet<StationId> stations =
        scenario.Stations.Select(id => new StationId(id)).ToImmutableSortedSet();
    private readonly ImmutableSortedDictionary<(StationId, StationId), int> distances =
        scenario.Routes.ToImmutableSortedDictionary(
            route => (new StationId(route.From), new StationId(route.To)), route => route.DistanceNm);

    public bool Contains(StationId station) => stations.Contains(station);

    /// <summary>Nautical miles along a direct route, or null when there is none.</summary>
    public int? Distance(StationId from, StationId to) => distances.TryGetValue((from, to), out var miles) ? miles : null;
}
