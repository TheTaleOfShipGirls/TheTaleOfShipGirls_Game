using System.Collections.Immutable;

namespace Maritime.Simulation.Intelligence;

/// <summary>Who is told of an event. Holder is the person in a post or office at that minute.</summary>
internal sealed record Observer(string Id, string Reason, string? Holder = null);

/// <summary>One event that a reader learned of.</summary>
/// <param name="IsIssuer">Learned in the office that gave the order.</param>
/// <param name="IsLeader">Learned in a leader's office. Only there the fuel accounts are read.</param>
internal sealed record Known(long Event, string Reason, bool IsIssuer, bool IsLeader);

/// <param name="Known">Oldest first.</param>
/// <param name="Silences">Orders that this reader knows to stand because the leader did not answer.</param>
internal sealed record Reader(string Id, ImmutableList<Known> Known, ImmutableSortedSet<string> Silences);

/// <summary>
/// Owner of who knows which event, and for what stated reason. A reader is a post, a leader's office or a person.
/// A person keeps what she learned in a post. What happened itself is not here. Empty for a v1 world.
/// </summary>
internal sealed record Knowledge
{
    private static readonly IComparer<Known> ByEvent = Comparer<Known>.Create((x, y) => x.Event.CompareTo(y.Event));

    public ImmutableSortedDictionary<string, Reader> Readers { get; init; } = ImmutableSortedDictionary.Create<string, Reader>(StringComparer.Ordinal);

    public ImmutableList<Known> Of(string reader) => Readers.GetValueOrDefault(reader)?.Known ?? [];

    public bool Knows(string reader, long item) => Find(reader, item) is not null;

    public Known? Find(string reader, long item)
    {
        var known = Of(reader);
        var index = known.BinarySearch(new(item, "", false, false), ByEvent);
        return index < 0 ? null : known[index];
    }

    /// <summary>
    /// Told twice of one event, a reader keeps the reason that says more, and she does not forget that an order was a silence.
    /// </summary>
    /// <param name="issuer">The office whose order the event belongs to.</param>
    /// <param name="order">That order, or the one that led to the event.</param>
    public Knowledge Learn(long item, string? issuer, string? order, IEnumerable<Observer> told, Predicate<string> isLeadersOffice)
    {
        var observers = told.DistinctBy(x => x.Id).ToList();
        var readers = Readers;
        foreach (var id in observers.SelectMany(x => new[] { x.Id, x.Holder }).OfType<string>().Distinct())
        {
            var through = observers.Where(x => x.Id == id).Concat(observers.Where(x => x.Holder == id)).ToList();
            var reason = through.Select(x => x.Reason).MinBy(x => x switch { Reasons.LeaderSilent => 0, Reasons.NotArrived => 2, _ => 1 })!;
            var (_, known, silences) = readers.GetValueOrDefault(id) ?? new(id, [], ImmutableSortedSet.Create<string>(StringComparer.Ordinal));
            if (order is not null && reason == Reasons.LeaderSilent) silences = silences.Add(order);
            else if (order is not null && reason == Reasons.ByLeader && silences.Contains(order)) reason = Reasons.LeaderSilent;
            readers = readers.SetItem(id, new(id, known.Add(new(item, reason,
                issuer is not null && through.Exists(x => x.Id == issuer), through.Exists(x => isLeadersOffice(x.Id)))), silences));
        }
        return this with { Readers = readers };
    }

    /// <summary>Only these are told of a silence. Everyone else hears that the leader decided, as for an instruction.</summary>
    public static IEnumerable<Observer> Discreet(IEnumerable<Observer> told, IReadOnlyCollection<string> aware) =>
        told.Select(x => x.Reason != Reasons.LeaderSilent || aware.Contains(x.Id) ? x : x with { Reason = Reasons.ByLeader });

    /// <summary>What a reader is shown of an event that she knows.</summary>
    public static Report Show(long number, Known known, EventKind kind, SimTime time, EventFacts facts, string? order) => new(
        number, kind, time, known.Reason, known.IsLeader ? facts : facts with { Fuel = null, FuelLeft = null },
        known.IsIssuer ? long.Parse(order![(order!.LastIndexOf('/') + 1)..], System.Globalization.CultureInfo.InvariantCulture) : null);

    /// <summary>Whether loaded knowledge fits the record: numbers in sequence, no reader nobody knows, and every silence from an event.</summary>
    /// <param name="orderOf">The order that an event belongs to or follows from.</param>
    public bool Fits(long last, Predicate<string> isReader, Predicate<string> isPerson, Predicate<string> isLeader, Predicate<string> isLeadersOffice, Func<long, (string? Order, string? Issuer)> orderOf) =>
        Readers.All(pair => isReader(pair.Key) && !pair.Value.Known.IsEmpty
            && pair.Value.Known[0].Event >= 1 && pair.Value.Known[^1].Event <= last
            && pair.Value.Known.Zip(pair.Value.Known.Skip(1)).All(two => two.First.Event < two.Second.Event)
            // A person learns through her offices of that time, which are not kept. But a leader never changes.
            && pair.Value.Known.All(x => isPerson(pair.Key) ? (!x.IsIssuer || orderOf(x.Event).Issuer is not null) && (!x.IsLeader || isLeader(pair.Key))
                : x.IsIssuer == (orderOf(x.Event).Issuer == pair.Key) && x.IsLeader == isLeadersOffice(pair.Key))
            && pair.Value.Silences.SetEquals(pair.Value.Known.Where(x => x.Reason == Reasons.LeaderSilent).Select(x => orderOf(x.Event).Order).OfType<string>()));
}
