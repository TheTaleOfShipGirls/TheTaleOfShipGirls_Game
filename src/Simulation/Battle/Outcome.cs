using System.Collections.Immutable;

namespace Maritime.Simulation.Battle;

/// <summary>The one result of the simple battle, and the records and news of it. See docs/plans/battle.md for the rule.</summary>
internal static class Outcome
{
    private const int DrawBound = 1000;

    /// <summary>Something that can hurt the enemy. Without a weapon it stands for the aircraft aboard.</summary>
    private sealed record Attack(long Fire, string Kind, string Type, BattleWeapon? Weapon);

    /// <param name="Attacks">The strongest first.</param>
    private sealed record Fighter(BattleUnit Unit, ImmutableArray<Attack> Attacks, long Strength);

    /// <param name="Exit">Null unless she is driven off.</param>
    private sealed record Fate(BattleUnit Unit, BattleCondition After, BattleExit? Exit)
    {
        /// <summary>What cannot move is silenced instead: it is released with 0 hull points.</summary>
        public bool Sunk => After.HullPoints == 0 && !Fixed(Unit);
        public bool There => After.HullPoints > 0 && Exit is null;
    }

    /// <summary>Everything that a battle draws comes from this one.</summary>
    public static string StreamOf(string battle) => $"battle.{battle}.hit";

    /// <summary>The minute of the result.</summary>
    public static SimTime Due(BattleRules rules, BattleRequest request) =>
        request.Start.Plus(Math.Min(rules.Minutes, request.LatestEnd.Minutes - request.Start.Minutes));

    /// <summary>Both sides see each other at once.</summary>
    public static ImmutableArray<BattleNews> Begin(BattleRequest request) => [.. Sides(request).SelectMany(side =>
        Of(request, side).Select(x => x.Id).ToImmutableArray() is var own
            ? Against(request, side).Select((x, n) => (BattleNews)new ContactNew(side, request.Start, n + 1, x.Layer, x.X, x.Y, x.Class)).Prepend(new BattleBegun(side, request.Start, own))
            : [])];

    /// <summary>Everyone is released where she is, with only the fuel used.</summary>
    public static BattleAdvanced Force(BattleRequest request, SimTime now) =>
        Report(request, now, BattleWords.ForceEnd, [.. Units(request).Select(x => new Fate(x, After(x, now.Minutes - request.Start.Minutes, 0, []), null))], _ => null);

    public static (IBattleDraws Draws, BattleAdvanced Result) Resolve(BattleRules rules, BattleRequest request, SimTime now, IBattleDraws draws)
    {
        var stream = StreamOf(request.Id);
        int Draw()
        {
            (var value, draws) = draws.Draw(stream, DrawBound);
            return value;
        }

        var minutes = now.Minutes - request.Start.Minutes;
        var sides = Sides(request);
        var fighters = sides.ToDictionary(side => side, side => Fighters(rules, request, side), StringComparer.Ordinal);
        // The order of the draws is part of the rule: the sides first, then every ship, side by side.
        var totals = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var side in sides)
            totals[side] = fighters[side].Sum(x => x.Strength) * (rules.LuckLeast + Draw() * (long)(rules.LuckMost - rules.LuckLeast) / DrawBound) / 1000;

        var fates = ImmutableArray.CreateBuilder<Fate>();
        foreach (var side in sides)
        {
            var (own, enemy) = (totals[side], totals[Other(sides, side)]);
            var percent = LossPercent(rules, own, enemy);
            var beaten = own < enemy;
            var exit = beaten ? request.Exits.Where(x => x.Side == side).MinBy(x => x.Id, StringComparer.Ordinal) : null;
            foreach (var x in fighters[side])
            {
                // From nothing to twice the average.
                var damage = x.Unit.Capabilities.HullPoints * percent * Draw() / (100 * DrawBound / 2);
                var stays = Fixed(x.Unit);
                // It cannot leave, so a lost battle silences it whatever was drawn.
                if (stays && beaten) damage = x.Unit.Condition.HullPoints;
                fates.Add(new(x.Unit, After(x.Unit, minutes, damage, x.Attacks), stays ? null : exit));
            }
        }
        fates.Sort((a, b) => string.CompareOrdinal(a.Unit.Id, b.Unit.Id));

        var stayed = fates.Where(x => x.There).Select(x => x.Unit.Side).ToHashSet(StringComparer.Ordinal);
        var reason = now >= request.LatestEnd ? BattleWords.MaxEnd : stayed.Count < sides.Length ? BattleWords.SideAbsent : BattleWords.Quiet;
        return (draws, Report(request, now, reason, fates.ToImmutable(), side => fighters[Other(sides, side)].MaxBy(x => x.Strength)));
    }

    /// <summary>The share of full hull points that the ships of a side lose on average.</summary>
    private static long LossPercent(BattleRules rules, long own, long enemy)
    {
        if (own == 0 && enemy == 0) return 0;
        var ratio = 100 * Math.Min(own, enemy) / Math.Max(own, enemy);
        return own < enemy ? rules.LossMost - (rules.LossMost - rules.LossEven) * ratio / 100 : rules.LossEven * ratio / 100;
    }

    /// <summary>By identifier.</summary>
    private static ImmutableArray<Fighter> Fighters(BattleRules rules, BattleRequest request, string side)
    {
        var layers = Against(request, side).Select(x => x.Layer).ToHashSet(StringComparer.Ordinal);
        return [.. Of(request, side).Select(unit =>
        {
            var attacks = Attacks(rules, unit, layers);
            return new Fighter(unit, attacks, Root(unit.Condition.HullPoints * attacks.Sum(x => x.Fire)));
        })];
    }

    private static ImmutableArray<Attack> Attacks(BattleRules rules, BattleUnit unit, HashSet<string> layers)
    {
        if (unit.Behaviour.Role == BattleWords.Convoy) return [];
        var attacks = unit.Capabilities.Weapons.Where(x => layers.Contains(x.TargetLayer) && unit.Condition.Salvos.GetValueOrDefault(x.Group) > 0)
            .Select(x => new Attack((long)x.Damage * x.Base / x.Reload, x.Kind, x.Type, x));
        var aircraft = unit.Condition.Aircraft.Values.Sum(x => (long)x);
        if (aircraft > 0 && rules.AircraftLayers.Any(layers.Contains)) attacks = attacks.Append(new(aircraft * rules.AircraftFire, BattleWords.Aircraft, BattleWords.Bomb, null));
        // Weapons before aircraft, then by name, so that the order of the request does not matter.
        return [.. attacks.OrderByDescending(x => x.Fire).ThenBy(x => x.Weapon is null).ThenBy(x => x.Kind, StringComparer.Ordinal).ThenBy(x => x.Type, StringComparer.Ordinal)];
    }

    private static BattleCondition After(BattleUnit unit, long minutes, long damage, ImmutableArray<Attack> attacks)
    {
        var before = unit.Condition;
        var salvos = before.Salvos;
        foreach (var weapon in attacks.Select(x => x.Weapon).OfType<BattleWeapon>())
            salvos = salvos.SetItem(weapon.Group, (int)Math.Max(0, salvos[weapon.Group] - minutes / weapon.Reload));
        return before with
        {
            HullPoints = Math.Max(0, before.HullPoints - damage),
            Fuel = Math.Max(0, before.Fuel - unit.Capabilities.Burn.Cruise * minutes),
            Salvos = salvos,
        };
    }

    /// <param name="fates">By identifier.</param>
    /// <param name="strongestEnemy">Of a side. Only asked for a side that lost a ship.</param>
    private static BattleAdvanced Report(BattleRequest request, SimTime now, string reason, ImmutableArray<Fate> fates, Func<string, Fighter?> strongestEnemy)
    {
        var id = request.Id;
        var sides = Sides(request);
        var contacts = sides.SelectMany(side => Of(request, side).Select((unit, n) => (unit.Id, Number: n + 1))).ToDictionary(x => x.Id, x => x.Number, StringComparer.Ordinal);
        var records = ImmutableArray.CreateBuilder<BattleRecord>();
        var news = sides.ToDictionary(side => side, _ => new List<BattleNews>(), StringComparer.Ordinal);
        foreach (var (unit, after, _) in fates.Where(x => x.Sunk))
        {
            var (side, other) = (unit.Side, Other(sides, unit.Side));
            var by = strongestEnemy(side)!;
            records.Add(new UnitSunk(id, records.Count + 1, now, unit.Id, unit.X, unit.Y, by.Attacks[0].Kind, by.Unit.Id, request.Start, after, unit.Cargo));
            news[side].Add(new OwnUnitSunk(side, now, unit.Id, unit.X, unit.Y, by.Attacks[0].Type));
            news[other].Add(new EnemySunkObserved(other, now, contacts[unit.Id]));
        }
        foreach (var (unit, after, exit) in fates.Where(x => !x.Sunk))
        {
            var (x, y) = exit is null ? (unit.X, unit.Y) : (exit.X, exit.Y);
            records.Add(new UnitReleased(id, records.Count + 1, now, unit.Id, exit?.Id, x, y, exit is null ? BattleWords.StillThere : BattleWords.Withdrew, after, unit.Cargo));
            if (exit is not null) news[unit.Side].Add(new OwnUnitLeft(unit.Side, now, unit.Id, x, y));
            news[unit.Side].Add(new OwnUnitReport(unit.Side, now, unit.Id, exit is null ? BattleWords.Over : BattleWords.Left, after.HullPoints, after.Fuel, after.Salvos));
        }
        records.Add(new BattleEnded(id, records.Count + 1, now, reason, now.Minutes - request.Start.Minutes, fates.ToImmutableSortedDictionary(x => x.Unit.Id,
            x => new UnitTotals(x.Unit.Condition.Salvos.Values.Sum() - x.After.Salvos.Values.Sum(), 0, 0, x.Unit.Condition.HullPoints - x.After.HullPoints), StringComparer.Ordinal)));
        foreach (var side in sides)
        {
            ImmutableArray<string> there = [.. fates.Where(x => x.Unit.Side == side && x.There).Select(x => x.Unit.Id)];
            // A side may not be told that the enemy left. It only learns that its own view of the end is not the whole one.
            var known = there.IsEmpty ? BattleWords.OwnForceGone : reason switch
            {
                BattleWords.Quiet => BattleWords.Quiet,
                BattleWords.MaxEnd => BattleWords.TimeLimit,
                _ => BattleWords.NotKnown,
            };
            news[side].Add(new BattleOver(side, now, known, there));
        }
        return new([], reason, now, null, records.ToImmutable(), [.. sides.SelectMany(side => news[side])]);
    }

    private static bool Fixed(BattleUnit unit) => unit.Capabilities.Speed is { Cruise: 0, Flank: 0 };
    private static string[] Sides(BattleRequest request) => [.. request.Sides.Select(x => x.Id).Order(StringComparer.Ordinal)];
    private static string Other(string[] sides, string side) => sides[0] == side ? sides[1] : sides[0];
    private static IEnumerable<BattleUnit> Units(BattleRequest request) => request.Units.OrderBy(x => x.Id, StringComparer.Ordinal);
    private static ImmutableArray<BattleUnit> Of(BattleRequest request, string side) => [.. Units(request).Where(x => x.Side == side)];
    private static ImmutableArray<BattleUnit> Against(BattleRequest request, string side) => [.. Units(request).Where(x => x.Side != side)];

    /// <summary>The whole part of a square root, without floating point.</summary>
    private static long Root(long value)
    {
        long root = 0;
        for (var bit = 1L << 31; bit > 0; bit >>= 1)
            if ((root + bit) * (root + bit) <= value) root += bit;
        return root;
    }
}
