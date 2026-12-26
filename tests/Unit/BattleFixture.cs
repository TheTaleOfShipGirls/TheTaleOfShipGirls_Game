using System.Collections.Immutable;
using Maritime.Simulation.Battle;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>Invented ships and figures. Nothing here is a figure of the game.</summary>
internal static class BattleFixture
{
    public static ImmutableSortedDictionary<string, int> None { get; } = ImmutableSortedDictionary<string, int>.Empty;

    public static BattleRules Rules { get; } = new(Version: 1, Minutes: 45, AircraftFire: 700, AircraftLayers: ["surface"], LuckLeast: 800, LuckMost: 1200, LossMost: 90, LossEven: 50,
        Layers: Layers(("heavy", "surface"), ("cruiser", "surface"), ("escort", "surface"), ("carrier", "surface"), ("submarine", "submerged"), ("merchant", "surface"), ("battery", "surface")));

    private static ImmutableSortedDictionary<string, ImmutableArray<string>> Layers(params (string Kind, string Layer)[] list) =>
        list.ToImmutableSortedDictionary(x => x.Kind, x => ImmutableArray.Create(x.Layer));

    public static BattleWeapon Weapon(string kind, string type, string layer, int reload, int @base, int damage, int group) =>
        new(kind, type, layer, 14000, reload, @base, 170, damage, 50, 25, 10, group);

    private static (int Hull, int Burn, BattleWeapon[] Weapons, int[] Salvos) Class(string kind) => kind switch
    {
        "heavy" => (840, 240, [Weapon("heavy_gun", "gun", "surface", 3, 310, 190, 1)], [90]),
        "cruiser" => (420, 130, [Weapon("medium_gun", "gun", "surface", 1, 250, 40, 1), Weapon("ship_torpedo", "torpedo", "surface", 15, 200, 260, 2)], [140, 6]),
        "escort" => (150, 55, [Weapon("light_gun", "gun", "surface", 1, 240, 18, 1), Weapon("depth_charge", "depth_charge", "submerged", 5, 300, 90, 2)], [110, 20]),
        "carrier" => (600, 260, [Weapon("light_gun", "gun", "surface", 1, 240, 18, 1)], [100]),
        "submarine" => (90, 20, [Weapon("sub_torpedo", "torpedo", "surface", 10, 260, 280, 1)], [10]),
        "battery" => (200, 0, [Weapon("coast_gun", "gun", "surface", 2, 280, 60, 1)], [150]),
        _ => (120, 25, [], []),
    };

    /// <summary>A ship whose identifier starts with n is north's, the others are south's.</summary>
    public static BattleUnit Ship(string id, string kind, long? hull = null, string role = "line", long? stores = null, int aircraft = 0)
    {
        var (full, burn, weapons, salvos) = Class(kind);
        var north = id[0] == 'n';
        return new(id, north ? "north" : "south", north ? "force-n" : "force-s", kind, kind, kind == "submarine" ? "submerged" : "surface", north ? 18000 : 43000, 21000,
            new(full, kind == "battery" ? new(0, 0) : new(400, 700), new(5, burn, burn * 3), [], None, [.. weapons], new(0, 0, 0), 0, 10, 0, 0),
            new(hull ?? full, 170_000, salvos.Select((count, n) => (n + 1, count)).ToImmutableSortedDictionary(x => x.Item1, x => x.count),
                aircraft == 0 ? None : None.Add("bomber", aircraft), 0, 0, 0),
            stores is { } tonnes ? new(ImmutableSortedDictionary<string, long>.Empty.Add("stores", tonnes)) : null, new(role, 0, 0, null));
    }

    public static BattleSide Side(string id, string? commander = null) => new(id, $"government-{id}",
        new(new(None, 14000, 30, 20, 50), 0, new("guard", None, 0, []), commander, ImmutableSortedDictionary<string, ImmutableSortedDictionary<string, int>>.Empty, []));

    public static BattleRequest Request(params BattleUnit[] units) => new("b1", 1, new(2000), new(3440), new(60000, 40000),
        [new("x-north", "north", 0, 17000, "way-north"), new("x-south", "south", 60000, 17000, "way-south")], new(None),
        [Side("north"), Side("south")], [.. units], []);

    public static Engagements Begin(BattleRequest request, BattleRules? rules = null)
    {
        var (next, started) = Engagements.Open(rules ?? Rules).Start(request);
        Assert.Equal([], started.Codes);
        return next;
    }

    /// <summary>One line for each record and each piece of news, in the calculator's words too.</summary>
    public static string[] Lines(IEnumerable<BattleRecord> records) => [.. records.Select(record => $"{record.Seq} {record.Time.Minutes} " + record switch
    {
        UnitSunk x => $"SUNK {x.Unit} at {x.X},{x.Y} by {x.Cause} of {x.Credited} until {x.LastWithdrawal.Minutes}: {State(x.Lost)} cargo {Goods(x.Cargo)}",
        UnitReleased x => $"RELEASED {x.Unit} at {x.X},{x.Y} exit {x.Exit ?? "-"} {x.Reason}: {State(x.Remaining)} cargo {Goods(x.Cargo)}",
        BattleEnded x => $"ENDED {x.Reason} after {x.Minutes}: {string.Join(' ', x.Totals.Select(t => $"{t.Key}={t.Value.SalvosFired}/{t.Value.Hits}/{t.Value.DamageCredited}/{t.Value.DamageTaken}"))}",
        _ => throw new InvalidOperationException(),
    })];

    public static string[] Lines(IEnumerable<BattleNews> news) => [.. news.Select(item => $"{item.Side} {item.Time.Minutes} " + item switch
    {
        BattleBegun x => $"BEGUN {string.Join(' ', x.OwnUnits)}",
        ContactNew x => $"CONTACT {x.Contact} {x.Layer} {x.X},{x.Y} {x.Class}",
        OwnUnitSunk x => $"SUNK {x.Unit} at {x.X},{x.Y} by {x.WeaponType}",
        EnemySunkObserved x => $"ENEMY_SUNK {x.Contact}",
        OwnUnitLeft x => $"LEFT {x.Unit} at {x.X},{x.Y}",
        OwnUnitReport x => $"REPORT {x.Unit} {x.Occasion}: hull {x.HullPoints} fuel {x.Fuel} salvos {Pairs(x.Salvos)}",
        BattleOver x => $"OVER {x.AsKnown} {Or(string.Join(' ', x.OwnUnits))}",
        _ => throw new InvalidOperationException(),
    })];

    private static string State(BattleCondition x) => $"hull {x.HullPoints} fuel {x.Fuel} salvos {Pairs(x.Salvos)} aircraft {Pairs(x.Aircraft)}";
    private static string Goods(BattleCargo? cargo) => cargo is null ? "-" : Pairs(cargo.Goods);
    private static string Pairs<TKey, TValue>(ImmutableSortedDictionary<TKey, TValue> list) where TKey : notnull => Or(string.Join(',', list.Select(x => $"{x.Key}:{x.Value}")));
    private static string Or(string text) => text.Length == 0 ? "-" : text;
}

/// <summary>Hands out given values, checks how each is asked for, and refuses one too many.</summary>
internal sealed record ListedDraws(ImmutableArray<int> Left, string Stream = "battle.b1.hit") : IBattleDraws
{
    public (int Value, IBattleDraws Next) Draw(string stream, int bound)
    {
        Assert.Equal((Stream, 1000), (stream, bound));
        Assert.NotEmpty(Left);
        return (Left[0], this with { Left = Left.RemoveAt(0) });
    }
}

/// <summary>What the campaign will hand in.</summary>
internal sealed record StreamDraws(RandomStreams Streams) : IBattleDraws
{
    public (int Value, IBattleDraws Next) Draw(string stream, int bound)
    {
        var (value, next) = Streams.Draw(stream, bound);
        return (value, new StreamDraws(next));
    }
}
