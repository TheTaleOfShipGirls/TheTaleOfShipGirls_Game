using System.Collections.Immutable;

namespace Maritime;

/// <summary>Whole minutes since the campaign began. A minute shown by the clock is finished.</summary>
public readonly record struct SimTime(long Minutes) : IComparable<SimTime>
{
    public const long MinutesPerDay = 1440;

    /// <summary>About 1.9 million years. Keeps every sum far from overflow.</summary>
    public static SimTime Limit { get; } = new(1_000_000_000_000);

    public SimTime Plus(long minutes) => new(checked(Minutes + minutes));
    public int CompareTo(SimTime other) => Minutes.CompareTo(other.Minutes);
    public static bool operator <(SimTime left, SimTime right) => left.Minutes < right.Minutes;
    public static bool operator >(SimTime left, SimTime right) => left.Minutes > right.Minutes;
    public static bool operator <=(SimTime left, SimTime right) => left.Minutes <= right.Minutes;
    public static bool operator >=(SimTime left, SimTime right) => left.Minutes >= right.Minutes;
    public override string ToString() => $"Day {Minutes / 1440 + 1} {Minutes / 60 % 24:D2}:{Minutes % 60:D2}";
}

public readonly record struct StationId(string Value) : IComparable<StationId>
{
    public int CompareTo(StationId other) => string.CompareOrdinal(Value, other.Value);
    public override string ToString() => Value;
}

public readonly record struct EscortId(string Value) : IComparable<EscortId>
{
    public int CompareTo(EscortId other) => string.CompareOrdinal(Value, other.Value);
    public override string ToString() => Value;
}

public readonly record struct ConvoyId(string Value) : IComparable<ConvoyId>
{
    public int CompareTo(ConvoyId other) => string.CompareOrdinal(Value, other.Value);
    public override string ToString() => Value;
}

public readonly record struct FleetId(string Value) : IComparable<FleetId>
{
    public int CompareTo(FleetId other) => string.CompareOrdinal(Value, other.Value);
    public override string ToString() => Value;
}

public abstract record Command;
public sealed record DispatchEscort(EscortId Escort, StationId Destination) : Command;

/// <summary>Send a convoy with exactly these escorts. Their sequence does not matter.</summary>
public sealed record SailConvoy : Command
{
    public SailConvoy(ConvoyId convoy, IEnumerable<EscortId> escorts) => (Convoy, Escorts) = (convoy, [.. escorts.Order()]);

    public ConvoyId Convoy { get; }
    public ImmutableArray<EscortId> Escorts { get; }

    public bool Equals(SailConvoy? other) => other is not null && Convoy == other.Convoy && Escorts.SequenceEqual(other.Escorts);
    public override int GetHashCode() => Convoy.GetHashCode();
}

/// <summary>Send all ships of a fleet that lie in one station to another. They sail together, as fast as the slowest.</summary>
public sealed record MoveFleet(FleetId Fleet, StationId From, StationId To) : Command;

/// <summary>Send all ships of a fleet that lie in one station to lie in the waters of a station, and then home again. They sail together.</summary>
/// <param name="From">Where they lie, and where they come back to.</param>
/// <param name="Waters">Those of this station. It can be From, and the station of anyone, because they do not dock there.</param>
/// <param name="Days">Whole days there, from 1 to 365. The first is the one after they arrive.</param>
public sealed record StayAt(FleetId Fleet, StationId From, StationId Waters, int Days) : Command;

/// <summary>End the stay of all ships of a fleet in these waters. Whoever is still on the way there turns round when she arrives.</summary>
public sealed record RecallFleet(FleetId Fleet, StationId Waters) : Command;

/// <summary>Fuel the station keeps back from departing ships, in whole tonnes.</summary>
public sealed record SetFuelReserve(StationId Station, int Tonnes) : Command;

/// <summary>Keep back an amount of any good. For what ships burn it is the same order as <see cref="SetFuelReserve"/>.</summary>
public sealed record SetReserve(StationId Station, string Good, long Amount) : Command;

/// <summary>Begin a hull in the yard of a station. The yard takes its material day by day.</summary>
/// <param name="Hull">The class.</param>
/// <param name="Fleet">The one that she will join.</param>
public sealed record LayDownHull(StationId Station, string Hull, FleetId Fleet) : Command;

/// <summary>Begin the one project of a government.</summary>
/// <param name="Station">It receives what the project yields.</param>
public sealed record BeginProject(StationId Station) : Command;

/// <summary>Send goods to another station with merchant ships. No escort goes with them.</summary>
public sealed record SendCargo(StationId From, StationId To, GoodAmounts Goods) : Command;

/// <summary>Send this much of a good to another station in the first minute of every day, or what there is of it. A new amount replaces the old one.</summary>
/// <param name="Amount">0 ends it.</param>
public sealed record SetShipment(StationId From, StationId To, string Good, long Amount) : Command;

/// <summary>A higher number goes first when fleets of one government want the same fuel. The default is 0.</summary>
public sealed record SetFleetPriority(FleetId Fleet, int Priority) : Command;

/// <summary>Let the warships of another government use all stations of one's own and take fuel there, or no longer.</summary>
public sealed record SetAccess(string Guest, bool IsAllowed) : Command;

/// <summary>For the record only. No rule may read it.</summary>
public enum Decider { Unstated, Player, Ai }

/// <summary>
/// Each issuer numbers its orders 1, 2, 3 and so on. In a v2 world the issuer is an office: a post, or
/// "leader:" and a government.
/// </summary>
public sealed record Order(string Issuer, long Number, Command Command)
{
    /// <summary>The leader's office, if the leader told this post to give the order.</summary>
    public string? InstructedBy { get; init; }

    /// <summary>The leader's office, if the leader was asked, gave no instruction in time, and this is the declared default.</summary>
    public string? AskedLeader { get; init; }

    /// <summary>The office whose choice this order is.</summary>
    public string DecidingOffice => InstructedBy ?? AskedLeader ?? Issuer;
    public Decider DecidedBy { get; init; }
}

/// <summary>Whether an order was queued. A queued order can still be refused when it takes effect.</summary>
public readonly record struct Submission(string? Rejection)
{
    public bool IsQueued => Rejection is null;
}

public static class OrderCodes
{
    public const string Issuer = "ORDER_ISSUER";
    public const string Command = "ORDER_COMMAND";
    public const string Text = "ORDER_TEXT";
    public const string Instruction = "ORDER_INSTRUCTION";
    public const string Amount = "ORDER_AMOUNT";
    public const string Duplicate = "ORDER_DUPLICATE";
    public const string Conflict = "ORDER_CONFLICT";
    public const string Stale = "ORDER_STALE";
    public const string Gap = "ORDER_GAP";
    public const string UnknownEscort = "UNKNOWN_ESCORT";
    public const string UnknownStation = "UNKNOWN_STATION";
    public const string UnderWay = "ESCORT_UNDER_WAY";
    public const string AlreadyThere = "ALREADY_THERE";
    public const string NoRoute = "NO_ROUTE";
    public const string NotAuthorized = "NOT_AUTHORIZED";
    public const string UnknownConvoy = "UNKNOWN_CONVOY";
    public const string UnknownFleet = "UNKNOWN_FLEET";
    public const string UnknownGovernment = "UNKNOWN_GOVERNMENT";
    public const string OwnGovernment = "OWN_GOVERNMENT";
    public const string UnknownDisruption = "UNKNOWN_DISRUPTION";
    public const string DisruptionUsed = "DISRUPTION_USED";
    public const string ConvoySailed = "CONVOY_SAILED";
    public const string ConvoyEscorts = "CONVOY_ESCORTS";
    public const string NoShips = "NO_SHIPS";
    public const string NotStaying = "NOT_STAYING";
    /// <summary>Nobody can be called back from a battle.</summary>
    public const string InBattle = "IN_BATTLE";
    public const string Committed = "SHIP_COMMITTED";
    public const string Elsewhere = "ESCORT_ELSEWHERE";
    public const string FuelReserve = "FUEL_RESERVE";
    public const string ForeignDestination = "FOREIGN_DESTINATION";
    /// <summary>The two governments are at war.</summary>
    public const string AtWar = "AT_WAR";
    /// <summary>She lies in a port that became an enemy's, and no way leads from there to a station of her own government.</summary>
    public const string NoStation = "NO_STATION";
    public const string Vacant = "OFFICE_VACANT";
    public const string UnknownOfficer = "UNKNOWN_OFFICER";
    public const string UnknownPost = "UNKNOWN_POST";
    public const string UnknownLetter = "UNKNOWN_LETTER";
    public const string NotAnOfficer = "NOT_AN_OFFICER";
    public const string AlreadyAppointed = "ALREADY_APPOINTED";
    public const string AlreadyAnswered = "ALREADY_ANSWERED";
    public const string Expired = "EXPIRED";
}

public abstract record CampaignEntry(SimTime Time);
public sealed record OrderCarriedOut(SimTime Time, Order Order) : CampaignEntry(Time);
public sealed record OrderRefused(SimTime Time, Order Order, string Code) : CampaignEntry(Time);

/// <summary>Another order of the same office on the same subject acted instead.</summary>
public sealed record OrderReplaced(SimTime Time, Order Order, long By) : CampaignEntry(Time);

/// <summary>Only in worlds that track fuel.</summary>
/// <param name="Waters">Where she will lie before she comes back. Then From and To are the same.</param>
public sealed record EscortDeparted(SimTime Time, EscortId Escort, StationId From, StationId To, SimTime Planned,
    long Fuel, ConvoyId? Convoy, StationId? Waters = null) : CampaignEntry(Time);
public sealed record ConvoyDelayed(SimTime Time, ConvoyId Convoy, string Disruption, SimTime Arrives) : CampaignEntry(Time);

/// <summary>The convoy was not at sea.</summary>
public sealed record DisruptionIgnored(SimTime Time, string Disruption) : CampaignEntry(Time);

/// <summary>Fleets of equal priority wanted the same fuel. They act in this sequence.</summary>
public sealed record LotsDrawn(SimTime Time, ImmutableArray<string> Offices) : CampaignEntry(Time)
{
    public bool Equals(LotsDrawn? other) => other is not null && Time == other.Time && Offices.SequenceEqual(other.Offices);
    public override int GetHashCode() => Time.GetHashCode();
}
public sealed record EscortArrived(SimTime Time, EscortId Escort, StationId Station) : CampaignEntry(Time);

/// <param name="Stay">Only for a fleet that was ordered to stay in some waters. It comes back to where it sailed from.</param>
public sealed record VoyageView(StationId From, StationId To, SimTime Departed, SimTime Arrives, StayView? Stay = null);

/// <param name="Waters">Those of this station.</param>
/// <param name="There">When she is there.</param>
/// <param name="Leaves">When she sails home. The same minute if she was called back on her way there.</param>
public sealed record StayView(StationId Waters, SimTime There, SimTime Leaves);

/// <summary>Exactly one of Station and Voyage is present.</summary>
public sealed record EscortView(EscortId Id, StationId? Station, VoyageView? Voyage);

/// <summary>What an office knows of a ship of its government, wherever she is.</summary>
/// <param name="Hull">The class of a ship that a yard finished in play. Null for one of the scenario, and so are the next two.</param>
/// <param name="BuiltAt">The yard's station.</param>
/// <param name="Day">The day whose close finished her.</param>
/// <param name="Class">What she is in a battle. Null if the scenario does not say.</param>
/// <param name="Name">For a ship that a yard finished, the next one on her government's list. Null once they have run out, and for a ship of the scenario, whose name is in its table.</param>
/// <param name="HullPoints">What she has left, as far as the office has heard. Null in a scenario without battles, and so is the next.</param>
/// <param name="MostHullPoints">Undamaged.</param>
public sealed record ShipReading(EscortId Id, FleetId Fleet, int SpeedKnots, int BurnMilliPerNm, string? Hull = null, StationId? BuiltAt = null, long? Day = null, string? Class = null, string? Name = null,
    long? HullPoints = null, long? MostHullPoints = null);

/// <summary>What it would take to move a fleet, for all that an office has heard.</summary>
/// <param name="Ships">Those of the fleet that would sail: all that lie there.</param>
/// <param name="Offers">One for each other station, the nearest first. Empty if no ship lies there.</param>
public sealed record FleetMoves(IReadOnlyList<EscortId> Ships, IReadOnlyList<MoveOffer> Offers);

/// <summary>What it would take to send a fleet or a cargo to one station.</summary>
/// <param name="Way">The way there, or null if no route leads there.</param>
/// <param name="Refusal">The code that would refuse the order, or null.</param>
/// <param name="IsReturnUnsure">The station belongs to another government, so nobody can say what fuel the ships would find there for their way home. Never set for cargo.</param>
public sealed record MoveOffer(StationId To, MoveWay? Way, string? Refusal, bool IsReturnUnsure = false);

/// <param name="Past">The stations between, in their order. They are passed without a stop.</param>
/// <param name="Fuel">For the whole way and all ships together, in whole tonnes. All of it is taken when they sail.</param>
/// <param name="FuelLeft">What the station then has, without fuel that sails as cargo, or would be short of if this is below 0. Null in a port of another government, which does not tell what it has.</param>
public sealed record MoveWay(IReadOnlyList<StationId> Past, int Miles, long Minutes, long Fuel, long? FuelLeft);

/// <summary>What it would take to let a fleet stay in some waters, for all that an office has heard.</summary>
/// <param name="Ships">Those of the fleet that would sail: all that lie there.</param>
/// <param name="Plan">Null if no ship lies there, no route leads to the waters or the number of days is not allowed.</param>
/// <param name="Refusal">The code that would refuse the order, or null.</param>
public sealed record StayOffer(IReadOnlyList<EscortId> Ships, StayPlan? Plan, string? Refusal);

/// <param name="Home">When they are back.</param>
/// <param name="Fuel">For the way there, the days, one day more and the way home, for all ships together. All of it is taken when they sail.</param>
/// <param name="FuelLeft">As for <see cref="MoveWay"/>.</param>
public sealed record StayPlan(SimTime There, SimTime Leaves, SimTime Home, long Fuel, long? FuelLeft);

/// <summary>How a government stands with another one about the stations of both, for all that its leader's office has heard.</summary>
/// <param name="AdmitsOurs">Whether our warships may use its stations.</param>
/// <param name="AdmitsTheirs">Whether its warships may use ours.</param>
/// <param name="WeOwe">The fuel that our warships took there, in whole tonnes.</param>
/// <param name="TheyOwe">The fuel that its warships took from us.</param>
public sealed record AccessReading(string Government, bool AdmitsOurs, bool AdmitsTheirs, long WeOwe, long TheyOwe);

/// <param name="SinceDay">The first day of the war, as the clock shows it.</param>
public sealed record EnemyReading(string Government, long SinceDay);

/// <summary>A sea zone, for all that an office has heard.</summary>
/// <param name="Stations">Whoever holds them.</param>
/// <param name="Holder">Null if nobody holds it, and if the office has heard nothing.</param>
/// <param name="Since">When that came to be. Null if the office has never heard who holds it: then it is not known.</param>
public sealed record ZoneReading(string Zone, IReadOnlyList<StationId> Stations, string? Holder, SimTime? Since);

/// <summary>The way that a voyage takes from one station to another.</summary>
/// <param name="Past">The stations between, in their order. Empty for a direct route.</param>
public sealed record WayReading(IReadOnlyList<StationId> Past, int Miles);

public sealed record StationView(StationId Id, long Fuel, long Reserve);

/// <summary>Plan is the fleet's own plan. Escorts are the ships that sailed, or the plan before. Departed and later values are null until the convoy sails. The planned arrival never changes.</summary>
public sealed record ConvoyView(ConvoyId Id, StationId From, StationId To, IReadOnlyList<EscortId> Escorts,
    IReadOnlyList<EscortId> Plan, SimTime? Departed, SimTime? Planned, SimTime? Arrives);

/// <summary>Stations and convoys are empty in a v1 world.</summary>
public sealed record CampaignView(
    SimTime Now,
    IReadOnlyList<EscortView> Escorts,
    IReadOnlyList<Order> Pending,
    IReadOnlyList<CampaignEntry> Log,
    IReadOnlyList<StationView> Stations,
    IReadOnlyList<ConvoyView> Convoys,
    PeopleView People,
    IReadOnlyList<FleetId> DelegatedFleets,
    HistoryView History);

/// <summary>How much of the record is kept, and what is remembered of the days that are not.</summary>
/// <param name="FromDay">The first day that is kept, as the clock shows it. Null if nothing was cut.</param>
/// <param name="Period">The days that a scenario keeps.</param>
/// <param name="IsShorter">Fewer days than that are kept, because there were too many records.</param>
/// <param name="Refused">Orders refused on days that were cut, by the office that decided them.</param>
/// <param name="ConvoyOrders">Oldest first, for each convoy and deciding office the order that sailed it before the days that are kept, or else the last one that was refused.</param>
public sealed record HistoryView(long? FromDay, long Period, bool IsShorter, IReadOnlyDictionary<string, long> Refused, IReadOnlyList<CampaignEntry> ConvoyOrders);
