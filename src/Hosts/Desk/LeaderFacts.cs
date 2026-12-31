using Maritime.Simulation;

namespace Maritime.Desk;

/// <summary>
/// The only reader of the campaign for the screens. Everything here is something the leader knows: her own
/// reports, orders, promises and letters, and the stock, ships in port and officers of her own stations.
/// Nothing about other governments or a new arrival time may be added.
/// </summary>
internal sealed class LeaderFacts(Campaign campaign, Demonstration demonstration)
{
    private readonly ScenarioV2 world = demonstration.Scenario.Details ?? throw new ArgumentException("A v2 scenario is needed.", nameof(demonstration));

    public ScenarioV2 World => world;
    public string Government => demonstration.Government;
    public string Leader => world.Governments.Single(x => x.Id == Government).Leader!;
    public string LeadersOffice => "leader:" + Government;
    public Convoy Convoy => world.Fixture!.Convoys.First(x => world.Fleets.Single(fleet => fleet.Id == x.Fleet).Government == Government);
    public Post FleetPost => world.Posts.Single(x => x.Kind == Post.FleetKind && x.Of == Convoy.Fleet);

    public SailConvoy Sail(IEnumerable<string> escorts) => new(new(Convoy.Id), escorts.Select(ship => new EscortId(ship)));

    public IReadOnlyList<Report> Reports => campaign.Reports(Leader);

    /// <summary>What is kept of the run's days. FromDay is null if that is everything.</summary>
    public HistoryView Kept => campaign.View().History;
    public bool IsCut => Kept.FromDay is not null;

    /// <summary>How many of her orders were refused in the whole run.</summary>
    public long Refused => campaign.View().History.Refused.Where(x => x.Key == LeadersOffice || x.Key == Leader).Sum(x => x.Value) + campaign.View().Log.Count(x => x is OrderRefused refused && IsHers(refused.Order));

    /// <summary>
    /// Orders she gave, or let stand, with their result. Oldest first. A waiting order has no entry. Of the days that are not kept
    /// there are only those that sailed a convoy or could not.
    /// </summary>
    public IReadOnlyList<(Order Order, CampaignEntry? Entry)> Orders
    {
        get
        {
            var view = campaign.View();
            return [.. view.History.ConvoyOrders.Concat(view.Log).Select(entry => (Order: entry switch
            {
                OrderCarriedOut x => x.Order,
                OrderRefused x => x.Order,
                OrderReplaced x => x.Order,
                _ => null
            }, Entry: (CampaignEntry?)entry)).Where(x => x.Order is not null && IsHers(x.Order)).Select(x => (x.Order!, x.Entry)),
                .. view.Pending.Where(IsHers).Select(order => (order, (CampaignEntry?)null))];
        }
    }

    /// <summary>Those for her convoy alone. Her fleets can have others.</summary>
    public IEnumerable<(Order Order, CampaignEntry? Entry)> Sailings => Orders.Where(x => x.Order.Command is SailConvoy sail && sail.Convoy.Value == Convoy.Id);

    /// <summary>No order of hers for the convoy waits or has acted.</summary>
    public bool IsUndecided => !Sailings.Any(x => x.Entry is null or OrderCarriedOut);

    /// <summary>The fleet's plan is what will happen, accepted or not, because no instruction for the convoy waits or has acted.</summary>
    public bool IsPlanStanding => IsUndecided || Given.Any(x => x.Command is SailConvoy) && Given.All(x => x.Command is not SailConvoy || x.InstructedBy is null);

    /// <summary>Whether this officer of hers was aboard the ship when it was delayed. She may write of it, also before others report it.</summary>
    public bool WasDelayed(string officer, string ship, SimTime by) => world.Characters.Single(x => x.Id == officer).Government == Government
        && campaign.Reports(officer).Any(x => x.Kind == EventKind.Delayed && x.Facts.Ship == ship && x.Time <= by);

    /// <summary>What an officer of hers writes to her about his or her own post: only what that post was told.</summary>
    public IReadOnlyList<Report> ToldTo(Post post) => IsOwn(post)
        ? campaign.Reports(post.Id) : throw new ArgumentException("Another government's post.", nameof(post));

    /// <summary>An outcome that is still news is open to her.</summary>
    public IReadOnlyList<CommitmentView> Commitments => [.. campaign.View().People.Commitments.Where(x => x.By == Leader)
        .Select(x => x.Outcome == Outcome.Open || (x.Outcome == Outcome.Lapsed ? IsToldLost(x.To) : IsTold(EventKind.CommitmentJudged, x.Id)) ? x : x with { Outcome = Outcome.Open, IsMakersFault = false, IsSettled = false })];

    /// <summary>The letters that have reached her.</summary>
    public IReadOnlyList<LetterView> Letters => [.. campaign.View().People.Letters.Where(x => x.To == Leader && IsTold(EventKind.LetterSent, x.Id))
        .Select(x => x.Answer == LetterAnswer.Lapsed && !IsToldLost(x.From) ? x with { Answer = null } : x)];

    /// <summary>What her fleet promised in her name. It is open until she hears how it ended.</summary>
    public PromiseView? Promise => campaign.View().People.Promises.FirstOrDefault(x => x.Convoy == Convoy.Id) is not { } promise ? null
        : promise.Outcome == Outcome.Open || IsTold(EventKind.PromiseJudged, promise.Id) ? promise : promise with { Outcome = Outcome.Open, Supplied = 0 };

    private bool IsToldLost(string officer) => Reports.Any(x => x.Kind == EventKind.ShipSunk && x.Facts.Person == officer);
    private bool IsTold(EventKind kind, string subject) => Reports.Any(x => x.Kind == kind && x.Facts.Subject == subject);
    /// <summary>Without what is still news to come.</summary>
    public Standing StandingOf(string person) => campaign.StandingAsTold(person, Leader);

    /// <summary>The newest holder she was told of.</summary>
    public string? HolderOf(Post post) => campaign.HolderAsTold(LeadersOffice, post.Id);

    /// <summary>All goods of her own station as she last heard of them, and the day they are from. Null for another government's.</summary>
    public StationReading? Read(string station) => campaign.Read(LeadersOffice, new(station));

    /// <summary>When each good of her own station runs short, for all she has heard. It plays a year, so ask for one page. Null for another government's.</summary>
    public IReadOnlyList<ShortDay>? ShortDays(string station) => campaign.ShortDays(LeadersOffice, new(station));

    /// <summary>What each of these orders for cargo would do to the stores within a year. It plays a year for each, so ask when something is chosen. Null without merchant ships.</summary>
    public IReadOnlyList<CargoForecast>? ForecastCargo(IReadOnlyList<CargoPlan> plans) => campaign.ForecastCargo(LeadersOffice, plans);

    /// <summary>The code that would refuse this order to one of her stations beside those for it that wait, or null.</summary>
    public string? RefusalOfCargo(Command command) => InstructStation(command, 1) is { } order ? campaign.Preview(order, [.. campaign.View().Pending.Where(x => x.Issuer == order.Issuer && IsHers(x))]) : OrderCodes.NotAuthorized;

    /// <summary>An order for cargo as she gives it: the sending station's office gives it on her word. Null for a station that is not hers.</summary>
    public Order? InstructStation(Command command, long? number = null)
    {
        var from = command switch { SendCargo send => send.From.Value, SetShipment set => set.From.Value, _ => null };
        if (from is null || !world.Stations.Any(x => x.Id == from) || !IsOwnStation(from)) return null;
        var post = world.Posts.Single(x => x.Kind == Post.StationKind && x.Of == from).Id;
        return new(post, number ?? campaign.NextNumber(post), command) { InstructedBy = LeadersOffice, DecidedBy = Decider.Player };
    }

    /// <summary>The fuel of her own station as she last heard of it, and its reserve. Null for another government's.</summary>
    public StationView? Stock(string station) => !IsOwnStation(station) ? null
        : Read(station)!.Goods.Single(x => x.IsShipFuel) is var fuel ? new(new(station), fuel.Stock, fuel.Reserve) : null;

    /// <summary>
    /// The port her ship lies in, or null at sea and for one that was lost, as she last heard of it. Where at sea, and until when, is not told. In the port
    /// where she is herself, she sees who is there and who is gone.
    /// </summary>
    public string? PortOf(Ship ship)
    {
        if (!ShipsOfHers.Contains(ship))
            return world.Escorts.Contains(ship) && IsOwnFleet(ship.Fleet) ? null : throw new ArgumentException("Another government's ship.", nameof(ship));
        var heard = PortHeard(ship);
        if (LeadersPort is not { } here) return heard;
        return campaign.View().Escorts.SingleOrDefault(x => x.Id.Value == ship.Id)?.Station?.Value == here ? here : heard == here ? null : heard;
    }

    private string? PortHeard(Ship ship) => LastMove(ship, Reports) is { } move ? move.Facts.Station : ship.Station;

    /// <summary>The station the leader is at, or null at sea.</summary>
    public string? LeadersPort => world.Characters.Single(x => x.Id == Leader) is { Escort: { } aboard } ? PortHeard(ShipsOfHers.Single(x => x.Id == aboard))
        : world.Characters.Single(x => x.Id == Leader).Station;

    /// <summary>The last time a ship sailed or arrived, for all these reports say.</summary>
    public static Report? LastMove(Ship ship, IEnumerable<Report> told) =>
        Newest(told, x => x.Facts.Ship == ship.Id && x.Kind is EventKind.Departed or EventKind.Arrived);

    /// <summary>By when it happened: news of a departure can come after the ship herself. A ship can arrive and leave in one minute, but not the other way round.</summary>
    private static Report? Newest(IEnumerable<Report> told, Func<Report, bool> about) => told.Where(about).OrderBy(x => (x.Time, x.Kind == EventKind.Departed)).LastOrDefault();

    /// <summary>Her ships at the start and those that her yards have finished since, as far as she has heard. A new one has her yard as her first station.</summary>
    public IReadOnlyList<Ship> ShipsOfHers => Known.Ships;

    /// <summary>The way that a voyage takes, over one or more routes, or null if none leads there. Time and fuel count for the whole of its miles at once.</summary>
    public WayReading? Way(string from, string to) => campaign.Way(new(from), new(to));

    /// <summary>What she knows of one of her ships, with class, yard and day if a yard of hers has built it. Null for a ship she has not heard of and for another government's.</summary>
    public ShipReading? ReadingOf(string ship) => Known.Readings.FirstOrDefault(x => x.Id.Value == ship);

    private (SimTime At, IReadOnlyList<ShipReading> Readings, Ship[] Ships) Known
    {
        get
        {
            // The list is asked for again and again for one page, and only time can change it.
            if (ships is { } known && known.At == campaign.Now) return known;
            var readings = campaign.Ships(LeadersOffice);
            known = (campaign.Now, readings, [.. readings.Select(x => x.BuiltAt is { } yard ? new Ship(x.Id.Value, x.Fleet.Value, yard.Value, x.SpeedKnots, x.BurnMilliPerNm) : world.Escorts.Single(ship => ship.Id == x.Id.Value))]);
            ships = known;
            return known;
        }
    }

    private (SimTime At, IReadOnlyList<ShipReading> Readings, Ship[] Ships)? ships;

    /// <summary>Some order of hers acts in the next minute.</summary>
    public bool HasWaiting => campaign.View().Pending.Any(IsHers);

    /// <summary>Orders of hers to the fleet that act in the next minute, oldest first. A newer one can replace an older one.</summary>
    private IReadOnlyList<Order> Given => [.. Orders.Where(x => x.Entry is null && x.Order.Issuer == FleetPost.Id).Select(x => x.Order)];

    /// <summary>The same without orders for a ship at sea, because their result could tell when she arrives.</summary>
    public IReadOnlyList<Order> Waiting => [.. Given.Where(x => !AtSea(x.Command).Any())];

    /// <summary>The waiting orders for a ship at sea that this command would not replace. They act before it, if at all.</summary>
    public IEnumerable<Command> UnsureBefore(Command command) => Given.Select(x => x.Command).Where(x => AtSea(x).Any() && !Replaces(command, x));

    /// <summary>The waiting order that this command would replace, or null.</summary>
    public Command? ReplacedBy(Command command) => Given.Select(x => x.Command).LastOrDefault(x => Replaces(command, x));

    private static bool Replaces(Command command, Command waiting) => (waiting, command) switch
    {
        (SailConvoy a, SailConvoy b) => a.Convoy == b.Convoy,
        (DispatchEscort a, DispatchEscort b) => a.Escort == b.Escort,
        (MoveFleet a, MoveFleet b) => (a.Fleet, a.From) == (b.Fleet, b.From),
        (MoveFleet a, StayAt b) => (a.Fleet, a.From) == (b.Fleet, b.From),
        (StayAt a, MoveFleet b) => (a.Fleet, a.From) == (b.Fleet, b.From),
        (StayAt a, StayAt b) => (a.Fleet, a.From) == (b.Fleet, b.From),
        (RecallFleet a, RecallFleet b) => a == b,
        _ => false
    };

    /// <summary>
    /// The code that would refuse this instruction beside her waiting orders, or null. For a ship at sea it is the
    /// code of every minute but the last one, which must look like any other.
    /// </summary>
    public string? RefusalOf(Command command) => AtSea(command).Any() ? OrderCodes.UnderWay : campaign.Preview(Instruction(command), Waiting);

    /// <summary>Whether this waiting order will act if a new convoy order replaces the one that waits.</summary>
    public bool ActsBesideNewSailing(DispatchEscort waiting) =>
        campaign.Preview(Instruction(waiting), [.. Waiting.Where(x => x.Command is not SailConvoy)]) is null;

    /// <summary>How her promises would end by planned times if the fleet got this instruction beside her waiting orders.</summary>
    public IReadOnlyList<Forecast> Expect(Command command) => campaign.Forecast(Instruction(command), Waiting);

    /// <summary>The ships of hers that this command moves and that are at sea now.</summary>
    public IEnumerable<Ship> AtSea(Command command)
    {
        IEnumerable<EscortId> moved = command switch { DispatchEscort one => [one.Escort], SailConvoy sail => sail.Escorts, _ => [] };
        return ShipsOfHers.Where(ship => moved.Any(x => x.Value == ship.Id) && PortOf(ship) is null);
    }

    private Order Instruction(Command command) => new(FleetPost.Id, 1, command) { InstructedBy = LeadersOffice };

    public bool IsOwnStation(string station) => world.Stations.Single(x => x.Id == station).Government == Government;
    private bool IsOwn(Post post) => post.Kind == Post.StationKind ? IsOwnStation(post.Of) : IsOwnFleet(post.Of);
    private bool IsOwnFleet(string fleet) => world.Fleets.Single(x => x.Id == fleet).Government == Government;
    private bool IsHers(Order order) => order.DecidingOffice == LeadersOffice || order.Issuer == Leader;
}
