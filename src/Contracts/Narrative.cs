using System.Collections.Immutable;

namespace Maritime;

/// <summary>A written event. It is data and never changes. Day 1 closes at minute 1,440, like in the Economy.</summary>
/// <param name="Office">Is asked, and the requests are made in its name.</param>
/// <param name="Text">May have several lines, like the text of a choice.</param>
/// <param name="FirstDay">After which it can open.</param>
/// <param name="LastDay">After which it can open. If it has not then, it never does.</param>
/// <param name="Requirements">All have to hold when one day closes. May be empty.</param>
/// <param name="DaysToAnswer">After the day it opened. An answer counts until the last of them closes. At least 1.</param>
/// <param name="DefaultChoice">Taken if there is no answer. It cannot be one that accepts.</param>
public sealed record EventDefinition(string Id, string Office, string Title, string Text, long FirstDay, long LastDay,
    ImmutableArray<Requirement> Requirements, int DaysToAnswer, ImmutableArray<EventChoice> Choices, string DefaultChoice);

public enum RequirementKind { AtLeast, AtMost, Is }
public sealed record Requirement(string Fact, RequirementKind Kind, long Value);

/// <param name="Accepts">It accepts what somebody offers. Silence never does.</param>
/// <param name="Effects">In the order in which they are requested. May be empty.</param>
public sealed record EventChoice(string Id, string Text, bool Accepts, ImmutableArray<EventEffect> Effects);

/// <summary>A command of another module, in plain words. Narrative does not know whether it exists.</summary>
/// <param name="Module">Owns the value that the command changes.</param>
public sealed record EventEffect(string Module, string Command, ImmutableArray<EffectValue> Values);
public sealed record EffectValue(string Name, string Value);

/// <summary>All that the module keeps.</summary>
/// <param name="LastDay">The last day that has closed. A new world starts with 0, or with the day before its first.</param>
/// <param name="Occurrences">At most one for each event, in the order in which they began.</param>
public sealed record NarrativeState(long LastDay, ImmutableArray<Occurrence> Occurrences);

public enum OccurrenceStatus { Open, Answered, Defaulted, Lapsed }

/// <param name="Opened">After this day closed. Null if it lapsed.</param>
/// <param name="Closed">The last day that had closed by then. Null while the event is open.</param>
/// <param name="Refusal">Why the default could not be carried out. Then nothing was requested.</param>
public sealed record Occurrence(string Event, OccurrenceStatus Status, long? Opened, long? Closed, string? Choice, string? Refusal);

/// <summary>Something that is so when a day closes. Yes is 1 and no is 0.</summary>
public sealed record Fact(string Name, long Value);

/// <param name="State">To be kept.</param>
/// <param name="DefaultsDue">To be closed now, one after the other in this order, before anything else happens. None of them opened today.</param>
public sealed record DayResult(NarrativeState State, ImmutableArray<EventOpened> Opened, ImmutableArray<EventLapsed> Lapsed, ImmutableArray<DefaultDue> DefaultsDue);

/// <param name="AnswerBy">An answer counts until this day closes.</param>
/// <param name="Reason">One line of plain English for a log or a replay, like every reason here.</param>
public sealed record EventOpened(string Event, string Office, long AnswerBy, string DefaultChoice, string Reason);
public sealed record EventLapsed(string Event, string Reason);
public sealed record DefaultDue(string Event, string Choice);

/// <param name="State">To be kept. The old one if the choice was refused.</param>
/// <param name="Refused">Why the choice was not taken. Then nothing happened. Otherwise null.</param>
/// <param name="Closed">Null if the choice was not taken.</param>
/// <param name="Requests">For other modules. All are carried out, or none.</param>
public sealed record CloseResult(NarrativeState State, string? Refused, EventClosed? Closed, ImmutableArray<EffectRequest> Requests);

/// <param name="Refusal">The code of a default that could not be carried out. Then nothing is requested.</param>
public sealed record EventClosed(string Event, string Choice, bool ByDefault, string? Refusal, string Reason);
public sealed record EffectRequest(string Event, string Choice, string Office, EventEffect Effect, string Reason);

/// <param name="Event">Null if it belongs to no single event.</param>
public sealed record NarrativeProblem(string Code, string? Event);

public static class NarrativeCodes
{
    // What is wrong with the events or with what was kept.

    /// <summary>A part or a name is missing. Nothing else was checked.</summary>
    public const string Incomplete = "NARRATIVE_INCOMPLETE";
    public const string DuplicateId = "DUPLICATE_ID";
    /// <summary>One that breaks the rule for all names, <see cref="PlainText.IsName"/>.</summary>
    public const string UnreadableName = "UNREADABLE_NAME";
    public const string FigureRange = "FIGURE_RANGE";
    /// <summary>The last day comes before the first.</summary>
    public const string WindowReversed = "WINDOW_REVERSED";
    public const string TooFewChoices = "TOO_FEW_CHOICES";
    /// <summary>Requirements for one fact that can never hold together.</summary>
    public const string Contradiction = "CONTRADICTION";
    public const string DefaultAccepts = "DEFAULT_ACCEPTS";
    /// <summary>What was kept does not fit the events. For example, an event is over and was never recorded.</summary>
    public const string StateBroken = "STATE_BROKEN";

    // The same, and why a choice is refused.

    public const string UnknownEvent = "UNKNOWN_EVENT";
    public const string UnknownChoice = "UNKNOWN_CHOICE";

    // Why a choice is refused.

    /// <summary>It has not opened, or it never will.</summary>
    public const string NotOpen = "NOT_OPEN";
    public const string AlreadyAnswered = "ALREADY_ANSWERED";
    public const string AfterDeadline = "AFTER_DEADLINE";
}
