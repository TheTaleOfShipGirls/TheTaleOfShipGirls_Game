using System.Collections.Immutable;

namespace Maritime.Simulation.Economy;

/// <summary>A station lacks a good, or its works or yard wait for one. The code is that of the entry.</summary>
/// <param name="Since">The first day that closed with it.</param>
public sealed record Trouble(string Station, string Code, string Good, long Since);

/// <summary>The stocks at the end of a day, or at the start for day 0.</summary>
/// <param name="Jobs">Of the yards that build.</param>
public sealed record Closing(long Day, ImmutableSortedDictionary<StationId, ImmutableSortedDictionary<string, long>> Stock, ImmutableList<Trouble> Troubles, ImmutableSortedDictionary<StationId, YardJob> Jobs);

/// <summary>A station was ordered to keep back an amount of a good. It can be the same as before while an earlier change is still news.</summary>
/// <param name="Before">What it kept back until then.</param>
/// <param name="By">The office that decided it.</param>
public sealed record ReserveChange(string Station, string Good, long Time, long Before, string By);

/// <summary>A standing shipment was set or ended.</summary>
/// <param name="Before">Those of the same station until then.</param>
/// <param name="By">The office that decided it.</param>
public sealed record ShipmentChange(Shipment Set, long Time, Shipment[] Before, string By);

/// <summary>A standing shipment that sent less than it was set to after a day had closed.</summary>
/// <param name="Code">What an order for one unit more would have been refused with then.</param>
/// <param name="Amount">What it was set to. Null in a save from before this was written.</param>
/// <param name="Sent">Null if nothing sailed.</param>
public sealed record UnsentShipment(string From, string To, string Good, long Day, string Code, long? Amount = null, long? Sent = null);

/// <summary>What the days leave behind: which troubles are open, and the last closings for whoever has not heard of the present.</summary>
public sealed record Daybook
{
    /// <summary>In the order of station, code and good.</summary>
    public ImmutableList<Trouble> Troubles { get; init; } = [];

    /// <summary>Of the last closed day and the day before, oldest first. Empty where news take no time.</summary>
    public ImmutableList<Closing> Closings { get; init; } = [];

    /// <summary>Changes of what stations keep back, oldest first. The next change drops those whose news have arrived. Empty where news take no time.</summary>
    public ImmutableList<ReserveChange> ReserveChanges { get; init; } = [];

    /// <summary>Changes of standing shipments, kept in the same way.</summary>
    public ImmutableList<ShipmentChange> ShipmentChanges { get; init; } = [];

    /// <summary>
    /// Shipments that sent less than they were set to after the last close, by station and then in the order of their turns. Where news take time, those of
    /// the close before come first. No event says it, because a large world would have many each day.
    /// </summary>
    public ImmutableList<UnsentShipment> Unsent { get; init; } = [];

    /// <summary>
    /// The troubles after a day has closed, which of them are new with what was missing, and which are over. A station without
    /// the good for work does nothing, so its works and its yard go on waiting if they did.
    /// </summary>
    public (Daybook Next, ImmutableArray<(Trouble Trouble, long Missing)> Begun, ImmutableArray<Trouble> Ended) After(long day, IEnumerable<EconomyEntry> entries, string workGood)
    {
        var today = entries.Where(x => IsTrouble(x.Code)).ToDictionary(x => (x.Of, x.Code, x.Good!), x => x.Amount);
        var idle = today.Keys.Where(x => x.Code == EconomyCodes.Short && x.Item3 == workGood).Select(x => x.Of).ToHashSet(StringComparer.Ordinal);
        var stay = Troubles.Where(x => today.ContainsKey((x.Station, x.Code, x.Good)) || x.Code != EconomyCodes.Short && idle.Contains(x.Station)).ToList();
        var known = stay.Select(x => (x.Station, x.Code, x.Good)).ToHashSet();
        var begun = Sorted(today.Keys.Where(x => !known.Contains(x)).Select(x => new Trouble(x.Of, x.Code, x.Item3, day)));
        return (this with { Troubles = Sorted(stay.Concat(begun)) }, [.. begun.Select(x => (x, today[(x.Station, x.Code, x.Good)]))], [.. Troubles.Except(stay)]);
    }

    public Daybook With(Closing closing) => this with { Closings = [.. Closings.TakeLast(1), closing] };

    public bool IsInOrder => Troubles.SequenceEqual(Sorted(Troubles.Distinct()));

    public static bool IsTrouble(string code) => code is EconomyCodes.Short or EconomyCodes.WorksWaiting or EconomyCodes.YardWaiting;

    private static ImmutableList<Trouble> Sorted(IEnumerable<Trouble> troubles) => [.. troubles.OrderBy(x => x.Station, StringComparer.Ordinal)
        .ThenBy(x => x.Code, StringComparer.Ordinal).ThenBy(x => x.Good, StringComparer.Ordinal)];
}
