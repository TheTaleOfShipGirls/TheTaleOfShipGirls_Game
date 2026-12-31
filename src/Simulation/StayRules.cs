using System.Collections.Immutable;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.People;

namespace Maritime.Simulation;

/// <summary>What happens while a fleet stays in some waters, and how it is called back. See docs/plans/fleet-moves.md.</summary>
internal sealed class StayRules(Scenario scenario, PeopleRules people)
{
    private const int UsualKnots = 8;

    /// <summary>What a ship burns while she lies there, as miles. It is paid for one day more than she was ordered to stay, because she arrives within a day.</summary>
    public int Miles(int days) => (days + 1) * 24 * (scenario.Details?.StayKnots ?? UsualKnots);

    /// <summary>A ship has come to the waters where she stays, or leaves them. If she was called back on the way there, both in one minute.</summary>
    public CampaignState Pass(CampaignState state, SimTime now, EscortId ship)
    {
        var voyage = state.Fleet.Escorts[ship].Voyage!;
        var stay = voyage.Stay!;
        if (stay.There == now) state = Tell(state, now, ship, EventKind.StayBegan, Reasons.InTime);
        if (stay.Leaves == now) state = Tell(state, now, ship, EventKind.StayEnded, stay.Leaves == stay.There ? Reasons.NewerOrder : Reasons.DaysOver);
        return state with { Schedule = state.Schedule.Add(voyage.Next(now), Phase.Completion, ship.Value, new EscortDue(ship)) };
    }

    private CampaignState Tell(CampaignState state, SimTime now, EscortId ship, EventKind kind, string reason)
    {
        var sailed = state.Passages.Ships[ship.Value];
        return people.Add(state, new(PeopleRules.Next(state), kind, now, sailed.DecidedBy, FactsNow(state, ship), sailed.Order, sailed.Departure),
            [.. PeopleRules.Told(people.PersonOf(ship.Value), reason), .. people.Movers(state, ship, reason)]);
    }

    /// <summary>
    /// The fleet's office and its leader's hear of a recall at once, whoever gave it, because it changes when the ships are home. Only after a
    /// battle that is still news to the leader, a recall that the leader did not order is news too. A ship that lies in the waters of her port docks in the same minute.
    /// </summary>
    public CampaignState Recall(CampaignState state, SimTime now, Order order, RecallFleet recall)
    {
        var (ships, reason, first) = (state.Fleet.Staying(recall.Fleet, recall.Waters, now), PeopleRules.ByWhom(order), PeopleRules.Next(state));
        state = state with { Fleet = state.Fleet.Recall(ships, now) };
        foreach (var ship in ships)
        {
            var (sailed, voyage, due) = (state.Passages.Ships[ship.Value], state.Fleet.Escorts[ship].Voyage, new EscortDue(ship));
            state = people.Record(state with { Schedule = voyage is null ? state.Schedule.Cancel(due) : state.Schedule.Move(due, voyage.Next(now)) }, now, EventKind.Recalled, order, sailed.Departure,
                sailed.Facts with { Planned = voyage?.Arrives ?? now, Until = voyage?.Stay!.Leaves ?? now }, [.. PeopleRules.Told(people.PersonOf(ship.Value), reason), .. people.Movers(state, ship, reason)]);
        }
        var docked = ships.Where(ship => state.Fleet.Escorts[ship].Voyage is null).ToImmutableArray();
        if (!docked.IsEmpty)
            state = people.Arrived(state with { Log = state.Log.AddRange(docked.Select(ship => new EscortArrived(now, ship, recall.Waters))) }, now, docked, recall.Waters.Value, null);
        // If the leader does not know of it yet, what she expects changes with the news.
        return state.Knowledge.OnTheWay.Keys.Any(x => x >= first && state.Events[x].Kind == EventKind.Recalled) ? state : Mend(state, ships);
    }

    /// <summary>By how much a battle on her last day made her late. Nobody chose that.</summary>
    public static long Overdue(CampaignState state, EscortId ship) => state.Fleet.Escorts[ship].Voyage is { Stay: not null } voyage && state.Passages.Ships[ship.Value].Facts.Planned is { } planned
        ? Math.Max(0, voyage.Arrives.Minutes - planned.Minutes) : 0;

    /// <summary>Whether a ship that was sunk would have been there in time, by the dates with which she sailed on the voyage on which she was lost.</summary>
    public static bool WasExpected(CampaignState state, EscortId ship, Commitment meeting) => state.Passages.Ships[ship.Value].Facts is var sailed
        && sailed.To == meeting.Station && sailed.Planned <= meeting.Due;

    /// <summary>Whether a battle holds her in the waters where she stays: then nothing says when she leaves.</summary>
    public static bool IsHeld(CampaignState state, EscortId ship) => state.Fleet.Escorts.GetValueOrDefault(ship)?.Voyage?.Stay is not null && !state.Schedule.Pending.Values.Contains(new EscortDue(ship));

    /// <summary>These ships come home sooner than they were to. Whoever would have missed a meeting for the stay may be there in time after all.</summary>
    public CampaignState Mend(CampaignState state, ImmutableArray<EscortId> ships)
    {
        var home = ships.Select(ship => people.PersonOf(ship.Value)).OfType<string>().ToHashSet();
        foreach (var open in state.Society.Commitments.Values.Where(x => x is { Outcome: Outcome.Open, Cause: not null } && (home.Contains(x.By) || home.Contains(x.To))))
            if (people.IsOnPlan(state, open)) state = state with { Society = state.Society.With(open with { Cause = null }) };
        return state;
    }

    /// <summary>What was said when she sailed, with the dates of the recall or of the battle if there was one since. Every later report of that voyage says this.</summary>
    public static EventFacts FactsNow(CampaignState state, EscortId ship)
    {
        var sailed = state.Passages.Ships[ship.Value];
        return sailed.Facts.Waters is not null && NewsRules.Newest(state).TakeWhile(x => x.Id > sailed.Departure)
            .FirstOrDefault(x => x.Kind is EventKind.Recalled or EventKind.ShipReported && x.Cause == sailed.Departure && x.Facts.Ship == ship.Value) is { Facts: var recall }
                ? sailed.Facts with { Planned = recall.Planned, Until = recall.Until } : sailed.Facts;
    }

    /// <summary>Whether every loaded stay comes home when it was planned, or when the recall that the record names says.</summary>
    public static bool Fits(CampaignState state) => state.Fleet.Escorts.All(pair => pair.Value.Voyage is not { } voyage
        || state.Passages.Ships.GetValueOrDefault(pair.Key.Value)?.Facts is { } sailed && sailed.Waters == voyage.Stay?.Waters.Value
            && (voyage.Stay is not { } stay || RecallOf(state, pair.Key) is var ended && IsAsIn(voyage, ended?.Facts ?? sailed)
                // Only a battle keeps her longer than an order can.
                && (ended?.Kind == EventKind.ShipReported || stay.Leaves <= Stay.EndOf(stay.There, Stay.MostDays))));

    private static bool IsAsIn(Voyage voyage, EventFacts facts) => facts.Planned == voyage.Arrives && facts.Until == voyage.Stay!.Leaves;

    /// <summary>The event that ended the stay of a ship at sea, an order or a battle, or null. It is held until she is home.</summary>
    public static EventRecord? RecallOf(CampaignState state, EscortId ship) => state.Fleet.Escorts[ship].Voyage is { Stay: not null } voyage
        && state.Passages.Ships.GetValueOrDefault(ship.Value) is { } sailed && !IsAsIn(voyage, sailed.Facts)
        ? state.Events.All.LastOrDefault(x => x.Kind is EventKind.Recalled or EventKind.ShipReported && x.Cause == sailed.Departure && x.Facts.Ship == sailed.Ship) : null;
}
