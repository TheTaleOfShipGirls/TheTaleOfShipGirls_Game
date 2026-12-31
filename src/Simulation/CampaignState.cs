using System.Collections.Immutable;
using Maritime.Simulation.Battle;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.People;

namespace Maritime.Simulation;

internal abstract record CampaignEvent;
/// <summary>All waiting orders act. There is one such event while any order waits.</summary>
internal sealed record OrdersDue : CampaignEvent;
internal sealed record EscortDue(EscortId Escort) : CampaignEvent;
internal sealed record ConvoyDue(ConvoyId Convoy) : CampaignEvent;
/// <summary>A battle goes on for a minute, or ends in it.</summary>
internal sealed record BattleDue(string Battle) : CampaignEvent;
/// <summary>Enemies who are in one zone meet. Never saved, because a minute always ends.</summary>
/// <param name="IsLate">After the orders of the minute, and not before them.</param>
internal sealed record ContactDue(bool IsLate) : CampaignEvent;
internal sealed record DisruptionDue(string Disruption) : CampaignEvent;
internal sealed record PromiseDue(string Promise) : CampaignEvent;
internal sealed record CommitmentDue(string Commitment) : CampaignEvent;
internal sealed record LetterDue(string Letter) : CampaignEvent;

/// <summary>A day of the economy closes.</summary>
internal sealed record DayDue : CampaignEvent;

/// <summary>Merchant ships land their cargo.</summary>
internal sealed record CargoDue(ConvoyId Cargo) : CampaignEvent;

/// <summary>The standing shipments of a new day sail, after the orders of its first minute. Never saved, because a minute always ends.</summary>
internal sealed record ShipmentsDue : CampaignEvent;

/// <summary>News of this event arrive.</summary>
internal sealed record NewsDue(long Event) : CampaignEvent;

/// <summary>People react at the end of the minute. Never saved, because a minute always ends.</summary>
internal sealed record PeopleDue : CampaignEvent;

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
    Stores Stores,
    /// <summary>Empty without an economy.</summary>
    Daybook Daybook,
    /// <summary>By fleet. A fleet without an entry has priority 0.</summary>
    ImmutableSortedDictionary<string, int> Priorities,
    /// <summary>Fleets whose convoys sail without asking the leader.</summary>
    ImmutableSortedSet<string> Delegated,
    /// <summary>Whose warships may use whose stations, and the fuel owed for it.</summary>
    Agreements Agreements,
    /// <summary>Disruptions that were started, whether or not they had an effect.</summary>
    ImmutableSortedSet<string> Disruptions,
    Posts Posts,
    Society Society,
    /// <summary>Without events in a v1 world.</summary>
    History Events,
    Passages Passages,
    /// <summary>Who was told of these events.</summary>
    Knowledge Knowledge,
    /// <summary>The dated orders of the scenario that were carried out.</summary>
    ImmutableSortedSet<string> Written,
    /// <summary>Those that have begun. Never saved, because the scenario and the clock say it.</summary>
    Wars Wars,
    /// <summary>Those that last. Null in a scenario without battles.</summary>
    Engagements? Battles,
    /// <summary>The hull points of guns ashore that a battle damaged, while an enemy is there. After that they are whole.</summary>
    ImmutableSortedDictionary<StationId, long> Guns,
    /// <summary>Which government holds a sea zone. One that nobody holds is not here.</summary>
    ImmutableSortedDictionary<string, string> Holders);
