using System.Collections.Immutable;
using Maritime.Simulation.Authority;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.People;

namespace Maritime.Simulation;

/// <summary>Who learns of an event. Holder is the person in a post or office at that minute.</summary>
internal sealed record Observer(string Id, string Reason, string? Holder = null);

/// <summary>What happened, complete. An observer only ever gets a Report.</summary>
internal sealed record EventRecord(long Id, EventKind Kind, SimTime Time, Decider DecidedBy, EventFacts Facts,
    Observer[] KnownTo, string? Order = null, long? Cause = null);

/// <summary>People, promises and who knows what. See docs/adr/0006-people-and-promises.md. Does nothing in a v1 world.</summary>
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

    /// <summary>The person who acts for an office, or null if it is vacant. A person acts for herself.</summary>
    public string? HolderOf(CampaignState state, string office) => offices.Find(office) switch
    {
        { Kind: OfficeKind.Leader } leader => offices.LeaderIn(leader.Government),
        { Kind: OfficeKind.Person } => office,
        _ => state.Society.Holders.GetValueOrDefault(office)
    };

    private string Decider(CampaignState state, Order order) => HolderOf(state, order.DecidingOffice)!;

    private EscortState? ShipOf(CampaignState state, string person) =>
        characters[person].Escort is { } ship ? state.Fleet.Escorts[new(ship)] : null;

    private bool IsAt(CampaignState state, string person, string station) =>
        (ShipOf(state, person) is { } ship ? ship.Station?.Value : characters[person].Station) == station;

    private bool IsDocked(CampaignState state, string person) => ShipOf(state, person) is not { Station: null };

    private bool IsPresentFor(CampaignState state, string officer, string post) => offices.Find(post) is { Kind: OfficeKind.Station } station
        ? IsAt(state, officer, station.Of) : IsDocked(state, officer);

    // Orders to people

    public string? Refusal(CampaignState state, Command command) => command switch
    {
        AppointOfficer appoint => characters[appoint.Officer] is var officer
            && (officer.Escort is null || officer.Government != offices.Find(appoint.Post)!.Government) ? OrderCodes.NotAnOfficer
            : state.Society.CanAppoint(appoint.Officer, appoint.Post) ? null : OrderCodes.AlreadyAppointed,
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
        var old = state.Society.Holders.FirstOrDefault(pair => pair.Value == appoint.Officer).Key;
        state = Record(state, now, EventKind.Appointed, order, null, new() { Person = appoint.Officer, Subject = appoint.Post },
            [.. Told(appoint.Officer, Reasons.ByLeader), .. new[] { appoint.Post, old, order.Issuer }.OfType<string>().Select(id => Desk(state, id, Reasons.ByLeader))]);
        return AtEndOf(now, state with { Society = state.Society.Appoint(appoint.Officer, appoint.Post) });
    }

    public CampaignState Answer(CampaignState state, SimTime now, Order order, AnswerLetter answer)
    {
        var letter = state.Society.Letters[answer.Letter];
        state = state with { Schedule = state.Schedule.Cancel(new LetterDue(letter.Id)) };
        state = Close(state, now, letter, answer.Answer, order);
        var about = state.Society.Commitments[letter.Commitment];
        if (answer.Answer == LetterAnswer.Explain)
            return AtEndOf(now, state with { Society = Settle(state.Society, about.Id).Remember(letter.From, letter.To, Deed.Explained) });

        var due = OfferDue(about, now);
        var isMeeting = letter.Offer == CommitmentKind.Meeting;
        var offer = new Commitment(Society.OfferFor(about.Id), letter.Offer, letter.To, letter.From,
            now, due, Outcome.Open, false, false, isMeeting ? about.Station : null, about.Id);
        return AtEndOf(now, state with
        {
            Society = state.Society.With(offer).Remember(letter.From, letter.To, Deed.Promised),
            Schedule = state.Schedule.Add(due, Phase.Deadline, offer.Id, new CommitmentDue(offer.Id))
        });
    }

    /// <summary>Thirty days after the meeting. Later only if she could write no earlier.</summary>
    private static SimTime OfferDue(Commitment about, SimTime made)
    {
        var due = StartOfDay(about.Due.Plus(30 * 1440));
        return due > made ? due : StartOfDay(made.Plus(30 * 1440));
    }

    private static SimTime StartOfDay(SimTime time) => new(time.Minutes - time.Minutes % 1440);

    /// <summary>A kept offer, or an explanation, settles the miss it was given for.</summary>
    private static Society Settle(Society society, string id) =>
        society.Commitments[id] is { Outcome: Outcome.Missed } missed ? society.With(missed with { IsSettled = true }) : society;

    private CampaignState Close(CampaignState state, SimTime now, Letter letter, LetterAnswer answer, Order? order)
    {
        var reason = order is null ? Reasons.Default : Reasons.Answered;
        return Record(state with { Society = state.Society.With(letter with { Answer = answer }) }, now, EventKind.LetterClosed, order,
            Last(state, EventKind.LetterSent, x => x.Subject == letter.Id),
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
        foreach (var (ship, fuel) in ships.Zip(charges))
            state = Record(state, now, EventKind.Departed, order, null, facts with { Ship = ship.Value, Person = PersonOf(ship.Value), Fuel = fuel, FuelLeft = left },
                [.. Told(PersonOf(ship.Value), reason), .. Desks(state, reason, post, leader, offices.PostOf(voyage.From.Value)),
                    .. Desks(state, plan is null ? Reasons.ShipSailed : Reasons.ConvoySailed, offices.PostOf(voyage.To.Value))]);

        var cause = new Cause(Reference(order), Decider(state, order));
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
            var sailed = LastDeparture(state, ship.Value);
            state = Again(state, now, EventKind.Arrived, sailed, sailed.Facts with { From = null, To = null, Station = station, Fuel = null, FuelLeft = null },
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
            state = Record(state, now, EventKind.Delayed, null, hidden, LastDeparture(state, ship.Value).Facts with { Office = null, Given = null, Fuel = null, FuelLeft = null },
                [.. Told(PersonOf(ship.Value), Reasons.RouteInterrupted), .. Movers(state, ship, Reasons.RouteInterrupted)]);
        return state;
    }

    private IEnumerable<Observer> Movers(CampaignState state, EscortId ship, string reason) => Desks(state, reason, MoversOf(state.Fleet.FleetOf(ship)));

    /// <summary>The offices that are told of every movement and delay of a fleet.</summary>
    private string[] MoversOf(FleetId fleet) => [offices.PostOf(fleet.Value), Offices.LeaderOf(offices.GovernmentOf(fleet))];

    private FleetId FleetOf(CampaignState state, ConvoyPromise promise) => new(state.Convoys.Plans[new(promise.Convoy)].Fleet);

    private static long? Last(CampaignState state, EventKind kind, Predicate<EventFacts> fits) =>
        state.Events.FindLast(x => x.Kind == kind && fits(x.Facts))?.Id;

    private static EventRecord LastDeparture(CampaignState state, string ship) =>
        state.Events.FindLast(x => x.Kind == EventKind.Departed && x.Facts.Ship == ship)!;

    // Deadlines

    public CampaignState PromiseDue(CampaignState state, SimTime now, string id)
    {
        var promise = promises[id];
        var voyage = state.Convoys.Voyages.GetValueOrDefault(new(promise.Convoy));
        var supplied = voyage is not null && voyage.Arrives <= now ? voyage.Escorts.Length : 0;
        var outcome = Judge(supplied);
        // What the sailing order could have kept, without any delay.
        var planned = voyage is null ? Outcome.Missed : Judge(voyage.Arrives.Plus(-voyage.Delay) <= now ? voyage.Escorts.Length : 0);
        var office = offices.Find(promise.By)!;
        var leader = offices.LeaderIn(office.Government);
        var isLeaders = voyage is not null && planned != Outcome.Kept && voyage.By == leader;
        string known = outcome == Outcome.Kept ? Reasons.InTime : voyage is null ? Reasons.NotSailed
            : planned != Outcome.Kept ? isLeaders ? ByLeader(state, order => order.Command is SailConvoy sail && sail.Convoy.Value == promise.Convoy) : Reasons.ByOffice : Reasons.RouteInterrupted;
        // Any other office has only its clock, unless it was told at the sailing.
        var told = known is Reasons.NotSailed or Reasons.RouteInterrupted ? Reasons.NotArrived : known;
        var movers = MoversOf(FleetOf(state, promise));
        var society = state.Society with { Promises = state.Society.Promises.Add(id, new(id, outcome, supplied)) };
        if (isLeaders && society.Holders.GetValueOrDefault(promise.To) is { } commander)
            society = society.Remember(commander, leader!, planned == Outcome.PartlyKept ? Deed.LeftConvoyShort : Deed.FailedConvoy);
        state = Record(state with { Society = society }, now, EventKind.PromiseJudged, null,
            Last(state, known == Reasons.RouteInterrupted ? EventKind.Delayed : EventKind.Departed, x => x.Convoy == promise.Convoy), new()
            {
                Convoy = promise.Convoy,
                Deadline = now,
                Asked = promise.Escorts,
                Supplied = supplied,
                Subject = id,
                Outcome = Code(outcome)
            }, [.. new[] { promise.By, Offices.LeaderOf(office.Government), promise.To }.Select(id => Desk(state, id, movers.Contains(id) ? known : told))]);
        return AtEndOf(now, state);

        Outcome Judge(int escorts) => escorts >= promise.Escorts ? Outcome.Kept : escorts > 0 ? Outcome.PartlyKept : Outcome.Missed;
    }

    public CampaignState CommitmentDue(CampaignState state, SimTime now, string id)
    {
        var due = state.Society.Commitments[id];
        if (due.Kind == CommitmentKind.Meeting && AreTogether(state, due)) return AtEndOf(now, Judged(state, now, due, true, Reasons.BothPresent));
        var reason = IsOnPlan(state, due) ? Reasons.DelayedAtSea : due.Cause is null ? Reasons.NoOrder
            : due.Cause.Person == due.By ? ByLeader(state, order => Reference(order) == due.Cause.Order) : Reasons.ByOffice;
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
        var society = state.Society.With(open with { Outcome = isKept ? Outcome.Kept : Outcome.Missed, IsMakersFault = isFault });
        if (isKept && open.After is { } missed) society = Settle(society, missed);
        if (isKept || isFault) society = society.Remember(open.To, open.By, isKept ? Deed.KeptCommitment : Deed.BrokeCommitment);
        // The delays that kept someone away. Who was not told of one only sees that nobody came.
        var delays = reason != Reasons.DelayedAtSea ? [] : new[] { open.By, open.To }.Where(person => !IsAt(state, person, open.Station!))
            .Select(person => state.Events.FindLast(x => x.Kind == EventKind.Delayed && x.Facts.Person == person)).OfType<EventRecord>().ToList();
        string For(string person) => reason != Reasons.DelayedAtSea || delays.Exists(x => x.KnownTo.Any(seen => seen.Id == person || seen.Holder == person))
            ? reason : Reasons.NotArrived;
        var cause = reason switch
        {
            Reasons.ByLeader or Reasons.LeaderSilent or Reasons.ByOffice => state.Events.Find(x => x.Kind == EventKind.Departed && x.Order == open.Cause!.Order)?.Id,
            Reasons.DelayedAtSea => delays.Max(x => (long?)x.Id),
            Reasons.SailedInConvoy => Last(state, EventKind.Departed, x => x.Person == open.To),
            _ => null
        };
        return Record(state with { Society = society }, now, EventKind.CommitmentJudged, null, cause, new()
        {
            Person = open.To,
            Station = open.Station,
            Deadline = open.Due,
            Subject = open.Id,
            Outcome = Code(isKept ? Outcome.Kept : Outcome.Missed)
        }, [.. Told(open.To, For(open.To)), .. Told(open.By, For(open.By))]);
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
                && MoversOf(FleetOf(state, x)).Any(office => HolderOf(state, office) == person))]);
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

        foreach (var (post, officer) in state.Society.Appointed)
        {
            if (!IsPresentFor(state, officer, post)) continue;
            var before = state.Society;
            var old = before.Holders.FirstOrDefault(pair => pair.Value == officer).Key;
            state = Record(state with { Society = before.TakePost(officer, post) }, now, EventKind.TookPost, null,
                Last(state, EventKind.Appointed, x => x.Person == officer && x.Subject == post),
                new() { Person = officer, Subject = post },
                [.. Told(officer, Reasons.ByLeader), .. Told(before.Holders.GetValueOrDefault(post), Reasons.ByLeader),
                    .. Desks(state with { Society = before.TakePost(officer, post) }, Reasons.ByLeader,
                        [post, Offices.LeaderOf(offices.Find(post)!.Government), .. old is null ? [] : new[] { old }])]);
        }

        foreach (var meeting in state.Society.Commitments.Values.Where(x => x.After is null && x.Outcome != Outcome.Open))
        {
            if (state.Society.Letters.ContainsKey(Society.LetterFor(meeting.Id)) || !IsDocked(state, meeting.To)
                || LetterOffer(state, meeting) is not { } offer) continue;
            var letter = new Letter(Society.LetterFor(meeting.Id), meeting.To, meeting.By, meeting.Id, offer, now, now.Plus(Society.ReplyMinutes));
            state = Record(state with
            {
                Society = state.Society.With(letter),
                Schedule = state.Schedule.Add(letter.ReplyBy, Phase.Deadline, letter.Id, new LetterDue(letter.Id))
            }, now, EventKind.LetterSent, null, Last(state, EventKind.CommitmentJudged, x => x.Subject == meeting.Id), new() { Person = letter.From, Deadline = letter.ReplyBy, Subject = letter.Id },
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

    // Loading

    /// <summary>Whether loaded people, promises and events fit the scenario, the clock and each other.</summary>
    public bool IsConsistent(CampaignState state, SimTime now)
    {
        var (society, events) = (state.Society, state.Events);
        if (!offices.Exist)
            return society.Holders.IsEmpty && society.Appointed.IsEmpty && society.Commitments.IsEmpty && society.Letters.IsEmpty
                && society.Promises.IsEmpty && society.Trusts.IsEmpty && events.IsEmpty;

        // Ships stay in stations of their own government.
        foreach (var (id, ship) in state.Fleet.Escorts)
        {
            var home = offices.GovernmentOf(state.Fleet.FleetOf(id));
            StationId[] places = ship.Voyage is { } voyage ? [voyage.From, voyage.To] : [ship.Station!.Value];
            if (places.Any(place => offices.GovernmentOf(place) != home)) return false;
        }
        return state.Convoys.Voyages.All(pair => IsPerson(pair.Value.By))
            && Fits(society.Holders) && Fits(society.Appointed) && society.Appointed.All(pair =>
                !IsPresentFor(state, pair.Value, pair.Key) && society.Holders.GetValueOrDefault(pair.Key) != pair.Value)
            && meetings.Keys.All(society.Commitments.ContainsKey) && society.Commitments.Values.All(FitsScenario)
            && society.Letters.Values.All(FitsLetter)
            && society.Promises.Keys.SequenceEqual(promises.Values.Where(x => x.Deadline <= now.Minutes).Select(x => x.Id))
            && society.Promises.Values.All(x => x.Supplied >= 0 && x.Outcome == (x.Supplied >= promises[x.Id].Escorts ? Outcome.Kept
                : x.Supplied > 0 ? Outcome.PartlyKept : Outcome.Missed))
            && society.Trusts.Values.All(x => IsPerson(x.From) && IsPerson(x.To) && x.From != x.To && x.Value is >= 0 and <= Trust.Highest and not Trust.Start)
            && events.Select((item, index) => item.Id == index + 1 && Enum.IsDefined(item.Kind) && Enum.IsDefined(item.DecidedBy)
                && item.Time.Minutes >= 1 && item.Time <= now && item.Cause is null or >= 1 && !(item.Cause >= item.Id)
                && item.KnownTo.Length == 0 == (item.Kind == EventKind.Interrupted)
                && item.KnownTo.All(seen => seen is not null && offices.Find(seen.Id) is not null && (seen.Holder is null || IsPerson(seen.Holder)))
                && (item.Order is null || IsReference(item.Order)) && item.Facts.Office == item.Order?[..item.Order.LastIndexOf('/')]).All(fits => fits)
            && events.Zip(events.Skip(1)).All(pair => pair.First.Time <= pair.Second.Time)
            && state.Log.Select(Told).OfType<(EventKind, SimTime, string)>().SequenceEqual(events.Where(item => item.Kind is EventKind.Departed or EventKind.Arrived
                    or EventKind.Interrupted or EventKind.Refused or EventKind.Replaced or EventKind.Appointed)
                .Select(item => (item.Kind, item.Time, item.Facts.Ship ?? item.Facts.Subject ?? item.Facts.Convoy ?? "")))
            && Subjects(EventKind.PromiseJudged).SequenceEqual(society.Promises.Keys)
            && Subjects(EventKind.CommitmentJudged).SequenceEqual(society.Commitments.Values.Where(x => x.Outcome != Outcome.Open).Select(x => x.Id))
            && Subjects(EventKind.LetterSent).SequenceEqual(society.Letters.Keys)
            && Subjects(EventKind.LetterClosed).SequenceEqual(society.Letters.Values.Where(x => x.Answer is not null).Select(x => x.Id))
            // An arrival is reported from its departure.
            && state.Fleet.Escorts.Where(pair => pair.Value.Voyage is not null).All(pair =>
                LastDeparture(state, pair.Key.Value)?.Time == pair.Value.Voyage!.Departed)
            // Every deadline once. Their phase is checked with the schedule.
            && state.Schedule.Pending.Where(pair => pair.Value is Simulation.PromiseDue or Simulation.CommitmentDue or Simulation.LetterDue)
                .Select(pair => (pair.Key.Time, pair.Key.Source, pair.Value)).ToList() is var pending
            && Deadlines(state).ToHashSet() is var due && pending.Count == due.Count && due.SetEquals(pending);

        // Each of these entries in the log has its event.
        static (EventKind, SimTime, string)? Told(CampaignEntry entry) => entry switch
        {
            EscortDeparted x => (EventKind.Departed, x.Time, x.Escort.Value),
            EscortArrived x => (EventKind.Arrived, x.Time, x.Escort.Value),
            ConvoyDelayed x => (EventKind.Interrupted, x.Time, x.Convoy.Value),
            OrderRefused x => (EventKind.Refused, x.Time, Offices.Subject(x.Order.Command).Id),
            OrderReplaced x => (EventKind.Replaced, x.Time, Offices.Subject(x.Order.Command).Id),
            OrderCarriedOut { Order.Command: AppointOfficer appoint } x => (EventKind.Appointed, x.Time, appoint.Post),
            _ => null
        };

        IEnumerable<string?> Subjects(EventKind kind) => events.Where(item => item.Kind == kind).Select(item => item.Facts.Subject).Order(StringComparer.Ordinal);

        bool IsPerson(string id) => characters.ContainsKey(id);

        bool Fits(ImmutableSortedDictionary<string, string> posts) => posts.Values.Distinct().Count() == posts.Count && posts.All(pair =>
            offices.Find(pair.Key) is { Kind: OfficeKind.Station or OfficeKind.Fleet } post && characters.TryGetValue(pair.Value, out var officer)
            && officer.Escort is not null && officer.Government == post.Government);

        bool FitsScenario(Commitment x)
        {
            if (x.Outcome is not (Outcome.Open or Outcome.Kept or Outcome.Missed)
                || (x.Outcome == Outcome.Missed && x.Due > now) || (x.Outcome != Outcome.Missed && (x.IsMakersFault || x.IsSettled))
                || (x.Cause is not null && (!IsPerson(x.Cause.Person) || !IsReference(x.Cause.Order)))) return false;
            if (x.After is null)
                return meetings.TryGetValue(x.Id, out var meeting) && (x.Outcome != Outcome.Kept || x.Due <= now)
                    && x.IsSettled == (x.Outcome == Outcome.Missed && (society.Letters.GetValueOrDefault(Society.LetterFor(x.Id))?.Answer == LetterAnswer.Explain
                        || society.Commitments.GetValueOrDefault(Society.OfferFor(x.Id))?.Outcome == Outcome.Kept))
                    && Society.Scripted(meeting) == x with { Outcome = Outcome.Open, Cause = null, IsMakersFault = false, IsSettled = false };
            return meetings.ContainsKey(x.After) && x.Id == Society.OfferFor(x.After) && society.Letters.GetValueOrDefault(Society.LetterFor(x.After)) is { Answer: LetterAnswer.Promise } letter
                && (x.Kind, x.By, x.To) == (letter.Offer, letter.To, letter.From) && x.Made >= letter.Sent && x.Made <= now && x.Made <= letter.ReplyBy
                && x.Due == OfferDue(society.Commitments[x.After], x.Made) && !x.IsSettled
                && x.Station == (x.Kind == CommitmentKind.Meeting ? meetings[x.After].Station : null);
        }

        bool FitsLetter(Letter x) => meetings.TryGetValue(x.Commitment, out var meeting) && x.Id == Society.LetterFor(x.Commitment)
            && (x.From, x.To) == (meeting.To, meeting.By) && x.Sent.Minutes >= meeting.Start && x.Sent <= now && x.ReplyBy == x.Sent.Plus(Society.ReplyMinutes)
            && society.Commitments[x.Commitment] is var about && x.Offer == (about.Outcome == Outcome.Missed ? CommitmentKind.Meeting : CommitmentKind.Voyage)
            && (about.Outcome == Outcome.Kept || about.IsMakersFault)
            && x.Answer switch
            {
                // The pending deadline proves that an open letter is not overdue.
                null => true,
                LetterAnswer.NoReply => x.ReplyBy <= now,
                LetterAnswer.Explain => true,
                LetterAnswer.Promise => society.Commitments.ContainsKey(Society.OfferFor(x.Commitment)),
                _ => false
            };

        bool IsReference(string order) => order.LastIndexOf('/') is > 0 and var at && offices.Find(order[..at]) is not null
            && long.TryParse(order.AsSpan(at + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
            && number >= 1 && state.LastOrders.GetValueOrDefault(order[..at])?.Number >= number;
    }

    // Events

    /// <summary>The office learns what became of its order. So does a leader who instructed it.</summary>
    public CampaignState NotCarriedOut(CampaignState state, SimTime now, Order order, EventKind kind, string reason) => !offices.Exist ? state
        : Record(state, now, kind, order, null, new() { Subject = Offices.Subject(order.Command).Id },
            [.. Desks(state, reason, [.. new[] { order.Issuer, order.DecidingOffice }.Distinct()])]);

    private CampaignState Record(CampaignState state, SimTime now, EventKind kind, Order? order, long? cause, EventFacts facts, Observer[] knownTo) =>
        state with
        {
            Events = state.Events.Add(new(state.Events.Count + 1, kind, now, order?.DecidedBy ?? default,
                order is null ? facts : facts with { Office = order.Issuer, Given = now.Plus(-1) }, Once(Discreet(state, order?.Issuer ?? (cause is { } id ? state.Events[(int)id - 1].Facts.Office : null), knownTo)),
                order is null ? null : Reference(order), cause))
        };

    /// <summary>
    /// Only the leader and the office that asked are told of a silence. Everyone else hears that the leader decided,
    /// as for an instruction. Reports adds what a person already knows.
    /// </summary>
    private Observer[] Discreet(CampaignState state, string? asker, Observer[] knownTo)
    {
        if (asker is null || Array.TrueForAll(knownTo, x => x.Reason != Reasons.LeaderSilent)) return knownTo;
        string[] aware = [asker, Offices.LeaderOf(offices.Find(asker)!.Government)];
        return [.. knownTo.Select(x => x.Reason != Reasons.LeaderSilent || aware.Contains(x.Id) || aware.Any(office => HolderOf(state, office) == x.Id)
            ? x : x with { Reason = Reasons.ByLeader })];
    }

    /// <summary>A later event of the same order.</summary>
    private static CampaignState Again(CampaignState state, SimTime now, EventKind kind, EventRecord cause, EventFacts facts, Observer[] knownTo) =>
        state with { Events = state.Events.Add(new(state.Events.Count + 1, kind, now, cause.DecidedBy, facts, Once(knownTo), cause.Order, cause.Id)) };

    private static Observer[] Once(Observer[] observers) => [.. observers.DistinctBy(x => x.Id)];

    private static string Reference(Order order) => $"{order.Issuer}/{order.Number}";
    private static string ByWhom(Order order) => order.InstructedBy is not null ? Reasons.ByLeader
        : order.AskedLeader is not null ? Reasons.LeaderSilent : Reasons.ByOffice;

    /// <summary>How the leader decided this order: by an instruction or by silence.</summary>
    private static string ByLeader(CampaignState state, Predicate<Order> isIt) =>
        state.Log.FindLast(entry => entry is OrderCarriedOut done && isIt(done.Order)) is OrderCarriedOut { Order.AskedLeader: not null }
            ? Reasons.LeaderSilent : Reasons.ByLeader;
    private string? PersonOf(string ship) => personOf.GetValueOrDefault(ship);
    private static Observer[] Told(string? person, string reason) => person is null ? [] : [new(person, reason)];
    private IEnumerable<Observer> Desks(CampaignState state, string reason, params string[] ids) => ids.Select(id => Desk(state, id, reason));
    private Observer Desk(CampaignState state, string id, string reason) => new(id, reason, HolderOf(state, id));

    public static string Code(Enum value) => string.Concat(value.ToString().Select((c, i) => char.IsUpper(c) && i > 0 ? $"_{c}" : $"{char.ToUpperInvariant(c)}"));

    /// <summary>
    /// The events one post, office or person learned of. A person also remembers what she learned in a post. Told
    /// twice of one event, she reads the reason that says more, and she does not forget that an order was a silence.
    /// </summary>
    public IEnumerable<Report> Reports(CampaignState state, string observer)
    {
        var number = 0L;
        var silences = new HashSet<string>();
        foreach (var item in state.Events)
        {
            var reason = item.KnownTo.Where(x => x.Id == observer).Concat(item.KnownTo.Where(x => x.Holder == observer)).Select(x => x.Reason)
                .MinBy(x => x switch { Reasons.LeaderSilent => 0, Reasons.NotArrived => 2, _ => 1 });
            if (reason is null) continue;
            if ((item.Order ?? (item.Cause is { } id ? state.Events[(int)id - 1].Order : null)) is { } order)
            {
                if (reason == Reasons.LeaderSilent) silences.Add(order);
                else if (reason == Reasons.ByLeader && silences.Contains(order)) reason = Reasons.LeaderSilent;
            }
            var isIssuer = item.Order is not null && item.KnownTo.Any(x => x.Id == item.Facts.Office && (x.Id == observer || x.Holder == observer));
            // Only a leader's office reads the fuel accounts.
            var isLeader = item.KnownTo.Any(x => (x.Id == observer || x.Holder == observer) && offices.Find(x.Id)!.Kind == OfficeKind.Leader);
            yield return new(++number, item.Kind, item.Time, reason, isLeader ? item.Facts : item.Facts with { Fuel = null, FuelLeft = null },
                isIssuer ? long.Parse(item.Order![(item.Order!.LastIndexOf('/') + 1)..], System.Globalization.CultureInfo.InvariantCulture) : null);
        }
    }
}
