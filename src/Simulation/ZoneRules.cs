using System.Collections.Immutable;
using Maritime.Simulation.Battle;
using Maritime.Simulation.Government;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;

namespace Maritime.Simulation;

/// <summary>
/// Who meets in a sea zone, and what a battle leaves behind. The battle itself is a module that is told everything and only hands back
/// records. See docs/plans/war.md.
/// </summary>
internal sealed class ZoneRules(Scenario scenario, Offices offices, PeopleRules people, StayRules stays, OrderRules orders)
{
    private const string Guns = "guns:";

    private readonly Muster? muster = scenario.Details?.Battle is { } figures ? new(figures) : null;
    private readonly ImmutableSortedDictionary<StationId, string> zones = (scenario.Details?.Stations ?? []).Where(x => x.Zone is not null).ToImmutableSortedDictionary(x => new StationId(x.Id), x => x.Zone!);
    /// <summary>The stations with guns, whoever holds them.</summary>
    private readonly ImmutableArray<StationId> armed = scenario.Details is { Battle: { } block, Economy: { } economy } ? ArmedOf(new(block), economy) : [];

    private static ImmutableArray<StationId> ArmedOf(Muster muster, EconomyBlock economy) => [.. economy.Stations.Where(x => muster.HasGuns(x.Class)).Select(x => new StationId(x.Id)).Order()];

    public Engagements? Open() => muster is null ? null : Engagements.Open(muster.Rules);

    /// <summary>Undamaged. Null in a scenario without battles, and for a ship of which it says no class.</summary>
    public long? MostHullPoints(CampaignState state, EscortId ship) => muster is not null && state.Fleet.ClassOf(ship) is { } kind ? muster.HullPoints(kind) : null;

    // Who meets

    /// <summary>Someone came, left or became an enemy. In this later phase of the minute it shows who meets.</summary>
    public CampaignState LookLater(CampaignState state, SimTime now, Phase phase) => muster is null || state.Wars.Since.IsEmpty || state.Schedule.Has(now, phase)
        ? state : state with { Schedule = state.Schedule.Add(now, phase, "", new ContactDue()) };

    /// <summary>Guns that no enemy keeps silent are whole again. Then a battle begins in every zone where enemies are, unless one lasts there.</summary>
    public CampaignState Meet(CampaignState state, SimTime now)
    {
        var there = Present(state, now);
        state = state with { Guns = state.Guns.RemoveRange(state.Guns.Keys.Where(x => !IsWatched(state, there, x))) };
        // The clock has no minute for a result any more.
        if (now >= SimTime.Limit) return state;
        foreach (var (zone, one, other) in Meetings(state, there)) state = Begin(state, now, zone, one, other, there[zone]);
        return state;
    }

    /// <summary>The ships in each zone: from the minute they come until the one in which they leave, or as long as a battle holds them.</summary>
    private ImmutableSortedDictionary<string, ImmutableArray<EscortId>> Present(CampaignState state, SimTime now)
    {
        var fighting = Fighting(state);
        return state.Fleet.Escorts.Where(x => x.Value.Voyage?.Stay is { } stay && stay.There <= now && (stay.Leaves > now || fighting.Contains(x.Key)))
            .GroupBy(x => zones[x.Value.Voyage!.Stay!.Waters]).ToImmutableSortedDictionary(x => x.Key, x => x.Select(y => y.Key).ToImmutableArray(), StringComparer.Ordinal);
    }

    private static HashSet<EscortId> Fighting(CampaignState state) => state.Battles is not { } battles ? [] : [.. battles.Running.Values.SelectMany(x => ShipsOf(x.Request))];
    private static IEnumerable<EscortId> ShipsOf(BattleRequest request) => request.Units.Where(x => !IsGuns(x.Id)).Select(x => new EscortId(x.Id));
    private static bool IsGuns(string unit) => unit.StartsWith(Guns, StringComparison.Ordinal);
    private static StationId StationOf(string guns) => new(guns[Guns.Length..]);

    private string GovernmentOf(CampaignState state, EscortId ship) => offices.GovernmentOf(state.Fleet.FleetOf(ship));

    /// <summary>Whether an enemy of this station has warships in its zone.</summary>
    private bool IsWatched(CampaignState state, ImmutableSortedDictionary<string, ImmutableArray<EscortId>> there, StationId station) =>
        there.TryGetValue(zones[station], out var ships) && ships.Any(x => state.Wars.AreEnemies(offices.GovernmentOf(station), GovernmentOf(state, x)));

    /// <summary>For each zone without a battle the first pair of enemies, by identifier. One of them at least has ships there.</summary>
    private IEnumerable<(string Zone, string One, string Other)> Meetings(CampaignState state, ImmutableSortedDictionary<string, ImmutableArray<EscortId>> there)
    {
        var busy = state.Battles!.Running.Keys.Select(Muster.ZoneOf).ToHashSet(StringComparer.Ordinal);
        foreach (var (zone, ships) in there.Where(x => !busy.Contains(x.Key)))
        {
            var fleets = ships.Select(x => GovernmentOf(state, x)).ToHashSet(StringComparer.Ordinal);
            List<string> all = [.. fleets.Concat(Firing(state, zone).Select(offices.GovernmentOf)).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
            var pairs = all.SelectMany((one, n) => all.Skip(n + 1).Select(other => (one, other)))
                .Where(x => state.Wars.AreEnemies(x.one, x.other) && (fleets.Contains(x.one) || fleets.Contains(x.other))).ToList();
            if (pairs.Count > 0) yield return (zone, pairs[0].one, pairs[0].other);
        }
    }

    private IEnumerable<StationId> Firing(CampaignState state, string zone) => armed.Where(x => zones[x] == zone && state.Guns.GetValueOrDefault(x, 1) > 0);

    private CampaignState Begin(CampaignState state, SimTime now, string zone, string one, string other, IEnumerable<EscortId> there)
    {
        ImmutableArray<EscortId> ships = [.. there.Where(x => GovernmentOf(state, x) is var own && (own == one || own == other))];
        var request = Request(state, zone, now, one, other, ships);
        var (battles, started) = state.Battles!.Start(request);
        if (!started.Codes.IsEmpty) throw new InvalidOperationException(string.Join(' ', started.Codes));
        // Nobody leaves before it ends.
        state = state with
        {
            Battles = battles,
            Schedule = ships.Aggregate(state.Schedule, (all, ship) => all.Cancel(new EscortDue(ship))).Add(started.NextWake!.Value, Phase.Battle, request.Id, new BattleDue(request.Id))
        };
        foreach (var side in new[] { one, other })
            state = people.Record(state, now, EventKind.BattleBegan, null, null, FactsOf(request, side) with { Enemies = Count(started.News.OfType<ContactNew>().Where(x => x.Side == side)) },
                Witnesses(state, request, side));
        return state;
    }

    private BattleRequest Request(CampaignState state, string zone, SimTime start, string one, string other, IEnumerable<EscortId> ships) => muster!.Request(Muster.NameOf(zone, start), start, one, other,
        ships.Select(x => new Combatant(x.Value, GovernmentOf(state, x), state.Fleet.FleetOf(x).Value, state.Fleet.ClassOf(x)!, state.Fleet.Escorts[x].Voyage!.To.Value,
                state.Fleet.Damaged.GetValueOrDefault(x, muster.HullPoints(state.Fleet.ClassOf(x))), state.Fleet.Speed(x), state.Fleet.Burn(x)))
            .Concat(Firing(state, zone).Where(x => offices.GovernmentOf(x) == one || offices.GovernmentOf(x) == other)
                .Select(x => new Combatant(Guns + x.Value, offices.GovernmentOf(x), x.Value, null, x.Value, state.Guns.GetValueOrDefault(x, muster.HullPoints(null))))));

    // What comes out

    /// <summary>A battle goes on for a minute. If it ends in it, its records are carried out, and nothing is worked out twice.</summary>
    public CampaignState Advance(CampaignState state, SimTime now, string battle)
    {
        var request = state.Battles!.Running[battle].Request;
        var (battles, draws, result) = state.Battles.Advance(battle, now, [], new Draws(state.Random));
        if (!result.Codes.IsEmpty) throw new InvalidOperationException(string.Join(' ', result.Codes));
        state = state with { Battles = battles, Random = ((Draws)draws).Streams };
        if (result.NextWake is { } wake) return state with { Schedule = state.Schedule.Add(wake, Phase.Battle, battle, new BattleDue(battle)) };

        state = state with { Random = state.Random.Forget(Battle.Outcome.StreamOf(battle)) };
        ImmutableArray<EscortId> sunk = [.. result.Records.OfType<UnitSunk>().Select(x => new EscortId(x.Unit))];
        var released = result.Records.OfType<UnitReleased>().ToList();
        ImmutableArray<EscortId> left = [.. released.Where(x => !IsGuns(x.Unit)).Select(x => new EscortId(x.Unit))];
        var leaving = released.Where(x => x.Exit is not null).Select(x => new EscortId(x.Unit)).ToHashSet();
        if (Second(state, request, released) is { } second) leaving.UnionWith(left.Where(x => GovernmentOf(state, x) == second));
        // Her days ended during the battle.
        leaving.UnionWith(left.Where(x => state.Fleet.Escorts[x].Voyage!.Stay!.Leaves <= now));

        foreach (var ship in sunk) state = Sink(state, ship);
        foreach (var x in released)
            state = IsGuns(x.Unit) ? state with { Guns = x.Remaining.HullPoints == muster!.HullPoints(null) ? state.Guns.Remove(StationOf(x.Unit)) : state.Guns.SetItem(StationOf(x.Unit), x.Remaining.HullPoints) }
                : state with { Fleet = state.Fleet.Hurt(new(x.Unit), x.Remaining.HullPoints, muster!.HullPoints(state.Fleet.ClassOf(new(x.Unit)))) };
        // In the waters of her own port she docks at once.
        state = state with { Fleet = state.Fleet.Recall([.. left.Where(leaving.Contains)], now) };
        state = state with { Schedule = left.Where(x => state.Fleet.Escorts[x].Voyage is not null).Aggregate(state.Schedule, (all, x) => all.Add(state.Fleet.Escorts[x].Voyage!.Next(now), Phase.Completion, x.Value, new EscortDue(x))) };
        var first = PeopleRules.Next(state);
        state = Dock(Tell(state, now, request, result, released, sunk), now, left);
        if (scenario.Details!.NewsDelay is null or 0) for (var number = first; number < PeopleRules.Next(state); number++) state = Heard(state, number);
        return LookLater(state, now, Phase.Contact);
    }

    /// <summary>
    /// If both sides still have a ship or guns that fire, the one whose first came last. Guns were always there, so a fleet never lies
    /// beside those of an enemy. Guns alone go nowhere, so if no ship is left nobody does.
    /// </summary>
    private static string? Second(CampaignState state, BattleRequest request, List<UnitReleased> released)
    {
        var sides = request.Units.ToDictionary(x => x.Id, x => x.Side, StringComparer.Ordinal);
        var still = released.Where(x => x.Exit is null && x.Remaining.HullPoints > 0).ToLookup(x => sides[x.Unit]);
        return still.Count < 2 ? null : still.Where(x => x.Any(y => !IsGuns(y.Unit)))
            .OrderBy(x => x.Min(y => IsGuns(y.Unit) ? new(0) : state.Fleet.Escorts[new(y.Unit)].Voyage!.Stay!.There)).ThenBy(x => x.Key, StringComparer.Ordinal).LastOrDefault()?.Key;
    }

    /// <summary>She is gone, and so is her officer: her post is vacant.</summary>
    private CampaignState Sink(CampaignState state, EscortId ship)
    {
        state = state with { Fleet = state.Fleet.Sink(ship) };
        return people.PersonOf(ship.Value) is { } officer ? state with { Posts = state.Posts.Without(officer) } : state;
    }

    /// <summary>
    /// What others expected of a ship changes when the news of her battle, or of a recall after it, have arrived, and not before: a meeting whose hour comes sooner is
    /// judged as if nothing had happened, or a judgement that does not come would tell of the loss. If news take no time that is at once.
    /// </summary>
    public CampaignState Heard(CampaignState state, long number)
    {
        if (state.Events[number] is not { Kind: EventKind.ShipReported or EventKind.ShipSunk or EventKind.Recalled, Facts.Ship: { } ship } item) return state;
        if (item.Kind != EventKind.ShipSunk) return state.Fleet.Escorts.ContainsKey(new(ship)) ? stays.Mend(state, [new(ship)]) : state;
        // In a look-ahead of someone for whom she is still afloat nothing ends.
        if (people.PersonOf(ship) is not { } officer || !state.Fleet.Sunk.Contains(new(ship))) return state;
        var (society, commitments, letters) = state.Society.Lose(officer);
        var schedule = commitments.Aggregate(state.Schedule, (all, x) => all.Cancel(new CommitmentDue(x.Id)));
        return state with { Society = society, Schedule = letters.Aggregate(schedule, (all, x) => all.Cancel(new LetterDue(x.Id))) };
    }

    private CampaignState Tell(CampaignState state, SimTime now, BattleRequest request, BattleAdvanced result, List<UnitReleased> released, ImmutableArray<EscortId> sunk)
    {
        var before = request.Units.ToDictionary(x => x.Id, x => x.Condition.HullPoints, StringComparer.Ordinal);
        // The numbers that a side gave to the enemies it saw. The battle hands them out in the same way each time.
        var seen = Engagements.Open(muster!.Rules).Start(request).Result.News.OfType<ContactNew>().ToList();
        foreach (var side in request.Sides.Select(x => x.Id))
        {
            foreach (var ship in sunk.Where(x => GovernmentOf(state, x) == side))
                state = Report(state, now, EventKind.ShipSunk, request, ship, now, now, 0, before[ship.Value], Witnesses(state, request, side));
            foreach (var x in released.Where(x => !IsGuns(x.Unit) && GovernmentOf(state, new(x.Unit)) == side))
            {
                var (ship, voyage) = (new EscortId(x.Unit), state.Fleet.Escorts[new(x.Unit)].Voyage);
                state = Report(state, now, EventKind.ShipReported, request, ship, voyage?.Arrives ?? now, voyage?.Stay!.Leaves ?? now, x.Remaining.HullPoints, before[x.Unit],
                    [.. PeopleRules.Told(people.PersonOf(x.Unit), Reasons.InBattle), .. people.Movers(state, ship, Reasons.InBattle)]);
            }
            foreach (var x in released.Where(x => IsGuns(x.Unit) && offices.GovernmentOf(StationOf(x.Unit)) == side))
                state = people.Record(state, now, EventKind.GunsReported, null, null, new() { Battle = request.Id, Station = StationOf(x.Unit).Value, HullPoints = x.Remaining.HullPoints, HullBefore = before[x.Unit] },
                    [.. people.Desks(state, Reasons.InBattle, offices.PostOf(StationOf(x.Unit).Value), Offices.LeaderOf(side))]);
            var gone = result.News.OfType<EnemySunkObserved>().Where(x => x.Side == side).Select(x => x.Contact).ToHashSet();
            state = people.Record(state, now, EventKind.BattleEnded, null, null, FactsOf(request, side) with
            {
                Enemies = Count(seen.Where(x => x.Side == side && gone.Contains(x.Contact))),
                Outcome = result.News.OfType<BattleOver>().Single(x => x.Side == side).AsKnown
            }, Witnesses(state, request, side));
        }
        return people.AtEndOf(now, state);
    }

    /// <summary>An event of the voyage on which she met the enemy, as a recall is. Her later reports say its dates.</summary>
    private CampaignState Report(CampaignState state, SimTime now, EventKind kind, BattleRequest request, EscortId ship, SimTime planned, SimTime until, long left, long before, Observer[] told)
    {
        var sailed = state.Passages.Ships[ship.Value];
        return people.Add(state, new(PeopleRules.Next(state), kind, now, sailed.DecidedBy,
            sailed.Facts with { Planned = planned, Until = until, Battle = request.Id, HullPoints = left, HullBefore = before }, sailed.Order, sailed.Departure), told);
    }

    private static EventFacts FactsOf(BattleRequest request, string side) => new() { Battle = request.Id, Zone = Muster.ZoneOf(request.Id), Subject = side, Against = request.Sides.Single(x => x.Id != side).Id };

    private static GoodAmounts? Count(IEnumerable<ContactNew> seen) => seen.GroupBy(x => x.Class).Select(x => KeyValuePair.Create(x.Key, (long)x.Count())).ToList() is { Count: > 0 } counts ? new(counts) : null;

    /// <summary>The officers of a side who are still there, the offices of its fleets and guns, and its leader.</summary>
    private Observer[] Witnesses(CampaignState state, BattleRequest request, string side)
    {
        var units = request.Units.Where(x => x.Side == side).ToList();
        return [.. units.Where(x => !IsGuns(x.Id) && state.Fleet.Escorts.ContainsKey(new(x.Id))).SelectMany(x => PeopleRules.Told(people.PersonOf(x.Id), Reasons.InBattle)),
            .. people.Desks(state, Reasons.InBattle, [.. units.Select(x => offices.PostOf(x.Force)).Distinct(StringComparer.Ordinal), Offices.LeaderOf(side)])];
    }

    private CampaignState Dock(CampaignState state, SimTime now, ImmutableArray<EscortId> ships)
    {
        foreach (var ship in ships)
            if (state.Fleet.Escorts[ship].Station is { } port)
                state = people.Arrived(state with { Log = state.Log.Add(new EscortArrived(now, ship, port)) }, now, [ship], port.Value, null);
        // The port can have become an enemy's since she sailed.
        return orders.LeaveEnemies(state, now, ships);
    }

    // Saves

    /// <summary>The figures of a saved battle come from the scenario and the state, because nothing in them changes while it lasts.</summary>
    /// <exception cref="ArgumentException">Nobody could be fighting like this.</exception>
    public Engagements? Restore(CampaignState state, SimTime now, IReadOnlyList<SavedBattle> saved)
    {
        if (muster is null) return saved.Count == 0 ? null : throw new ArgumentException("There are no battles in this scenario.");
        return Engagements.Restore(muster.Rules, saved.Select(x =>
        {
            ImmutableArray<EscortId> ships = [.. x.Ships.Select(ship => new EscortId(ship))];
            if (!state.Wars.AreEnemies(x.One, x.Other) || string.CompareOrdinal(x.One, x.Other) >= 0 || !ships.All(ship => state.Fleet.Escorts.GetValueOrDefault(ship)?.Voyage?.Stay is { } stay
                && stay.There.Minutes <= x.Since && stay.Leaves.Minutes > x.Since && zones[stay.Waters] == x.Zone && (GovernmentOf(state, ship) == x.One || GovernmentOf(state, ship) == x.Other)))
                throw new ArgumentException("A ship is in a battle where she is not.");
            if (!new[] { x.One, x.Other }.All(side => ships.Any(ship => GovernmentOf(state, ship) == side) || Firing(state, x.Zone).Any(guns => offices.GovernmentOf(guns) == side)))
                throw new ArgumentException("A battle has two sides.");
            return new Engagement(Request(state, x.Zone, new(x.Since), x.One, x.Other, ships), now, 0);
        }));
    }

    public static IEnumerable<SavedBattle> Save(Engagements battles) => battles.Running.Values.Select(x => new SavedBattle(Muster.ZoneOf(x.Request.Id), x.Request.Start.Minutes, x.Request.Sides[0].Id, x.Request.Sides[1].Id,
        [.. ShipsOf(x.Request).Select(ship => ship.Value)]));

    /// <summary>
    /// Whether damage, losses and battles are such as play could leave: enemies who are in one zone fight, one battle in a zone and one for a
    /// ship, and only guns that an enemy watches are damaged.
    /// </summary>
    public bool Fits(CampaignState state, SimTime now)
    {
        if (muster is null || state.Wars.Since.IsEmpty) return state.Fleet.Damaged.IsEmpty && state.Fleet.Sunk.IsEmpty && state.Guns.IsEmpty && state.Battles is null or { Running.IsEmpty: true };
        var there = Present(state, now);
        var ships = state.Battles!.Running.Values.SelectMany(x => ShipsOf(x.Request)).ToList();
        return ships.Distinct().Count() == ships.Count && state.Battles.Running.Keys.Select(Muster.ZoneOf).Distinct(StringComparer.Ordinal).Count() == state.Battles.Running.Count
            && (now >= SimTime.Limit || !Meetings(state, there).Any())
            && state.Fleet.Damaged.All(x => x.Value >= 1 && x.Value < MostHullPoints(state, x.Key))
            && state.Guns.All(x => armed.Contains(x.Key) && x.Value >= 0 && x.Value < muster.HullPoints(null) && IsWatched(state, there, x.Key))
            && state.Events.All.Where(x => x.Kind == EventKind.ShipSunk).Select(x => new EscortId(x.Facts.Ship!)).Order().SequenceEqual(state.Fleet.Sunk);
    }

    /// <summary>Whether every report of a battle names it, and each that is still on its way the sailing on which that ship met the enemy.</summary>
    public static bool HasReports(CampaignState state) => state.Events.All.All(x => x.Kind switch
    {
        EventKind.BattleBegan or EventKind.BattleEnded or EventKind.GunsReported => x.Facts.Battle is not null,
        EventKind.ShipReported or EventKind.ShipSunk => x.Facts is { Battle: not null, Ship: { } ship } && (state.Fleet.Escorts.ContainsKey(new(ship)) || state.Fleet.Sunk.Contains(new(ship)))
            && (!state.Knowledge.OnTheWay.ContainsKey(x.Id) || x.Cause is { } cause && state.Events.Find(cause) is { Kind: EventKind.Departed, Facts: { Waters: not null, Ship: { } sailed } } && sailed == ship),
        _ => true
    });

    /// <summary>The campaign's own chance, as a battle asks for it.</summary>
    private sealed record Draws(RandomStreams Streams) : IBattleDraws
    {
        public (int Value, IBattleDraws Next) Draw(string stream, int bound) => Streams.Draw(stream, bound) is var (value, next) ? (value, new Draws(next)) : default;
    }
}
