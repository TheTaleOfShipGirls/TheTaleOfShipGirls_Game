using System.Collections.Immutable;
using System.Globalization;

namespace Maritime.Simulation.Planning;

/// <summary>
/// What a government that no player runs orders on one day. It keeps nothing and reads nothing but what it is given. See
/// docs/plans/planning.md for the rules.
/// </summary>
public static class Planner
{
    /// <summary>Throws only if the rules are impossible.</summary>
    /// <param name="sea">The map. It is no secret, so it is not part of the briefing.</param>
    public static PlanningResult Decide(PlanningRules rules, Briefing briefing, ISeaRoutes sea)
    {
        BriefingCheck.Rules(rules);
        var codes = BriefingCheck.Refusals(briefing, sea);
        if (codes.Length > 0) return new(codes, []);
        var convoys = Convoys(rules, briefing, sea);
        var escorts = convoys.Select(x => x.Escort).OfType<string>().ToHashSet(StringComparer.Ordinal);
        return new([], [.. convoys, .. Landings(rules, briefing), .. Attack(rules, briefing, sea, escorts)]);
    }

    private static List<ProposeConvoy> Convoys(PlanningRules rules, Briefing briefing, ISeaRoutes sea)
    {
        var stock = briefing.Stations.ToDictionary(x => x.Id, x => x.Fuel - briefing.Convoys.Where(c => c.From == x.Id && !c.HasSailed).Sum(c => c.Fuel), StringComparer.Ordinal);
        var coming = briefing.Stations.ToDictionary(x => x.Id, x => briefing.Convoys.Where(c => c.To == x.Id).Sum(c => c.Fuel), StringComparer.Ordinal);
        long Has(OwnStation x) => stock[x.Id] + coming[x.Id];
        long Spare(OwnStation x) => stock[x.Id] - Mark(x, rules.LowPercent);

        var away = Away(briefing);
        var ships = briefing.Fleets.Where(x => !away.Contains(x.Id)).SelectMany(fleet => fleet.Ships.Where(x => x.IsFree && x.CanEscort).Select(ship => (fleet.Office, Ship: ship))).ToList();
        var proposals = new List<ProposeConvoy>();
        // Without a reserve there is nothing to keep. A station that gives stays at its low mark, so none is in need because of this.
        foreach (var to in briefing.Stations.Where(x => x.Reserve > 0 && Has(x) < Mark(x, rules.LowPercent)).OrderBy(x => Has(x) * 1000 / x.Reserve).ThenBy(x => x.Id, StringComparer.Ordinal).ToList())
        {
            var (from, miles) = briefing.Stations.Where(x => x.Id != to.Id && Spare(x) >= rules.LeastCargo).Select(x => (x, Miles(sea, x.Id, to.Id)))
                .Where(x => x.Item2 is not null).OrderBy(x => x.Item2).ThenBy(x => x.x.Id, StringComparer.Ordinal).FirstOrDefault();
            if (from is null) continue;
            var fuel = Math.Min(Spare(from), Math.Clamp(Mark(to, rules.FillPercent) - Has(to), rules.LeastCargo, rules.MostCargo));
            var escort = ships.Where(x => x.Ship.Station == from.Id && x.Ship.EscortReach >= miles).OrderBy(x => x.Ship.Strength).ThenBy(x => x.Ship.Id, StringComparer.Ordinal).FirstOrDefault();
            var reason = Text($"{to.Id} has {to.Fuel} t and {coming[to.Id]} t on the way for a reserve of {to.Reserve} t, told on day {to.Learned + 1}. {from.Id}, {miles} miles away, is the nearest that can spare enough. ")
                + (escort.Ship is null ? "No escort is free there." : $"{escort.Ship.Id} is the weakest free escort there.");
            proposals.Add(new(escort.Office ?? from.Office, reason, from.Id, to.Id, fuel, escort.Ship?.Id));
            stock[from.Id] -= fuel;
            ships.Remove(escort);
        }
        return proposals;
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
            var reason = Text($"{fleet.Id} has a strength of {strength}. {target.Zone} is defended by {against} as far as known, so {Part(against, rules.BeatPercent)} is enough. {target.Id} is {miles} miles away.");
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
