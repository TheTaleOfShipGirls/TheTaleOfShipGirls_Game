using System.Collections.Immutable;
using Maritime.Simulation.Government;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.People;

namespace Maritime.Simulation;

/// <summary>People and promises, and who is told of what. See docs/adr/0006-people-and-promises.md. Does nothing in a v1 world.</summary>
internal sealed class PeopleRules
{
    private readonly Offices offices;
    private readonly ImmutableSortedDictionary<string, Character> characters;
    private readonly ImmutableSortedDictionary<string, string> personOf;
    private readonly ImmutableSortedDictionary<string, ConvoyPromise> promises;
    private readonly ImmutableSortedDictionary<string, Meeting> meetings;

    public PeopleRules(Scenario scenario, Offices offices)
    {
        this.offices = offices;
        var file = scenario.Details;
        characters = Society.Sorted(file?.Characters ?? [], x => x.Id);
        personOf = characters.Values.Where(x => x.Escort is not null).ToImmutableSortedDictionary(x => x.Escort!, x => x.Id, StringComparer.Ordinal);
        promises = Society.Sorted(file?.Fixture?.Promises ?? [], x => x.Id);
        meetings = Society.Sorted(file?.Fixture?.Meetings ?? [], x => x.Id);
    }

    public CampaignState Begin(CampaignState state)
    {
        foreach (var (time, source, item) in Deadlines(state)) state = state with { Schedule = state.Schedule.Add(time, Phase.Deadline, source, item) };
        return state;
    }

    /// <summary>Every deadline that must be pending.</summary>
    public IEnumerable<(SimTime Time, string Source, CampaignEvent Item)> Deadlines(CampaignState state) =>
        promises.Values.Where(x => !state.Society.Promises.ContainsKey(x.Id)).Select(x => (new SimTime(x.Deadline), x.Id, (CampaignEvent)new PromiseDue(x.Id)))
            .Concat(state.Society.Commitments.Values.Where(x => x.Outcome == Outcome.Open).Select(x => (x.Due, x.Id, (CampaignEvent)new CommitmentDue(x.Id))))
            .Concat(state.Society.Letters.Values.Where(x => x.Answer is null).Select(x => (x.ReplyBy, x.Id, (CampaignEvent)new LetterDue(x.Id))));

    // Who and where

    public string? HolderOf(CampaignState state, string office) => state.Posts.HolderOf(offices, office);

    private string Decider(CampaignState state, Order order) => HolderOf(state, order.DecidingOffice)!;

    private EscortState? ShipOf(CampaignState state, string person) =>
        characters[person].Escort is { } ship ? state.Fleet.Escorts[new(ship)] : null;

    private bool IsAt(CampaignState state, string person, string station) =>
        (ShipOf(state, person) is { } ship ? ship.Station?.Value : characters[person].Station) == station;

    private bool IsDocked(CampaignState state, string person) => ShipOf(state, person) is not { Station: null };

    public bool IsPresentFor(CampaignState state, string officer, string post) => offices.Find(post) is { Kind: OfficeKind.Station } station
        ? IsAt(state, officer, station.Of) : IsDocked(state, officer);

    // Orders to people

    public string? Refusal(CampaignState state, Command command) => command switch
    {
        AppointOfficer appoint => characters[appoint.Officer] is var officer
            && (officer.Escort is null || officer.Government != offices.Find(appoint.Post)!.Government) ? OrderCodes.NotAnOfficer
            : state.Posts.CanAppoint(appoint.Officer, appoint.Post) ? null : OrderCodes.AlreadyAppointed,
        AnswerLetter answer => state.Society.Letters[answer.Letter].Answer switch
        {
            null => null,
            LetterAnswer.NoReply => OrderCodes.Expired,
            _ => OrderCodes.AlreadyAnswered
        },
        _ => null
    };

    /// <summary>A letter to someone else is unknown too. Any other code would tell that it was written.</summary>
    public string? Unknown(CampaignState state, string? office, Command command) => command switch
    {
        AppointOfficer appoint => !characters.ContainsKey(appoint.Officer) ? OrderCodes.UnknownOfficer
            : offices.Find(appoint.Post) is not { Kind: OfficeKind.Station or OfficeKind.Fleet } ? OrderCodes.UnknownPost : null,
        AnswerLetter answer => state.Society.Letters.GetValueOrDefault(answer.Letter) is { } letter && (office is null || letter.To == office)
            ? null : OrderCodes.UnknownLetter,
        _ => null
    };

    public CampaignState Appoint(CampaignState state, SimTime now, Order order, AppointOfficer appoint)
    {
        var (old, waiting) = (state.Posts.HeldBy(appoint.Officer), state.Posts.Appointed.GetValueOrDefault(appoint.Post));
        state = Record(state, now, EventKind.Appointed, order, null, new() { Person = appoint.Officer, Subject = appoint.Post },
            [.. Told(appoint.Officer, Reasons.ByLeader), .. new[] { appoint.Post, old, order.Issuer }.OfType<string>().Select(id => Desk(state, id, Reasons.ByLeader))]);
        state = state with { Posts = state.Posts.Appoint(appoint.Officer, appoint.Post, state.Events[^1].Id) };
        if (waiting is not null && waiting.Officer != appoint.Officer)
            state = Record(state, now, EventKind.Overtaken, order, waiting.Event, new() { Person = waiting.Officer, Subject = appoint.Post },
                [.. Told(waiting.Officer, Reasons.NewerOrder), Desk(state, order.Issuer, Reasons.NewerOrder)]);
        return AtEndOf(now, state);
    }

    public CampaignState Answer(CampaignState state, SimTime now, Order order, AnswerLetter answer)
    {
        var letter = state.Society.Letters[answer.Letter];
        state = state with { Schedule = state.Schedule.Cancel(new LetterDue(letter.Id)) };
        state = Close(state, now, letter, answer.Answer, order);
        var about = state.Society.Commitments[letter.Commitment];
        if (answer.Answer == LetterAnswer.Explain)
            return AtEndOf(now, state with { Society = state.Society.Settle(about.Id).Remember(letter.From, letter.To, Deed.Explained) });

        var due = Society.OfferDue(about, now);
        var isMeeting = letter.Offer == CommitmentKind.Meeting;
        var offer = new Commitment(Society.OfferFor(about.Id), letter.Offer, letter.To, letter.From,
            now, due, Outcome.Open, false, false, isMeeting ? about.Station : null, about.Id);
        return AtEndOf(now, state with
        {
            Society = state.Society.With(offer).Remember(letter.From, letter.To, Deed.Promised),
            Schedule = state.Schedule.Add(due, Phase.Deadline, offer.Id, new CommitmentDue(offer.Id))
        });
    }

    private CampaignState Close(CampaignState state, SimTime now, Letter letter, LetterAnswer answer, Order? order)
    {
        var reason = order is null ? Reasons.Default : Reasons.Answered;
        return Record(state with { Society = state.Society.With(letter with { Answer = answer }) }, now, EventKind.LetterClosed, order,
            letter.Sending,
            new() { Person = letter.From, Subject = letter.Id, Outcome = Code(answer) }, [.. Told(letter.From, reason), .. Told(letter.To, reason)]);
    }

    // Movements

    /// <summary>The order was carried out and these ships are at sea.</summary>
    public CampaignState Departed(CampaignState state, SimTime now, Order order, ImmutableArray<EscortId> ships, ImmutableArray<long> charges, Voyage voyage)
    {
        var fleet = state.Fleet.FleetOf(ships[0]);
        string post = offices.PostOf(fleet.Value), leader = Offices.LeaderOf(offices.GovernmentOf(fleet));
        var reason = ByWhom(order);
        var plan = voyage.Convoy is { } convoy ? state.Convoys.Plans[convoy] : null;
        var promise = plan is null ? null : promises.Values.Where(x => x.Convoy == plan.Id).OrderBy(x => x.Deadline).FirstOrDefault();
        var facts = new EventFacts
        {
            From = voyage.From.Value,
            To = voyage.To.Value,
            Convoy = plan?.Id,
            Planned = voyage.Arrives,
            Deadline = promise is null ? null : new SimTime(promise.Deadline),
            Asked = promise?.Escorts,
            Supplied = plan is null ? null : ships.Length
        };
        if (plan is not null)
            foreach (var ship in plan.Escorts.Concat(ships.Select(x => x.Value)).Distinct().Order(StringComparer.Ordinal))
            {
                var sails = ships.Contains(new(ship));
                if (sails == plan.Escorts.Contains(ship)) continue;
                state = Record(state, now, EventKind.Assigned, order, null, facts with { Ship = ship, Person = PersonOf(ship), Outcome = sails ? "ADDED" : "WITHDRAWN" },
                    [.. Told(PersonOf(ship), reason), .. Desks(state, reason, post, leader, offices.PostOf(plan.From), offices.PostOf(plan.To))]);
            }
        var left = state.Fuel.Stations[voyage.From].Tonnes;
        var (reference, wasSilent, first) = (Offices.Reference(order), order.AskedLeader is not null, Next(state));
        foreach (var (ship, fuel) in ships.Zip(charges))
        {
            state = Record(state, now, EventKind.Departed, order, null, facts with { Ship = ship.Value, Person = PersonOf(ship.Value), Fuel = fuel, FuelLeft = left },
                [.. Told(PersonOf(ship.Value), reason), .. Desks(state, reason, post, leader, offices.PostOf(voyage.From.Value)),
                    .. Desks(state, plan is null ? Reasons.ShipSailed : Reasons.ConvoySailed, offices.PostOf(voyage.To.Value))]);
            var gone = state.Events[^1];
            state = state with { Passages = state.Passages.With(new Passage(ship.Value, gone.Id, reference, gone.DecidedBy, WithoutFuel(gone.Facts))) };
        }
        if (plan is not null) state = state with { Passages = state.Passages.With(new ConvoyPassage(plan.Id, state.Events[^1].Id, reference, wasSilent)) };

        var cause = new Cause(reference, Decider(state, order), wasSilent, first);
        var sailing = ships.Select(ship => PersonOf(ship.Value)).OfType<string>().ToHashSet();
        foreach (var open in state.Society.Commitments.Values.Where(x => x.Outcome == Outcome.Open))
        {
            if (open.Kind == CommitmentKind.Meeting)
            {
                if (!sailing.Contains(open.To) && !sailing.Contains(open.By)) continue;
                var wasOnPlan = new[] { open.By, open.To }.All(person => sailing.Contains(person)
                    ? voyage.From.Value == open.Station : IsExpected(state, person, open));
                state = state with
                {
                    Society = state.Society.With(open with { Cause = IsOnPlan(state, open) ? null : wasOnPlan ? cause : open.Cause })
                };
            }
            else if (plan is null) continue;
            else if (sailing.Contains(open.To))
                state = Judged(state with { Schedule = state.Schedule.Cancel(new CommitmentDue(open.Id)) }, now, open, true, Reasons.SailedInConvoy);
            else if (state.Fleet.FleetOf(new(characters[open.To].Escort!)) == fleet)
                state = state with { Society = state.Society.With(open with { Cause = open.Cause ?? cause }) };
        }
        return AtEndOf(now, state);
    }

    public CampaignState Arrived(CampaignState state, SimTime now, IEnumerable<EscortId> ships, string station, ConvoyVoyage? voyage)
    {
        if (!offices.Exist) return state;
        var reason = voyage is { Delay: > 0 } ? Reasons.DelayedAtSea : Reasons.InTime;
        foreach (var ship in ships)
        {
            var sailed = state.Passages.Ships[ship.Value];
            state = Add(state, new(Next(state), EventKind.Arrived, now, sailed.DecidedBy, sailed.Facts with { From = null, To = null, Station = station }, sailed.Order, sailed.Departure),
                [.. Told(PersonOf(ship.Value), reason), .. Movers(state, ship, reason), .. Desks(state, reason, offices.PostOf(station))]);
        }
        return AtEndOf(now, state);
    }

    /// <summary>The receiving station is not told, and nobody learns the new arrival.</summary>
    public CampaignState Delayed(CampaignState state, SimTime now, ConvoyId convoy)
    {
        state = Record(state, now, EventKind.Interrupted, null, null, new() { Convoy = convoy.Value }, []);
        var hidden = state.Events[^1].Id;
        foreach (var ship in state.Convoys.Voyages[convoy].Escorts)
        {
            state = Record(state, now, EventKind.Delayed, null, hidden, state.Passages.Ships[ship.Value].Facts with { Office = null, Given = null },
                [.. Told(PersonOf(ship.Value), Reasons.RouteInterrupted), .. Movers(state, ship, Reasons.RouteInterrupted)]);
            state = state with { Passages = state.Passages.Delayed(convoy.Value, ship.Value, state.Events[^1].Id) };
        }
        return state;
    }

    private IEnumerable<Observer> Movers(CampaignState state, EscortId ship, string reason) => Desks(state, reason, offices.MoversOf(state.Fleet.FleetOf(ship)));

    private FleetId FleetOf(CampaignState state, ConvoyPromise promise) => new(state.Convoys.Plans[new(promise.Convoy)].Fleet);

    // Deadlines

    public CampaignState PromiseDue(CampaignState state, SimTime now, string id)
    {
        var promise = promises[id];
        var voyage = state.Convoys.Voyages.GetValueOrDefault(new(promise.Convoy));
        var passage = state.Passages.Convoys.GetValueOrDefault(promise.Convoy);
        var supplied = voyage is not null && voyage.Arrives <= now ? voyage.Escorts.Length : 0;
        var outcome = Judge(supplied);
        // What the sailing order could have kept, without any delay.
        var planned = voyage is null ? Outcome.Missed : Judge(voyage.Arrives.Plus(-voyage.Delay) <= now ? voyage.Escorts.Length : 0);
        var office = offices.Find(promise.By)!;
        var leader = offices.LeaderIn(office.Government);
        var isLeaders = voyage is not null && planned != Outcome.Kept && voyage.By == leader;
        string known = outcome == Outcome.Kept ? Reasons.InTime : voyage is null ? Reasons.NotSailed
            : planned != Outcome.Kept ? isLeaders ? ByLeader(passage!.WasLeaderSilent) : Reasons.ByOffice : Reasons.RouteInterrupted;
        // Any other office has only its clock, unless it was told at the sailing.
        var told = known is Reasons.NotSailed or Reasons.RouteInterrupted ? Reasons.NotArrived : known;
        var movers = offices.MoversOf(FleetOf(state, promise));
        var society = state.Society with { Promises = state.Society.Promises.Add(id, new(id, outcome, supplied, isLeaders)) };
        if (isLeaders && state.Posts.Holders.GetValueOrDefault(promise.To) is { } commander)
            society = society.Remember(commander, leader!, planned == Outcome.PartlyKept ? Deed.LeftConvoyShort : Deed.FailedConvoy);
        state = Record(state with { Society = society }, now, EventKind.PromiseJudged, null,
            known == Reasons.RouteInterrupted ? passage!.Delay : passage?.Departure, new()
            {
                Convoy = promise.Convoy,
                Deadline = now,
                Asked = promise.Escorts,
                Supplied = supplied,
                Subject = id,
                Outcome = Code(outcome)
            }, [.. new[] { promise.By, Offices.LeaderOf(office.Government), promise.To }.Select(id => Desk(state, id, movers.Contains(id) ? known : told))], passage?.Order);
        return AtEndOf(now, state);

        Outcome Judge(int escorts) => escorts >= promise.Escorts ? Outcome.Kept : escorts > 0 ? Outcome.PartlyKept : Outcome.Missed;
    }

    public CampaignState CommitmentDue(CampaignState state, SimTime now, string id)
    {
        var due = state.Society.Commitments[id];
        if (due.Kind == CommitmentKind.Meeting && AreTogether(state, due)) return AtEndOf(now, Judged(state, now, due, true, Reasons.BothPresent));
        var reason = IsOnPlan(state, due) ? Reasons.DelayedAtSea : due.Cause is null ? Reasons.NoOrder
            : due.Cause.Person == due.By ? ByLeader(due.Cause.WasLeaderSilent) : Reasons.ByOffice;
        return AtEndOf(now, Judged(state, now, due, false, reason));
    }

    /// <summary>By planned times, without any delay, both would be there in time.</summary>
    private bool IsOnPlan(CampaignState state, Commitment open) => open.Kind == CommitmentKind.Meeting
        && IsExpected(state, open.By, open) && IsExpected(state, open.To, open);

    private bool IsExpected(CampaignState state, string person, Commitment meeting) =>
        ShipOf(state, person)?.Voyage is not { } voyage ? IsAt(state, person, meeting.Station!)
            : voyage.To.Value == meeting.Station && voyage.Arrives.Plus(-(voyage.Convoy is { } convoy ? state.Convoys.Voyages[convoy].Delay : 0)) <= meeting.Due;

    private bool AreTogether(CampaignState state, Commitment meeting) =>
        IsAt(state, meeting.By, meeting.Station!) && IsAt(state, meeting.To, meeting.Station!);

    private CampaignState Judged(CampaignState state, SimTime now, Commitment open, bool isKept, string reason)
    {
        var isFault = !isKept && (reason == Reasons.NoOrder || Reasons.IsLeaders(reason));
        var society = state.Society.With(open with { Outcome = isKept ? Outcome.Kept : Outcome.Missed, IsMakersFault = isFault, Judgement = Next(state) });
        if (isKept && open.After is { } missed) society = society.Settle(missed);
        if (isKept || isFault) society = society.Remember(open.To, open.By, isKept ? Deed.KeptCommitment : Deed.BrokeCommitment);
        // The delays that kept someone away. Who was not told of one only sees that nobody came.
        var delays = reason != Reasons.DelayedAtSea ? [] : new[] { open.By, open.To }.Where(person => !IsAt(state, person, open.Station!))
            .Select(person => PassageOf(state, person)?.Delay).OfType<long>().ToList();
        string For(string person) => reason != Reasons.DelayedAtSea || delays.Exists(delay => state.Knowledge.Knows(person, delay))
            ? reason : Reasons.NotArrived;
        var cause = reason switch
        {
            Reasons.ByLeader or Reasons.LeaderSilent or Reasons.ByOffice => open.Cause!.Departure,
            Reasons.DelayedAtSea => delays.Max(x => (long?)x),
            Reasons.SailedInConvoy => PassageOf(state, open.To)!.Departure,
            _ => null
        };
        return Record(state with { Society = society }, now, EventKind.CommitmentJudged, null, cause, new()
        {
            Person = open.To,
            Station = open.Station,
            Deadline = open.Due,
            Subject = open.Id,
            Outcome = Code(isKept ? Outcome.Kept : Outcome.Missed)
        }, [.. Told(open.To, For(open.To)), .. Told(open.By, For(open.By))], open.Cause?.Order);
    }

    /// <summary>
    /// The open items that this person answers for: a leader's commitments, and the promises of convoys of a
    /// fleet that the person leads or commands. They are told of every delay in it. An item that waits for a
    /// delayed ship is left out, because even they do not know her new arrival.
    /// </summary>
    public (List<Commitment> Commitments, List<ConvoyPromise> Promises) Foreseeable(CampaignState state, string? person)
    {
        if (person is null) return ([], []);
        bool IsLate(ConvoyId convoy) => state.Convoys.Voyages.GetValueOrDefault(convoy) is { Delay: > 0 } voyage && voyage.Arrives > state.Schedule.Now;
        bool IsAboardLate(string who) => ShipOf(state, who)?.Voyage?.Convoy is { } convoy && IsLate(convoy);
        return ([.. state.Society.Commitments.Values.Where(x => x.Outcome == Outcome.Open && x.By == person && !IsAboardLate(x.By) && !IsAboardLate(x.To))],
            [.. promises.Values.Where(x => !state.Society.Promises.ContainsKey(x.Id) && !IsLate(new(x.Convoy))
                && offices.MoversOf(FleetOf(state, x)).Any(office => HolderOf(state, office) == person))]);
    }

    public CampaignState LetterDue(CampaignState state, SimTime now, string id) =>
        Close(state, now, state.Society.Letters[id], LetterAnswer.NoReply, null);

    // End of a minute

    private CampaignState AtEndOf(SimTime now, CampaignState state) =>
        state with { Schedule = state.Schedule.Add(now, Phase.Planning, "", new PeopleDue()) };

    public CampaignState EndMinute(CampaignState state, SimTime now)
    {
        // A meeting offered later can happen in any minute.
        foreach (var open in state.Society.Commitments.Values.Where(x => x is { Outcome: Outcome.Open, After: not null, Kind: CommitmentKind.Meeting }))
            if (AreTogether(state, open))
                state = Judged(state with { Schedule = state.Schedule.Cancel(new CommitmentDue(open.Id)) }, now, open, true, Reasons.BothPresent);
        state = state with { Society = state.Society.WeighDeeds() };

        foreach (var (post, (officer, appointed)) in state.Posts.Appointed)
        {
            if (!IsPresentFor(state, officer, post)) continue;
            var before = state.Posts;
            var old = before.HeldBy(officer);
            state = Record(state with { Posts = before.Take(officer, post) }, now, EventKind.TookPost, null, appointed,
                new() { Person = officer, Subject = post },
                [.. Told(officer, Reasons.ByLeader), .. Told(before.Holders.GetValueOrDefault(post), Reasons.ByLeader),
                    .. Desks(state with { Posts = before.Take(officer, post) }, Reasons.ByLeader,
                        [post, Offices.LeaderOf(offices.Find(post)!.Government), .. old is null ? [] : new[] { old }])]);
        }

        foreach (var meeting in state.Society.Commitments.Values.Where(x => x.After is null && x.Outcome != Outcome.Open))
        {
            if (state.Society.Letters.ContainsKey(Society.LetterFor(meeting.Id)) || !IsDocked(state, meeting.To)
                || LetterOffer(state, meeting) is not { } offer) continue;
            var letter = new Letter(Society.LetterFor(meeting.Id), meeting.To, meeting.By, meeting.Id, offer, now, now.Plus(Society.ReplyMinutes), Next(state));
            state = Record(state with
            {
                Society = state.Society.With(letter),
                Schedule = state.Schedule.Add(letter.ReplyBy, Phase.Deadline, letter.Id, new LetterDue(letter.Id))
            }, now, EventKind.LetterSent, null, meeting.Judgement, new() { Person = letter.From, Deadline = letter.ReplyBy, Subject = letter.Id },
                [.. Told(letter.From, Reasons.AfterMeeting), .. Told(letter.To, Reasons.AfterMeeting)]);
        }
        return state;
    }

    /// <summary>What a promise in reply would offer, or null if she has nothing to write about.</summary>
    private CommitmentKind? LetterOffer(CampaignState state, Commitment meeting)
    {
        if (meeting.Outcome == Outcome.Missed) return meeting.IsMakersFault ? CommitmentKind.Meeting : null;
        var ship = characters[meeting.To].Escort!;
        return state.Convoys.Voyages.Any(pair => pair.Value.By == meeting.By && pair.Value.Departed <= meeting.Due
            && state.Convoys.Plans[pair.Key].Escorts.Contains(ship) && !pair.Value.Escorts.Contains(new(ship))) ? CommitmentKind.Voyage : null;
    }

    // Events

    /// <summary>The office learns what became of its order. So does a leader who instructed it.</summary>
    public CampaignState NotCarriedOut(CampaignState state, SimTime now, Order order, EventKind kind, string reason) => !offices.Exist ? state
        : Record(state, now, kind, order, null, new() { Subject = Offices.Subject(order.Command).Id },
            [.. Desks(state, reason, [.. new[] { order.Issuer, order.DecidingOffice }.Distinct()])]);

    /// <param name="about">The order that led to the event, if it is not the event's own.</param>
    private CampaignState Record(CampaignState state, SimTime now, EventKind kind, Order? order, long? cause, EventFacts facts, Observer[] told, string? about = null) =>
        Add(state, new(Next(state), kind, now, order?.DecidedBy ?? default,
            order is null ? facts : facts with { Office = order.Issuer, Given = now.Plus(-1) }, order is null ? null : Offices.Reference(order), cause), told, about);

    private CampaignState Add(CampaignState state, EventRecord item, IEnumerable<Observer> told, string? about = null)
    {
        var order = item.Order ?? about;
        // Only the leader, the office that asked and their holders may read of a silence.
        if (order is not null)
        {
            string[] aware = [Offices.IssuerOf(order), Offices.LeaderOf(offices.Find(Offices.IssuerOf(order))!.Government)];
            told = Knowledge.Discreet(told, [.. aware, .. aware.Select(office => HolderOf(state, office)).OfType<string>()]);
        }
        return state with
        {
            Events = state.Events.Add(item),
            Knowledge = state.Knowledge.Learn(item.Id, item.Order is null ? null : Offices.IssuerOf(item.Order), order, told, offices.IsLeaders)
        };
    }

    /// <summary>The number of the next event.</summary>
    private static long Next(CampaignState state) => state.Events.Count + 1;
    public static EventFacts WithoutFuel(EventFacts facts) => facts with { Fuel = null, FuelLeft = null };
    private Passage? PassageOf(CampaignState state, string person) =>
        characters[person].Escort is { } ship ? state.Passages.Ships.GetValueOrDefault(ship) : null;

    private static string ByWhom(Order order) => order.InstructedBy is not null ? Reasons.ByLeader
        : order.AskedLeader is not null ? Reasons.LeaderSilent : Reasons.ByOffice;

    private static string ByLeader(bool wasSilent) => wasSilent ? Reasons.LeaderSilent : Reasons.ByLeader;
    private string? PersonOf(string ship) => personOf.GetValueOrDefault(ship);
    private static Observer[] Told(string? person, string reason) => person is null ? [] : [new(person, reason)];
    private IEnumerable<Observer> Desks(CampaignState state, string reason, params string[] ids) => ids.Select(id => Desk(state, id, reason));
    private Observer Desk(CampaignState state, string id, string reason) => new(id, reason, HolderOf(state, id));

    public static string Code(Enum value) => string.Concat(value.ToString().Select((c, i) => char.IsUpper(c) && i > 0 ? $"_{c}" : $"{char.ToUpperInvariant(c)}"));
}
