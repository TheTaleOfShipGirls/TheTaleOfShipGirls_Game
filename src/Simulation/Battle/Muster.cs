using System.Collections.Immutable;

namespace Maritime.Simulation.Battle;

/// <param name="Class">A key of the scenario's classes. Null for the guns of a station.</param>
/// <param name="LeadsTo">The port that she goes back to, or the station of the guns.</param>
/// <param name="HullPoints">What is left.</param>
internal sealed record Combatant(string Id, string Side, string Force, string? Class, string LeadsTo, long HullPoints, int SpeedKnots = 0, int BurnMilliPerNm = 0);

/// <summary>Turns the figures of a scenario into the request of a battle. The figures never change, so the same combatants give the same request.</summary>
internal sealed class Muster(BattleBlock file)
{
    private const int MetresPerMile = 1852, MinutesPerHour = 60;

    /// <summary>The part of the block that the outcome follows.</summary>
    public BattleRules Rules { get; } = new(file.Rules.Version, file.Rules.Minutes, file.Rules.AircraftFire, [.. file.Rules.AircraftLayers], file.Rules.LuckLeast, file.Rules.LuckMost,
        file.Rules.LossMost, file.Rules.LossEven, file.Classes.Values.Select(x => (x.Kind, x.Layer)).Concat(file.Guns is { } guns ? [(guns.Kind, guns.Layer)] : [])
            .GroupBy(x => x.Kind, StringComparer.Ordinal).ToImmutableSortedDictionary(x => x.Key, x => x.Select(y => y.Layer).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToImmutableArray(), StringComparer.Ordinal));

    /// <summary>Undamaged. Null stands for guns.</summary>
    public long HullPoints(string? kind) => kind is null ? file.Guns!.HullPoints : file.Classes[kind].HullPoints;

    public bool HasGuns(string stationClass) => file.Guns?.StationClasses.Contains(stationClass) == true;

    /// <summary>A zone has one battle at a time, so its name with the minute is never used twice.</summary>
    public static string NameOf(string zone, SimTime start) => $"{zone}:{start.Minutes}";
    public static string ZoneOf(string battle) => battle[..battle.LastIndexOf(':')];

    /// <summary>
    /// The first side stands in the west and the second in the east. What the simple battle never reads is empty: contacts, sensors, armour,
    /// orders and traits. So is the commander, because abilities have no part in a battle yet.
    /// </summary>
    public BattleRequest Request(string id, SimTime start, string one, string other, IEnumerable<Combatant> combatants)
    {
        List<Combatant> all = [.. combatants.OrderBy(x => x.Id, StringComparer.Ordinal)];
        string[] sides = [one, other];
        var latest = Math.Min(start.Minutes + file.LatestEndMinutes, SimTime.Limit.Minutes);
        return new(id, file.Rules.Version, start, new(latest), file.Area,
            [.. sides.Select((side, n) => new BattleExit($"exit:{side}", side, n * file.Area.Width, file.Area.Height / 2, all.First(x => x.Side == side).LeadsTo))],
            new(ImmutableSortedDictionary<string, int>.Empty),
            [.. sides.Select(side => new BattleSide(side, side, new(new(Empty, 0, 0, 0, 0), 0, new("guard", Empty, 0, []), null,
                ImmutableSortedDictionary<string, ImmutableSortedDictionary<string, int>>.Empty, [])))],
            [.. all.Select(x => Unit(x, (x.Side == one ? 1 : 3) * (file.Area.Width / 4)))], []);
    }

    private BattleUnit Unit(Combatant x, int place)
    {
        var figures = x.Class is { } name ? file.Classes[name]
            : new ClassFigures(file.Guns!.Kind, file.Guns.Class, file.Guns.Layer, file.Guns.HullPoints, file.Guns.Weapons);
        List<KeyValuePair<string, int>> weapons = [.. figures.Weapons.OrderBy(weapon => weapon.Key, StringComparer.Ordinal)];
        var speed = (int)Math.Min(int.MaxValue, (long)x.SpeedKnots * MetresPerMile / MinutesPerHour);
        // Thousandths of a tonne are kilograms.
        var burn = (int)Math.Min(int.MaxValue, ((long)x.BurnMilliPerNm * x.SpeedKnots + MinutesPerHour - 1) / MinutesPerHour);
        return new(x.Id, x.Side, x.Force, figures.Kind, figures.Class, figures.Layer, place, file.Area.Height / 2,
            new(figures.HullPoints, new(speed, speed), new(burn, burn, burn), [], Empty, [.. weapons.Select((weapon, n) => file.Weapons[weapon.Key] is var gun
                ? new BattleWeapon(weapon.Key, gun.Type, gun.TargetLayer, gun.MostRange, gun.Reload, gun.Base, gun.Falloff, gun.Damage, gun.PenetrationNear, gun.PenetrationFar, gun.Critical, n + 1) : null!)],
                new(0, 0, 0), 0, 0, 0, 0),
            // Every battle begins with a day's fuel and all salvos. Only hull points are kept.
            new(x.HullPoints, (long)burn * SimTime.MinutesPerDay, weapons.Select((weapon, n) => (Group: n + 1, Salvos: weapon.Value)).ToImmutableSortedDictionary(y => y.Group, y => y.Salvos),
                figures.Aircraft == 0 ? Empty : Empty.Add(BattleWords.Aircraft, figures.Aircraft), 0, 0, 0),
            null, new("line", 0, 0, null));
    }

    private static ImmutableSortedDictionary<string, int> Empty { get; } = ImmutableSortedDictionary.Create<string, int>(StringComparer.Ordinal);

    /// <summary>
    /// Whether every ship and every gun of a scenario could fight. A battle of all of them, on both sides, is made up and handed in, so nothing that
    /// a battle refuses can come up in play.
    /// </summary>
    /// <param name="ships">The class, speed and use of fuel of each. A class of another name is refused here too.</param>
    public static bool IsValid(BattleBlock file, IEnumerable<(string Class, int SpeedKnots, int BurnMilliPerNm)> ships)
    {
        if (file.LatestEndMinutes is < 1 or > (int)SimTime.MinutesPerDay || file.Area is not { Width: > 0, Height: > 0 } || file.Rules.AircraftLayers.Any(x => x is null)
            || file.Weapons.Values.Any(x => x is null) || file.Classes.Any(x => x.Value is null || !PlainText.IsName(x.Key) || !IsWhole(x.Value.Weapons, x.Value.HullPoints) || x.Value.Aircraft < 0)
            || file.Classes.Values.Any(x => string.IsNullOrWhiteSpace(x.Kind) || string.IsNullOrWhiteSpace(x.Layer) || !PlainText.IsName(x.Class))
            || file.Guns is { } guns && (!IsWhole(guns.Weapons, guns.HullPoints) || string.IsNullOrWhiteSpace(guns.Kind) || string.IsNullOrWhiteSpace(guns.Layer) || !PlainText.IsName(guns.Class))) return false;
        List<(string? Class, int Knots, int Burn)> all = [.. ships.Distinct().Concat(file.Classes.Keys.Select(x => (x, 1, 1))).Select(x => ((string?)x.Item1, x.Item2, x.Item3))];
        if (all.Count == 0 || all.Exists(x => !file.Classes.ContainsKey(x.Class!))) return false;
        if (file.Guns is not null) all.Add((null, 0, 0));
        var muster = new Muster(file);
        try
        {
            string[] sides = ["a", "b"];
            var request = muster.Request("trial", new(0), sides[0], sides[1], sides.SelectMany(side => all.Select((x, n) =>
                new Combatant($"{side}-{n}", side, side, x.Class, side, muster.HullPoints(x.Class), x.Knots, x.Burn))));
            return Engagements.Open(muster.Rules).Start(request).Result.Codes.IsEmpty;
        }
        catch (ArgumentException)
        {
            return false;
        }

        bool IsWhole(IReadOnlyDictionary<string, int> weapons, int hull) => hull > 0 && weapons.All(x => x.Value >= 0 && file.Weapons.ContainsKey(x.Key));
    }
}
