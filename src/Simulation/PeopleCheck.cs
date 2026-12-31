using System.Collections.Immutable;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.People;

namespace Maritime.Simulation;

/// <summary>Whether a loaded state could have come from play, as far as people are concerned. It changes nothing.</summary>
internal sealed class PeopleCheck(Scenario scenario, Offices offices, PeopleRules rules, NewsRules news)
{
    private readonly ImmutableSortedDictionary<string, Character> characters = Society.Sorted(scenario.Details?.Characters ?? [], x => x.Id);
    private readonly ImmutableSortedDictionary<string, ConvoyPromise> promises = Society.Sorted(scenario.Details?.Fixture?.Promises ?? [], x => x.Id);
    private readonly ImmutableSortedDictionary<string, Meeting> meetings = Society.Sorted(scenario.Details?.Fixture?.Meetings ?? [], x => x.Id);

    /// <summary>Whether loaded people, events and knowledge fit the scenario, the clock and each other.</summary>
    public bool IsConsistent(CampaignState state, SimTime now)
    {
        var (posts, society, events, passages) = (state.Posts, state.Society, state.Events, state.Passages);
        if (!offices.Exist)
            return posts.Holders.IsEmpty && posts.Appointed.IsEmpty && society.Commitments.IsEmpty && society.Letters.IsEmpty
                && society.Promises.IsEmpty && society.Trusts.IsEmpty && events is { Last: 0, Held.IsEmpty: true } && state.Knowledge.Readers.IsEmpty
                && state.Knowledge.OnTheWay.IsEmpty
                && passages.Ships.IsEmpty && passages.Convoys.IsEmpty;

        // A ship lies abroad only if her last voyage led there. Whether she was admitted then may be cut with its day.
        foreach (var (id, ship) in state.Fleet.Escorts)
        {
            var home = offices.GovernmentOf(state.Fleet.FleetOf(id));
            StationId[] places = ship.Voyage is { } voyage ? [voyage.From, voyage.To] : [ship.Station!.Value];
            if (places.Any(place => offices.GovernmentOf(place) != home) && !(passages.Ships.GetValueOrDefault(id.Value)?.Facts is { } sailed
                && sailed.To == places[^1].Value && (places.Length == 1 || sailed.From == places[0].Value))) return false;
        }
        return state.Convoys.Voyages.All(pair => characters.ContainsKey(pair.Value.By))
            && posts.Fits(offices, id => characters.GetValueOrDefault(id) is { Escort: not null } officer && !news.IsLost(state, id) ? officer.Government : null)
            && new SocietyCheck(characters, promises, meetings).Fits(society, now, IsReference, id => news.IsLostForAll(state, id))
            && posts.Appointed.All(pair => !rules.IsPresentFor(state, pair.Value.Officer, pair.Key))
            && events.All.All(item => Enum.IsDefined(item.Kind) && Enum.IsDefined(item.DecidedBy)
                && item.Time.Minutes >= 1 && item.Time <= now && item.Cause is null or >= 1 && !(item.Cause >= item.Id)
                && (item.Order is null || IsReference(item.Order)) && item.Facts.Office == (item.Order is null ? null : Offices.IssuerOf(item.Order)))
            && state.Log.Select(Told).OfType<(EventKind, SimTime, string)>().SequenceEqual(events.Kept.Where(item => item.Kind is EventKind.Departed or EventKind.Arrived
                    or EventKind.Interrupted or EventKind.Refused or EventKind.Replaced or EventKind.Appointed)
                .Select(item => (item.Kind, item.Time, item.Facts.Ship ?? item.Facts.Subject ?? item.Facts.Convoy ?? "")))
            && Subjects(EventKind.PromiseJudged).SequenceEqual(society.Promises.Keys)
            && Subjects(EventKind.CommitmentJudged).SequenceEqual(society.Commitments.Values.Where(x => x.Outcome is not (Outcome.Open or Outcome.Lapsed)).Select(x => x.Id))
            && Subjects(EventKind.LetterSent).SequenceEqual(society.Letters.Keys)
            && Subjects(EventKind.LetterClosed).SequenceEqual(society.Letters.Values.Where(x => x.Answer is not (null or LetterAnswer.Lapsed)).Select(x => x.Id))
            && Knows(state) && CarriesForward(state) && HasNews(state, now) && HasAgreements(state)
            // An arrival is reported from its departure. A convoy can be late, any other ship comes when it was planned.
            && state.Fleet.Escorts.Where(pair => pair.Value.Voyage is not null).All(pair =>
                passages.Ships.GetValueOrDefault(pair.Key.Value) is { } sailed && events.Find(sailed.Departure)?.Time == pair.Value.Voyage!.Departed
                && (pair.Value.Voyage.Convoy is not null || pair.Value.Voyage.Stay is not null || sailed.Facts.Planned == pair.Value.Voyage.Arrives))
            && StayRules.Fits(state)
            // Every deadline once. Their phase is checked with the schedule.
            && state.Schedule.Pending.Where(pair => pair.Value is Simulation.PromiseDue or Simulation.CommitmentDue or Simulation.LetterDue)
                .Select(pair => (pair.Key.Time, pair.Key.Source, pair.Value)).ToList() is var pending
            && rules.Deadlines(state).ToHashSet() is var due && pending.Count == due.Count && due.SetEquals(pending);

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

        IEnumerable<string?> Subjects(EventKind kind) => events.All.Where(item => item.Kind == kind).Select(item => item.Facts.Subject).Order(StringComparer.Ordinal);

        bool IsReference(string order) => order.LastIndexOf('/') is > 0 and var at && offices.Find(order[..at]) is not null
            && long.TryParse(order.AsSpan(at + 1), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var number)
            && number >= 1 && state.LastOrders.GetValueOrDefault(order[..at])?.Number >= number;
    }

    /// <summary>Whether the agreements and the fuel that is owed are those that the record leads to, as far as it is kept.</summary>
    private bool HasAgreements(CampaignState state)
    {
        var (begun, isWhole) = (Agreements.From(scenario.Details), state.Events.First == 1);
        var changes = new Dictionary<(string Host, string Guest), bool>();
        var taken = new Dictionary<(string Host, string Guest), long>();
        foreach (var item in state.Events.Kept)
        {
            if (item is { Kind: EventKind.AccessGranted or EventKind.AccessEnded })
            {
                if (item.Facts is not { Office: { } office, Subject: { } other } || offices.Find(office) is not { Kind: OfficeKind.Leader } leader || !offices.HasGovernment(other) || other == leader.Government) return false;
                changes[(leader.Government, other)] = item.Kind == EventKind.AccessGranted;
            }
            // Then neither admits the other any more.
            else if (item is { Kind: EventKind.WarBegan, Facts: { Subject: { } one, Against: { } against } }) changes[(one, against)] = changes[(against, one)] = false;
            else if (item is { Kind: EventKind.Departed, Facts: { From: { } from, Ship: { } ship, Fuel: { } fuel } } && state.Stores.Stations.ContainsKey(new(from))
                // Also of a ship that was sunk since: what she took is still owed.
                && (state.Fleet.Escorts.ContainsKey(new(ship)) || state.Fleet.Sunk.Contains(new(ship)))
                && (offices.GovernmentOf(new StationId(from)), offices.GovernmentOf(state.Fleet.FleetOf(new(ship)))) is var (host, guest) && host != guest)
                taken[(host, guest)] = taken.GetValueOrDefault((host, guest)) + fuel;
        }
        return state.Agreements.All.Values.All(x => x.Owed is >= 0 and <= long.MaxValue / 4 && (x.IsAllowed || x.Owed > 0) && x.Host != x.Guest && offices.HasGovernment(x.Host) && offices.HasGovernment(x.Guest))
            && !state.Agreements.All.Values.Any(x => x.IsAllowed && state.Wars.AreEnemies(x.Host, x.Guest))
            && changes.All(x => state.Agreements.Between(x.Key.Host, x.Key.Guest).IsAllowed == x.Value)
            && taken.All(x => state.Agreements.Between(x.Key.Host, x.Key.Guest).Owed >= x.Value)
            // Before anything is cut the record tells all of it.
            && (!isWhole || state.Agreements.All.Values.Concat(begun.All.Values).All(x => state.Agreements.Between(x.Host, x.Guest) is var now
                && now.IsAllowed == (changes.TryGetValue((x.Host, x.Guest), out var changed) ? changed : begun.Between(x.Host, x.Guest).IsAllowed) && now.Owed == taken.GetValueOrDefault((x.Host, x.Guest))));
    }

    /// <summary>Someone knows of every event or will, except of a cause that nobody may know.</summary>
    private bool Knows(CampaignState state)
    {
        var known = state.Knowledge.Readers.Values.SelectMany(x => x.Known).Select(x => x.Event).Concat(state.Knowledge.OnTheWay.Keys).ToHashSet();
        return state.Events.Kept.All(x => known.Contains(x.Id) != (x.Kind == EventKind.Interrupted))
            && state.Knowledge.Fits(number => state.Events.Find(number) is not null, state.Events.Since == 0 ? null : HistoryRules.Orders(state), id => offices.Find(id) is not null, id => offices.Find(id) is { Kind: OfficeKind.Person },
                id => offices.LeaderIn(offices.Find(id)!.Government) == id, offices.IsLeaders, number =>
                state.Events[number] is var item && item.Order is { } order ? (order, Offices.IssuerOf(order))
                    : (item.Cause is { } cause ? state.Events.Find(cause)?.Order : null, null));
    }

    /// <summary>All news on the way arrive the delay after their event, and nobody has learned of anything too early.</summary>
    private bool HasNews(CampaignState state, SimTime now)
    {
        var due = state.Schedule.Pending.Where(pair => pair.Value is NewsDue).Select(pair => (((NewsDue)pair.Value).Event, pair.Key.Time)).ToList();
        return due.Select(x => x.Event).Order().SequenceEqual(state.Knowledge.OnTheWay.Keys)
            && due.All(x => state.Events.Find(x.Event) is not null && x.Time == state.Events[x.Event].Time.Plus(news.Delay))
            && state.Knowledge.OnTheWay.Values.All(x => !x.Readers.IsEmpty && x.Readers.All(reader => offices.Find(reader.Id) is not null)
                && x.Readers.DistinctBy(reader => reader.Id).Count() == x.Readers.Length && x.Order == Behind(state.Events[x.Event]))
            && state.Knowledge.Readers.Values.All(x => x.Known.All(known => known.Told <= now && (!known.IsLate || news.Delay > 0)));

        string? Behind(EventRecord item) => item.Order ?? item.Kind switch
        {
            EventKind.PromiseJudged => state.Passages.Convoys.GetValueOrDefault(item.Facts.Convoy!) is { } sailed && sailed.Departure < item.Id ? sailed.Order : null,
            EventKind.CommitmentJudged => state.Society.Commitments[item.Facts.Subject!].Cause?.Order,
            _ => null
        };
    }

    /// <summary>What is carried forward is what the record says, as far as it is kept or held. Only here the past is searched.</summary>
    private bool CarriesForward(CampaignState state)
    {
        var (society, events) = (state.Society, state.Events);
        var silent = state.Log.OfType<OrderCarriedOut>().Where(x => x.Order.AskedLeader is not null).Select(x => Offices.Reference(x.Order)).ToHashSet();
        // An order that was cut with its day is taken as saved. HistoryRules checks the one of a convoy.
        bool IsSilence(string order, long departure, bool saved) => departure >= events.First ? silent.Contains(order) : saved;
        var expected = new Passages();
        foreach (var item in events.All)
        {
            if (item is { Kind: EventKind.Departed, Order: { } order, Facts.Ship: { } ship })
            {
                expected = expected.With(new Passage(ship, item.Id, order, item.DecidedBy, PeopleRules.WithoutFuel(item.Facts)));
                if (item.Facts.Convoy is { } convoy) expected = expected.With(new ConvoyPassage(convoy, item.Id, order, IsSilence(order, item.Id, state.Passages.Convoys.GetValueOrDefault(convoy)?.WasLeaderSilent ?? false), []));
            }
            // Directly after the appointment that overtook it.
            else if (item.Kind == EventKind.Overtaken && item.Id >= events.First && !(item.Id > events.First && events[item.Id - 1] is { Kind: EventKind.Appointed } newer
                && newer.Order == item.Order && newer.Facts.Subject == item.Facts.Subject && newer.Facts.Person != item.Facts.Person
                && item.Cause is { } cause && (cause < events.First || events[cause] is { Kind: EventKind.Appointed } older
                && older.Facts.Person == item.Facts.Person && older.Facts.Subject == item.Facts.Subject))) return false;
            else if (item is { Kind: EventKind.Delayed, Facts: { Ship: { } late, Convoy: { } slowed } })
            {
                // A convoy sails once, so its last departure is always there. A ship can have sailed again, and then her older departure may be cut.
                var isOnBoard = expected.Ships.GetValueOrDefault(late)?.Facts.Convoy == slowed;
                if (!expected.Convoys.TryGetValue(slowed, out var struck) || !isOnBoard && events.Since == 0) return false;
                if (isOnBoard) expected = expected.Delayed(slowed, late, item.Id, item.Time);
                else expected = expected.With(struck with { Delays = struck.Delays.Add(new(item.Id, item.Time)) });
            }
        }
        return expected.Ships.SequenceEqual(state.Passages.Ships) && expected.Convoys.SequenceEqual(state.Passages.Convoys)
            && state.Posts.Appointed.All(pair => events.All.LastOrDefault(x => x.Kind == EventKind.Appointed && x.Facts.Person == pair.Value.Officer && x.Facts.Subject == pair.Key)?.Id == pair.Value.Event)
            && society.Letters.Values.All(x => Is(x.Sending, EventKind.LetterSent, x.Id))
            && society.Commitments.Values.All(x => (x.Judgement is not { } judged || Is(judged, EventKind.CommitmentJudged, x.Id))
                && (x.Cause is not { } cause || cause.Departure < events.First || (cause.WasLeaderSilent == silent.Contains(cause.Order)
                    && events.Kept.Find(item => item.Kind == EventKind.Departed && item.Order == cause.Order)?.Id == cause.Departure)))
            && society.Promises.Values.All(x => events.All.FirstOrDefault(item => item.Kind == EventKind.PromiseJudged && item.Facts.Subject == x.Id) is { } judged
                && (state.Knowledge.Find(promises[x.Id].By, judged.Id, judged.Time, news.Delay)?.Reason
                    ?? state.Knowledge.OnTheWay.GetValueOrDefault(judged.Id)?.Readers.FirstOrDefault(reader => reader.Id == promises[x.Id].By)?.Reason) is { } reason
                && Reasons.IsLeaders(reason) == x.IsLeadersFault);

        bool Is(long number, EventKind kind, string subject) => events.Find(number) is { } item
            && item.Kind == kind && item.Facts.Subject == subject;
    }
}
