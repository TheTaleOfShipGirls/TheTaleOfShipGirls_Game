using System.Collections.Immutable;
using Maritime.Simulation.Government;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.People;

namespace Maritime.Simulation;

/// <summary>
/// When each reader hears of an event: at once, or after the news delay of the scenario. See docs/adr/0012-news-takes-time.md.
/// It asks several modules where people are, so it stands above them.
/// </summary>
internal sealed class NewsRules(Scenario scenario, Offices offices)
{
    private readonly ImmutableSortedDictionary<string, Character> characters = Society.Sorted(scenario.Details?.Characters ?? [], x => x.Id);

    /// <summary>Minutes. 0 means that everyone hears of everything at once.</summary>
    public long Delay { get; } = scenario.Details?.NewsDelay ?? 0;

    // Who is where

    public EscortState? ShipOf(CampaignState state, string person) =>
        characters[person].Escort is { } ship ? state.Fleet.Escorts.GetValueOrDefault(new(ship)) : null;

    /// <summary>Whether she was sunk with her ship.</summary>
    public bool IsLost(CampaignState state, string person) => characters.GetValueOrDefault(person)?.Escort is { } ship && state.Fleet.Sunk.Contains(new(ship));

    /// <summary>The same, once the news of it have arrived. Until then everything that was open between her and others is.</summary>
    public bool IsLostForAll(CampaignState state, string person) => IsLost(state, person) && !state.Knowledge.OnTheWay.Keys.Any(x => state.Events.Find(x) is { Kind: EventKind.ShipSunk } sunk && sunk.Facts.Ship == characters[person].Escort);

    public string? StationOf(CampaignState state, string person) =>
        ShipOf(state, person) is { } ship ? ship.Station?.Value : characters[person].Station;

    // Telling

    /// <param name="about">The order that led to the event, if it is not the event's own.</param>
    /// <param name="own">The event's own order. The office that gave or decided it hears at once.</param>
    public CampaignState Tell(CampaignState state, EventRecord item, IEnumerable<Observer> told, string? about, Order? own)
    {
        var order = item.Order ?? about;
        // Only the leader, the office that asked and their holders may read of a silence.
        if (order is not null)
        {
            string[] aware = [Offices.IssuerOf(order), Offices.LeaderOf(offices.Find(Offices.IssuerOf(order))!.Government)];
            told = Knowledge.Discreet(told, [.. aware, .. aware.Select(office => state.Posts.HolderOf(offices, office)).OfType<string>()]);
        }
        if (Delay == 0) return Learn(state, item, order, told, null);
        var all = told.ToLookup(x => HearsAtOnce(state, item, x, own));
        state = Learn(state, item, order, all[true].Select(x => AsHeardHere(state, item, x)), null);
        if (!all[false].Any()) return state;
        // Who holds the office is asked when the news arrive.
        var news = new News(item.Id, order, [.. all[false].Select(x => x with { Holder = null }).DistinctBy(x => x.Id)]);
        return state with
        {
            Knowledge = state.Knowledge with { OnTheWay = state.Knowledge.OnTheWay.Add(item.Id, news) },
            Schedule = state.Schedule.Add(item.Time.Plus(Delay), Phase.Report, "", new NewsDue(item.Id))
        };
    }

    /// <summary>News reach everyone who has not heard of the event in another way.</summary>
    public CampaignState Deliver(CampaignState state, long number)
    {
        var news = state.Knowledge.OnTheWay[number];
        var item = state.Events[number];
        state = state with { Knowledge = state.Knowledge with { OnTheWay = state.Knowledge.OnTheWay.Remove(number) } };
        return Learn(state, item, news.Order, news.Readers.Select(x => offices.Find(x.Id) is { Kind: OfficeKind.Person }
            ? x : x with { Holder = state.Posts.HolderOf(offices, x.Id) }), item.Time.Plus(Delay));
    }

    private CampaignState Learn(CampaignState state, EventRecord item, string? order, IEnumerable<Observer> told, SimTime? late) => state with
    {
        Knowledge = state.Knowledge.Learn(item.Id, item.Time, late, item.Order is null ? null : Offices.IssuerOf(item.Order), order, told, offices.IsLeaders)
    };

    /// <summary>An order reaches those it names at once. What happens is seen by whoever is there, and by the office of the place.</summary>
    private bool HearsAtOnce(CampaignState state, EventRecord item, Observer reader, Order? own)
    {
        if (own is not null && (reader.Id == own.Issuer || reader.Id == own.DecidingOffice)) return true;
        if (item.Kind is EventKind.Appointed or EventKind.Overtaken or EventKind.Refused or EventKind.Replaced or EventKind.WarBegan) return true;
        // A recall names the ships that are left. If the leader did not order it, she hears that only after the battle that left them.
        if (item.Kind == EventKind.Recalled) return offices.Find(reader.Id) is not { Kind: OfficeKind.Leader } || !HasUnheardBattle(state, item);
        // A meeting is judged by the clock, and both know the hour. That someone kept her word by sailing has to be told.
        if (item.Kind == EventKind.CommitmentJudged && reader.Reason != Reasons.SailedInConvoy) return true;
        // Both see the deadline of a letter pass. An answer has to travel.
        if (item.Kind == EventKind.LetterClosed && own is null) return true;
        // A battle is seen by whoever is in it, and their offices hear of it as if they were.
        if (IsOfBattle(item.Kind) && offices.Find(reader.Id) is { Kind: not OfficeKind.Leader }) return true;
        var facts = item.Facts;
        var sailing = item.Kind == EventKind.CommitmentJudged ? ShipOf(state, facts.Person!)!.Voyage : null;
        var place = item.Kind switch
        {
            EventKind.Departed or EventKind.Assigned or EventKind.CargoSailed => facts.From,
            EventKind.Arrived or EventKind.CargoArrived or EventKind.ShortageBegan or EventKind.ShortageEnded or EventKind.HullLaidDown or EventKind.HullFinished or EventKind.ProjectEnded or EventKind.GunsReported => facts.Station,
            EventKind.PromiseJudged => state.Convoys.Plans[new(facts.Convoy!)].To,
            EventKind.TookPost or EventKind.LetterSent => StationOf(state, facts.Person!),
            EventKind.LetterClosed => StationOf(state, own!.Issuer),
            EventKind.CommitmentJudged => sailing!.From.Value,
            _ => null
        };
        if (offices.Find(reader.Id) is { Kind: OfficeKind.Station } port && port.Of == place) return true;
        var person = offices.Find(reader.Id) is { Kind: OfficeKind.Person } ? reader.Id : reader.Holder;
        return person is not null && (person == facts.Person && item.Kind is not (EventKind.LetterClosed or EventKind.Assigned)
            || place is not null && StationOf(state, person) == place
            || ShipOf(state, person)?.Voyage?.Convoy is { } convoy && convoy.Value == (item.Kind switch
            {
                EventKind.Departed or EventKind.Assigned or EventKind.Delayed => facts.Convoy,
                EventKind.CommitmentJudged => sailing!.Convoy?.Value,
                _ => null
            })
            // Whoever sails in a move of her fleet sees the others sail, and what happens to all of them on a stay.
            || (item.Kind == EventKind.Departed && own?.Command is MoveFleet or StayAt || item.Kind is EventKind.StayBegan or EventKind.StayEnded) && ShipOf(state, person)?.Voyage is { } hers && state.Fleet.Escorts[new(facts.Ship!)].Voyage is { } theirs
                && hers with { Pace = null } == theirs with { Pace = null } && state.Fleet.FleetOf(new(characters[person].Escort!)) == state.Fleet.FleetOf(new(facts.Ship!)));
    }

    /// <summary>Whether news of a battle of this fleet are on the way, wherever it was.</summary>
    private static bool HasUnheardBattle(CampaignState state, EventRecord recall) => state.Knowledge.OnTheWay.Keys.Select(x => state.Events[x]).Any(x => x.Kind is EventKind.ShipReported or EventKind.ShipSunk
        && state.Fleet.FleetOf(new(x.Facts.Ship!)) == state.Fleet.FleetOf(new(recall.Facts.Ship!)));

    /// <summary>
    /// Whoever sees that a convoy is missing need not know why yet: not that it was delayed, not who sent it, and not even
    /// whether it sailed. If it is there with too few ships, they can say why.
    /// </summary>
    private Observer AsHeardHere(CampaignState state, EventRecord item, Observer reader)
    {
        if (item.Kind != EventKind.PromiseJudged || item.Facts.Supplied > 0) return reader;
        var convoy = new ConvoyId(item.Facts.Convoy!);
        var isKnown = reader.Reason switch
        {
            Reasons.RouteInterrupted => HasHeard(id => KnowsOfDelay(state, id, convoy)),
            Reasons.ByLeader or Reasons.LeaderSilent or Reasons.ByOffice => HasHeard(id => Knows(state, id, state.Passages.Convoys[convoy.Value].Departure)),
            // The post that gives the order knows that it gave none.
            Reasons.NotSailed => reader.Id == offices.PostOf(state.Convoys.Plans[convoy].Fleet),
            _ => false
        };
        return isKnown ? reader : reader with { Reason = Reasons.NotArrived };

        bool HasHeard(Func<string, bool> knows) => knows(reader.Id) || reader.Holder is { } holder && knows(holder);
    }

    // Asking

    public bool Knows(CampaignState state, string reader, long item, SimTime time) => state.Knowledge.Find(reader, item, time, Delay) is not null;

    public bool Knows(CampaignState state, string reader, long item) => Knows(state, reader, item, state.Events[item].Time);

    /// <summary>
    /// Whether a sailing is still news to come for this person: neither she nor an office of hers has read of it or of a later move of
    /// that ship, and the ship does not lie in the port where she is. The ships of a convoy sail together, so what she knows of one
    /// tells of all. News of a minute come at its end.
    /// </summary>
    /// <param name="now">The minute that is played. The clock of the state stands still until the whole step is done.</param>
    public bool IsUnheard(CampaignState state, SimTime now, string person, long departure) =>
        Delay > 0 && state.Events[departure] is { } sailed && sailed.Time.Plus(Delay) >= now && Unheard(state, person, [sailed]).Count > 0;

    /// <summary>Those of these sailings, oldest first, that are still news to come for this person. The record is walked once for all of them.</summary>
    private List<EventRecord> Unheard(CampaignState state, string person, IEnumerable<EventRecord> sailings)
    {
        var open = sailings.Where(x => !HasHeard(state, person, x)).Select(x => (Sailed: x, Ships: ShipsOf(state, x))).ToList();
        if (open.Count == 0) return [];
        var (here, ships) = (StationOf(state, person), open.SelectMany(x => x.Ships).ToHashSet());
        // The newest move of each ship that she knows of, and the convoys of which she knows that a ship sailed.
        var (known, sailed) = (new Dictionary<EscortId, long>(), new HashSet<string>(StringComparer.Ordinal));
        // The ships of a convoy sail in the same minute.
        foreach (var move in Newest(state).TakeWhile(x => x.Time >= open[0].Sailed.Time))
        {
            if (move.Kind is not (EventKind.Departed or EventKind.Arrived or EventKind.Recalled)) continue;
            // Whoever knows that a convoy sailed knows of each of its ships that she lay in that port and has left it.
            var moved = move.Kind == EventKind.Departed ? ShipsOf(state, move) : [new(move.Facts.Ship!)];
            if (!moved.Any(ships.Contains) || !HasHeard(state, person, move)) continue;
            foreach (var ship in moved) known.TryAdd(ship, move.Id);
            if (move is { Kind: EventKind.Departed, Facts.Convoy: { } convoy }) sailed.Add(convoy);
        }
        return [.. open.Where(x => !(x.Sailed.Facts.Convoy is { } convoy && sailed.Contains(convoy)) && !x.Ships.Any(ship => known.GetValueOrDefault(ship) > x.Sailed.Id
            || here is not null && here != x.Sailed.Facts.From && state.Fleet.Escorts.GetValueOrDefault(ship)?.Station?.Value == here)).Select(x => x.Sailed)];
    }

    /// <summary>The ship of a sailing, and all others if it was a convoy's.</summary>
    private static ImmutableArray<EscortId> ShipsOf(CampaignState state, EventRecord sailed) =>
        sailed.Facts.Convoy is { } convoy && state.Convoys.Voyages.GetValueOrDefault(new(convoy)) is { } voyage ? voyage.Escorts : [new(sailed.Facts.Ship!)];

    /// <summary>Whether she, or an office that she holds, has read of an event.</summary>
    private bool HasHeard(CampaignState state, string person, EventRecord item) => Knows(state, person, item.Id, item.Time)
        || state.Posts.Holders.Any(x => x.Value == person && Knows(state, x.Key, item.Id, item.Time));

    public bool KnowsOfDelay(CampaignState state, string reader, ConvoyId convoy) =>
        state.Passages.Convoys.GetValueOrDefault(convoy.Value) is { } sailed && sailed.Delays.Any(x => Knows(state, reader, x.Event, x.Time));

    /// <summary>Whether this person has read of a delay of the convoy, in person or in an office that directs its fleet.</summary>
    private bool IsAware(CampaignState state, string person, ConvoyId convoy) => KnowsOfDelay(state, person, convoy)
        || offices.MoversOf(new(state.Convoys.Plans[convoy].Fleet)).Any(office => state.Posts.HolderOf(offices, office) == person && KnowsOfDelay(state, office, convoy));

    /// <summary>Whether a delayed convoy is still at sea for all that this person knows. It takes a state as known to her.</summary>
    public bool IsAwaited(CampaignState state, string person, ConvoyId convoy) =>
        state.Convoys.Voyages.GetValueOrDefault(convoy) is { Delay: > 0 } voyage && (voyage.Arrives > state.Schedule.Now
            || voyage.Arrives.Plus(Delay) > state.Schedule.Now && StationOf(state, person) != state.Convoys.Plans[convoy].To && IsAware(state, person, convoy));

    /// <summary>
    /// The campaign as this person has to take it: a convoy whose delay is news to come sails by its plan. If it should be there already,
    /// it arrives in the next minute, unless the person stands in the port and sees that it does not.
    /// </summary>
    public CampaignState AsKnownTo(CampaignState state, string? person)
    {
        if (Delay == 0 || person is null) return state;
        state = WithoutBattles(state, person);
        var now = state.Schedule.Now;
        foreach (var (id, voyage) in state.Convoys.Voyages.Where(x => x.Value.Delay > 0 && x.Value.Arrives > now))
        {
            var planned = voyage.Arrives.Plus(-voyage.Delay);
            if (IsAware(state, person, id) || planned <= now && StationOf(state, person) == state.Convoys.Plans[id].To) continue;
            var arrives = planned > now ? planned : now.Plus(1);
            var (convoys, fleet) = state.Convoys.AsPlanned(state.Fleet, id, arrives);
            state = state with { Convoys = convoys, Fleet = fleet, Schedule = state.Schedule.Move(new ConvoyDue(id), arrives) };
        }
        return state;
    }

    /// <summary>
    /// For the trial of an order this person thinks of: ships whose sailing is still news to come lie in the port where she last
    /// knew them, their convoys have not sailed, and the posts are held as she was told. A ship that she believes to be at sea is
    /// not put anywhere else. A new ship of which she has not heard is in none of it. One that lay in what is an enemy's port now is on her
    /// way home or there already, because everyone knows that such ships leave at once. Whatever else she did is still news to come.
    /// Her landing is not planned: whatever waits for a ship that sailed unheard is in no forecast.
    /// </summary>
    /// <param name="office">The one that decides. If nobody holds it, only the new ships are left out.</param>
    /// <param name="wayHome">The voyage of a ship that cannot lie in that port any more, if she was there until then. Null for any other.</param>
    public CampaignState WithoutUnheard(CampaignState state, string? person, string office, Func<CampaignState, EscortId, StationId, SimTime, Operations.Voyage?> wayHome)
    {
        if (Delay == 0) return state;
        if (offices.Find(office) is { } asking) state = state with { Agreements = AgreementsAsTold(state, asking.Government) };
        var unknown = UnheardShips(state, person, office).ToHashSet();
        if (person is null) return Without(state, unknown);
        var unheard = Unheard(state, person, state.Knowledge.OnTheWay.Keys.Select(x => state.Events[x]).Where(x => x.Kind == EventKind.Departed));
        // A ship can sail more than once in the time that news take. The first of these sailings tells where she lay.
        // What a ship did after a battle that is news to come as well is in none of it.
        var blows = UnheardSinceMove(state, person);
        var ports = unheard.Where(x => !blows.TryGetValue(new(x.Facts.Ship!), out var blow) || x.Id < blow.Id).DistinctBy(x => x.Facts.Ship).ToDictionary(x => new EscortId(x.Facts.Ship!), x => (Port: new StationId(x.Facts.From!), Home: wayHome(state, new(x.Facts.Ship!), new(x.Facts.From!), x.Time)));
        var convoys = unheard.Select(x => x.Facts.Convoy).OfType<string>().Select(x => new ConvoyId(x)).ToHashSet();
        // An order that is given now acts in the next minute.
        var acts = state.Schedule.Now.Plus(1);
        return Without(state with
        {
            Fleet = ports.Aggregate(state.Fleet, (fleet, x) => x.Value.Home is not { } home ? fleet.PutBack(x.Key, x.Value.Port)
                : home.Arrives > acts ? fleet.PutToSea([x.Key], home) : fleet.PutBack(x.Key, home.To)),
            Convoys = convoys.Aggregate(state.Convoys, (all, convoy) => all.Without(convoy)),
            Schedule = state.Schedule.Pending.Values.Where(x => x is EscortDue due && ports.ContainsKey(due.Escort) || x is ConvoyDue lead && convoys.Contains(lead.Convoy))
                .Aggregate(state.Schedule, (schedule, item) => schedule.Cancel(item)),
            Posts = PostsKnownTo(state, person)
        }, unknown);
    }

    private static bool IsOfBattle(EventKind kind) => kind is EventKind.BattleBegan or EventKind.BattleEnded or EventKind.ShipReported or EventKind.ShipSunk or EventKind.GunsReported;

    /// <summary>
    /// For each ship the first report of a battle that is still news to come: neither this person nor an office of hers has read of it, or that
    /// the ship arrived somewhere after it, and she does not lie in the port where the person is. Whoever hears of an arrival before the battle is
    /// there and sees her. That she sailed or was called back after it says nothing of what she has left.
    /// </summary>
    /// <param name="office">Asked too, and alone if nobody holds it.</param>
    public Dictionary<EscortId, EventRecord> UnheardBlows(CampaignState state, string? person, string? office = null) => Blows(state, person, office, x => x == EventKind.Arrived, IsOfShip);

    /// <summary>
    /// The same, but only what happened after the last move of which she has heard. Until that move she knows where the ship was, and from then
    /// on she counts on the voyage as it was ordered. A recall can be news too, and changes nothing for her before.
    /// </summary>
    private Dictionary<EscortId, EventRecord> UnheardSinceMove(CampaignState state, string person) => Blows(state, person, null, x => x is EventKind.Departed or EventKind.Arrived or EventKind.Recalled, x => IsOfShip(x) || x == EventKind.Recalled);
    private static bool IsOfShip(EventKind kind) => kind is EventKind.ShipReported or EventKind.ShipSunk;

    /// <param name="ends">The kinds of moves that make older reports needless, once she has heard of them.</param>
    /// <param name="counts">The kinds of reports that are looked for.</param>
    private Dictionary<EscortId, EventRecord> Blows(CampaignState state, string? person, string? office, Func<EventKind, bool> ends, Func<EventKind, bool> counts)
    {
        var blows = new Dictionary<EscortId, EventRecord>();
        if (Delay == 0) return blows;
        var unheard = state.Knowledge.OnTheWay.Keys.Select(x => state.Events[x]).Where(x => counts(x.Kind) && !IsHeard(x)).ToList();
        if (unheard.Count == 0) return blows;
        var last = new Dictionary<EscortId, long>();
        foreach (var move in Newest(state).TakeWhile(x => x.Id > unheard[0].Id).Where(x => ends(x.Kind) && IsHeard(x)))
            foreach (var ship in move.Kind == EventKind.Departed ? ShipsOf(state, move) : [new(move.Facts.Ship!)]) last.TryAdd(ship, move.Id);
        // Whoever comes into the port where she lies sees her too, long after she arrived.
        var here = person is null ? null : StationOf(state, person);
        bool IsSeen(EscortId ship) => here is not null && state.Fleet.Escorts.GetValueOrDefault(ship)?.Station?.Value == here;
        foreach (var item in unheard.Where(x => x.Id > last.GetValueOrDefault(new(x.Facts.Ship!)) && !IsSeen(new(x.Facts.Ship!)))) blows.TryAdd(new(item.Facts.Ship!), item);
        return blows;

        bool IsHeard(EventRecord item) => person is not null && HasHeard(state, person, item) || office is not null && Knows(state, office, item.Id, item.Time);
    }

    /// <summary>The ships that were not sunk, for all that someone has heard to whom these reports are still news.</summary>
    public static IEnumerable<EscortId> Afloat(CampaignState state, Dictionary<EscortId, EventRecord> blows) =>
        state.Fleet.Escorts.Keys.Concat(state.Fleet.Sunk.Where(blows.ContainsKey)).Order();

    /// <summary>Whether an officer was lost, for all that this person and this office have heard.</summary>
    public bool IsLostAsTold(CampaignState state, string officer, string? person, string office) =>
        IsLost(state, officer) && !UnheardBlows(state, person, office).ContainsKey(new(characters[officer].Escort!));

    /// <summary>
    /// The campaign as this person has to take it, as far as battles go. One of which she has not heard did not begin, and its ships stay and
    /// come home as they were ordered to. Whatever a ship did after the last move of which she has heard is in none of it. One of which she has heard only that it began still lasts: its ships are held.
    /// </summary>
    private CampaignState WithoutBattles(CampaignState state, string person)
    {
        var own = offices.Find(person)!.Government;
        var begun = state.Knowledge.OnTheWay.Keys.Select(x => state.Events[x]).Where(x => x.Kind == EventKind.BattleBegan && x.Facts.Subject == own && !HasHeard(state, person, x)).Select(x => x.Facts.Battle!).ToHashSet(StringComparer.Ordinal);
        var blows = UnheardSinceMove(state, person).Where(x => offices.GovernmentOf(state.Fleet.FleetOf(x.Key)) == own).ToList();
        foreach (var battle in begun.Where(x => state.Battles!.Running.ContainsKey(x)))
        {
            var ships = state.Battles!.Running[battle].Request.Units.Where(x => x.Side == own).Select(x => new EscortId(x.Id)).Where(state.Fleet.Escorts.ContainsKey).ToList();
            state = state with { Battles = state.Battles.WithoutUnheard(battle), Schedule = state.Schedule.Cancel(new BattleDue(battle)) };
            foreach (var ship in ships) state = Believe(state, ship, state.Fleet.Escorts[ship].Voyage!, false);
        }
        foreach (var (ship, blow) in blows)
        {
            if (state.Events.Find(blow.Cause!.Value) is not { Facts: { Planned: { } planned, Until: { } until, From: { } from, Waters: { } waters } } sailed) continue;
            var there = sailed.Time.Plus(planned.Minutes - until.Minutes);
            // The report that is still to come can be of an earlier battle than the one in which she was sunk.
            var officer = state.Fleet.Sunk.Contains(ship) ? characters.Values.FirstOrDefault(x => x.Escort == ship.Value) : null;
            state = Believe(state, ship, new(new(from), new(from), sailed.Time, planned, Stay: new(new(waters), there, until)), blow.Kind != EventKind.Recalled && !begun.Contains(blow.Facts.Battle!));
            // Her last voyage is the one on which she met the enemy.
            state = state with { Passages = state.Passages.With(new Passage(ship.Value, sailed.Id, sailed.Order!, sailed.DecidedBy, PeopleRules.WithoutFuel(sailed.Facts))) };
            if (officer is not null) state = Revive(state, officer.Id);
        }
        return state;

        CampaignState Believe(CampaignState state, EscortId ship, Operations.Voyage voyage, bool isHeld)
        {
            var now = state.Schedule.Now;
            // If she is due already she comes in the next minute, before any order. So nobody who stands in that port is told that she is there.
            if (!isHeld && voyage.Arrives <= now) voyage = voyage with { Arrives = now.Plus(1) };
            var schedule = state.Schedule.Pending.Values.Contains(new EscortDue(ship)) ? state.Schedule.Cancel(new EscortDue(ship)) : state.Schedule;
            return state with
            {
                Fleet = state.Fleet.AsBelieved(ship, voyage),
                Schedule = isHeld ? schedule : schedule.Add(voyage.Next(now), Phase.Completion, ship.Value, new EscortDue(ship))
            };
        }
    }

    /// <summary>For someone who has not heard that an officer was lost. Who held her post is asked when the posts are.</summary>
    private static CampaignState Revive(CampaignState state, string officer) => WaitedFor(state, officer) is { Facts.Subject: { } post } waiting
        && !state.Posts.Appointed.ContainsKey(post) ? state with { Posts = state.Posts with { Appointed = state.Posts.Appointed.Add(post, new(officer, waiting.Id)) } } : state;

    /// <summary>The appointment for which an officer waited when she was lost, or null. The last thing that was said of her and a post tells it.</summary>
    public static EventRecord? WaitedFor(CampaignState state, string officer) =>
        state.Events.All.LastOrDefault(x => x.Kind is EventKind.Appointed or EventKind.TookPost or EventKind.Overtaken && x.Facts.Person == officer) is { Kind: EventKind.Appointed } waited ? waited : null;

    /// <summary>These ships do not exist: they land nowhere, and a convoy has only its others, or did not sail.</summary>
    private static CampaignState Without(CampaignState state, HashSet<EscortId> ships)
    {
        var convoys = ships.Aggregate(state.Convoys, (all, ship) => all.Without(ship));
        return state with
        {
            Fleet = ships.Aggregate(state.Fleet, (fleet, ship) => fleet.Without(ship)),
            Convoys = convoys,
            Schedule = state.Schedule.Pending.Values.Where(x => x is EscortDue due && ships.Contains(due.Escort) || x is ConvoyDue lead && !convoys.Voyages.ContainsKey(lead.Convoy))
                .Aggregate(state.Schedule, (schedule, item) => schedule.Cancel(item))
        };
    }

    /// <summary>
    /// The ships that a yard has finished and of which that is still news to come: neither this person nor an office of hers has read
    /// of it or of a move of that ship, she does not lie in the port where the person is, and they do not sail together.
    /// </summary>
    /// <param name="office">Asked too, and alone if nobody holds it.</param>
    public IEnumerable<EscortId> UnheardShips(CampaignState state, string? person, string? office = null)
    {
        var fresh = state.Fleet.Built.Where(x => x.Value.Day * SimTime.MinutesPerDay + Delay > state.Schedule.Now.Minutes).ToList();
        if (fresh.Count == 0) return [];
        var since = fresh.Min(x => x.Value.Day) * SimTime.MinutesPerDay;
        var told = new HashSet<string>(StringComparer.Ordinal);
        foreach (var reader in state.Posts.Holders.Where(x => x.Value == person).Select(x => x.Key).Append(person).Append(office).OfType<string>())
        {
            var known = state.Knowledge.Of(reader);
            // By index, because a copy of a long list takes longer than the search.
            for (var index = known.Count - 1; index >= 0 && known[index].Told.Minutes >= since; index--)
                if (state.Events[known[index].Event] is { Facts.Ship: not null } item)
                    told.UnionWith((item.Kind == EventKind.Departed ? ShipsOf(state, item) : [new(item.Facts.Ship)]).Select(x => x.Value));
        }
        var (here, hers) = person is null ? (null, null) : (StationOf(state, person), ShipOf(state, person)?.Voyage);
        return fresh.Select(x => (x.Key, Ship: state.Fleet.Escorts.GetValueOrDefault(x.Key))).Where(x => !told.Contains(x.Key.Value) && (here is null || x.Ship?.Station?.Value != here)
            && (hers is null || x.Ship?.Voyage is not { } theirs || hers with { Pace = null } != theirs with { Pace = null })).Select(x => x.Key);
    }

    /// <summary>
    /// How many of these ships are at sea for all that an office has heard: she has read that they sailed, and not that they arrived.
    /// Whoever holds the office sees the port that he or she is in.
    /// </summary>
    /// <param name="wayHome">As for <see cref="WithoutUnheard"/>.</param>
    public int ShipsAtSea(CampaignState state, string office, IEnumerable<EscortId> ships, Func<CampaignState, EscortId, StationId, SimTime, Operations.Voyage?> wayHome)
    {
        var person = state.Posts.HolderOf(offices, office);
        // The newest move that the office knows of, or the oldest that it does not.
        var (known, unknown) = (new Dictionary<EscortId, EventRecord>(), new Dictionary<EscortId, EventRecord>());
        foreach (var move in Delay == 0 ? [] : Newest(state).TakeWhile(x => x.Time.Minutes + Delay > state.Schedule.Now.Minutes))
        {
            // Whoever hears of a recall knows that she sailed.
            if (move.Kind is not (EventKind.Departed or EventKind.Arrived or EventKind.Recalled)) continue;
            // Each ship of a convoy has a record of her own.
            var ship = new EscortId(move.Facts.Ship!);
            if (known.ContainsKey(ship)) continue;
            if (Knows(state, office, move.Id, move.Time) || person is not null && HasHeard(state, person, move)) known.Add(ship, move);
            else unknown[ship] = move;
        }
        var here = person is null ? null : StationOf(state, person);
        return ships.Count(ship =>
        {
            var present = state.Fleet.Escorts.GetValueOrDefault(ship)?.Station?.Value;
            var port = known.TryGetValue(ship, out var last) ? last.Kind == EventKind.Arrived ? last.Facts.Station : null
                : unknown.TryGetValue(ship, out var first) ? first.Kind == EventKind.Departed ? PortOf(ship, first) : null
                : present;
            return here is not null && (present == here || port == here) ? present != here : port is null;
        });

        // From the port of an enemy she had to sail, and everyone knows how long that takes.
        string? PortOf(EscortId ship, EventRecord sailed) => wayHome(state, ship, new(sailed.Facts.From!), sailed.Time) is { } home
            ? home.Arrives > state.Schedule.Now ? null : home.To.Value : sailed.Facts.From;
    }

    /// <summary>
    /// The events, the newest first. A full record can cut even yesterday, but news on their way are held, and the recall of a ship at sea.
    /// By index, because a copy of a long record takes milliseconds.
    /// </summary>
    public static IEnumerable<EventRecord> Newest(CampaignState state)
    {
        var kept = state.Events.Kept;
        for (var index = kept.Count - 1; index >= 0; index--) yield return kept[index];
        foreach (var held in state.Events.Held.Values.Reverse()) yield return held;
    }

    /// <summary>
    /// Who admits the warships of this government, for all that has reached it. Whoever ends or grants it knows it at once, and the word
    /// takes the same time to everyone of the other government.
    /// </summary>
    public Agreements AgreementsAsTold(CampaignState state, string government) => state.Knowledge.OnTheWay.Keys.Reverse().Select(x => state.Events[x])
        .Where(x => x.Kind is EventKind.AccessGranted or EventKind.AccessEnded && x.Facts.Subject == government)
        // A war ended it, and of that everyone knows.
        .Where(x => !state.Wars.AreEnemies(offices.Find(x.Facts.Office!)!.Government, government))
        // An event is only written when something changed, so before it the opposite was true.
        .Aggregate(state.Agreements, (all, x) => all.Allow(offices.Find(x.Facts.Office!)!.Government, government, x.Kind == EventKind.AccessEnded));

    /// <summary>The fuel that ships took abroad, without what is still news to come for this office.</summary>
    public long OwedAsTold(CampaignState state, string office, string host, string guest) => state.Agreements.Between(host, guest).Owed
        - state.Knowledge.OnTheWay.Values.Where(x => x.Readers.Any(reader => reader.Id == office)).Select(x => state.Events[x.Event])
            .Where(x => x.Kind == EventKind.Departed && offices.GovernmentOf(new StationId(x.Facts.From!)) == host && offices.GovernmentOf(state.Fleet.FleetOf(new(x.Facts.Ship!))) == guest)
            .Sum(x => x.Facts.Fuel ?? 0);

    /// <summary>The posts for a trial: held as she was told. Whoever took one unheard is still appointed to it.</summary>
    private Posts PostsKnownTo(CampaignState state, string person)
    {
        var (holders, appointed) = (Posts(state, x => HasHeard(state, person, x)).Holders, state.Posts.Appointed);
        foreach (var taken in state.Knowledge.OnTheWay.Keys.Reverse().Select(x => state.Events[x]).Where(x => x.Kind == EventKind.TookPost && !HasHeard(state, person, x)))
        {
            var (officer, post) = (taken.Facts.Person!, taken.Facts.Subject!);
            // A newer appointment of hers or to this post counts, and the present one is newer than all.
            if (!appointed.ContainsKey(post) && appointed.Values.All(x => x.Officer != officer) && holders.GetValueOrDefault(post) != officer) appointed = appointed.Add(post, new(officer, taken.Id));
        }
        return new() { Holders = holders, Appointed = appointed };
    }

    /// <summary>
    /// Who holds the posts, for all that this office was told. Whoever takes a post leaves her old one. Only those concerned are told at
    /// once or by letter, but after the news delay everyone has heard who commands, as of what a station keeps back or sends.
    /// </summary>
    public Posts PostsAsTold(CampaignState state, string office) => Delay == 0 ? state.Posts : PostsAsTold(state, [office], long.MaxValue);

    /// <summary>The same for several readers together, as it was when an earlier minute began. Whoever takes a post does so at the end of a minute. It walks the whole record.</summary>
    public Posts PostsAsTold(CampaignState state, IReadOnlyCollection<string> readers, long minute) =>
        Posts(state, x => x.Time.Minutes < minute && (x.Time.Plus(Delay) <= state.Schedule.Now || readers.Any(reader => Knows(state, reader, x.Id, x.Time))));

    private Posts Posts(CampaignState state, Func<EventRecord, bool> counts) => state.Events.All.Where(x => x is { Kind: EventKind.TookPost or EventKind.ShipSunk, Facts.Person: not null } && counts(x))
        .Aggregate(Government.Posts.From(scenario), (posts, x) => x.Kind == EventKind.ShipSunk ? posts.Without(x.Facts.Person!) : posts.Take(x.Facts.Person!, x.Facts.Subject!));

    /// <summary>
    /// How one person stands with a leader, for all that the leader was told: without what is still news to come. That is only the end
    /// of a convoy promise that she answers for, or of a meeting that someone kept by sailing.
    /// </summary>
    public int TrustAsTold(CampaignState state, string person, string leader)
    {
        var trust = state.Society.TrustOf(person, leader);
        return trust.Value - state.Knowledge.OnTheWay.Keys.Where(x => !Knows(state, leader, x)).Select(x => state.Events[x]).Select(DeedOf).OfType<Deed>().Sum(deed => Trust.Change(deed, trust));

        Deed? DeedOf(EventRecord item)
        {
            if (item.Kind == EventKind.CommitmentJudged) return state.Society.Commitments[item.Facts.Subject!] is { Outcome: Outcome.Kept } kept && kept.To == person && kept.By == leader ? Deed.KeptCommitment : null;
            if (item.Kind != EventKind.PromiseJudged || !state.Society.Promises[item.Facts.Subject!].IsLeadersFault) return null;
            var promise = scenario.Details!.Fixture!.Promises.Single(x => x.Id == item.Facts.Subject);
            var voyage = state.Convoys.Voyages[new(promise.Convoy)];
            // Whoever held the post then is the one who minds, and she may have left it since.
            return offices.LeaderIn(offices.Find(promise.By)!.Government) == leader && Posts(state, x => x.Id < item.Id).Holders.GetValueOrDefault(promise.To) == person
                ? voyage.Arrives.Plus(-voyage.Delay) <= item.Time ? Deed.LeftConvoyShort : Deed.FailedConvoy : null;
        }
    }
}
