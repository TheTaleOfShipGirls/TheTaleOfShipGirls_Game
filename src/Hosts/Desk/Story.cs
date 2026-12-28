using Maritime.Simulation;
using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>What the leader's reports say about her convoy up to one minute, and the fixed facts around it.</summary>
internal sealed class Story
{
    private readonly LeaderFacts facts;
    private readonly IReadOnlyList<Report> convoy;
    /// <summary>The first day that is kept whole, looked up once.</summary>
    private readonly Lazy<long?> keptFrom;
    private readonly Lazy<string?> leadersPort;
    private readonly Dictionary<string, string?> ports;

    /// <param name="before">An earlier story, if no ship and no leader has moved since. What was looked up for it still holds.</param>
    public Story(LeaderFacts facts, SimTime asOf, Story? before = null)
    {
        (this.facts, AsOf) = (facts, asOf);
        keptFrom = new(() => facts.Kept.FromDay);
        leadersPort = before?.leadersPort ?? new(() => facts.LeadersPort);
        ports = before?.ports ?? new(StringComparer.Ordinal);
        Told = [.. facts.Reports.Where(x => x.Told <= asOf)];
        convoy = !HasConvoy ? [] : [.. Told.Where(x => x.Facts.Convoy == facts.Convoy.Id)];
    }

    public SimTime AsOf { get; }
    public IReadOnlyList<Report> Told { get; }
    /// <summary>Without a scripted convoy, only names and places may be read here.</summary>
    public bool HasConvoy => facts.World.Fixture is { Convoys.Length: > 0 };
    public Convoy Plan => facts.Convoy;
    public string Name => ConvoyName(Plan.Id);
    public static string ConvoyName(string id) => $"Convoy {id.ToUpperInvariant()}";
    public string From => NameOf(Plan.From);
    public string To => NameOf(Plan.To);
    public int Miles => facts.World.Routes.Single(x => (x.From, x.To) == (Plan.From, Plan.To)).DistanceNm;
    public ConvoyPromise Promise => facts.World.Fixture!.Promises.Single(x => x.Convoy == Plan.Id);
    public SimTime Deadline => new(Promise.Deadline);
    public Post Receiver => facts.World.Posts.Single(x => x.Id == Promise.To);

    public IReadOnlyList<Report> Departures => Of(EventKind.Departed);
    public IReadOnlyList<Report> Arrivals => Of(EventKind.Arrived);
    public Report? Sailed => Departures.FirstOrDefault();
    public Report? Delayed => Of(EventKind.Delayed).FirstOrDefault();
    public Report? Arrived => Arrivals.FirstOrDefault();
    public Report? Judged => Of(EventKind.PromiseJudged).FirstOrDefault();
    public long Fuel => Departures.Sum(x => x.Facts.Fuel ?? 0);

    /// <summary>The meeting she promised before the run, and the officer it was promised to.</summary>
    public CommitmentView Meeting => facts.Commitments.Single(x => facts.World.Fixture!.Meetings.Any(meeting => meeting.Id == x.Id));
    public string Officer => Meeting.To;
    public Ship OfficersShip => ShipOf(Officer)!;
    public Report? MeetingJudged => Told.FirstOrDefault(x => x.Kind == EventKind.CommitmentJudged && x.Facts.Subject == Meeting.Id);
    /// <summary>A delay that kept the officer herself at sea at the hour of the meeting.</summary>
    public bool WasOfficerDelayed => Told.Any(x => x.Kind == EventKind.Delayed && x.Facts.Ship == OfficersShip.Id && x.Time <= Meeting.Due);

    /// <summary>What a commitment is called, for example "Meeting with Teal at Amber Quay".</summary>
    public string Title(CommitmentView x) => x.Kind == CommitmentKind.Voyage
        ? $"A place for {NameOf(x.To)} in the next convoy" : $"{(x.Id == Meeting.Id ? "Meeting" : "New meeting")} with {NameOf(x.To)} at {NameOf(x.Station!)}";
    public LetterView? Letter => facts.Letters.FirstOrDefault(x => x.Commitment == Meeting.Id && x.Sent <= AsOf);

    /// <summary>
    /// When the reports on the promise reach her, and the minute the station wrote its own. A late arrival has reports
    /// too, but not before she knows of the missed deadline. A promise that was kept says that the convoy is in, so its
    /// reports wait for that news: she can be in port when the promise is judged and not when the convoy came. If both reach her in one minute, the later one says it all.
    /// </summary>
    public IReadOnlyList<(SimTime Reached, SimTime Written)> Closings
    {
        get
        {
            if (Judged is not { } judged) return [];
            if (Arrived is not { } arrived) return judged.Facts.Outcome is "KEPT" or "PARTLY_KEPT" ? [] : [(judged.Told, judged.Time)];
            var both = arrived.Told > judged.Told ? arrived.Told : judged.Told;
            if (arrived.Time <= judged.Time) return [(both, judged.Time)];
            var late = (Reached: both, arrived.Time);
            return late.Reached == judged.Told ? [late] : [(judged.Told, judged.Time), late];
        }
    }

    public string Status => Arrived is not null ? "Arrived" : Delayed is not null ? "Delayed" : Sailed is not null ? "Under way" : "In port";

    /// <summary>
    /// How much of the way lies behind the convoy by the plan she was told. A delay stops it where the clock stood
    /// when she heard, and without a report it never quite arrives.
    /// </summary>
    public double Share
    {
        get
        {
            const double nearlyThere = 0.95;
            if (Arrived is not null) return 1;
            if (Sailed is not { Facts.Planned: { } planned } sailed) return 0;
            var end = Delayed?.Time ?? AsOf;
            return Math.Clamp((double)(end.Minutes - sailed.Time.Minutes) / (planned.Minutes - sailed.Time.Minutes), 0, nearlyThere);
        }
    }

    public Report? LastWord => convoy.LastOrDefault(x => x.Kind is EventKind.Departed or EventKind.Delayed or EventKind.Arrived);

    public string NameOf(string id) => facts.World.Names.GetValueOrDefault(id, id);
    public string NamesOf(IEnumerable<string> ids) => List(ids.Select(NameOf));

    public Link PersonLink(string id) => new(Place.Person, id, NameOf(id));
    public string HolderName(Post post) => facts.HolderOf(post) is { } holder ? NameOf(holder) : "nobody";

    public Ship? ShipOf(string person) => facts.World.Characters.Single(x => x.Id == person).Escort is { } ship ? facts.World.Escorts.Single(x => x.Id == ship) : null;
    public string? PersonOf(string ship) => facts.World.Characters.FirstOrDefault(x => x.Escort == ship)?.Id;

    /// <summary>The station the leader is at, or null at sea. Looked up once too.</summary>
    public string? LeadersPort => leadersPort.Value;

    /// <summary>The port where a ship of hers lies now, or null. Looked up once, because lists and maps ask for each ship many times. A story is of one minute.</summary>
    public string? PortOf(Ship ship) => ports.TryGetValue(ship.Id, out var known) ? known : ports[ship.Id] = facts.PortOf(ship);

    /// <summary>Where a ship of hers is, as the reports up to this minute tell it.</summary>
    public string Whereabouts(Ship ship)
    {
        // An older report would find a move that came before the last one, and say something false.
        if (keptFrom.Value is { } from && AsOf.Minutes < (from - 1) * SimTime.MinutesPerDay) return "at a place that is no longer on record";
        var last = LeaderFacts.LastMove(ship, Told);
        if (last is null) return $"{NameOf(ship.Station)}, since before the run";
        return last.Kind == EventKind.Arrived ? $"{NameOf(last.Facts.Station!)}, since {At(last.Time)}"
            : $"at sea between {NameOf(last.Facts.From!)} and {NameOf(last.Facts.To!)}, since {At(last.Time)}";
    }

    /// <summary>
    /// Where a ship of hers is now. In the port where the leader is herself, she sees who is there and who is gone, and that
    /// can be ahead of every report.
    /// </summary>
    public string WhereNow(Ship ship)
    {
        if (GoneFrom(ship) is { } left) return $"gone from {NameOf(left)}. No report says yet where she went";
        return PortOf(ship) is { } port && port != PortTold(ship) ? $"{NameOf(port)}, as you can see" : Whereabouts(ship);
    }

    /// <summary>The leader's own port, if the reports still have the ship there and she is not. Null otherwise.</summary>
    public string? GoneFrom(Ship ship) => PortOf(ship) is null ? PortTold(ship) : null;

    private string? PortTold(Ship ship) => LeaderFacts.LastMove(ship, Told) is { } last ? last.Facts.Station : ship.Station;

    private Report[] Of(EventKind kind) => [.. convoy.Where(x => x.Kind == kind)];
}
