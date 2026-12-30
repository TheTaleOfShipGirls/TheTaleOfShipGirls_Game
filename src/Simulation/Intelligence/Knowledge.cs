using System.Collections.Immutable;

namespace Maritime.Simulation.Intelligence;

/// <summary>Who is told of an event. Holder is the person in a post or office at that minute.</summary>
internal sealed record Observer(string Id, string Reason, string? Holder = null);

/// <summary>One event that a reader learned of.</summary>
/// <param name="Number">Of the report, for this reader.</param>
/// <param name="Told">The minute in which the reader learned of it.</param>
/// <param name="IsLate">Learned as news, not at once. Within a minute, news come last.</param>
/// <param name="IsIssuer">Learned in the office that gave the order.</param>
/// <param name="IsLeader">Learned in a leader's office. Only there the fuel accounts are read.</param>
internal sealed record Known(long Number, long Event, SimTime Told, bool IsLate, string Reason, bool IsIssuer, bool IsLeader)
{
    /// <summary>1 for the office that gave the order, 2 for a leader's office, 4 for news.</summary>
    public int Flags => (IsIssuer ? 1 : 0) + (IsLeader ? 2 : 0) + (IsLate ? 4 : 0);

    /// <summary>When she learned of it follows from the event.</summary>
    /// <param name="delay">Of news, in minutes.</param>
    public static Known From(long number, long item, SimTime happened, string reason, int flags, long delay) =>
        new(number, item, (flags & 4) != 0 ? happened.Plus(delay) : happened, (flags & 4) != 0, reason, (flags & 1) != 0, (flags & 2) != 0);
}

/// <summary>News of an event that have not arrived yet.</summary>
/// <param name="Order">The order that the event belongs to or follows from.</param>
internal sealed record News(long Event, string? Order, ImmutableArray<Observer> Readers)
{
    public bool Equals(News? other) => other is not null && Event == other.Event && Order == other.Order && Readers.SequenceEqual(other.Readers);
    public override int GetHashCode() => Event.GetHashCode();
}

/// <param name="Known">In the order of learning.</param>
/// <param name="Count">Of all reports so far, those that were cut included.</param>
/// <param name="Silences">Orders that this reader knows to stand because the leader did not answer.</param>
internal sealed record Reader(string Id, long Count, ImmutableList<Known> Known, ImmutableSortedSet<string> Silences);

/// <summary>
/// Owner of who knows which event, and for what stated reason. A reader is a post, a leader's office or a person.
/// A person keeps what she learned in a post. What happened itself is not here. Empty for a v1 world.
/// </summary>
internal sealed record Knowledge
{
    private static readonly IComparer<Known> AsLearned = Comparer<Known>.Create((x, y) =>
        (x.Told, x.IsLate, x.Event).CompareTo((y.Told, y.IsLate, y.Event)));

    public ImmutableSortedDictionary<string, Reader> Readers { get; init; } = ImmutableSortedDictionary.Create<string, Reader>(StringComparer.Ordinal);

    /// <summary>By event.</summary>
    public ImmutableSortedDictionary<long, News> OnTheWay { get; init; } = ImmutableSortedDictionary<long, News>.Empty;

    public ImmutableList<Known> Of(string reader) => Readers.GetValueOrDefault(reader)?.Known ?? [];

    /// <param name="time">The minute of the event.</param>
    /// <param name="delay">Of news, in minutes.</param>
    public Known? Find(string reader, long item, SimTime time, long delay)
    {
        var known = Of(reader);
        var index = known.BinarySearch(new(0, item, time, false, "", false, false), AsLearned);
        if (index < 0) index = known.BinarySearch(new(0, item, time.Plus(delay), true, "", false, false), AsLearned);
        return index < 0 ? null : known[index];
    }

    /// <summary>
    /// Told twice of one event, a reader keeps the reason that says more, and she does not forget that an order was a silence.
    /// </summary>
    /// <param name="late">The minute in which news of it arrive, or null for those who hear at once. News of what a reader knows are no news.</param>
    /// <param name="issuer">The office whose order the event belongs to.</param>
    /// <param name="order">That order, or the one that led to the event.</param>
    public Knowledge Learn(long item, SimTime time, SimTime? late, string? issuer, string? order, IEnumerable<Observer> told, Predicate<string> isLeadersOffice)
    {
        var observers = told.DistinctBy(x => x.Id).ToList();
        var readers = Readers;
        foreach (var id in observers.SelectMany(x => new[] { x.Id, x.Holder }).OfType<string>().Distinct())
        {
            if (late is not null && Find(id, item, time, 0) is { } before)
            {
                // She read it in a post. The accounts come with the news to her as the leader.
                if (!before.IsLeader && observers.Exists(x => x.Holder == id && isLeadersOffice(x.Id)))
                    readers = readers.SetItem(id, readers[id] with { Known = readers[id].Known.Replace(before, before with { IsLeader = true }) });
                continue;
            }
            var through = observers.Where(x => x.Id == id).Concat(observers.Where(x => x.Holder == id)).ToList();
            var reason = through.Select(x => x.Reason).MinBy(x => x switch { Reasons.LeaderSilent => 0, Reasons.NotArrived => 2, _ => 1 })!;
            var (_, count, known, silences) = readers.GetValueOrDefault(id) ?? new(id, 0, [], ImmutableSortedSet.Create<string>(StringComparer.Ordinal));
            if (order is not null && reason == Reasons.LeaderSilent) silences = silences.Add(order);
            else if (order is not null && reason == Reasons.ByLeader && silences.Contains(order)) reason = Reasons.LeaderSilent;
            readers = readers.SetItem(id, new(id, count + 1, known.Add(new(count + 1, item, late ?? time, late is not null, reason,
                issuer is not null && through.Exists(x => x.Id == issuer), through.Exists(x => isLeadersOffice(x.Id)))), silences));
        }
        return this with { Readers = readers };
    }

    /// <summary>Only these are told of a silence. Everyone else hears that the leader decided, as for an instruction.</summary>
    public static IEnumerable<Observer> Discreet(IEnumerable<Observer> told, IReadOnlyCollection<string> aware) =>
        told.Select(x => x.Reason != Reasons.LeaderSilent || aware.Contains(x.Id) ? x : x with { Reason = Reasons.ByLeader });

    /// <summary>What a reader is shown of an event that she knows.</summary>
    /// <param name="isOfHers">Whether the stocks that the event tells of are those of her own government.</param>
    public static Report Show(Known known, EventKind kind, SimTime time, EventFacts facts, string? order, bool isOfHers) => new(
        known.Number, kind, time, known.Told, known.Reason, !known.IsLeader ? facts with { Fuel = null, FuelLeft = null, Left = null }
            // What her own ships took abroad is owed, so she may know it.
            : isOfHers ? facts : facts with { Fuel = kind == EventKind.Departed ? facts.Fuel : null, FuelLeft = null, Left = null },
        known.IsIssuer ? long.Parse(order![(order!.LastIndexOf('/') + 1)..], System.Globalization.CultureInfo.InvariantCulture) : null);

    /// <summary>Whether loaded knowledge fits the record: numbers in sequence, no reader nobody knows, and every silence from an event.</summary>
    /// <param name="isThere">Whether the event is kept or held.</param>
    /// <param name="orderOf">The order that an event belongs to or follows from.</param>
    /// <param name="orders">Those that something in the state carries, if days were cut. Then what showed a silence may be gone.</param>
    public bool Fits(Predicate<long> isThere, IReadOnlySet<string>? orders, Predicate<string> isReader, Predicate<string> isPerson, Predicate<string> isLeader, Predicate<string> isLeadersOffice, Func<long, (string? Order, string? Issuer)> orderOf) =>
        Readers.All(pair => isReader(pair.Key) && pair.Value.Count >= 1 && (orders is not null || pair.Value.Known.Count == pair.Value.Count)
            && pair.Value.Known.All(x => x.Number >= 1 && x.Number <= pair.Value.Count && isThere(x.Event))
            && pair.Value.Known.Zip(pair.Value.Known.Skip(1)).All(two => AsLearned.Compare(two.First, two.Second) < 0 && two.First.Number < two.Second.Number)
            && pair.Value.Known.Select(x => x.Event).Distinct().Count() == pair.Value.Known.Count
            // A person learns through her offices of that time, which are not kept. But a leader never changes.
            && pair.Value.Known.All(x => isPerson(pair.Key) ? (!x.IsIssuer || orderOf(x.Event).Issuer is not null) && (!x.IsLeader || isLeader(pair.Key))
                : x.IsIssuer == (orderOf(x.Event).Issuer == pair.Key) && x.IsLeader == isLeadersOffice(pair.Key))
            && pair.Value.Known.Where(x => x.Reason == Reasons.LeaderSilent).Select(x => orderOf(x.Event).Order).OfType<string>().ToHashSet() is var silent
            && (orders is null ? pair.Value.Silences.SetEquals(silent) : pair.Value.Silences.IsSupersetOf(silent) && pair.Value.Silences.IsSubsetOf(orders)));
}
