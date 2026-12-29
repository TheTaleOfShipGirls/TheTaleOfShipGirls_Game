using System.Collections.Immutable;

namespace Maritime.Simulation.World;

/// <summary>A way over one or more routes.</summary>
/// <param name="Past">The stations between its ends. A ship passes them and does not stop.</param>
public sealed record SeaWay(int Miles, ImmutableArray<StationId> Past);

/// <summary>Fixed facts about stations, directed routes and the ways over them.</summary>
public sealed class WorldMap : ISeaRoutes
{
    private readonly ImmutableSortedSet<StationId> stations;
    private readonly Dictionary<(StationId, StationId), SeaWay> ways = [];

    public WorldMap(Scenario scenario)
    {
        stations = scenario.Stations.Select(id => new StationId(id)).ToImmutableSortedSet();
        var routes = scenario.Routes.ToLookup(x => new StationId(x.From), x => (To: new StationId(x.To), x.DistanceNm));
        foreach (var from in stations)
        {
            if (scenario.Details is not null) Explore(from, routes);
            else foreach (var (to, miles) in routes[from]) ways[(from, to)] = new(miles, []);
        }
    }

    /// <summary>
    /// The shortest ways from one station to all others. Of two that are equally long the one over fewer routes counts, then the one
    /// whose stations come first by identifier, so the order of the file never matters.
    /// </summary>
    private void Explore(StationId from, ILookup<StationId, (StationId To, int Miles)> routes)
    {
        var open = new SortedSet<Reach>(Comparer<Reach>.Create(Reach.Compare)) { new(0, [from]) };
        var best = new Dictionary<StationId, Reach> { [from] = open.Min! };
        while (open.Min is { } next)
        {
            open.Remove(next);
            foreach (var (to, miles) in routes[next.End])
            {
                // A sum beyond every number of the game counts as no way.
                var reach = new Reach(next.Miles + miles, next.Path.Add(to));
                if (reach.Miles > int.MaxValue || best.TryGetValue(to, out var known) && Reach.Compare(known, reach) <= 0) continue;
                if (known is not null) open.Remove(known);
                best[to] = reach;
                open.Add(reach);
            }
        }
        foreach (var (to, reach) in best)
            if (to != from) ways[(from, to)] = new((int)reach.Miles, reach.Path[1..^1]);
    }

    private sealed record Reach(long Miles, ImmutableArray<StationId> Path)
    {
        public StationId End => Path[^1];

        public static int Compare(Reach left, Reach right)
        {
            var order = left.Miles.CompareTo(right.Miles);
            if (order == 0) order = left.Path.Length.CompareTo(right.Path.Length);
            for (var index = 0; order == 0 && index < left.Path.Length; index++) order = left.Path[index].CompareTo(right.Path[index]);
            return order;
        }
    }

    public bool Contains(StationId station) => stations.Contains(station);

    /// <summary>Null when no route leads there.</summary>
    public SeaWay? Way(StationId from, StationId to) => ways.GetValueOrDefault((from, to));

    public int? Distance(StationId from, StationId to) => Way(from, to)?.Miles;
}
