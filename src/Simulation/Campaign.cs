using System.Collections.Immutable;
using Maritime.Simulation.Battle;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.People;
using Maritime.Simulation.World;

namespace Maritime.Simulation;

/// <summary>
/// One running campaign and its only writer. Hosts give orders, advance time and read views.
/// Not safe for concurrent use.
/// </summary>
public sealed class Campaign
{
    private readonly Offices offices;
    private readonly OrderRules rules;
    private readonly WrittenOrders written;
    private readonly WarRules war;
    private readonly PeopleRules people;
    private readonly NewsRules news;
    private readonly HistoryRules history;
    private readonly SupplyRules supply;
    private readonly CargoRules cargo;
    private readonly DutyRules duty;
    private readonly LeaderRules leading;
    private readonly ForecastRules forecasts;
    private readonly StayRules stays;
    private readonly ZoneRules sea;
    private readonly Scenario scenario;
    private readonly WorldMap map;
    private readonly ImmutableSortedDictionary<string, Disruption> disruptions;
    private readonly string fingerprint;
    private CampaignState state;
    /// <summary>Whoever thinks of an order cannot know what a leader will order by herself, not even her own government, nor that a war will begin.</summary>
    private bool isTrial;

    private Campaign(Scenario scenario, WorldMap map, string fingerprint, CampaignState state)
    {
        offices = new(scenario.Details);
        news = new(scenario, offices);
        history = new(scenario, offices);
        people = new(scenario, offices, news);
        duty = new(scenario, offices);
        cargo = new(map, offices, people, duty);
        supply = new(scenario, offices, people, news, cargo);
        stays = new(scenario, people);
        rules = new(map, offices, people, supply, cargo, stays, duty);
        written = new(scenario, offices, rules, supply);
        war = new(scenario, offices, people, rules);
        sea = new(scenario, offices, people, stays, rules);
        leading = new(scenario, offices, people, news, supply);
        forecasts = new(offices, rules, cargo, supply);
        (this.scenario, this.map) = (scenario, map);
        disruptions = (scenario.Details?.Fixture?.Disruptions ?? []).ToImmutableSortedDictionary(x => x.Id, x => x, StringComparer.Ordinal);
        (this.fingerprint, this.state) = (fingerprint, state);
    }

    /// <exception cref="InvalidDataException">The scenario is invalid. The message is its code.</exception>
    public static Campaign Start(Scenario scenario, ulong seed)
    {
        ScenarioCheck.Inspect(scenario);
        var campaign = new Campaign(scenario, new(scenario), StateCodec.Fingerprint(scenario), new(
            Schedule<CampaignEvent>.Empty,
            new RandomStreams(seed),
            Fleet.From(scenario),
            ImmutableSortedDictionary.Create<string, Order>(StringComparer.Ordinal),
            [],
            [],
            Convoys.From(scenario),
            Stores.From(scenario),
            new(),
            ImmutableSortedDictionary.Create<string, int>(StringComparer.Ordinal),
            ImmutableSortedSet.Create<string>(StringComparer.Ordinal),
            Agreements.From(scenario.Details),
            ImmutableSortedSet.Create<string>(StringComparer.Ordinal),
            Posts.From(scenario),
            Society.From(scenario),
            new(),
            new(),
            new(),
            ImmutableSortedSet.Create<string>(StringComparer.Ordinal),
            new(),
            scenario.Details?.Battle is { } figures ? Engagements.Open(new Muster(figures).Rules) : null,
            ImmutableSortedDictionary<StationId, long>.Empty,
            ImmutableSortedDictionary.Create<string, string>(StringComparer.Ordinal)));
        campaign.state = campaign.supply.Begin(campaign.people.Begin(campaign.state));
        return campaign;
    }

    /// <exception cref="InvalidDataException">
    /// The scenario is invalid, or the save cannot be used with it. The message is the code. Nothing is changed.
    /// </exception>
    public static Campaign Load(Scenario scenario, ReadOnlyMemory<byte> save)
    {
        ScenarioCheck.Inspect(scenario);
        var map = new WorldMap(scenario);
        var fingerprint = StateCodec.Fingerprint(scenario);
        return new(scenario, map, fingerprint, StateCodec.Read(save, scenario, fingerprint, map));
    }

    /// <summary>The complete campaign at the last finished minute, including orders still pending.</summary>
    public byte[] Save() => StateCodec.Write(StateCodec.Encode(fingerprint, state));

    /// <summary>
    /// The same, after the days that were cut are safely in the archive. If one cannot be written, nothing is returned and all go on
    /// waiting. Store the bytes afterwards: a stop in between leaves parts that nothing uses, and the save before is whole.
    /// </summary>
    public byte[] Save(IHistoryArchive archive)
    {
        foreach (var day in Closed) archive.Write(day.Name, day.Content);
        Closed = [];
        return Save();
    }

    internal CampaignState State => state;

    /// <summary>Days that were cut and wait for the archive. No rule reads them, and the state holds only the name of the newest.</summary>
    internal ImmutableList<ClosedDay> Closed { get; private set; } = [];

    /// <summary>
    /// Keep the days that are cut until <see cref="Save(IHistoryArchive)"/> writes them. For whoever saves, from the start and after each
    /// loading. Without saves they would only pile up. No result depends on it, and a trial never keeps them.
    /// </summary>
    public bool KeepsHistory { get; set; }

    /// <summary>Another number is for tests.</summary>
    internal int MostRecords { get; set; } = HistoryRules.MostRecords;

    public SimTime Now => state.Schedule.Now;

    /// <summary>Queue an order for the next minute. The same order twice is reported and applied once.</summary>
    public Submission Submit(Order order)
    {
        if (rules.Unacceptable(order) is { } code) return new(code);
        var last = state.LastOrders.GetValueOrDefault(order.Issuer);
        var expected = (last?.Number ?? 0) + 1;
        if (order.Number > expected) return new(OrderCodes.Gap);
        if (order == last) return new(OrderCodes.Duplicate);
        if (order.Number == last?.Number) return new(OrderCodes.Conflict);
        if (order.Number < expected) return new(OrderCodes.Stale);
        state = state with
        {
            Schedule = state.Waiting.IsEmpty ? state.Schedule.Add(Now.Plus(1), Phase.Command, "", new OrdersDue()) : state.Schedule,
            Waiting = state.Waiting.Add(order),
            LastOrders = state.LastOrders.SetItem(order.Issuer, order)
        };
        return default;
    }

    /// <summary>Start a scripted disruption. It strikes in the next minute, once.</summary>
    public Submission Disrupt(string disruption)
    {
        if (disruption is null || !disruptions.ContainsKey(disruption)) return new(OrderCodes.UnknownDisruption);
        if (state.Disruptions.Contains(disruption)) return new(OrderCodes.DisruptionUsed);
        state = state with
        {
            Schedule = state.Schedule.Add(Now.Plus(1), Phase.Loss, disruption, new DisruptionDue(disruption)),
            Disruptions = state.Disruptions.Add(disruption)
        };
        return default;
    }

    /// <summary>The next number this issuer must use.</summary>
    public long NextNumber(string issuer) => (state.LastOrders.GetValueOrDefault(issuer)?.Number ?? 0) + 1;

    /// <summary>
    /// The code that would refuse this command if it were given now, or null. An order acts in the next
    /// minute, after its escorts may have arrived and a day may have closed. Orders still waiting are ignored. Name an office to
    /// check its authority too. Then a port of another government does not say that it has too little fuel.
    /// </summary>
    public string? Preview(Command command, string? office = null)
    {
        if (!rules.IsKnown(command)) return OrderCodes.Command;
        if (OrderRules.Texts(command).Contains(null)) return OrderCodes.Text;
        return rules.Refusal(WhenOrdersAct(office is not null && offices.Find(office) is { } asking ? supply.WithoutStocksAbroad(state, asking.Government) : state), Now.Plus(1), office, command);
    }

    /// <summary>The ships and stocks of the next minute, before any order.</summary>
    private CampaignState WhenOrdersAct(CampaignState start)
    {
        var next = Now.Plus(1);
        if (landed is not { } known || known.Next != next || !ReferenceEquals(known.Before, start.Fleet))
            landed = known = new(start.Fleet, next, start.Fleet.Escorts.Where(x => x.Value.Voyage is { } voyage && voyage.Arrives == next && !rules.LeavesAtOnce(start, x.Key, voyage.To) && !StayRules.IsHeld(start, x.Key)).Aggregate(start.Fleet, (moved, x) => moved.Arrive(x.Key, next)));
        return supply.At(start with { Fleet = known.After }, next);
    }

    /// <summary>
    /// The last answer to where the ships are in the next minute. Hundreds of questions may be asked in one minute, and to go through
    /// every ship for each of them took most of the time in a large world. No part of the state.
    /// </summary>
    private Landed? landed;

    private sealed record Landed(Fleet Before, SimTime Next, Fleet After);

    /// <summary>
    /// The way that ships and cargo take from one station to another, with its miles and the stations between. Null if no route leads there,
    /// for a station to itself and for an unknown one. The map is no secret, so no office is asked for.
    /// </summary>
    public WayReading? Way(StationId from, StationId to) => map.Way(from, to) is { } way ? new(way.Past, way.Miles) : null;

    /// <summary>
    /// What it would take to send the ships of a fleet from one station to each other one, if the order were given now. The fleet's
    /// office and its leader's may ask, and are answered for all that whoever holds the office has heard. Null for anyone else and for an unknown
    /// station or fleet. Orders that still wait are ignored. What promises a move would break, a forecast says.
    /// </summary>
    public FleetMoves? Moves(string office, FleetId fleet, StationId from)
    {
        if (offices.Find(office) is not { } asking || !state.Fleet.HasFleet(fleet) || !map.Contains(from) || !offices.MoversOf(fleet).Contains(asking.Id)) return null;
        // Nobody has heard anything at a vacant post. Its leader asks for herself.
        if (people.HolderOf(state, office) is not { } person) return null;
        return rules.Moves(WhenOrdersAct(ForTrial(AsHeard(person), person, office)), Now.Plus(1), offices.PostOf(fleet.Value), fleet, from, asking.Kind == OfficeKind.Leader);
    }

    /// <summary>
    /// What it would take to let a fleet stay in the waters of a station for some days, if the order were given now. Whoever may ask
    /// for <see cref="Moves"/> may ask this, and is answered in the same way.
    /// </summary>
    public StayOffer? Stay(string office, FleetId fleet, StationId from, StationId waters, int days)
    {
        if (Moves(office, fleet, from) is null || !map.Contains(waters)) return null;
        return rules.OfferStay(WhenOrdersAct(ForTrial(AsHeard(people.HolderOf(state, office)), people.HolderOf(state, office), office)), Now.Plus(1), offices.PostOf(fleet.Value), new(fleet, from, waters, days),
            offices.IsLeaders(office));
    }

    /// <summary>
    /// What it would take to send cargo from a station to each other one, the nearest first, if the order were given now. The
    /// station's office and its leader's may ask, and are answered as for <see cref="Moves"/>. Null for anyone else, for an unknown station and in a scenario without merchant ships.
    /// </summary>
    /// <param name="goods">What would be sent. Null while nothing is chosen: a code then says what stops even one unit of every good.</param>
    public IReadOnlyList<MoveOffer>? Shipping(string office, StationId from, GoodAmounts? goods = null)
    {
        if (offices.Find(office) is not { } asking || !state.Stores.Stations.ContainsKey(from)) return null;
        if (asking.Id != offices.PostOf(from.Value) && asking.Id != Offices.LeaderOf(offices.GovernmentOf(from))) return null;
        if (people.HolderOf(state, office) is not { } person) return null;
        return rules.Shipping(WhenOrdersAct(ForTrial(AsHeard(person), person, office)), Now.Plus(1), offices.PostOf(from.Value), from, goods, asking.Kind == OfficeKind.Leader);
    }

    /// <summary>
    /// What each of these orders for cargo would do to the stores of both ports within a year, if it alone were given now and nothing else
    /// changed. Whoever may ask for <see cref="Shipping"/> may ask this. Null for anyone else, for a vacant office, and where no days close or
    /// no merchant ships sail. It plays a year for each order and once more, so ask for all at once, and not for each picture.
    /// </summary>
    public IReadOnlyList<CargoForecast>? ForecastCargo(string office, params IReadOnlyList<CargoPlan> plans)
    {
        if (offices.Find(office) is not { Kind: OfficeKind.Leader or OfficeKind.Station } asking || state.Stores.Rules.Shipping is null || people.HolderOf(state, office) is not { } person) return null;
        return forecasts.Of(state, WhenOrdersAct(ForTrial(AsHeard(person), person, office)), Now.Plus(1), asking, plans);
    }

    /// <summary>
    /// The code that would refuse this order if it were given now together with these others of the same office, or null. It
    /// answers for all that the person who decides the order has heard: a ship that sailed unheard counts as in port, and one that is late unheard as in time. The order
    /// itself can then still be refused, or pass where this names a code: a ship that is late unheard counts as arrived, and would need fuel.
    /// </summary>
    public string? Preview(Order order, params IReadOnlyList<Order> others)
    {
        var office = rules.AsItCounts(state, order).DecidingOffice;
        var decider = people.HolderOf(state, office);
        var (trial, number) = Trial(ForTrial(AsHeard(decider), decider, office), order, others);
        if (number == 0) return OrderCodes.Command;
        trial.AdvanceTo(Now.Plus(1));
        // The newest entries are those of this one minute.
        for (var index = trial.state.Log.Count - 1; index >= 0 && trial.state.Log[index].Time > Now; index--)
            if (trial.state.Log[index] is OrderRefused refused && refused.Order.Issuer == order.Issuer && refused.Order.Number == number) return refused.Code;
        return null;
    }

    private CampaignState AsHeard(string? person) => supply.AsKnownTo(news.AsKnownTo(state, person), person);

    /// <summary>What an order of this office finds, for all that whoever decides it may know.</summary>
    private CampaignState ForTrial(CampaignState heard, string? person, string office) => news.WithoutUnheard(heard, person, office, rules.WayHome) is var known
        && offices.Find(office) is { } asking ? supply.WithoutStocksAbroad(known, asking.Government) : known;

    /// <summary>A copy in which only these orders wait, with fresh numbers. The number of the first is 0 if it cannot be given.</summary>
    private (Campaign Trial, long Number) Trial(CampaignState start, Order order, IEnumerable<Order> others)
    {
        var trial = new Campaign(scenario, map, fingerprint, start with
        {
            Waiting = [],
            // Nobody can know of an interruption that is about to strike.
            Schedule = start.Schedule.Pending.Values.Where(item => item is OrdersDue or DisruptionDue)
                .Aggregate(start.Schedule, (schedule, item) => schedule.Cancel(item))
        })
        { MostRecords = MostRecords, isTrial = true };
        foreach (var other in others) trial.Submit(other with { Number = trial.NextNumber(other.Issuer) });
        var number = trial.NextNumber(order.Issuer);
        return (trial, trial.Submit(order with { Number = number }).IsQueued ? number : 0);
    }

    /// <summary>Finish every minute up to the target. On an unexpected error nothing changes.</summary>
    public void AdvanceTo(SimTime target)
    {
        if (target < Now || target > SimTime.Limit) throw new ArgumentOutOfRangeException(nameof(target));
        var (next, closed) = (state, Closed);
        do
        {
            // The oldest days are cut after the first minute of a day, so the steps of the clock change nothing.
            var midnight = new SimTime((History.DayOf(next.Schedule.Now) + 1) * SimTime.MinutesPerDay);
            var stop = midnight < target ? midnight : target;
            while (next.Schedule.Take(stop) is { } due) next = Handle(next with { Schedule = due.Remaining }, due.Key.Time, due.Item);
            next = next with { Schedule = next.Schedule.FinishAt(stop) };
            if (stop != midnight) continue;
            (next, var days) = history.Cut(next, midnight, MostRecords);
            if (KeepsHistory) closed = closed.AddRange(days);
        }
        while (next.Schedule.Now < target);
        (state, Closed) = (next, closed);
    }

    public CampaignView View() => new(
        Now,
        [.. state.Fleet.Escorts.Select(pair => new EscortView(pair.Key, pair.Value.Station,
            pair.Value.Voyage is { } v ? new(v.From, v.To, v.Departed, v.Arrives, v.Stay is { } stay ? new(stay.Waters, stay.There, stay.Leaves) : null) : null))],
        state.Waiting,
        state.Log,
        [.. state.Stores.Stations.Select(pair => new StationView(pair.Key, pair.Value.Stock[state.Stores.ShipGood], pair.Value.Reserve[state.Stores.ShipGood]))],
        [.. state.Convoys.Plans.Select(pair => View(pair.Key, pair.Value, state.Convoys.Voyages.GetValueOrDefault(pair.Key)))],
        ViewPeople(),
        [.. state.Delegated.Select(id => new FleetId(id))],
        history.View(state));

    private PeopleView ViewPeople() => new(
        [.. (scenario.Details?.Posts ?? []).Select(post => post.Id).Order(StringComparer.Ordinal).Select(post =>
            new PostView(post, state.Posts.Holders.GetValueOrDefault(post), state.Posts.Appointed.GetValueOrDefault(post)?.Officer))],
        [.. state.Society.Commitments.Values.Select(x => new CommitmentView(x.Id, x.Kind, x.By, x.To, x.Station, x.Due, x.Outcome, x.IsMakersFault, x.IsSettled))],
        [.. state.Society.Letters.Values.Select(x => new LetterView(x.Id, x.From, x.To, x.Commitment, x.Offer, x.Sent, x.ReplyBy, x.Answer))],
        [.. (scenario.Details?.Fixture?.Promises ?? []).OrderBy(x => x.Id, StringComparer.Ordinal).Select(x => new PromiseView(x.Id, x.Convoy, x.By, x.To,
            x.Escorts, new(x.Deadline), state.Society.Promises.GetValueOrDefault(x.Id)?.Outcome ?? Outcome.Open, state.Society.Promises.GetValueOrDefault(x.Id)?.Supplied ?? 0))],
        [.. state.Society.Trusts.Values.Select(x => new StandingView(x.From, x.To, x.Value < Trust.Start ? Standing.Cooler : Standing.Warmer))]);

    /// <summary>How many reports this reader has had, those of the days that were cut included.</summary>
    public long ReportCount(string observer) => state.Knowledge.Readers.GetValueOrDefault(observer)?.Count ?? 0;

    /// <summary>
    /// What a post, a leader's office or a person has been told, oldest first. A person's list includes
    /// what she learned while she held a post. Of the days that were cut it has only what something still refers to.
    /// </summary>
    public IReadOnlyList<Report> Reports(string observer) => [.. state.Knowledge.Of(observer).Select(known => Show(observer, known, state.Events[known.Event]))];

    /// <summary>
    /// Those that <see cref="Reports"/> no longer has, from the archive: the newest page first. It reads files, so ask when somebody wants to
    /// see them and not for each picture. The pages belong to the reports as they were before the first page. Once a midnight has passed, read
    /// <see cref="Reports"/> again and begin with null: days may have been cut, and a report would be there twice or not at all.
    /// </summary>
    /// <param name="from">The Next of the page before, or null for the newest.</param>
    public EarlierReports Earlier(IHistoryArchive archive, string observer, ReportPlace? from = null) =>
        new HistoryPages(state, Closed, archive, news.Delay, (known, item) => Show(observer, known, item)).Of(observer, from, 100);

    private Report Show(string observer, Known known, EventRecord item) => Knowledge.Show(known, item.Kind, item.Time, item.Facts, item.Order, IsOfHers(observer, item));

    /// <summary>What was left in a port is for the leader of that port.</summary>
    private bool IsOfHers(string observer, EventRecord item) => item.Kind switch
    {
        EventKind.CargoSailed or EventKind.Departed => item.Facts.From,
        EventKind.CargoArrived => item.Facts.Station,
        _ => null
    } is not { } station || offices.GovernmentOf(new StationId(station)) == offices.Find(observer)?.Government;

    /// <summary>
    /// What a leader's office or a station's own has heard of the stocks of a station of its government. The figures are those of
    /// the last closed day whose news have arrived. Null for anyone else.
    /// </summary>
    public StationReading? Read(string office, StationId station) => supply.Read(state, office, station);

    /// <summary>
    /// The first day on which the station will lack each good it uses, or since when it does, for all that this office has heard. The
    /// days are played on with the cargo of which this office has heard that it sailed, and with the standing shipments it has heard of. A leader's
    /// office lets them take what the sender has, as far as it knows. A station does not know what others have, so it counts on the
    /// whole amounts. What else will be ordered and what a project yields are left out. A good that lasts longer than a year is left out. Null for
    /// whoever may not read of the station. For more than one station ask for all of them, which takes as long as one.
    /// </summary>
    public IReadOnlyList<ShortDay>? ShortDays(string office, StationId station) => supply.ShortDays(state, office, station);

    /// <summary>The same for all stations of which this office may read: a leader's office for those of its government, a station's for its own.</summary>
    public IReadOnlyDictionary<StationId, IReadOnlyList<ShortDay>> ShortDays(string office) => supply.ShortDays(state, office);

    /// <summary>
    /// What needs an office now, for all that it has heard: what is short, what will be within so many days, which shipments did not
    /// sail, and which ships were finished of which it heard in the last 1,440 minutes. In this order. For a leader's office, or for
    /// a station's own. Empty for anyone else. It counts days ahead, so ask after a midnight, news or an order and keep the answer,
    /// and do not ask for each picture.
    /// </summary>
    public IReadOnlyList<Alert> Alerts(string office, int days) => leading.Alerts(state, office, days);

    /// <summary>A few figures on all stations and ships of a leader's government. Null for anyone but her office. Ask as seldom as for <see cref="Alerts"/>.</summary>
    public Overview? Overview(string office) => leading.Overview(state, office, rules.WayHome);

    /// <summary>
    /// The ships of an office's government that were not sunk, for all it has heard: those of the scenario, and those that its yards have finished. Such a ship is on the list for
    /// whoever has read of her or sees her, and for everyone once the news have had their time. Empty for an unknown office.
    /// </summary>
    public IReadOnlyList<ShipReading> Ships(string office)
    {
        if (offices.Find(office) is not { } asking) return [];
        var unheard = news.UnheardShips(state, people.HolderOf(state, office), office).ToHashSet();
        var blows = news.UnheardBlows(state, people.HolderOf(state, office), office);
        var names = scenario.Details!.Governments.First(x => x.Id == asking.Government).ShipNames is not { Length: > 0 } list ? [] : state.Fleet.Built
            .Where(x => offices.GovernmentOf(new FleetId(x.Value.Fleet)) == asking.Government).OrderBy(x => x.Value.Day).ThenBy(x => x.Value.Station, StringComparer.Ordinal)
            .Zip(list).ToDictionary(x => x.First.Key, x => x.Second);
        return [.. NewsRules.Afloat(state, blows).Where(x => offices.GovernmentOf(state.Fleet.FleetOf(x)) == asking.Government && !unheard.Contains(x)).Select(x =>
            state.Fleet.Built.GetValueOrDefault(x) is var built ? new ShipReading(x, state.Fleet.FleetOf(x), state.Fleet.Speed(x), state.Fleet.Burn(x),
                built?.Hull, built is null ? null : new StationId(built.Station), built?.Day, state.Fleet.ClassOf(x), names.GetValueOrDefault(x),
                sea.MostHullPoints(state, x) is { } most ? blows.TryGetValue(x, out var blow) ? blow.Facts.HullBefore : state.Fleet.Damaged.GetValueOrDefault(x, most) : null, sea.MostHullPoints(state, x)) : null!)];
    }

    /// <summary>The project of a government, for its leader's office. Null for anyone else, and before it has begun.</summary>
    public ProjectReading? Project(string office) => supply.Project(state, office);

    /// <summary>
    /// How a government stands with each other one: who admits whose warships, and what is owed for the fuel they took, for all that the
    /// leader's office has heard. Empty for any other office.
    /// </summary>
    public IReadOnlyList<AccessReading> Access(string office)
    {
        if (offices.Find(office) is not { Kind: OfficeKind.Leader, Government: var own }) return [];
        var told = news.AgreementsAsTold(state, own);
        return [.. scenario.Details!.Governments.Select(x => x.Id).Where(x => x != own).Order(StringComparer.Ordinal).Select(x =>
            new AccessReading(x, told.Admits(x, own), told.Admits(own, x), news.OwedAsTold(state, office, x, own), news.OwedAsTold(state, office, own, x)))];
    }

    /// <summary>The governments with which that of an office is at war, by identifier. Everyone knows of a war from the minute it begins. Empty for an unknown office.</summary>
    public IReadOnlyList<EnemyReading> Enemies(string office) => offices.Find(office) is not { Government: var own } ? []
        : [.. scenario.Details!.Governments.Select(x => x.Id).Where(x => state.Wars.AreEnemies(own, x)).Order(StringComparer.Ordinal).Select(x => new EnemyReading(x, state.Wars.SinceDay(own, x)))];

    /// <summary>Every sea zone and who holds it, by name, for all that an office has heard. Empty for an unknown office and in a scenario without battles.</summary>
    public IReadOnlyList<ZoneReading> Zones(string office) => offices.Find(office) is null ? [] : sea.ReadZones(state, office);

    /// <summary>Who holds a post, for all that a leader's office has been told. Null for a vacant post and for one of another government.</summary>
    public string? HolderAsTold(string leadersOffice, string post) => offices.Find(leadersOffice) is { Kind: OfficeKind.Leader } leader
        && offices.Find(post)?.Government == leader.Government ? news.PostsAsTold(state, leadersOffice).Holders.GetValueOrDefault(post) : null;

    /// <summary>How a person stands with a leader, for all that the leader has been told.</summary>
    public Standing StandingAsTold(string person, string leader) => news.TrustAsTold(state, person, leader) switch
    {
        < Trust.Start => Standing.Cooler,
        > Trust.Start => Standing.Warmer,
        _ => Standing.Unchanged
    };

    /// <summary>
    /// The officers who could take a post, the best first. Only a leader's office reads abilities, and only of its own officers.
    /// Empty for anyone else, for a post of another government, and in a world without abilities.
    /// </summary>
    public IReadOnlyList<Candidate> Candidates(string office, string post) =>
        scenario.Details is { Fitness: { } weights } file && offices.Find(office) is { Kind: OfficeKind.Leader } leader
            && file.Posts.FirstOrDefault(x => x.Id == post) is { } wanted && offices.Find(post)!.Government == leader.Government
            ? [.. file.Characters.Where(x => x.Abilities is not null && x.Government == leader.Government && !news.IsLostAsTold(state, x.Id, people.HolderOf(state, office), office))
                .Select(x => (Officer: x, Fit: Duty.Fit(weights, wanted.Kind, x.Abilities!)))
                .Select(x => new Candidate(x.Officer.Id, x.Officer.Abilities!, x.Fit, duty.Change(wanted.Kind, x.Fit), LoadingWith(wanted, duty.Change(wanted.Kind, x.Fit))))
                .OrderByDescending(x => x.Fit).ThenBy(x => x.Officer, StringComparer.Ordinal)]
            : [];

    private long? LoadingWith(Post post, int change) => post.Kind == Post.StationKind && state.Stores.Rules.Shipping is not null
        ? Duty.Loading(state.Stores.Rules.ShippingFrom(new(post.Of)), change) : null;

    /// <summary>
    /// How open commitments and convoy promises would end if this order were given now, with these others of the
    /// same office, and no other followed. It covers only what the person who decides the order answers for.
    /// Orders that wait and are not named are ignored.
    /// Anything that depends on a ship already delayed is left out, because her new arrival is not known. If that
    /// person has not heard of the delay, it counts as if there were none.
    /// Empty if the order could not be given.
    /// </summary>
    public IReadOnlyList<Forecast> Forecast(Order order, params IReadOnlyList<Order> others)
    {
        var office = rules.AsItCounts(state, order).DecidingOffice;
        var decider = people.HolderOf(state, office);
        var known = AsHeard(decider);
        var (trial, number) = Trial(ForTrial(known, decider, office), order, others);
        if (number == 0) return [];
        var (commitments, promises) = people.Foreseeable(known, decider);
        var end = commitments.Select(x => x.Due).Concat(promises.Select(x => new SimTime(x.Deadline))).Append(Now.Plus(1)).Max();
        trial.AdvanceTo(end);
        return [.. commitments.Select(x => trial.state.Society.Commitments[x.Id]).Select(x => new Forecast(x.Id, x.Outcome, x.IsMakersFault))
            .Concat(promises.Select(x => trial.state.Society.Promises[x.Id]).Select(x => new Forecast(x.Id, x.Outcome, x.IsLeadersFault)))
            .OrderBy(x => x.Id, StringComparer.Ordinal)];
    }

    private static ConvoyView View(ConvoyId id, Convoy plan, ConvoyVoyage? voyage) => new(
        id, new(plan.From), new(plan.To), voyage is null ? [.. plan.Escorts.Select(ship => new EscortId(ship)).Order()] : voyage.Escorts,
        [.. plan.Escorts.Select(ship => new EscortId(ship)).Order()], voyage?.Departed, voyage?.Arrives.Plus(-voyage.Delay), voyage?.Arrives);

    /// <summary>Identifies the complete state. Equal campaigns have equal checksums on every platform.</summary>
    public string Checksum() => StateCodec.Checksum(StateCodec.Encode(fingerprint, state));

    /// <summary>As the checksum, without the marks of who decided. A player and an AI that give the same orders get the same.</summary>
    public string EffectsChecksum() => StateCodec.Checksum(StateBytes(withDeciders: false));

    internal byte[] StateBytes(bool withDeciders) => StateCodec.Encode(fingerprint, withDeciders ? state : StateCodec.WithoutDeciders(state));

    private CampaignState Handle(CampaignState before, SimTime now, CampaignEvent item)
    {
        switch (item)
        {
            case OrdersDue:
                // A fleet can go out into the waters of its own port, or leave some, in the minute of the order.
                return rules.CarryOut(before, now) is var ordered && before.Waiting.Exists(x => x.Command is StayAt or RecallFleet) ? sea.LookLater(ordered, now, Phase.LateContact) : ordered;
            case ContactDue { IsLate: var isLate }:
                // Whoever thinks of an order cannot know whom a ship will meet, nor how a battle ends that lasts now.
                return isTrial ? before : sea.Meet(before, now, isLate);
            case BattleDue { Battle: var battle }:
                return isTrial ? before : sea.Advance(before, now, battle);
            case EscortDue { Escort: var staying } when before.Fleet.Escorts[staying].Voyage!.Arrives != now:
                return sea.LookLater(stays.Pass(before, now, staying), now, Phase.Contact);
            case EscortDue { Escort: var escort }:
                var docked = before.Fleet.Arrive(escort, now);
                var station = docked.Escorts[escort].Station!.Value;
                // From the waters of her own port she comes in the minute in which she leaves them.
                return sea.LookLater(rules.LeaveEnemies(people.Arrived(before with
                {
                    Fleet = docked,
                    Log = before.Log.Add(new EscortArrived(now, escort, station))
                }, now, [escort], station.Value, null), now, [escort]), now, Phase.Contact);
            case ConvoyDue { Convoy: var convoy }:
                var ended = before.Convoys.Voyages[convoy];
                var (ships, port) = (ended.Escorts, before.Convoys.Plans[convoy].To);
                return people.Arrived(before with
                {
                    Fleet = ships.Aggregate(before.Fleet, (fleet, ship) => fleet.Arrive(ship, now)),
                    Log = before.Log.AddRange(ships.Select(ship =>
                        new EscortArrived(now, ship, new(port))))
                }, now, ships, port, ended);
            case DisruptionDue { Disruption: var id }:
                var struck = new ConvoyId(disruptions[id].Convoy);
                if (!before.Convoys.IsAtSea(struck, now))
                    return before with { Log = before.Log.Add(new DisruptionIgnored(now, id)) };
                var (convoys, slowed, arrives) = before.Convoys.Postpone(before.Fleet, struck, disruptions[id].Delay, now);
                return people.Delayed(before with
                {
                    Convoys = convoys,
                    Fleet = slowed,
                    Schedule = before.Schedule.Move(new ConvoyDue(struck), arrives),
                    Log = before.Log.Add(new ConvoyDelayed(now, struck, id, arrives))
                }, now, struck);
            case PromiseDue due:
                return people.PromiseDue(before, now, due.Promise);
            case CommitmentDue due:
                return people.CommitmentDue(before, now, due.Commitment);
            case LetterDue due:
                return people.LetterDue(before, now, due.Letter);
            case PeopleDue:
                return people.EndMinute(before, now);
            case DayDue:
                var closed = supply.Close(before, now);
                if (isTrial) return closed;
                var tried = written.Try(war.Begin(closed, now), now);
                // A new war, or a fleet that goes out into the waters of its own port by a written order.
                return ReferenceEquals(tried.Wars, closed.Wars) && tried.Written.Count == closed.Written.Count ? tried : sea.LookLater(tried, now, Phase.LateContact);
            case CargoDue due:
                return cargo.Arrive(before, now, due.Cargo);
            case ShipmentsDue:
                return cargo.SendShipments(before, now);
            case NewsDue due:
                return news.Deliver(before, due.Event);
            default:
                throw new NotSupportedException(item.GetType().Name);
        }
    }
}
