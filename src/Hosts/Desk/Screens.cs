namespace Maritime.Desk;

/// <summary>Where a link or an inbox item leads.</summary>
public enum Place { Decision, Reading, Station, Convoy, Person, Fleet, Promises, Journal, Cargo, BringCargo, SendCargo, CargoOrder }
public sealed record Link(Place Place, string Id, string Text);

/// <summary>A label and its text, or a plain line if the label is empty.</summary>
public sealed record Line(string Label, string Text);
public sealed record Section(string Title, IReadOnlyList<Line> Lines);

/// <param name="Next">The nearest deadline, or null.</param>
/// <param name="You">Which nation the player leads.</param>
/// <param name="Here">Where the leader is, and the link to that station. No link at sea.</param>
public sealed record TopBar(string You, string Here, Link? HereLink, string Clock, string? Next, Link? NextLink, int NewItems, int Orders, int OpenPromises)
{
    /// <summary>The same two in the few words that a bar has room for.</summary>
    public required string Nation { get; init; }
    public required string Port { get; init; }
    public required BarFigures Figures { get; init; }
}

/// <summary>How her nation stands, in figures, for all that she has heard. The window adds nothing up itself.</summary>
/// <param name="Stores">Null in a scenario without an economy.</param>
public sealed record BarFigures(int Ships, int AtSea, StoreFigures? Stores = null)
{
    public string OfShips => $"Ships {Ships}, {AtSea} at sea";
}

/// <param name="Short">Stations that are short of something.</param>
/// <param name="Due">Standing shipments that were due at the last midnight, and those of them that sent something.</param>
public sealed record StoreFigures(int Stations, int Short, int Due, int Sailed)
{
    public string OfStations => $"Supplied {Stations - Short} of {Stations}{(Short > 0 ? $" · {Short} short" : "")}";
    public string OfShipments => Due == 0 ? "No shipments due today" : $"Shipments sent {Sailed} of {Due}";
}

/// <summary>The lists beside the map.</summary>
public enum ListKind { Nation, Fleets, Ships, Stations, Cargo }
public sealed record ListRow(string Id, string Title, string Text, IReadOnlyList<ListAction> Actions);

/// <param name="Link">Where it leads. Null if it cannot be done now, and then Why says the reason.</param>
public sealed record ListAction(string Label, Link? Link, string? Why = null);

/// <param name="Mark">A letter, so that no government is told apart by colour alone.</param>
/// <param name="Commander">Null for a foreign station, like everything after it.</param>
public sealed record StationMark(string Id, string Name, string Government, char Mark, bool IsYours, string? Commander, long? Fuel, int? ShipsInPort)
{
    /// <summary>One of hers that builds ships.</summary>
    public bool HasYard { get; init; }
    /// <summary>Where the leader is.</summary>
    public bool IsHere { get; init; }
    /// <summary>Another nation's, with a standing shipment to one of hers or from it, as far as she has heard.</summary>
    public bool Trades { get; init; }
}
public sealed record RouteMark(string From, string To, int Miles, bool HasConvoy)
{
    /// <summary>A standing shipment to or from a port of hers takes it, as far as she has heard.</summary>
    public bool HasShipments { get; init; }
}

/// <param name="Port">The station it lies at. Null at sea. The leader does not know its position: the sample's drawing has it at the middle of its route, and a world where the plan would have it.</param>
/// <param name="Share">How much of the way lies behind it by the plan she was told, from 0 to 1. An estimate for the maps of a world.</param>
public sealed record ConvoyMark(string Id, string Name, string From, string To, string Status, int Escorts, string? Port, double Share)
{
    public bool IsAtSea => Port is null;
}
/// <param name="Convoy">Null for a scenario without one.</param>
public sealed record MapScreen(IReadOnlyList<StationMark> Stations, IReadOnlyList<RouteMark> Routes, ConvoyMark? Convoy)
{
    /// <summary>What merchant ships carry now, for all that the leader was told.</summary>
    public IReadOnlyList<CargoMark> Cargo { get; init; } = [];
}

/// <summary>A cargo that sailed and of whose landing nothing was told yet.</summary>
/// <param name="Way">The stations of its way, both ends included.</param>
/// <param name="Due">When it lands by the plan she was told.</param>
public sealed record CargoMark(string Id, IReadOnlyList<string> Way, SimTime Sailed, SimTime Due)
{
    /// <summary>The page of the day on which it sailed.</summary>
    public Link Link => new(Place.Cargo, CargoDays.IdOf(CargoDays.DayOf(Sailed)), "");

    /// <summary>How much of the way lies behind it by that plan, from 0 to 1. Nobody has told where it is.</summary>
    public double Share(SimTime now) => Due.Minutes <= Sailed.Minutes ? 1 : Math.Clamp((double)(now.Minutes - Sailed.Minutes) / (Due.Minutes - Sailed.Minutes), 0, 1);
}

/// <param name="Portrait">Only on an officer's page. The first three lines stand beside it.</param>
public sealed record Panel(string Title, IReadOnlyList<Line> Lines, IReadOnlyList<Link> Links, bool CanInstruct = false, Portrait? Portrait = null)
{
    /// <summary>What can be ordered here. It stands above everything else on the page.</summary>
    public IReadOnlyList<Link> Orders { get; init; } = [];
}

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
