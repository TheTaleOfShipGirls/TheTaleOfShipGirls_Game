using System.Collections.Immutable;

namespace Maritime;

/// <summary>A written event. It is data and never changes. Days are minutes divided by 1,440, rounded down, so the first is 0.</summary>
/// <param name="Office">Is asked, and the requests are made in its name.</param>
/// <param name="Text">May have several lines, like the text of a choice.</param>
/// <param name="FirstDay">On which it can open.</param>
/// <param name="LastDay">On which it can open. If it has not, it never does.</param>
/// <param name="Requirements">All have to hold on one day. May be empty.</param>
/// <param name="DaysToAnswer">After the day it opened. An answer on the last of them counts.</param>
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
/// <param name="NextDay">The only day that can be played next.</param>
/// <param name="Occurrences">At most one for each event, in the order in which they began.</param>
public sealed record NarrativeState(long NextDay, ImmutableArray<Occurrence> Occurrences);

public enum OccurrenceStatus { Open, Answered, Defaulted, Lapsed }

/// <param name="Opened">Null if it lapsed.</param>
/// <param name="Closed">Null while it is open. If it lapsed, the last day on which it could have opened.</param>
/// <param name="Refusal">Why the default could not be carried out. Then nothing was requested.</param>
public sealed record Occurrence(string Event, OccurrenceStatus Status, long? Opened, long? Closed, string? Choice, string? Refusal);

/// <summary>What the module is told on one day.</summary>
/// <param name="Facts">Every fact that an event needs which could open today. Yes is 1 and no is 0.</param>
/// <param name="Answers">Since the last day, in the order given.</param>
/// <param name="Blocked">Choices whose commands would be refused now.</param>
public sealed record NarrativeDay(long Today, ImmutableArray<Fact> Facts, ImmutableArray<Answer> Answers, ImmutableArray<BlockedChoice> Blocked);
public sealed record Fact(string Name, long Value);
public sealed record Answer(string Event, string Choice);
public sealed record BlockedChoice(string Event, string Choice, string Code);

/// <param name="Problems">Why the day could not be played, by code and then event. If there are any, the state is the old one and all else is empty.</param>
/// <param name="State">To be kept for the next day.</param>
/// <param name="Requests">For other modules. Those of one event belong together: all are carried out, or none.</param>
public sealed record NarrativeResult(ImmutableArray<NarrativeProblem> Problems, NarrativeState State, ImmutableArray<EventClosed> Closed,
    ImmutableArray<EventOpened> Opened, ImmutableArray<EventLapsed> Lapsed, ImmutableArray<EffectRequest> Requests, ImmutableArray<RefusedAnswer> RefusedAnswers);

/// <param name="Refusal">The code of a default that was blocked. Then nothing is requested.</param>
/// <param name="Reason">One line of plain English for a log or a replay, like every reason here. It shows days as the clock does.</param>
public sealed record EventClosed(string Event, string Choice, bool ByDefault, string? Refusal, string Reason);

/// <param name="AnswerBy">The last day on which an answer counts.</param>
public sealed record EventOpened(string Event, string Office, long AnswerBy, string DefaultChoice, string Reason);
public sealed record EventLapsed(string Event, string Reason);
public sealed record EffectRequest(string Event, string Choice, string Office, EventEffect Effect, string Reason);

/// <param name="Code">One of the codes for an answer, or that of the blocked choice.</param>
public sealed record RefusedAnswer(Answer Answer, string Code);

/// <param name="Event">Null if it belongs to no single event.</param>
public sealed record NarrativeProblem(string Code, string? Event);

public static class NarrativeCodes
{
    // Why a day cannot be played.

    /// <summary>A part or a name is missing. Nothing else was checked.</summary>
    public const string Incomplete = "NARRATIVE_INCOMPLETE";
    public const string DuplicateId = "DUPLICATE_ID";
    public const string UnreadableName = "UNREADABLE_NAME";
    public const string FigureRange = "FIGURE_RANGE";
    /// <summary>The last day comes before the first.</summary>
    public const string WindowReversed = "WINDOW_REVERSED";
    public const string TooFewChoices = "TOO_FEW_CHOICES";
    public const string DefaultAccepts = "DEFAULT_ACCEPTS";
    /// <summary>What was kept does not fit the events. For example, an event is over and was never recorded.</summary>
    public const string StateBroken = "STATE_BROKEN";
    /// <summary>Not the day after the last one.</summary>
    public const string WrongDay = "WRONG_DAY";
    /// <summary>An event could open today, and nothing was said about a fact it needs.</summary>
    public const string MissingFact = "MISSING_FACT";

    // The same, and why an answer is refused.

    public const string UnknownEvent = "UNKNOWN_EVENT";
    public const string UnknownChoice = "UNKNOWN_CHOICE";

    // Why an answer is refused.

    /// <summary>It has not opened, or it never will.</summary>
    public const string NotOpen = "NOT_OPEN";
    public const string AlreadyAnswered = "ALREADY_ANSWERED";
    public const string AfterDeadline = "AFTER_DEADLINE";
}
