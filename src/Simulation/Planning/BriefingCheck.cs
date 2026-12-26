using System.Collections.Immutable;

namespace Maritime.Simulation.Planning;

/// <summary>What the planner can be asked with.</summary>
internal static class BriefingCheck
{
    /// <summary>Keeps every product and sum far from overflow.</summary>
    private const long Most = 1_000_000_000;
    private const int MostPercent = 10_000;

    public static void Rules(PlanningRules rules)
    {
        if (rules is null) throw new ArgumentException("PLANNING_RULES There are no rules.");
        if (rules.LowPercent <= 100 || rules.FillPercent <= rules.LowPercent || rules.FillPercent > MostPercent) throw Fault("marks");
        if (rules.LeastCargo < 1 || rules.MostCargo < rules.LeastCargo || rules.MostCargo > Most) throw Fault("cargo");
        if (rules.BeatPercent is < 100 or > MostPercent) throw Fault("strength for an attack");
        if (rules.SightingDays < 0 || rules.LandingDays < 1 || rules.StayDays - 2 < rules.LandingDays) throw Fault("days");

        static ArgumentException Fault(string part) => new($"PLANNING_RULES The rules have impossible {part}.");
    }

    /// <summary>Every reason against the briefing, sorted, or none.</summary>
    public static ImmutableArray<string> Refusals(Briefing x, ISeaRoutes sea)
    {
        if (!Complete(x)) return [PlanningCodes.Incomplete];
        var ships = x.Fleets.SelectMany(fleet => fleet.Ships).ToImmutableArray();
        var codes = ImmutableSortedSet.CreateBuilder<string>(StringComparer.Ordinal);
        void Refuse(bool wrong, string code)
        {
            if (wrong) codes.Add(code);
        }

        // A station is held by one government, so it cannot be in both lists.
        Refuse(Twice(x.Stations.Select(s => s.Id).Concat(x.Foreign.Select(s => s.Id))) || Twice(x.Fleets.Select(f => f.Id))
            || Twice(ships.Select(s => s.Id)) || Twice(x.Seen.Select(s => s.Id)) || Twice(x.Holding.Select(h => h.Fleet))
            || Twice(x.Attacks.Select(a => a.Fleet)), PlanningCodes.DuplicateId);
        Refuse(x.Attacks.Select(a => a.Fleet).Concat(x.Holding.Select(h => h.Fleet)).Except(x.Fleets.Select(f => f.Id), StringComparer.Ordinal).Any(), PlanningCodes.UnknownFleet);
        Refuse(x.Fleets.Any(f => f.Ships.IsEmpty && x.Holding.Any(h => h.Fleet == f.Id)), PlanningCodes.EmptyFleet);
        Refuse(x.Convoys.Any(c => c.From == c.To), PlanningCodes.SameStation);
        // Every other name has to be one of the map or of these.
        Refuse(x.AtWarWith.Append(x.Government).Concat(x.Stations.SelectMany(s => new[] { s.Id, s.Office })).Concat(x.Fleets.SelectMany(f => new[] { f.Id, f.Office })).Concat(ships.Select(s => s.Id))
            .Concat(x.Foreign.SelectMany(s => new[] { s.Id, s.Government, s.Zone })).Concat(x.Seen.SelectMany(s => new[] { s.Id, s.Government, s.Zone })).Concat(x.Holding.Select(h => h.Zone))
            .Any(name => name.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029')), PlanningCodes.UnreadableName);
        Refuse(x.Stations.Select(s => s.Id).Concat(x.Foreign.Select(s => s.Id)).Concat(ships.Select(s => s.Station).OfType<string>())
            .Concat(x.Convoys.SelectMany(c => new[] { c.From, c.To })).Concat(x.Attacks.Select(a => a.Station)).Concat(x.Landings.Select(l => l.Station)).Any(id => !sea.Contains(new(id))), PlanningCodes.UnknownStation);
        var learned = x.Stations.Select(s => s.Learned).Concat(x.Foreign.Select(s => s.Learned)).Concat(x.Seen.Select(s => s.Learned)).ToImmutableArray();
        Refuse(learned.Any(day => day > x.Today), PlanningCodes.LearnedLater);
        Refuse(x.Today is < 0 or > Most || learned.Any(day => day < 0) || x.Stations.SelectMany(s => new[] { s.Fuel, s.Reserve }).Concat(ships.SelectMany(s => new[] { s.Strength, s.EscortReach, s.AttackReach }))
            .Concat(x.Foreign.Select(s => s.Guns ?? 0)).Concat(x.Seen.Select(s => s.Strength)).Concat(x.Convoys.Select(c => c.Fuel)).Concat(x.Holding.Select(h => h.DaysLeft)).Any(figure => figure is < 0 or > Most), PlanningCodes.FigureRange);
        Refuse(x.AtWarWith.Concat(x.Foreign.Select(s => s.Government)).Concat(x.Seen.Select(s => s.Government)).Contains(x.Government, StringComparer.Ordinal), PlanningCodes.OwnGovernment);
        return [.. codes];
    }

    private static bool Complete(Briefing? x) => x is not null && Named(x.Government) && !x.AtWarWith.IsDefault && Named([.. x.AtWarWith])
        && All(x.Stations, s => Named(s.Id, s.Office))
        && All(x.Fleets, f => Named(f.Id, f.Office) && All(f.Ships, s => Named(s.Id) && (s.Station is null || Named(s.Station))))
        && All(x.Foreign, s => Named(s.Id, s.Government, s.Zone)) && All(x.Seen, s => Named(s.Id, s.Government, s.Zone))
        && All(x.Convoys, c => Named(c.From, c.To)) && All(x.Attacks, a => Named(a.Fleet, a.Station))
        && All(x.Holding, h => Named(h.Fleet, h.Zone)) && All(x.Landings, l => Named(l.Station));

    private static bool All<T>(ImmutableArray<T> list, Func<T, bool> complete) where T : class => !list.IsDefault && list.All(x => x is not null && complete(x));

    private static bool Named(params string?[] names) => names.All(name => !string.IsNullOrWhiteSpace(name));

    private static bool Twice(IEnumerable<string> names)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return names.Any(name => !seen.Add(name));
    }
}
