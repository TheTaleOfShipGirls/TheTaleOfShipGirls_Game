namespace Maritime.Desk;

/// <summary>Where a link or an inbox item leads.</summary>
public enum Place { Decision, Reading, Station, Convoy, Person, Fleet, Promises, Journal, Cargo }
public sealed record Link(Place Place, string Id, string Text);

/// <summary>A label and its text, or a plain line if the label is empty.</summary>
public sealed record Line(string Label, string Text);
public sealed record Section(string Title, IReadOnlyList<Line> Lines);

/// <param name="Next">The nearest deadline, or null.</param>
/// <param name="You">Which nation the player leads.</param>
/// <param name="Here">Where the leader is, and the link to that station. No link at sea.</param>
public sealed record TopBar(string You, string Here, Link? HereLink, string Clock, string? Next, Link? NextLink, int NewItems, int Orders, int OpenPromises);

/// <summary>The lists beside the map.</summary>
public enum ListKind { Nation, Fleets, Ships, Stations, Cargo }
public sealed record ListRow(string Id, string Title, string Text, IReadOnlyList<ListAction> Actions);

/// <param name="Link">Where it leads. Null if it cannot be done now, and then Why says the reason.</param>
public sealed record ListAction(string Label, Link? Link, string? Why = null);

/// <param name="Mark">A letter, so that no government is told apart by colour alone.</param>
/// <param name="Commander">Null for a foreign station, like everything after it.</param>
public sealed record StationMark(string Id, string Name, string Government, char Mark, bool IsYours, string? Commander, long? Fuel, int? ShipsInPort);
public sealed record RouteMark(string From, string To, int Miles, bool HasConvoy);

/// <param name="Port">The station it lies at. Null at sea. The leader does not know its position: the sample's drawing has it at the middle of its route, and a world where the plan would have it.</param>
/// <param name="Share">How much of the way lies behind it by the plan she was told, from 0 to 1. An estimate for the maps of a world.</param>
public sealed record ConvoyMark(string Id, string Name, string From, string To, string Status, int Escorts, string? Port, double Share)
{
    public bool IsAtSea => Port is null;
}
/// <param name="Convoy">Null for a scenario without one.</param>
public sealed record MapScreen(IReadOnlyList<StationMark> Stations, IReadOnlyList<RouteMark> Routes, ConvoyMark? Convoy);

/// <param name="Portrait">Only on an officer's page. The first three lines stand beside it.</param>
public sealed record Panel(string Title, IReadOnlyList<Line> Lines, IReadOnlyList<Link> Links, bool CanInstruct = false, Portrait? Portrait = null);

/// <param name="Picture">The name of a picture that the player may have, or null. Nobody has checked that there is one.</param>
public sealed record Portrait(string Initials, string? Picture);

/// <param name="Mark">ANSWER BY, NEW, read or DONE.</param>
/// <param name="Default">What happens without an answer. Only for an item that needs one.</param>
public sealed record InboxItem(string Key, string Mark, string Subject, string From, SimTime Happened, SimTime Reached, string? Default, Link Target)
{
    public string Times => $"Happened {Words.At(Happened)} · Reached you {Words.At(Reached)}";
}
public sealed record InboxGroup(string Title, IReadOnlyList<InboxItem> Items);

public sealed record AnswerChoice(LetterAnswer Answer, string Label, string Meaning);

/// <param name="Body">Fixed-width text of at most 79 characters a line.</param>
/// <param name="Note">What became of the answer, or how long there is to give one.</param>
public sealed record Reading(string Title, string Times, string Body, string? Note, IReadOnlyList<AnswerChoice> Answers, IReadOnlyList<Link> Links);

/// <param name="Warning">Why this choice would be refused, as far as the leader can know now.</param>
public sealed record Choice(string Title, bool IsDefault, IReadOnlyList<string> Escorts, IReadOnlyList<Line> Effects, string? Warning);

/// <param name="Default">What stands without an instruction. Null once there is one or the time has passed.</param>
public sealed record Decision(string Title, string When, string? Default, IReadOnlyList<Section> Background, IReadOnlyList<Choice> Choices, string TakesEffect);

/// <summary>One ship sent alone.</summary>
public sealed record ShipChoice(string Ship, string Name, IReadOnlyList<(string Station, string Name)> Destinations);

public sealed record OrderRow(string Key, string Given, string Through, string What, string State, string Since, string DecidedBy, IReadOnlyList<Line>? Refusal);
public sealed record PromiseRow(string Id, string To, string What, string Due, string Left, string State, string Detail, Link Link);

/// <param name="IsUrgent">Stays until it is dismissed.</param>
public sealed record Notice(string Text, bool IsUrgent, Link? Link);

/// <summary>One finished run. Rows are in the same sequence in every column.</summary>
public sealed record Column(string Heading, bool IsOnScript, IReadOnlyList<Line> Rows);
