using Maritime.Simulation;
using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>Why a scenario cannot be watched, in words.</summary>
public static class WatchCodes
{
    public const string NewsDelay = "NEWS_DELAY", NoNations = "NO_NATIONS", UnknownGovernment = "UNKNOWN_GOVERNMENT", NoLeader = "NO_LEADER";

    /// <summary>The code alone, for a log. Some messages go on with a sentence that names parts of the player's own file.</summary>
    public static string CodeOf(string message) => message.Split(' ')[0];

    /// <param name="code">The message of the exception that refused it.</param>
    public static string Explain(string code) => code switch
    {
        NewsDelay => "News take time in this scenario, and the window cannot show that yet. Set newsDelay to 0 to look at it.",
        NoNations => "This is a file of version 1. It has no nations and no leaders, so there is nobody to lead.",
        UnknownGovernment => "The scenario has no government with the identifier that was named at the start.",
        NoLeader => "Nobody leads this government, or any of the scenario if none was named.",
        "FIXTURE" => "The file has a scripted part for tests. Take out \"fixture\" to look at it.",
        "INVALID_JSON" => "The file is not a scenario, or a field is missing, unknown or of the wrong kind.",
        "VERSION" => "The file is of a version that this program does not know.",
        _ => $"The scenario breaks a rule of the game: {code.TrimEnd('.')}. The rules are in contracts/README.md."
    };
}

/// <summary>
/// A run of any scenario: its leader reads what she is told while days pass, and sends cargo. It can be saved if it was given a place
/// for that. See docs/plans/scenario-window.md and docs/plans/first-order.md.
/// </summary>
public sealed class Watch : IRun
{
    /// <summary>Nothing in such a run is drawn by lot yet.</summary>
    private const ulong Seed = 1;
    private readonly LeaderFacts facts;
    private readonly OwnSaves? saves;
    private readonly CargoAtSea atSea;
    /// <summary>Of each station that was looked at, until something changes, because each asks the game to play a year.</summary>
    private readonly Dictionary<string, IReadOnlyList<ShortDay>> shorts = new(StringComparer.Ordinal);
    private Story story;
    private MapScreen? map;
    private CargoDays? cargo;
    /// <summary>Those before the first day that is kept. Null if there are none, or no place where they are kept.</summary>
    private OlderDays? older;
    private bool hasOlderNews = true;
    private BarFigures? figures;
    /// <summary>What was last asked of the sheet, because the game plays years for it.</summary>
    private (CargoDraft Draft, SimTime At, MapScreen Map, CargoSheet Sheet)? sheet;
    private CargoOrders? orders;
    /// <summary>Some order acts in the next minute.</summary>
    private bool hasWaiting;

    private Watch(Campaign campaign, LeaderFacts facts, OwnSaves? saves)
    {
        (Campaign, this.facts, this.saves, atSea, story) = (campaign, facts, saves, new(facts), new(facts, campaign.Now));
        // Days that are cut go to the archive with the next save. Without a place for saves they would only pile up.
        campaign.KeepsHistory = saves is not null;
        hasWaiting = facts.HasWaiting;
        older = FindOlder();
    }

    /// <param name="government">Who is led. Null for the first government of the file that has a leader.</param>
    /// <exception cref="InvalidDataException">The message is a code, which <see cref="WatchCodes.Explain"/> puts into words.</exception>
    public static Watch Open(Scenario scenario, string? government = null, OwnSaves? saves = null)
    {
        // The game's own check goes first, so that nothing below meets a broken file.
        var campaign = Campaign.Start(scenario, Seed);
        return Of(campaign, scenario, LedIn(scenario, government), saves);
    }

    private static string LedIn(Scenario scenario, string? government)
    {
        var file = scenario.Details ?? throw new InvalidDataException(WatchCodes.NoNations);
        if (file.Fixture is not null) throw new InvalidDataException("FIXTURE");
        if (file.NewsDelay > 0) throw new InvalidDataException(WatchCodes.NewsDelay);
        if (government is not null && file.Governments.All(x => x.Id != government)) throw new InvalidDataException(WatchCodes.UnknownGovernment);
        return file.Governments.FirstOrDefault(x => x.Leader is not null && (government is null || x.Id == government))?.Id ?? throw new InvalidDataException(WatchCodes.NoLeader);
    }

    /// <param name="previous">The save before the last one.</param>
    /// <exception cref="InvalidDataException">The message is a code. Nothing is changed.</exception>
    public static Watch Resume(Scenario scenario, string? government, OwnSaves saves, bool previous = false)
    {
        var led = LedIn(scenario, government);
        return Of(Campaign.Load(scenario, saves.Read(led, previous).Save), scenario, led, saves);
    }

    // No decision, no interruption and no end.
    private static Watch Of(Campaign campaign, Scenario scenario, string government, OwnSaves? saves) =>
        new(campaign, new(campaign, new(scenario, ReadOnlyMemory<byte>.Empty, government, long.MaxValue, "", long.MaxValue, long.MaxValue)), saves);

    /// <summary>The time of the last save of this scenario and nation, or of the one before it. The campaign in it is not loaded, because that takes long.</summary>
    /// <exception cref="InvalidDataException">The message is a code.</exception>
    public string SavedAt(bool previous) => At((saves ?? throw new InvalidOperationException("This run has no place for a save.")).Read(facts.Government, previous).At);

    public bool CanSave => saves is not null;
    /// <summary>Time has passed or an order was given since it was opened or saved.</summary>
    public bool HasUnsaved { get; private set; }

    /// <summary>The days that were cut go to the archive first. If that fails, nothing is saved.</summary>
    public void Save()
    {
        if (saves is null) throw new InvalidOperationException("This run has no place for a save.");
        saves.Write(facts.Government, Now, Campaign.Save(saves.Archive));
        HasUnsaved = false;
    }

    // Cargo

    /// <summary>The sheet for cargo to this port, filled in. Null if no port of hers can send there.</summary>
    public CargoDraft? CargoTo(string station) => HasStation(station) && HasMerchants ? Cargoes.Bring(station) : null;
    /// <summary>The same for cargo from a port of hers.</summary>
    public CargoDraft? CargoFrom(string station) => HasStation(station) && facts.IsOwnStation(station) && HasMerchants ? Cargoes.Send(station) : null;

    /// <summary>What the order would do. Asked again when the choice, the day or the news change.</summary>
    public CargoSheet SheetOf(CargoDraft draft)
    {
        if (sheet is { } known && known.Draft == draft && known.At == Now && ReferenceEquals(known.Map, Map)) return known.Sheet;
        var next = Cargoes.Sheet(draft);
        sheet = (draft, Now, Map, next);
        return next;
    }

    public CargoOrders CargoOrders => orders ??= HasMerchants ? Cargoes.Orders() : new([], []);

    /// <summary>Give the order. It acts in the next minute. One that would be refused is not given.</summary>
    public Submission Give(CargoDraft draft) => draft.Amount < 1 ? new(OrderCodes.Amount) : Give(CargoDesk.Command(draft));

    /// <summary>End what sails there every day. What is at sea still lands.</summary>
    public Submission End(CargoDraft daily) => Give(new SetShipment(new(daily.From), new(daily.To), daily.Good, 0));

    private Submission Give(Command command)
    {
        if (facts.RefusalOfCargo(command) is { } code) return new(code);
        var result = Campaign.Submit(facts.InstructStation(command)!);
        if (!result.IsQueued) return result;
        (hasWaiting, HasUnsaved, orders, sheet) = (true, true, null, null);
        return result;
    }

    private CargoDesk Cargoes => new(facts, story);
    private bool HasMerchants => CargoDesk.HasShips(facts);
    private bool HasStation(string id) => facts.World.Stations.Any(x => x.Id == id);

    internal Campaign Campaign { get; }

    public SimTime Now => Campaign.Now;
    public bool IsFinished => false;

    /// <summary>Who is led, for the first page.</summary>
    public string Introduction => $"You lead the {story.NameOf(facts.Government)}, one of {Count(facts.World.Governments.Length, "nation")} with {facts.World.Stations.Count(x => facts.IsOwnStation(x.Id))} of {Count(facts.World.Stations.Length, "station")} and {Count(facts.ShipsOfHers.Count(), "ship")}. {(HasMerchants ? "You can send cargo between ports." : "Nothing can be ordered in it.")}";

    /// <summary>For a log: without the names of a player's own file.</summary>
    public string Summary => $"Governments={facts.World.Governments.Length} Stations={facts.World.Stations.Length} Ships={facts.World.Escorts.Length}";

    public TopBar Top => new($"You lead the {story.NameOf(facts.Government)}", Lists.Here, story.LeadersPort is { } port ? new(Place.Station, port, "") : null, At(Now), null, null, 0, 0, 0)
    { Nation = story.NameOf(facts.Government), Port = Lists.Port, Figures = Figures };
    /// <summary>Asked once after a midnight or news, because the game looks at every station for it.</summary>
    private BarFigures Figures => figures ??= Campaign.Overview(facts.LeadersOffice) is { } known
        ? new(known.Ships, known.AtSea, HasCargo ? new(known.Stations, known.InNeed, known.Shipments, known.Sailed) : null) : Lists.Ships;
    /// <summary>The same object until a day closes or news come. Nothing on it changes before that: where a cargo is by its plan, the map works out by the clock.</summary>
    public MapScreen Map => map ??= new StationPage(facts, story).Map(atSea.Way) with { Cargo = atSea.Of(story) };
    public bool HasCargo => facts.World.Economy is not null;
    public IReadOnlyList<ListRow> List(ListKind kind) => kind == ListKind.Cargo ? Cargo?.Rows() ?? [] : Lists.Of(kind);
    public int CountOf(ListKind kind) => kind == ListKind.Cargo ? Cargo?.Count ?? 0 : Lists.CountOf(kind);
    /// <summary>The page of any station of hers names all goods. A nation without a station hears of no cargo.</summary>
    private CargoDays? Cargo => cargo ??= HasCargo && facts.World.Stations.FirstOrDefault(x => facts.IsOwnStation(x.Id)) is { } own
        ? new(story, facts.Read(own.Id)!.Goods.ToDictionary(x => x.Good, StringComparer.Ordinal), FirstShown, older?.Reports ?? [],
            older is null ? $"Days before Day {FirstShown} are no longer on record." : older.HasMore ? $"The reports go back to Day {FirstShown}. Show older, under Reports, looks for the days before." : older.Row(true).Text) : null;
    private long FirstShown => older?.From ?? facts.Kept.FromDay ?? 1;

    /// <summary>What the list of cargo ends with. Null while the run still has all its days.</summary>
    public OlderRow? Older => Cargo is null || facts.Kept.FromDay is not { } from ? null
        : older?.Row(hasOlderNews) ?? new($"Before Day {from}", "These days are no longer on record.", false);

    /// <summary>Read a week or more from the archive. The list has them until the next midnight.</summary>
    public void ShowOlder()
    {
        if (older is not { HasMore: true }) return;
        var before = Cargo?.Count;
        older.ReadMore();
        cargo = null;
        hasOlderNews = Cargo?.Count > before;
    }

    private OlderDays? FindOlder() => saves is not null && facts.Kept.FromDay is { } from ? new(from, place => facts.Earlier(saves.Archive, place)) : null;
    private Lists Lists => new(facts, story, isOver: false);

    public Panel? Panel(Place place, string id) => place switch
    {
        Place.Station when facts.World.Stations.Any(x => x.Id == id) => new StationPage(facts, story).Of(id, () => ShortDays(id)),
        Place.Person when facts.World.Characters.Any(x => x.Id == id && x.Government == facts.Government && x.Escort is not null) => Officer(id),
        Place.Cargo => Cargo?.Page(id),
        _ => null
    };

    public IReadOnlyList<Notice> Advance(long minutes)
    {
        if (minutes <= 0) return [];
        var before = Now;
        Campaign.AdvanceTo(before.Plus(minutes));
        HasUnsaved = true;
        // Nobody orders a ship away, so every ship is where she was.
        story = new(facts, Now, story);
        // A cargo changes a stock during a day, and with news that take no time she has heard of it.
        if (DayOf(before) != DayOf(Now) || story.Told.Any(x => x.Told > before))
        {
            ForgetFigures();
            cargo = null;
        }
        // What was cut now is not among the older days that were read. They are read anew when she asks.
        if (DayOf(before) != DayOf(Now)) (older, hasOlderNews) = (FindOlder(), true);
        IReadOnlyList<Notice> refused = [];
        if (hasWaiting)
        {
            // They have acted. A shipment that was set is told in no report, but the pages and the map know it.
            ForgetFigures();
            refused = [.. facts.Orders.Where(x => x.Entry is OrderRefused && x.Entry.Time > before && x.Order.Command is SendCargo or SetShipment)
                .Select(x => new Notice($"Order refused: {Cargoes.What(x.Order.Command)}. {CargoDesk.Refusal(((OrderRefused)x.Entry!).Code)}", true, null))];
            hasWaiting = false;
        }
        return [.. refused, .. story.Told.Where(x => x.Told > before && x.Kind is EventKind.ShortageBegan or EventKind.ShortageEnded).Select(x => new Notice(Shortage(x), false, new(Place.Station, x.Facts.Station!, "")))];
    }

    private void ForgetFigures()
    {
        (map, figures, orders, sheet) = (null, null, null, null);
        shorts.Clear();
    }

    private IReadOnlyList<ShortDay> ShortDays(string station)
    {
        return shorts.TryGetValue(station, out var known) ? known : shorts[station] = facts.ShortDays(station)!;
    }

    private static long DayOf(SimTime time) => time.Minutes / SimTime.MinutesPerDay;

    private string Shortage(Report report)
    {
        var (station, good) = (story.NameOf(report.Facts.Station!), facts.Read(report.Facts.Station!)!.Goods.Single(x => x.Good == report.Facts.Good));
        var began = report.Kind == EventKind.ShortageBegan;
        // The close of a day falls into the first minute of the next one.
        var since = $"since Day {report.Time.Minutes / SimTime.MinutesPerDay}";
        return report.Reason switch
        {
            EconomyCodes.Short => began ? $"{station} is short of {good.Name} {since}. {report.Facts.Missing} {good.Unit} were missing" : $"{station} is no longer short of {good.Name}, after {Count(report.Facts.Days ?? 0, "day")}",
            EconomyCodes.WorksWaiting => began ? $"The works at {station} wait for {good.Name} {since}" : $"The works at {station} have {good.Name} again, after {Count(report.Facts.Days ?? 0, "day")}",
            _ => began ? $"The yard at {station} waits for {good.Name} {since}" : $"The yard at {station} has {good.Name} again, after {Count(report.Facts.Days ?? 0, "day")}"
        };
    }

    /// <summary>Without the letters, promises and orders of the convoy sample.</summary>
    private Panel Officer(string id)
    {
        var (ship, person) = (story.ShipOf(id)!, facts.World.Characters.Single(x => x.Id == id));
        var posts = facts.World.Posts.Where(x => facts.HolderOf(x) == id).Select(x => x.Of).ToList();
        var lines = new List<Line>
        {
            new("Post", posts.Count > 0 ? $"Commands {story.NamesOf(posts)}" : id == facts.Leader ? $"You, the leader of the {story.NameOf(facts.Government)}" : "None now"),
            new("Where", Capital(story.WhereNow(ship))),
            new("Fleet", story.NameOf(ship.Fleet))
        };
        if (person.Abilities is { } can) lines.Add(new("Abilities", OfficerPage.Of(can)));
        return new(story.NameOf(id), lines, story.PortOf(ship) is { } port ? [new(Place.Station, port, story.NameOf(port))] : [], Portrait: new(OfficerPage.Initials(story.NameOf(id)), person.Picture));
    }
}
