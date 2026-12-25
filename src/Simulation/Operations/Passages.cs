using System.Collections.Immutable;

namespace Maritime.Simulation.Operations;

/// <summary>What an arrival, a delay or a judgement needs of the last sailing of a ship. The next sailing replaces it.</summary>
/// <param name="Departure">The number of its event. So is Delay.</param>
/// <param name="Facts">As recorded, without the fuel.</param>
internal sealed record Passage(string Ship, long Departure, string Order, Decider DecidedBy, EventFacts Facts, long? Delay = null);

/// <summary>The same for a convoy, which sails once. Departure is that of its last ship.</summary>
internal sealed record ConvoyPassage(string Convoy, long Departure, string Order, bool WasLeaderSilent, long? Delay = null);

/// <summary>Carries the past forward, so that no rule searches the record for it. Empty for a v1 world.</summary>
internal sealed record Passages
{
    public ImmutableSortedDictionary<string, Passage> Ships { get; init; } = ImmutableSortedDictionary.Create<string, Passage>(StringComparer.Ordinal);
    public ImmutableSortedDictionary<string, ConvoyPassage> Convoys { get; init; } = ImmutableSortedDictionary.Create<string, ConvoyPassage>(StringComparer.Ordinal);

    public Passages With(Passage passage) => this with { Ships = Ships.SetItem(passage.Ship, passage) };
    public Passages With(ConvoyPassage passage) => this with { Convoys = Convoys.SetItem(passage.Convoy, passage) };

    public Passages Delayed(string convoy, string ship, long number) =>
        With(Ships[ship] with { Delay = number }).With(Convoys[convoy] with { Delay = number });
}
