namespace Maritime;

/// <summary>Give an officer a post. She takes it once she is present.</summary>
public sealed record AppointOfficer(string Officer, string Post) : Command;

/// <summary>
/// Who answers for the convoys of a fleet. Limited, the default: the leader is asked before one sails, and silence is a
/// choice. Delegated: the fleet's plan is its own order.
/// </summary>
public sealed record SetFleetDelegation(FleetId Fleet, bool IsDelegated) : Command;

/// <summary>Given by the person the letter is addressed to, not by an office.</summary>
public sealed record AnswerLetter(string Letter, LetterAnswer Answer) : Command;

/// <summary>NoReply is the declared default. It is applied at the deadline and cannot be ordered.</summary>
public enum LetterAnswer
{
    NoReply,
    Explain,
    Promise,
    /// <summary>She who wrote it was lost before an answer. Nobody chose it.</summary>
    Lapsed
}
public enum CommitmentKind { Meeting, Voyage }
public enum Outcome
{
    Open,
    Kept,
    PartlyKept,
    Missed,
    /// <summary>She to whom it was made was lost before it fell due. Nobody judges it.</summary>
    Lapsed
}

/// <summary>Compared with the start of the campaign. The number behind it is internal.</summary>
public enum Standing { Cooler, Unchanged, Warmer }

/// <summary>An officer who could take a post.</summary>
/// <param name="Fit">In tenths of a point.</param>
/// <param name="Change">What she would change in this post, in hundredths of a percent: 400 is 4 % more loading for a station, or 4 % less fuel for a fleet.</param>
/// <param name="Loading">The tonnes of cargo that could leave the station in a day with her. Null for a fleet and for a station without merchant ships.</param>
public sealed record Candidate(string Officer, Abilities Abilities, int Fit, int Change = 0, long? Loading = null)
{
    /// <summary>Less than a point apart, there is little to choose.</summary>
    public bool IsCloseTo(Candidate other) => Math.Abs(Fit - other.Fit) < 10;
}

public sealed record PostView(string Id, string? Holder, string? Appointed);

/// <summary>The maker is at fault if their order, or their silence, broke the commitment.</summary>
public sealed record CommitmentView(string Id, CommitmentKind Kind, string By, string To, string? Station, SimTime Due,
    Outcome Outcome, bool IsMakersFault, bool IsSettled);

/// <summary>Answer is null while the letter is open. Default is applied at ReplyBy.</summary>
public sealed record LetterView(string Id, string From, string To, string Commitment, CommitmentKind Offer,
    SimTime Sent, SimTime ReplyBy, LetterAnswer? Answer)
{
    public LetterAnswer Default => LetterAnswer.NoReply;
}

public sealed record PromiseView(string Id, string Convoy, string By, string To, int Asked, SimTime Deadline, Outcome Outcome, int Supplied);
public sealed record StandingView(string From, string To, Standing Standing);

/// <summary>Empty in a v1 world.</summary>
public sealed record PeopleView(
    IReadOnlyList<PostView> Posts,
    IReadOnlyList<CommitmentView> Commitments,
    IReadOnlyList<LetterView> Letters,
    IReadOnlyList<PromiseView> Promises,
    IReadOnlyList<StandingView> Standings);

/// <summary>How an open commitment or convoy promise would end, by planned times alone.</summary>
public sealed record Forecast(string Id, Outcome Outcome, bool IsLeadersFault);

public enum EventKind
{
    /// <summary>A convoy sails with other escorts than planned. The outcome says how for this ship.</summary>
    Assigned,
    Departed,
    Arrived,
    Delayed,
    Refused,
    Replaced,
    /// <summary>Never known to anyone.</summary>
    Interrupted,
    Appointed,
    TookPost,
    PromiseJudged,
    CommitmentJudged,
    LetterSent,
    LetterClosed,
    /// <summary>Someone else is appointed before she took the post.</summary>
    Overtaken,
    /// <summary>A station begins to lack a good, or its works or yard to wait for one. The reason says which.</summary>
    ShortageBegan,
    ShortageEnded,
    /// <summary>The subject is the class of the hull.</summary>
    HullLaidDown,
    HullFinished,
    ProjectBegun,
    ProjectEnded,
    /// <summary>The subject is the name of the cargo.</summary>
    CargoSailed,
    CargoArrived,
    /// <summary>A government lets the warships of another one use its stations, or no longer. The subject is the other one.</summary>
    AccessGranted,
    AccessEnded,
    /// <summary>A ship is in the waters where she was ordered to stay.</summary>
    StayBegan,
    /// <summary>Her days there are over, and she sails home.</summary>
    StayEnded,
    /// <summary>Her stay was ended by an order. Planned says when she is home.</summary>
    Recalled,
    /// <summary>Two governments are at war from this minute on: the subject, and the one it is against.</summary>
    WarBegan,
    /// <summary>Enemies have met in a sea zone. Each side has one of its own, with the classes that it sees.</summary>
    BattleBegan,
    /// <summary>How it ended, as far as this side can tell. With the classes of the enemy ships that it saw sink.</summary>
    BattleEnded,
    /// <summary>What a ship has left after a battle. Planned and Until are other ones than before if she sails home for it.</summary>
    ShipReported,
    /// <summary>A ship was sunk, and the officer aboard was lost with her.</summary>
    ShipSunk,
    /// <summary>What the guns of a station have left after a battle. With 0 they are silent.</summary>
    GunsReported,
    /// <summary>Enemy warships have come to the waters of a sea zone. The subject is the side that sees them, with their classes.</summary>
    EnemySeen,
    /// <summary>Another government holds a sea zone from this minute on: the subject, or nobody. Against is the one that held it before.</summary>
    ZoneHeld
}

/// <summary>The stated reason. It can differ between observers of one event.</summary>
public static class Reasons
{
    public const string ByLeader = "ORDERED_BY_LEADER";
    /// <summary>The leader was asked and did not answer, so the default order stood. Only the leader and the office that asked read it.</summary>
    public const string LeaderSilent = "LEADER_SILENT";
    public const string ByOffice = "ORDERED_BY_OFFICE";
    public const string ConvoySailed = "CONVOY_SAILED";
    public const string ShipSailed = "SHIP_SAILED";
    public const string CargoSailed = "CARGO_SAILED";
    public const string Shipment = "STANDING_SHIPMENT";
    public const string InTime = "ARRIVED_IN_TIME";
    public const string DelayedAtSea = "DELAYED_AT_SEA";
    public const string RouteInterrupted = "ROUTE_INTERRUPTED";
    public const string DaysOver = "DAYS_OVER";
    public const string NotSailed = "NOT_SAILED";
    public const string NotArrived = "NOT_ARRIVED";
    public const string NewerOrder = "NEWER_ORDER";
    public const string BothPresent = "BOTH_PRESENT";
    public const string SailedInConvoy = "SAILED_IN_CONVOY";
    public const string WarBegan = "WAR_BEGAN";
    /// <summary>Whoever was there, and the offices of the fleets and stations that fought.</summary>
    public const string InBattle = "IN_BATTLE";
    public const string NoOrder = "NO_ORDER";
    public const string AfterMeeting = "AFTER_MEETING";
    public const string Answered = "ANSWERED";
    public const string Default = "DEFAULT";

    /// <summary>Whether it names a choice of the leader. Not answering is one.</summary>
    public static bool IsLeaders(string reason) => reason is ByLeader or LeaderSilent;
}

/// <summary>
/// What one observer may know of an event. The number counts this observer's reports, so a gap cannot reveal
/// a hidden event. OrderNumber is present only for the office that gave the order.
/// </summary>
/// <param name="Time">When it happened.</param>
/// <param name="Told">When this observer heard of it. Reports are in this order.</param>
public sealed record Report(long Number, EventKind Kind, SimTime Time, SimTime Told, string Reason, EventFacts Facts, long? OrderNumber);

/// <summary>One page of reports that a campaign no longer keeps, oldest first.</summary>
/// <param name="Next">Where the page before this one begins. Null if there is none. A page can have few reports or none although there is a next one.</param>
/// <param name="LostBefore">What happened before this day, as the clock shows it, cannot be shown: a part of the archive is missing or damaged. Null if none was missing.</param>
public sealed record EarlierReports(IReadOnlyList<Report> Reports, ReportPlace? Next, long? LostBefore);

/// <summary>A place between two pages. Hand it back as it is.</summary>
/// <param name="Below">Only reports with a smaller number follow.</param>
/// <param name="Before">The part is of a day before this one, as the clock shows it.</param>
public sealed record ReportPlace(string Part, long Below, long Before);

/// <summary>The facts of an event that every observer may read, except where noted.</summary>
public sealed record EventFacts
{
    public string? Office { get; init; }
    public SimTime? Given { get; init; }
    public string? Ship { get; init; }
    public string? Person { get; init; }
    public string? From { get; init; }
    public string? To { get; init; }
    public string? Station { get; init; }
    public string? Convoy { get; init; }
    public SimTime? Planned { get; init; }
    public SimTime? Deadline { get; init; }
    public int? Asked { get; init; }
    public int? Supplied { get; init; }
    /// <summary>Tonnes this ship took. Only for the leader's office.</summary>
    public long? Fuel { get; init; }
    /// <summary>Tonnes in the station after the whole order. Only for the leader's office.</summary>
    public long? FuelLeft { get; init; }
    public string? Good { get; init; }
    /// <summary>What a cargo contains.</summary>
    public GoodAmounts? Goods { get; init; }
    /// <summary>What the station then holds of these goods, and of the fuel if cargo sailed. Only for the leader's office.</summary>
    public GoodAmounts? Left { get; init; }
    /// <summary>What was missing on the first day of a shortage. Null for works and yards.</summary>
    public long? Missing { get; init; }
    /// <summary>How many days in a row closed with a shortage that has ended.</summary>
    public long? Days { get; init; }
    /// <summary>The fleet that a new hull will join.</summary>
    public string? Fleet { get; init; }
    /// <summary>The station in whose waters a ship was ordered to stay.</summary>
    public string? Waters { get; init; }
    /// <summary>When she was to leave them.</summary>
    public SimTime? Until { get; init; }
    public string? Subject { get; init; }
    /// <summary>The other side of a war.</summary>
    public string? Against { get; init; }
    /// <summary>The name of a battle, the same for both sides.</summary>
    public string? Battle { get; init; }
    /// <summary>The sea zone of a battle.</summary>
    public string? Zone { get; init; }
    /// <summary>How many enemy ships and guns of each class were seen.</summary>
    public GoodAmounts? Enemies { get; init; }
    /// <summary>What a ship or the guns of a station have left.</summary>
    public long? HullPoints { get; init; }
    /// <summary>What they had when the battle began.</summary>
    public long? HullBefore { get; init; }
    public string? Outcome { get; init; }
}
