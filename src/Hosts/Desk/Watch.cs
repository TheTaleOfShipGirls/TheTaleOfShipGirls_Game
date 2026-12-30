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
/// A run of any scenario that only looks on: its leader reads what she is told while days pass, and nobody gives orders.
/// It cannot be saved. See docs/plans/scenario-window.md.
/// </summary>
public sealed class Watch : IRun
{
    /// <summary>Nothing in such a run is drawn by lot yet.</summary>
    private const ulong Seed = 1;
    private readonly LeaderFacts facts;
    private readonly CargoAtSea atSea;
    /// <summary>Of each station that was looked at, until something changes, because each asks the game to play a year.</summary>
    private readonly Dictionary<string, IReadOnlyList<ShortDay>> shorts = new(StringComparer.Ordinal);
    private Story story;
    private MapScreen? map;
    private CargoDays? cargo;
    private BarFigures? figures;

    private Watch(Campaign campaign, LeaderFacts facts) => (Campaign, this.facts, atSea, story) = (campaign, facts, new(facts), new(facts, campaign.Now));

    /// <param name="government">Who is led. Null for the first government of the file that has a leader.</param>
    /// <exception cref="InvalidDataException">The message is a code, which <see cref="WatchCodes.Explain"/> puts into words.</exception>
    public static Watch Open(Scenario scenario, string? government = null)
    {
        // The game's own check goes first, so that nothing below meets a broken file.
        var campaign = Campaign.Start(scenario, Seed);
        var file = scenario.Details ?? throw new InvalidDataException(WatchCodes.NoNations);
        if (file.Fixture is not null) throw new InvalidDataException("FIXTURE");
        if (file.NewsDelay > 0) throw new InvalidDataException(WatchCodes.NewsDelay);
        if (government is not null && file.Governments.All(x => x.Id != government)) throw new InvalidDataException(WatchCodes.UnknownGovernment);
        var led = file.Governments.FirstOrDefault(x => x.Leader is not null && (government is null || x.Id == government)) ?? throw new InvalidDataException(WatchCodes.NoLeader);
        // No decision, no interruption and no end.
        return new(campaign, new(campaign, new(scenario, ReadOnlyMemory<byte>.Empty, led.Id, long.MaxValue, "", long.MaxValue, long.MaxValue)));
    }

    internal Campaign Campaign { get; }

    public SimTime Now => Campaign.Now;
    public bool IsFinished => false;

    /// <summary>Who is led, for the first page.</summary>
    public string Introduction => $"You lead the {story.NameOf(facts.Government)}, one of {Count(facts.World.Governments.Length, "nation")} with {facts.World.Stations.Count(x => facts.IsOwnStation(x.Id))} of {Count(facts.World.Stations.Length, "station")} and {Count(facts.ShipsOfHers.Count(), "ship")}. You look on: nothing can be ordered, and the run cannot be saved.";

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
        ? new(story, facts.Read(own.Id)!.Goods.ToDictionary(x => x.Good, StringComparer.Ordinal), facts.Kept.FromDay ?? 1) : null;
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
        // Nobody orders a ship away, so every ship is where she was.
        story = new(facts, Now, story);
        // A cargo changes a stock during a day, and with news that take no time she has heard of it.
        if (DayOf(before) != DayOf(Now) || story.Told.Any(x => x.Told > before))
        {
            map = null;
            cargo = null;
            figures = null;
            shorts.Clear();
        }
        return [.. story.Told.Where(x => x.Told > before && x.Kind is EventKind.ShortageBegan or EventKind.ShortageEnded).Select(x => new Notice(Shortage(x), false, new(Place.Station, x.Facts.Station!, "")))];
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
