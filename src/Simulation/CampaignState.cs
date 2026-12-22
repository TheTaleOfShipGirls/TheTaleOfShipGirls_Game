using System.Collections.Immutable;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;

namespace Maritime.Simulation;

internal abstract record CampaignEvent;
internal sealed record OrderDue(Order Order) : CampaignEvent;
internal sealed record EscortDue(EscortId Escort) : CampaignEvent;

/// <summary>Everything that changes during play. Replaced as a whole, never edited.</summary>
internal sealed record CampaignState(
    Schedule<CampaignEvent> Schedule,
    RandomStreams Random,
    Fleet Fleet,
    ImmutableSortedDictionary<string, Order> LastOrders,
    ImmutableList<CampaignEntry> Log);
