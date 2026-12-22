using System.Collections.Immutable;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.Supply;

namespace Maritime.Simulation;

internal abstract record CampaignEvent;
/// <summary>All waiting orders act. There is one such event while any order waits.</summary>
internal sealed record OrdersDue : CampaignEvent;
internal sealed record EscortDue(EscortId Escort) : CampaignEvent;
internal sealed record ConvoyDue(ConvoyId Convoy) : CampaignEvent;
internal sealed record DisruptionDue(string Disruption) : CampaignEvent;

/// <summary>Everything that changes during play. Replaced as a whole, never edited.</summary>
internal sealed record CampaignState(
    Schedule<CampaignEvent> Schedule,
    RandomStreams Random,
    Fleet Fleet,
    ImmutableSortedDictionary<string, Order> LastOrders,
    ImmutableList<CampaignEntry> Log,
    /// <summary>In the sequence they were given.</summary>
    ImmutableList<Order> Waiting,
    Convoys Convoys,
    FuelStores Fuel,
    /// <summary>By fleet. A fleet without an entry has priority 0.</summary>
    ImmutableSortedDictionary<string, int> Priorities,
    /// <summary>Disruptions that were started, whether or not they had an effect.</summary>
    ImmutableSortedSet<string> Disruptions);
