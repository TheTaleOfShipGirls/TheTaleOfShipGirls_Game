using Maritime.Simulation;

namespace Maritime.Desk;

/// <summary>
/// One run as the leader plays it. It gives orders through offices, keeps the script of the run and hands out
/// screens. The scene draws them and sends input back.
/// </summary>
public sealed class Desk : IRun
{
    private readonly Demonstration demonstration;
    private readonly ICampaignStore store;
    private readonly RunKind kind;
    private readonly HashSet<string> read;

    private Desk(Demonstration demonstration, ICampaignStore store, Campaign campaign, RunKind kind, IEnumerable<string> read)
    {
        (this.demonstration, this.store, Campaign, this.kind) = (demonstration, store, campaign, kind);
        this.read = [.. read];
        Facts = new(campaign, demonstration);
    }

    /// <summary>For checks. A scene must not read it.</summary>
    public string Checksum => Campaign.Checksum();
    public SimTime Now => Campaign.Now;
    public bool IsFinished => Now.Minutes >= demonstration.End;
    internal Demonstration Script => demonstration;
    internal Campaign Campaign { get; }
    internal LeaderFacts Facts { get; }

    private Board Board => new(Facts, demonstration, Now, read);

    /// <summary>Who the player is and what is at stake, for the start of a run.</summary>
    public string Introduction => Board.Introduction();
    public TopBar Top => Board.Top();
    public IReadOnlyList<ListRow> List(ListKind kind) => Board.List(kind);
    public int CountOf(ListKind kind) => Board.CountOf(kind);
    public MapScreen Map => Board.Map();
    public IReadOnlyList<InboxGroup> Inbox => Board.Inbox();
    /// <summary>The sample has no economy.</summary>
    public bool HasCargo => false;
    public Decision Decision => Board.Decision();
    public IReadOnlyList<ShipChoice> Ships => Board.Ships();
    /// <returns>Null for a ship that is not the leader's, or an unknown station.</returns>
    public Choice? Ship(string ship, string station) => Board.Ship(ship, station);
    public IReadOnlyList<OrderRow> Orders => Board.Orders();
    public IReadOnlyList<PromiseRow> Promises => Board.Promises();
    public Reading Journal => Board.Journal();

    /// <returns>Null if there is nothing to show for it.</returns>
    public Panel? Panel(Place place, string id) => Board.Panel(place, id);

    /// <summary>Open one item. It is no longer new. Null for an unknown key.</summary>
    public Reading? Read(string key)
    {
        var reading = Board.Read(key);
        if (reading is not null) read.Add(key);
        return reading;
    }

    /// <summary>This run as a column of the comparison, once it is finished.</summary>
    public Column? Column => IsFinished ? Board.Column(kind) : null;

    /// <summary>Who decided what in this run and what it cost, once it is finished.</summary>
    public IReadOnlyList<Line>? Ending => IsFinished ? new Ending(Facts, demonstration, Now).Lines() : null;

    /// <summary>Remember a finished run for the comparison.</summary>
    public void Remember() => FinishedRuns.Add(store, Column ?? throw new InvalidOperationException("The run is not finished."));

    public static Desk Open(Demonstration demonstration, ICampaignStore store, RunKind kind) =>
        new(demonstration, store, Campaign.Load(demonstration.Scenario, demonstration.Start), kind, []);

    /// <param name="previous">Resume the save before the last one, for example if the last one is damaged.</param>
    /// <exception cref="InvalidDataException">The message is a code. Nothing is changed.</exception>
    public static Desk Resume(Demonstration demonstration, ICampaignStore store, bool previous = false)
    {
        var (file, kind) = RunFile.Load(store, previous);
        return new(demonstration, store, Campaign.Load(demonstration.Scenario, file.Save), kind, file.Read);
    }

    public void Save() => RunFile.Write(store, Campaign.Save(), kind, read.Order(StringComparer.Ordinal));

    /// <summary>
    /// The question to show before the decision's last minute passes without an instruction, or null.
    /// Time stands still until the leader instructs the fleet or accepts it.
    /// </summary>
    public Question? Question => Now.Minutes == demonstration.DecideBefore - 1 && Facts.IsUndecided ? new(this) : null;

    /// <summary>Advance by at most this many minutes. The clock stops at an open question and at the end.</summary>
    /// <returns>What reached the leader on the way.</returns>
    public IReadOnlyList<Notice> Advance(long minutes)
    {
        var before = Now;
        var target = Now.Minutes + Math.Min(minutes, demonstration.End - Now.Minutes);
        while (Now.Minutes < target && Question is null)
        {
            // Every stop is a minute at which the run itself does something.
            var stop = target;
            foreach (var minute in new[] { demonstration.DecideBefore - 1, demonstration.InterruptAfter })
                if (minute > Now.Minutes) stop = Math.Min(stop, minute);
            // A resumed run can stand at that very minute with the disruption already given. A second one is ignored.
            if (kind == RunKind.Interrupted && Now.Minutes == demonstration.InterruptAfter) Campaign.Disrupt(demonstration.Interruption);
            Campaign.AdvanceTo(new(stop));
        }
        if (Now == before) return [];
        var items = Inbox.SelectMany(x => x.Items).Where(x => x.Reached > before).OrderBy(x => x.Reached)
            .Select(x => new Notice($"{x.Subject}. {x.Times}", false, x.Target));
        var refused = Facts.Orders.Where(x => x.Entry is OrderRefused && x.Entry.Time > before)
            .Select(x => new Notice($"Order refused: {Board.What(x.Order.Command)}. Nothing was held, charged or moved.", true, null));
        return [.. refused, .. items];
    }

    /// <summary>Tell the fleet to sail its convoy with the escorts of one of the two choices.</summary>
    public Submission InstructConvoy(IReadOnlyCollection<string> escorts) =>
        Board.EscortChoices.FirstOrDefault(x => x.Length == escorts.Count && x.ToHashSet().SetEquals(escorts)) is { } choice
            ? Instruct(Facts.Sail(choice)) : new(OrderCodes.ConvoyEscorts);

    /// <summary>Tell the fleet to send one ship.</summary>
    public Submission InstructShip(string ship, string station) => Instruct(new DispatchEscort(new(ship), new(station)));

    /// <summary>An order that would be refused may be given, but not if it would first cancel one that waits.</summary>
    private Submission Instruct(Command command) => IsFinished ? new("RUN_FINISHED") : Facts.ReplacedBy(command) is not null && Facts.RefusalOf(command) is { } code
        ? new(code) : Give(command, instructed: true);

    /// <summary>Answer a letter that waits for one.</summary>
    public Submission Answer(string letter, LetterAnswer answer) => !Facts.Letters.Any(x => x.Id == letter && x.Answer is null)
        ? new(OrderCodes.UnknownLetter) : Campaign.Submit(new(Facts.Leader, Campaign.NextNumber(Facts.Leader), new AnswerLetter(letter, answer)) { DecidedBy = Decider.Player });

    /// <summary>Only a question whose text was read may call this.</summary>
    internal Submission LetPlanStand() => Give(Facts.Sail(Facts.Convoy.Escorts), instructed: false);

    internal string DefaultText => Board.Default;

    private Submission Give(Command command, bool instructed) =>
        Campaign.Submit(new(Facts.FleetPost.Id, Campaign.NextNumber(Facts.FleetPost.Id), command)
        {
            InstructedBy = instructed ? Facts.LeadersOffice : null,
            AskedLeader = instructed ? null : Facts.LeadersOffice,
            DecidedBy = Decider.Player
        });
}

/// <summary>
/// The leader is asked once more before the default applies. Accepting it makes the fleet's plan the leader's
/// choice, so it can be accepted only after this object has handed out the text that still holds. Whether the
/// player saw it is up to the scene.
/// </summary>
public sealed class Question
{
    private readonly Desk desk;
    private string? told;
    internal Question(Desk desk) => this.desk = desk;

    public string Text => told = Current;
    private string Current => $"The escort decision is due this minute. {desk.DefaultText}";

    /// <returns>Whether the plan was ordered. It is not if the leader has instructed the fleet since, or if the text was not read or has changed.</returns>
    public bool Accept() => desk.Question is not null && told == Current && desk.LetPlanStand().IsQueued;
}
