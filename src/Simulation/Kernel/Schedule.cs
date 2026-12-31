using System.Collections.Immutable;

namespace Maritime.Simulation.Kernel;

/// <summary>Order of work within one minute. The numbers are saved, so never reuse one. 1 to 6 were used up to format 5.</summary>
public enum Phase { Battle = 8, Completion = 10, Contact = 15, Loss = 20, DayEnd = 30, Command = 40, LateContact = 42, Shipment = 45, Deadline = 50, Planning = 60, Report = 70 }

public readonly record struct EventKey(SimTime Time, Phase Phase, string Source, long Sequence) : IComparable<EventKey>
{
    public int CompareTo(EventKey other)
    {
        var order = Time.CompareTo(other.Time);
        if (order == 0) order = ((int)Phase).CompareTo((int)other.Phase);
        if (order == 0) order = string.CompareOrdinal(Source, other.Source);
        return order != 0 ? order : Sequence.CompareTo(other.Sequence);
    }
}

/// <summary>The campaign's only clock and its future events. It knows nothing about their meaning.</summary>
public sealed record Schedule<T>
{
    private Schedule() { }

    public static Schedule<T> Empty { get; } = new();

    /// <summary>The last finished minute.</summary>
    public SimTime Now { get; private init; }
    public long LastSequence { get; private init; }
    public ImmutableSortedDictionary<EventKey, T> Pending { get; private init; } = ImmutableSortedDictionary<EventKey, T>.Empty;

    /// <summary>The event being handled, if any.</summary>
    private EventKey? Current { get; init; }

    /// <exception cref="InvalidDataException">The saved clock and events contradict each other.</exception>
    public static Schedule<T> Restore(SimTime now, long lastSequence, IEnumerable<KeyValuePair<EventKey, T>> pending)
    {
        var events = pending.ToImmutableSortedDictionary();
        if (now.Minutes < 0 || now > SimTime.Limit || lastSequence < 0
            || events.Keys.Any(key => key.Time <= now || !Enum.IsDefined(key.Phase) || key.Sequence < 1 || key.Sequence > lastSequence)
            || events.Keys.Select(key => key.Sequence).Distinct().Count() != events.Count)
            throw new InvalidDataException(SaveCodes.Invalid);
        return new() { Now = now, LastSequence = lastSequence, Pending = events };
    }

    public Schedule<T> Add(SimTime time, Phase phase, string source, T item)
    {
        var allowed = Current is { } current
            ? time > current.Time || (time == current.Time && phase > current.Phase)
            : time > Now;
        if (!allowed) throw new InvalidOperationException("An event must fall in a later phase or minute.");
        var key = new EventKey(time, phase, source, LastSequence + 1);
        return this with { LastSequence = key.Sequence, Pending = Pending.Add(key, item) };
    }

    /// <summary>Whether something waits for this phase of a minute that is being played. All that is due in it lies at the front.</summary>
    public bool Has(SimTime now, Phase phase) => Pending.Keys.TakeWhile(key => key.Time == now && key.Phase <= phase).Any(key => key.Phase == phase);

    /// <summary>Remove the one event equal to this item.</summary>
    public Schedule<T> Cancel(T item) => this with { Pending = Pending.Remove(Pending.Single(pair => Equals(pair.Value, item)).Key) };

    /// <summary>Give the one event equal to this item another time. It keeps its phase and source.</summary>
    public Schedule<T> Move(T item, SimTime time)
    {
        var key = Pending.Single(pair => Equals(pair.Value, item)).Key;
        return (this with { Pending = Pending.Remove(key) }).Add(time, key.Phase, key.Source, item);
    }

    /// <summary>Take the next event due by the limit.</summary>
    public (Schedule<T> Remaining, EventKey Key, T Item)? Take(SimTime limit)
    {
        if (Pending.IsEmpty) return null;
        var (key, item) = Pending.First();
        return key.Time > limit ? null : (this with { Current = key, Pending = Pending.Remove(key) }, key, item);
    }

    public Schedule<T> FinishAt(SimTime time)
    {
        if (time < Now || (!Pending.IsEmpty && Pending.First().Key.Time <= time))
            throw new InvalidOperationException("The clock cannot run backwards or skip events.");
        return this with { Now = time, Current = null };
    }
}
