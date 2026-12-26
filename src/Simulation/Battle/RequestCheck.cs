using System.Collections.Immutable;

namespace Maritime.Simulation.Battle;

/// <summary>What a battle can be started with.</summary>
internal static class RequestCheck
{
    /// <summary>Keeps every product and sum of the outcome far from overflow. For figures of rules, ships and weapons.</summary>
    private const int Most = 100_000;
    private const int MostWeapons = 1_000;

    public static void Rules(BattleRules rules)
    {
        if (rules is null) throw new ArgumentException("BATTLE_RULES There are no rules.");
        if (rules.Minutes is < 1 or > Most) throw Fault("minutes");
        if (rules.AircraftFire is < 0 or > Most) throw Fault("fire of an aircraft");
        if (rules.AircraftLayers.IsDefault || !Named([.. rules.AircraftLayers])) throw Fault("layers of an aircraft");
        if (rules.LuckLeast < 0 || rules.LuckMost < rules.LuckLeast || rules.LuckMost > Most) throw Fault("luck");
        if (rules.LossEven < 0 || rules.LossMost < rules.LossEven || rules.LossMost > 100) throw Fault("losses");
        if (rules.Layers is null || rules.Layers.Values.Any(x => x.IsDefault)) throw Fault("layers");

        static ArgumentException Fault(string part) => new($"BATTLE_RULES The rules have missing or impossible {part}.");
    }

    /// <summary>Every reason against the request, sorted, or none.</summary>
    public static ImmutableArray<string> Start(BattleRules rules, BattleRequest request, Func<string, bool> running)
    {
        if (!Complete(request)) return [BattleCodes.Incomplete];
        var codes = ImmutableSortedSet.CreateBuilder<string>(StringComparer.Ordinal);
        void Refuse(bool wrong, string code)
        {
            if (wrong) codes.Add(code);
        }

        Refuse(request.RulesVersion != rules.Version, BattleCodes.RulesVersion);
        Refuse(request.Start.Minutes < 0 || request.LatestEnd > SimTime.Limit, BattleCodes.FigureRange);
        Refuse(request.Area.Width < 0 || request.Area.Height < 0, BattleCodes.FigureRange);
        Refuse(request.LatestEnd <= request.Start, BattleCodes.EndNotAfterStart);
        Refuse(request.Sides.Length != 2, BattleCodes.SideCount);
        Refuse(running(request.Id) || Twice(request.Sides.Select(x => x.Id)) || Twice(request.Exits.Select(x => x.Id)) || Twice(request.Units.Select(x => x.Id)),
            BattleCodes.DuplicateId);

        var sides = request.Sides.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        Refuse(request.Units.Select(x => x.Side).Concat(request.Exits.Select(x => x.Side)).Concat(request.EarlierContacts.Select(x => x.Side)).Any(x => !sides.Contains(x)),
            BattleCodes.UnknownSide);
        Refuse(request.Exits.Any(x => Outside(x.X, x.Y)), BattleCodes.ExitOutsideArea);
        foreach (var side in request.Sides)
        {
            Refuse(request.Exits.All(x => x.Side != side.Id), BattleCodes.SideWithoutExit);
            Refuse(side.Policy.Commander is { } ship && !request.Units.Any(x => x.Id == ship && x.Side == side.Id), BattleCodes.CommanderNotInSide);
        }
        foreach (var unit in request.Units)
        {
            Refuse(Outside(unit.X, unit.Y), BattleCodes.UnitOutsideArea);
            Refuse(!rules.Layers.TryGetValue(unit.Kind, out var layers) || !layers.Contains(unit.Layer), BattleCodes.LayerNotAllowed);
            var (able, now) = (unit.Capabilities, unit.Condition);
            Refuse(now.HullPoints <= 0, BattleCodes.HullNotPositive);
            Refuse(now.Fuel < 0 || now.AviationFuel < 0 || now.Ordnance < 0 || now.TorpedoProtection < 0
                || now.Salvos.Values.Any(x => x < 0) || now.Aircraft.Values.Any(x => x < 0), BattleCodes.NegativeStock);
            Refuse(able.HullPoints > Most || now.HullPoints > able.HullPoints || able.Burn.Cruise is < 0 or > Most
                || able.Speed.Cruise < 0 || able.Speed.Flank < 0 || now.Aircraft.Values.Sum(x => (long)x) > Most
                || now.Salvos.Values.Sum(x => (long)x) > Most
                || able.Weapons.Length > MostWeapons || able.Weapons.Any(x => x.Reload < 1 || x.Base is < 0 or > Most || x.Damage is < 0 or > Most), BattleCodes.FigureRange);
        }
        var ships = request.Units.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        Refuse(request.EarlierContacts.Any(x => !ships.Contains(x.Unit)), BattleCodes.UnknownUnit);
        Refuse(request.EarlierContacts.Any(x => x.ObservedAt >= request.Start), BattleCodes.ContactNotEarlier);
        return [.. codes];

        bool Outside(int x, int y) => x < 0 || y < 0 || x > request.Area.Width || y > request.Area.Height;
    }

    private static bool Twice(IEnumerable<string> names)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        return names.Any(name => !seen.Add(name));
    }

    private static bool Complete(BattleRequest? x) => x is not null && Named(x.Id) && x.Area is not null && x.Conditions?.SensorPercent is not null
        && All(x.Exits, exit => Named(exit.Id, exit.Side, exit.LeadsTo)) && All(x.Sides, side => Named(side.Id, side.Government) && Complete(side.Policy)) && All(x.Units, Complete)
        && All(x.EarlierContacts, contact => Named(contact.Side, contact.Unit, contact.Level));

    private static bool Complete(BattlePolicy? x) => x is { Doctrine.ClassWeights: not null, Order.ClassWeights: not null, CommanderTraits: not null }
        && Named(x.Order.Posture) && All(x.Order.Waypoints, _ => true) && All(x.Succession, ship => Named(ship)) && x.CommanderTraits.Values.All(traits => traits is not null);

    private static bool Complete(BattleUnit x) => Named(x.Id, x.Side, x.Force, x.Kind, x.Class, x.Layer) && Named(x.Behaviour?.Role) && (x.Cargo is null || x.Cargo.Goods is not null)
        && x is { Condition: { Salvos: not null, Aircraft: not null }, Capabilities: { Speed: not null, Burn: not null, Signature: not null, Armour: not null } }
        && All(x.Capabilities.Sensors, sensor => Named(sensor.Kind, sensor.Detects)) && All(x.Capabilities.Weapons, weapon => Named(weapon.Kind, weapon.Type, weapon.TargetLayer));

    private static bool All<T>(ImmutableArray<T> list, Func<T, bool> complete) where T : class => !list.IsDefault && list.All(x => x is not null && complete(x));

    private static bool Named(params string?[] names) => names.All(name => !string.IsNullOrWhiteSpace(name));
}
