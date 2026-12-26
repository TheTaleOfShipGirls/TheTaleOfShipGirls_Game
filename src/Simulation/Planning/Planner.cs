using System.Collections.Immutable;
using System.Globalization;

namespace Maritime.Simulation.Planning;

/// <summary>
/// What a government that no player runs orders on one day. It keeps nothing and reads nothing but what it is given. See
/// docs/plans/planning.md for the rules.
/// </summary>
public static class Planner
{
    /// <summary>Throws only if the rules are impossible or there is no map.</summary>
    /// <param name="sea">The map. It is no secret, so it is not part of the briefing.</param>
    public static PlanningResult Decide(PlanningRules rules, Briefing briefing, ISeaRoutes sea)
    {
        ArgumentNullException.ThrowIfNull(sea);
        BriefingCheck.Rules(rules);
        var codes = BriefingCheck.Refusals(briefing, sea);
        if (codes.Length > 0) return new(codes, []);
        var convoys = Convoys(rules, briefing, sea);
        var escorts = convoys.Select(x => x.Escort).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return new([], [.. convoys, .. Returns(briefing, sea, escorts), .. Landings(rules, briefing), .. Attack(rules, briefing, sea, escorts)]);
    }

    private static List<ProposeConvoy> Convoys(PlanningRules rules, Briefing briefing, ISeaRoutes sea)
    {
        var stock = briefing.Stations.ToDictionary(x => x.Id, x => x.Fuel - briefing.Convoys.Where(c => c.From == x.Id && !c.HasSailed).Sum(c => c.Fuel), StringComparer.Ordinal);
        var coming = briefing.Stations.ToDictionary(x => x.Id, x => briefing.Convoys.Where(c => c.To == x.Id).Sum(c => c.Fuel), StringComparer.Ordinal);
        long Has(OwnStation x) => stock[x.Id] + coming[x.Id];
        long Spare(OwnStation x, int kept) => stock[x.Id] - Mark(x, kept);
        // The nearest that can give all that is wanted. If none can, the one that can give most, or a small income nearby would keep a full depot away.
        (OwnStation From, int Miles, long Fuel, long Wanted, int Kept)? Source(OwnStation to, int kept)
        {
            var wanted = Math.Clamp(Mark(to, kept) - Has(to), rules.LeastCargo, rules.MostCargo);
            return briefing.Stations.Where(x => Spare(x, kept) >= rules.LeastCargo)
                .Select(x => (From: x, Miles: Miles(sea, x.Id, to.Id), Fuel: Math.Min(Spare(x, kept), wanted))).Where(x => x.Miles is not null)
                .OrderByDescending(x => x.Fuel).ThenBy(x => x.Miles).ThenBy(x => x.From.Id, StringComparer.Ordinal)
                .Select(x => ((OwnStation, int, long, long, int)?)(x.From, x.Miles!.Value, x.Fuel, wanted, kept)).FirstOrDefault();
        }

        var away = Away(briefing);
        var ships = briefing.Fleets.Where(x => !away.Contains(x.Id)).SelectMany(fleet => fleet.Ships.Where(x => x.IsFree && x.CanEscort).Select(ship => (fleet.Office, Ship: ship))).ToList();
        var proposals = new List<ProposeConvoy>();
        // Without a reserve there is nothing to keep. A station that gives stays at its low mark or above, so none is in need because of this.
        // The proportion is exact: two of them differ by at least 1 in the square of the largest reserve.
        foreach (var to in briefing.Stations.Where(x => x.Reserve > 0 && Has(x) < Mark(x, rules.LowPercent)).OrderBy(x => (Int128)Has(x) * 1_000_000_000_000_000_000 / x.Reserve).ThenBy(x => x.Id, StringComparer.Ordinal).ToList())
        {
            var source = Source(to, rules.FillPercent);
            if (Has(to) < to.Reserve && Source(to, rules.LowPercent) is { } help && help.Fuel > (source?.Fuel ?? 0)) source = help;
            if (source is not var (from, miles, fuel, wanted, kept)) continue;
            var escort = ships.Where(x => x.Ship.Station == from.Id && x.Ship.EscortReach >= miles).OrderBy(x => x.Ship.Strength).ThenBy(x => x.Ship.Id, StringComparer.Ordinal).FirstOrDefault();
            var reason = Text($"{to.Id} has {to.Fuel} t, {to.Fuel - stock[to.Id]} t of it promised, and {coming[to.Id]} t on the way for a reserve of {to.Reserve} t, told on day {to.Learned + 1}. {from.Id}, {miles} miles away, ")
                + (fuel == wanted ? "is the nearest that can spare enough. " : "can spare the most, if not enough. ")
                + (kept == rules.LowPercent ? "It gives what it would rather keep, because the other is below its reserve. " : "")
                + (escort.Ship is null ? "No escort there is free to go so far." : $"{escort.Ship.Id} is the weakest free escort there.");
            proposals.Add(new(escort.Office ?? from.Office, reason, from.Id, to.Id, fuel, escort.Ship?.Id));
            stock[from.Id] -= fuel;
            ships.Remove(escort);
        }
        return proposals;
    }

    /// <summary>A voyage leaves an escort where it ends. Without this her fleet would never be together again.</summary>
    /// <param name="escorts">Ships that a convoy takes today.</param>
    private static IEnumerable<ProposeReturn> Returns(Briefing briefing, ISeaRoutes sea, HashSet<string> escorts)
    {
        var away = Away(briefing);
        foreach (var fleet in briefing.Fleets.Where(x => !away.Contains(x.Id)).OrderBy(x => x.Id, StringComparer.Ordinal))
        {
            var places = fleet.Ships.Where(x => x.IsFree && x.Station is not null && !escorts.Contains(x.Id)).GroupBy(x => x.Station!, StringComparer.Ordinal)
                .OrderByDescending(x => x.Sum(ship => ship.Strength)).ThenBy(x => x.Key, StringComparer.Ordinal).ToList();
            foreach (var ship in places.Skip(1).SelectMany(x => x).OrderBy(x => x.Id, StringComparer.Ordinal))
                if (Miles(sea, ship.Station!, places[0].Key) is { } miles && miles <= ship.EscortReach)
                    yield return new(fleet.Office, Text($"No station has more of the free ships of {fleet.Id} than {places[0].Key}, by strength. {ship.Id} is free at {ship.Station}, {miles} miles away."), ship.Id, places[0].Key);
        }
    }

    /// <summary>One at a time in each zone, by the fleet that stays there longest. Its stay has to outlast the landing.</summary>
    private static IEnumerable<ProposeLanding> Landings(PlanningRules rules, Briefing briefing)
    {
        var busy = Zones(briefing, briefing.Landings.Select(x => x.Station)).ToHashSet(StringComparer.Ordinal);
        var enemies = EnemyStations(briefing);
        return briefing.Holding.Where(x => x.DaysLeft > rules.LandingDays && !busy.Contains(x.Zone))
            .Join(briefing.Fleets, x => x.Fleet, x => x.Id, (x, fleet) => (x.Zone, x.DaysLeft, Fleet: fleet), StringComparer.Ordinal)
            .GroupBy(x => x.Zone, StringComparer.Ordinal).OrderBy(x => x.Key, StringComparer.Ordinal)
            .Select(zone => (zone.OrderByDescending(x => x.DaysLeft).ThenBy(x => x.Fleet.Id, StringComparer.Ordinal).First(),
                Station: enemies.Where(x => x.Zone == zone.Key).Select(x => x.Id).Min(StringComparer.Ordinal)))
            .Where(x => x.Station is not null)
            .Select(x => new ProposeLanding(x.Item1.Fleet.Office,
                Text($"{x.Item1.Fleet.Id} holds {x.Item1.Zone} and stays {x.Item1.DaysLeft} more days. A landing at {x.Station} takes {rules.LandingDays}."), x.Item1.Fleet.Id, x.Station!));
    }

    /// <summary>One attack or none.</summary>
    /// <param name="escorts">Ships that a convoy takes today.</param>
    private static IEnumerable<ProposeAttack> Attack(PlanningRules rules, Briefing briefing, ISeaRoutes sea, HashSet<string> escorts)
    {
        var enemies = briefing.AtWarWith.ToHashSet(StringComparer.Ordinal);
        var stations = EnemyStations(briefing);
        var taken = Zones(briefing, briefing.Attacks.Select(x => x.Station)).Concat(briefing.Holding.Select(x => x.Zone)).ToHashSet(StringComparer.Ordinal);
        // A zone with guns that nobody has counted is left alone.
        var defence = stations.GroupBy(x => x.Zone, StringComparer.Ordinal).Where(zone => !taken.Contains(zone.Key) && zone.All(x => x.Guns is not null))
            .ToDictionary(zone => zone.Key, zone => zone.Sum(x => x.Guns!.Value)
                + briefing.Seen.Where(x => x.Zone == zone.Key && enemies.Contains(x.Government) && briefing.Today - x.Learned <= rules.SightingDays).Sum(x => x.Strength), StringComparer.Ordinal);

        var away = Away(briefing);
        var fleets = briefing.Fleets.Where(x => !away.Contains(x.Id) && x.Ships.All(ship => ship.IsFree && ship.Station is not null && ship.Station == x.Ships[0].Station && !escorts.Contains(ship.Id)))
            .Select(x => (Fleet: x, Strength: x.Ships.Sum(ship => ship.Strength))).Where(x => x.Strength > 0);
        foreach (var (fleet, strength) in fleets.OrderByDescending(x => x.Strength).ThenBy(x => x.Fleet.Id, StringComparer.Ordinal))
        {
            var reach = fleet.Ships.Min(x => x.AttackReach);
            var (target, miles) = stations.Where(x => defence.ContainsKey(x.Zone)).Select(x => (x, Miles(sea, fleet.Ships[0].Station!, x.Id))).Where(x => x.Item2 <= reach)
                .OrderBy(x => defence[x.x.Zone]).ThenBy(x => x.Item2).ThenBy(x => x.x.Id, StringComparer.Ordinal).FirstOrDefault();
            if (target is null || strength * 100 < defence[target.Zone] * rules.BeatPercent) continue;
            var against = defence[target.Zone];
            var reason = Text($"{fleet.Id} has a strength of {strength}. {target.Zone} is defended by {against} as far as known, with news of guns there from day {stations.Where(x => x.Zone == target.Zone).Min(x => x.Learned) + 1}, so {Part(against, rules.BeatPercent)} is enough. {target.Id} is {miles} miles away.");
            return [new(fleet.Office, reason, fleet.Id, target.Id, rules.StayDays)];
        }
        return [];
    }

    private static ImmutableArray<ForeignStation> EnemyStations(Briefing briefing) => [.. briefing.Foreign.Where(x => briefing.AtWarWith.Contains(x.Government, StringComparer.Ordinal))];
    private static IEnumerable<string> Zones(Briefing briefing, IEnumerable<string> stations) => briefing.Foreign.IntersectBy(stations, x => x.Id, StringComparer.Ordinal).Select(x => x.Zone);
    /// <summary>Fleets that already do something.</summary>
    private static HashSet<string> Away(Briefing briefing) => briefing.Attacks.Select(x => x.Fleet).Concat(briefing.Holding.Select(x => x.Fleet)).ToHashSet(StringComparer.Ordinal);

    private static long Mark(OwnStation station, int percent) => Part(station.Reserve, percent);
    /// <summary>Rounded up.</summary>
    private static long Part(long whole, int percent) => (whole * percent + 99) / 100;
    private static int? Miles(ISeaRoutes sea, string from, string to) => sea.Distance(new(from), new(to));
    /// <summary>The same in every language of the computer.</summary>
    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
