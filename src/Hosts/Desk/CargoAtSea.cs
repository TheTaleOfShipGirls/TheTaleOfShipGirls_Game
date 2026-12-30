using Maritime.Simulation;

namespace Maritime.Desk;

/// <summary>The cargoes on their way that the leader was told of, for the map. See docs/plans/one-map.md.</summary>
internal sealed class CargoAtSea(LeaderFacts facts)
{
    /// <summary>Routes never change, and the same ways are sailed every day.</summary>
    private readonly Dictionary<(string From, string To), string[]> ways = [];

    public IReadOnlyList<CargoMark> Of(Story story)
    {
        var landed = story.Told.Where(x => x.Kind == EventKind.CargoArrived).Select(x => x.Facts.Subject).ToHashSet();
        return [.. story.Told.Where(x => x.Kind == EventKind.CargoSailed && !landed.Contains(x.Facts.Subject))
            .Select(x => new CargoMark(x.Facts.Subject!, Way(x.Facts.From!, x.Facts.To!), x.Time, x.Facts.Planned!.Value))];
    }

    private string[] Way(string from, string to) =>
        ways.TryGetValue((from, to), out var known) ? known : ways[(from, to)] = [from, .. facts.Way(from, to)?.Past.Select(x => x.Value) ?? [], to];
}
