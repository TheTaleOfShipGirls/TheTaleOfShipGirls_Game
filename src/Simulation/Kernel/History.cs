using System.Collections.Immutable;

namespace Maritime.Simulation.Kernel;

/// <summary>
/// The shared record of what happened, by number from 1. A cut takes the oldest days away. Older events that something still
/// refers to are held, so a rule finds what it needs by number and never knows that anything was cut.
/// </summary>
internal sealed record History
{
    /// <summary>The number of the first event that is kept, or of the next one if none is.</summary>
    public long First { get; init; } = 1;

    /// <summary>Without a gap.</summary>
    public ImmutableList<EventRecord> Kept { get; init; } = [];

    /// <summary>Older ones, by number.</summary>
    public ImmutableSortedDictionary<long, EventRecord> Held { get; init; } = ImmutableSortedDictionary<long, EventRecord>.Empty;

    /// <summary>The first day of which everything is kept. 0 if nothing was cut.</summary>
    public long Since { get; init; }

    /// <summary>The newest closed part. Null if nothing was cut.</summary>
    public string? Part { get; init; }

    /// <summary>The same part and all before it, named without who decided.</summary>
    public string? EffectsPart { get; init; }

    /// <summary>How many orders were refused on the days that were cut, by the office that decided them.</summary>
    public ImmutableSortedDictionary<string, long> Refused { get; init; } = ImmutableSortedDictionary.Create<string, long>(StringComparer.Ordinal);

    /// <summary>By convoy and deciding office the order that sailed it, or else the last one that was refused, from the days that were cut.</summary>
    public ImmutableSortedDictionary<string, CampaignEntry> ConvoyOrders { get; init; } = ImmutableSortedDictionary.Create<string, CampaignEntry>(StringComparer.Ordinal);

    public long Last => First + Kept.Count - 1;
    public EventRecord Newest => Kept[^1];
    public IEnumerable<EventRecord> All => Held.Values.Concat(Kept);
    public EventRecord this[long number] => Find(number) ?? throw new KeyNotFoundException($"Event {number} was cut.");
    public EventRecord? Find(long number) => number > Last ? null : number >= First ? Kept[(int)(number - First)] : Held.GetValueOrDefault(number);
    public History Add(EventRecord item) => this with { Kept = Kept.Add(item) };

    /// <summary>Counted from 0. The clock shows the first day as Day 1.</summary>
    public static long DayOf(SimTime time) => time.Minutes / SimTime.MinutesPerDay;
}
