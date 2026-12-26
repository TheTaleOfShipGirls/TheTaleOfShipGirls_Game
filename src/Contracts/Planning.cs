using System.Collections.Immutable;

namespace Maritime;

/// <summary>The figures of the planning rules. They are data. The marks are percentages of a station's reserve.</summary>
/// <param name="LowPercent">Below this mark a station needs fuel. Above 100.</param>
/// <param name="FillPercent">A convoy fills a station up to this mark with what lies above it in another. One below its reserve is filled up to its low mark with what lies above the low mark of another, if that is more.</param>
/// <param name="BeatPercent">A fleet attacks only with at least this percentage of the known defence.</param>
/// <param name="SightingDays">An older sighting does not count.</param>
/// <param name="StayDays">For an attacking fleet. At least two more than a landing takes, because a fleet arrives between two decisions.</param>
/// <param name="LandingDays">How long a landing takes.</param>
public sealed record PlanningRules(int LowPercent, int FillPercent, long LeastCargo, long MostCargo, int BeatPercent, int SightingDays, int StayDays,
    int LandingDays);

/// <summary>
/// All that a government, or one office of it, knows on one day. Nothing else is read. A day is a minute divided by 1,440,
/// rounded down, so the first is 0. What is not known is left out.
/// </summary>
/// <param name="Convoys">On the way, or ordered and not sailed yet.</param>
/// <param name="Holding">Its fleets that stay in waters its side holds.</param>
/// <param name="Landings">Under way.</param>
public sealed record Briefing(string Government, long Today, ImmutableArray<string> AtWarWith, ImmutableArray<OwnStation> Stations,
    ImmutableArray<OwnFleet> Fleets, ImmutableArray<ForeignStation> Foreign, ImmutableArray<Sighting> Seen,
    ImmutableArray<ConvoyInFlight> Convoys, ImmutableArray<AttackInFlight> Attacks,
    ImmutableArray<HoldingFleet> Holding, ImmutableArray<LandingInFlight> Landings);

/// <param name="Office">Gives the order for a convoy from here that has no escort.</param>
/// <param name="Fuel">Whole tonnes, like the reserve.</param>
/// <param name="Learned">The day the figures are from.</param>
public sealed record OwnStation(string Id, string Office, long Fuel, long Reserve, long Learned);

/// <param name="Office">Gives the orders of this fleet and its ships.</param>
public sealed record OwnFleet(string Id, string Office, ImmutableArray<OwnShip> Ships);

/// <param name="Station">Null at sea.</param>
/// <param name="EscortReach">Miles of one voyage, with the fuel she can get.</param>
/// <param name="AttackReach">Miles out, if she then stays for the days of the rules and comes back.</param>
/// <param name="IsFree">She has no order and is not in a battle.</param>
public sealed record OwnShip(string Id, string? Station, long Strength, int EscortReach, int AttackReach, bool CanEscort, bool IsFree);

/// <param name="Guns">The strength of the guns ashore. Null if it is not known. Old news counts like new.</param>
public sealed record ForeignStation(string Id, string Government, string Zone, long? Guns, long Learned);

/// <summary>A foreign ship where she was last seen.</summary>
public sealed record Sighting(string Id, string Government, string Zone, long Strength, long Learned);

/// <param name="HasSailed">If not, the fuel is still in the stock of the station it leaves.</param>
public sealed record ConvoyInFlight(string From, string To, long Fuel, bool HasSailed);
public sealed record AttackInFlight(string Fleet, string Station);

/// <summary>A fleet in a zone that its side holds, so no enemy guns there are unbeaten.</summary>
/// <param name="DaysLeft">Whole days of its stay, rounded down.</param>
public sealed record HoldingFleet(string Fleet, string Zone, long DaysLeft);
public sealed record LandingInFlight(string Station);

/// <param name="Codes">Empty if the briefing could be used. Otherwise there are no proposals.</param>
/// <param name="Proposals">In the order in which they should be given.</param>
public sealed record PlanningResult(ImmutableArray<string> Codes, ImmutableArray<Proposal> Proposals);

/// <summary>An order that an office should give. The campaign may still refuse it.</summary>
/// <param name="Office">Copied from the briefing.</param>
/// <param name="Reason">One line of plain English for a log or a replay. It names only what is in the briefing, and days as the clock shows them.</param>
public abstract record Proposal(string Office, string Reason);

/// <param name="Escort">Null if none there is free to go that far.</param>
public sealed record ProposeConvoy(string Office, string Reason, string From, string To, long Fuel, string? Escort) : Proposal(Office, Reason);

/// <summary>Send one ship back to the others of her fleet.</summary>
public sealed record ProposeReturn(string Office, string Reason, string Ship, string Station) : Proposal(Office, Reason);

/// <summary>Send a whole fleet to the waters of an enemy station.</summary>
/// <param name="Days">To stay there.</param>
public sealed record ProposeAttack(string Office, string Reason, string Fleet, string Station, int Days) : Proposal(Office, Reason);

/// <summary>Land at an enemy station from the zone that the fleet holds. The fleet stays there meanwhile.</summary>
public sealed record ProposeLanding(string Office, string Reason, string Fleet, string Station) : Proposal(Office, Reason);

/// <summary>Why a briefing cannot be used.</summary>
public static class PlanningCodes
{
    /// <summary>A part or a name is missing. Nothing else was checked.</summary>
    public const string Incomplete = "BRIEFING_INCOMPLETE";
    public const string DuplicateId = "DUPLICATE_ID";
    /// <summary>Not on the map. One that is on the map and not in the briefing is only not counted.</summary>
    public const string UnknownStation = "UNKNOWN_STATION";
    /// <summary>One that attacks or holds a zone and is not among the fleets.</summary>
    public const string UnknownFleet = "UNKNOWN_FLEET";
    /// <summary>One without ships holds a zone.</summary>
    public const string EmptyFleet = "EMPTY_FLEET";
    /// <summary>A convoy from a station to itself.</summary>
    public const string SameStation = "SAME_STATION";
    /// <summary>A line break or another control character, which would break the one line of a reason.</summary>
    public const string UnreadableName = "UNREADABLE_NAME";
    public const string LearnedLater = "LEARNED_LATER";
    public const string FigureRange = "FIGURE_RANGE";
    /// <summary>At war with itself, or its own station or ship among the foreign ones.</summary>
    public const string OwnGovernment = "OWN_GOVERNMENT";
}
