using System.Collections.Immutable;

namespace Maritime.Simulation.Operations;

/// <summary>One event of a delay, and its minute.</summary>
internal sealed record DelayEvent(long Event, SimTime Time);

/// <summary>What an arrival, a delay or a judgement needs of the last sailing of a ship. The next sailing replaces it.</summary>
/// <param name="Departure">The number of its event.</param>
/// <param name="Facts">As recorded, without the fuel.</param>
/// <param name="Delay">The last one.</param>
internal sealed record Passage(string Ship, long Departure, string Order, Decider DecidedBy, EventFacts Facts, DelayEvent? Delay = null);

/// <summary>The same for a convoy, which sails once. Departure is that of its last ship.</summary>
/// <param name="Delays">All of them, one for each ship, oldest first.</param>
internal sealed record ConvoyPassage(string Convoy, long Departure, string Order, bool WasLeaderSilent, ImmutableArray<DelayEvent> Delays)
{
    public bool Equals(ConvoyPassage? other) => other is not null && Convoy == other.Convoy && Departure == other.Departure && Order == other.Order
        && WasLeaderSilent == other.WasLeaderSilent && Delays.SequenceEqual(other.Delays);
    public override int GetHashCode() => Departure.GetHashCode();
}

/// <summary>Carries the past forward, so that no rule searches the record for it. Empty for a v1 world.</summary>
internal sealed record Passages
{
    public ImmutableSortedDictionary<string, Passage> Ships { get; init; } = ImmutableSortedDictionary.Create<string, Passage>(StringComparer.Ordinal);
    public ImmutableSortedDictionary<string, ConvoyPassage> Convoys { get; init; } = ImmutableSortedDictionary.Create<string, ConvoyPassage>(StringComparer.Ordinal);

    public Passages With(Passage passage) => this with { Ships = Ships.SetItem(passage.Ship, passage) };
    public Passages With(ConvoyPassage passage) => this with { Convoys = Convoys.SetItem(passage.Convoy, passage) };

    public Passages Delayed(string convoy, string ship, long number, SimTime time) =>
        With(Ships[ship] with { Delay = new(number, time) }).With(Convoys[convoy] with { Delays = Convoys[convoy].Delays.Add(new(number, time)) });
}
