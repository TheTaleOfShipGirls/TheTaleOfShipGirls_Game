using System.Collections.Immutable;
using Maritime.Simulation.Battle;
using Maritime.Simulation.Kernel;
using Xunit;
using static Maritime.Tests.BattleFixture;

namespace Maritime.Tests;

public class BattleTests
{
    private static readonly SimTime Start = new(2000), Latest = new(3440);
    private static readonly ListedDraws NoDraws = new([]);

    private static BattleRequest Duel => Request(Ship("n-1", "escort"), Ship("s-1", "escort"));
    private static BattleRequest With(Func<BattleUnit, BattleUnit> change) => Duel with { Units = [change(Duel.Units[0]), Duel.Units[1]] };
    private static BattleRequest Condition(Func<BattleCondition, BattleCondition> change) => With(x => x with { Condition = change(x.Condition) });
    private static BattleRequest Able(Func<BattleCapabilities, BattleCapabilities> change) => With(x => x with { Capabilities = change(x.Capabilities) });
    private static BattleRequest Gun(Func<BattleWeapon, BattleWeapon> change) => Able(x => x with { Weapons = [change(x.Weapons[0])] });
    private static BattleRequest Policy(Func<BattlePolicy, BattlePolicy> change) => Duel with { Sides = [Duel.Sides[0] with { Policy = change(Duel.Sides[0].Policy) }, Duel.Sides[1]] };
    private static BattleRequest Exit(Func<BattleExit, BattleExit> change) => Duel with { Exits = [change(Duel.Exits[0]), Duel.Exits[1]] };
    private static BattleRequest Seen(string side, long minute) => Duel with { EarlierContacts = [new(side, "s-1", 0, 0, new(minute), "detected")] };
    private static BattleChange Force(long number, long minute) => new(number, BattleWords.ForceEnd, new(minute));

    public static TheoryData<string, BattleRequest> RefusedStarts => new()
    {
        { "DUPLICATE_ID", Duel with { Id = "running" } },
        { "DUPLICATE_ID", Duel with { Units = Duel.Units.Add(Duel.Units[0]) } },
        { "DUPLICATE_ID", Duel with { Exits = Duel.Exits.Add(Duel.Exits[0]) } },
        { "DUPLICATE_ID", Duel with { Sides = [Side("north"), Side("north")], Units = [Duel.Units[0]], Exits = [Duel.Exits[0]] } },
        { "SIDE_COUNT", Duel with { Sides = [Side("north")], Units = [Duel.Units[0]], Exits = [Duel.Exits[0]] } },
        { "SIDE_COUNT", Duel with { Sides = Duel.Sides.Add(Side("west")), Exits = Duel.Exits.Add(new("x-west", "west", 0, 0, "way")) } },
        { "UNKNOWN_SIDE", With(x => x with { Side = "west" }) },
        { "UNKNOWN_SIDE", Duel with { Exits = Duel.Exits.Add(new("x-west", "west", 0, 0, "way")) } },
        { "UNKNOWN_SIDE", Seen("west", 1999) },
        { "UNIT_OUTSIDE_AREA", With(x => x with { X = 60001 }) },
        { "UNIT_OUTSIDE_AREA", With(x => x with { X = -1 }) },
        { "UNIT_OUTSIDE_AREA", With(x => x with { Y = 40001 }) },
        { "UNIT_OUTSIDE_AREA", With(x => x with { Y = -1 }) },
        { "EXIT_OUTSIDE_AREA", Exit(x => x with { X = -1 }) },
        { "EXIT_OUTSIDE_AREA", Exit(x => x with { X = 60001 }) },
        { "EXIT_OUTSIDE_AREA", Duel with { Exits = [Duel.Exits[0], Duel.Exits[1] with { X = 60001 }] } },
        { "EXIT_OUTSIDE_AREA", Exit(x => x with { Y = -1 }) },
        { "EXIT_OUTSIDE_AREA", Exit(x => x with { Y = 40001 }) },
        { "UNKNOWN_UNIT", Duel with { EarlierContacts = [new("north", "s-1", 0, 0, new(1999), "detected"), new("north", "s-9", 0, 0, new(1999), "detected")] } },
        { "EXIT_OUTSIDE_AREA FIGURE_RANGE", Duel with { Units = [], Area = new(-1, 40000) } },
        { "EXIT_OUTSIDE_AREA FIGURE_RANGE", Duel with { Units = [], Area = new(60000, -1) } },
        { "FIGURE_RANGE", Able(x => x with { Speed = new(-1, 700) }) },
        { "FIGURE_RANGE", Able(x => x with { Speed = new(400, -1) }) },
        { "HP_NOT_POSITIVE", Condition(x => x with { HullPoints = 0 }) },
        { "NEGATIVE_STOCK", Condition(x => x with { Fuel = -1 }) },
        { "NEGATIVE_STOCK", Condition(x => x with { Salvos = x.Salvos.SetItem(2, -1) }) },
        { "NEGATIVE_STOCK", Condition(x => x with { Aircraft = None.Add("bomber", -1) }) },
        { "NEGATIVE_STOCK", Condition(x => x with { AviationFuel = -1 }) },
        { "NEGATIVE_STOCK", Condition(x => x with { Ordnance = -1 }) },
        { "NEGATIVE_STOCK", Condition(x => x with { TorpedoProtection = -1 }) },
        { "LAYER_NOT_ALLOWED", With(x => x with { Layer = "submerged" }) },
        { "LAYER_NOT_ALLOWED", With(x => x with { Kind = "balloon" }) },
        { "COMMANDER_NOT_IN_SIDE", Policy(x => x with { Commander = "s-1" }) },
        { "COMMANDER_NOT_IN_SIDE", Policy(x => x with { Commander = "n-9" }) },
        { "SIDE_WITHOUT_EXIT", Duel with { Exits = [Duel.Exits[0]] } },
        { "END_NOT_AFTER_START", Duel with { LatestEnd = Start } },
        { "INITIAL_CONTACT_NOT_EARLIER", Seen("north", 2000) },
        { "RULES_VERSION", Duel with { RulesVersion = 2 } },
        { "FIGURE_RANGE", Condition(x => x with { HullPoints = 151 }) },
        { "FIGURE_RANGE", Able(x => x with { HullPoints = 100_001 }) },
        { "FIGURE_RANGE", Able(x => x with { Burn = x.Burn with { Cruise = -1 } }) },
        { "FIGURE_RANGE", Condition(x => x with { Aircraft = None.Add("bomber", 100_001) }) },
        { "FIGURE_RANGE", Gun(x => x with { Reload = 0 }) },
        { "FIGURE_RANGE", Gun(x => x with { Base = -1 }) },
        { "FIGURE_RANGE", Gun(x => x with { Damage = -1 }) },
        { "FIGURE_RANGE", Gun(x => x with { Damage = 100_001 }) },
        { "FIGURE_RANGE", Gun(x => x with { Base = 100_001 }) },
        { "FIGURE_RANGE", Able(x => x with { Weapons = [.. Enumerable.Repeat(x.Weapons[0], 1001)] }) },
        { "FIGURE_RANGE", Able(x => x with { Burn = x.Burn with { Cruise = 100_001 } }) },
        { "FIGURE_RANGE", Condition(x => x with { Salvos = x.Salvos.SetItem(1, 100_000).SetItem(2, 1) }) },
        { "FIGURE_RANGE", Condition(x => x with { Salvos = x.Salvos.SetItem(1, int.MaxValue).SetItem(2, 1) }) },
        { "FIGURE_RANGE", Duel with { Start = new(-1) } },
        { "FIGURE_RANGE", Duel with { LatestEnd = SimTime.Limit.Plus(1) } },
        { "REQUEST_INCOMPLETE", Duel with { Id = " " } },
        { "REQUEST_INCOMPLETE", Duel with { Area = null! } },
        { "REQUEST_INCOMPLETE", Duel with { Exits = default } },
        { "REQUEST_INCOMPLETE", Duel with { Conditions = null! } },
        { "REQUEST_INCOMPLETE", Duel with { Sides = [null!, Side("south")] } },
        { "REQUEST_INCOMPLETE", Duel with { Units = default } },
        { "REQUEST_INCOMPLETE", Duel with { EarlierContacts = default } },
        { "REQUEST_INCOMPLETE", Policy(x => x with { Doctrine = null! }) },
        { "REQUEST_INCOMPLETE", Policy(x => null!) },
        { "REQUEST_INCOMPLETE", With(x => x with { Id = "" }) },
        { "REQUEST_INCOMPLETE", With(x => x with { Class = null! }) },
        { "REQUEST_INCOMPLETE", With(x => x with { Behaviour = null! }) },
        { "REQUEST_INCOMPLETE", Able(x => x with { Weapons = default }) },
        { "REQUEST_INCOMPLETE", Able(x => x with { Burn = null! }) },
        { "REQUEST_INCOMPLETE", Gun(x => x with { Kind = null! }) },
        { "REQUEST_INCOMPLETE", Condition(x => x with { Salvos = null! }) },
        { "REQUEST_INCOMPLETE", Condition(x => x with { Aircraft = null! }) },
        { "REQUEST_INCOMPLETE", Duel with { Exits = [Duel.Exits[0] with { LeadsTo = null! }, Duel.Exits[1]] } },
        { "REQUEST_INCOMPLETE", Duel with { Sides = [Duel.Sides[0] with { Government = null! }, Duel.Sides[1]] } },
        { "REQUEST_INCOMPLETE", Duel with { EarlierContacts = [new("north", "s-1", 0, 0, new(1999), null!)] } },
        { "REQUEST_INCOMPLETE", Policy(x => x with { Order = x.Order with { Posture = null! } }) },
        { "REQUEST_INCOMPLETE", Policy(x => x with { Order = x.Order with { Waypoints = [null!] } }) },
        { "REQUEST_INCOMPLETE", Policy(x => x with { Succession = [null!] }) },
        { "REQUEST_INCOMPLETE", Policy(x => x with { CommanderTraits = x.CommanderTraits.Add("n-1", null!) }) },
        { "REQUEST_INCOMPLETE", With(x => x with { Force = null! }) },
        { "REQUEST_INCOMPLETE", With(x => x with { Cargo = new(null!) }) },
        { "REQUEST_INCOMPLETE", Able(x => x with { Sensors = [new(null!, 1, "surface")] }) },
        { "HP_NOT_POSITIVE NEGATIVE_STOCK UNIT_OUTSIDE_AREA", With(x => x with { X = -1, Condition = x.Condition with { HullPoints = 0, Fuel = -1 } }) },
    };

    [Theory]
    [MemberData(nameof(RefusedStarts), DisableDiscoveryEnumeration = true)]
    public void A_start_is_refused_with_every_reason_and_changes_nothing(string codes, BattleRequest request)
    {
        var battles = Begin(Duel with { Id = "running" });
        var (next, result) = battles.Start(request);
        Assert.Equal(codes.Split(' '), result.Codes);
        Assert.Same(battles, next);
        Assert.Null(result.NextWake);
        Assert.Empty(result.News);
    }

    [Fact]
    public void A_battle_may_start_at_the_edges()
    {
        var edge = Seen("north", 1999) with { Units = [Duel.Units[0] with { X = 60000, Y = 40000 }, Duel.Units[1] with { X = 0, Y = 0 }], LatestEnd = new(2001), Exits = [Duel.Exits[0] with { X = 60000, Y = 40000 }, Duel.Exits[1] with { X = 0, Y = 0 }] };
        Assert.Equal(new SimTime(2001), Engagements.Open(Rules).Start(edge).Result.NextWake);
        var seenBySouth = Duel with { EarlierContacts = [new("south", "n-1", 0, 0, new(1999), "detected")] };
        Assert.Equal([], Engagements.Open(Rules).Start(seenBySouth).Result.Codes);
        var commanded = Policy(x => x with { Commander = "n-1" });
        Assert.Equal([], Engagements.Open(Rules).Start(commanded).Result.Codes);
    }

    public static TheoryData<string, string, long, BattleChange[]> RefusedAdvances => new()
    {
        { "UNKNOWN_BATTLE", "b9", 2010, [] },
        { "TO_MINUTE_RANGE", "b1", 2000, [] },
        { "TO_MINUTE_RANGE", "b1", 3441, [] },
        { "CHANGE_GAP", "b1", 2010, [Force(2, 2005)] },
        { "CHANGE_GAP", "b1", 2010, [Force(1, 2005), Force(1, 2005)] },
        { "EFFECTIVE_MINUTE_RANGE", "b1", 2010, [Force(1, 2000)] },
        { "EFFECTIVE_MINUTE_RANGE", "b1", 2010, [Force(1, 2011)] },
        { "RESERVED_CHANGE_KIND", "b1", 2010, [new(1, "REINFORCEMENT", new(2005))] },
        { "RESERVED_CHANGE_KIND", "b1", 2010, [new(1, "ORDER_CHANGE", new(2005))] },
        { "RESERVED_CHANGE_KIND", "b1", 2010, [new(1, "RECALL", new(2005))] },
        { "UNKNOWN_CHANGE_KIND", "b1", 2010, [new(1, "PAUSE", new(2005))] },
        { "CHANGE_GAP TO_MINUTE_RANGE UNKNOWN_CHANGE_KIND", "b1", 3441, [new(3, "PAUSE", new(2005))] },
    };

    [Theory]
    [MemberData(nameof(RefusedAdvances), DisableDiscoveryEnumeration = true)]
    public void An_advance_is_refused_with_every_reason_and_changes_nothing(string codes, string battle, long to, BattleChange[] changes)
    {
        var battles = Begin(Duel);
        var (next, draws, result) = battles.Advance(battle, new(to), [.. changes], NoDraws);
        Assert.Equal(codes.Split(' '), result.Codes);
        Assert.Same(battles, next);
        Assert.Same(NoDraws, draws);
        Assert.Equal((null, null, 0, 0), (result.EndReason, result.NextWake, result.Records.Length, result.News.Length));
        Assert.Equal(new SimTime(battle == "b1" ? 2000 : 0), result.Now);
    }

    [Fact]
    public void Nothing_happens_before_the_minute_of_the_result()
    {
        var (battles, draws, result) = Begin(Duel).Advance("b1", new(2044), [], NoDraws);
        Assert.Same(NoDraws, draws);
        Assert.Equal((null, new SimTime(2044), new SimTime(2045)), (result.EndReason, result.Now, result.NextWake));
        Assert.Empty(result.Records);
        Assert.Empty(result.News);
        Assert.Equal(new SimTime(2044), battles.Running["b1"].Now);

        var ended = battles.Advance("b1", new(2045), [], new ListedDraws([500, 500, 0, 0])).Result;
        Assert.Equal(("QUIET", new SimTime(2045), null), (ended.EndReason, ended.Now, ended.NextWake));
        Assert.All(ended.Records, x => Assert.Equal(new SimTime(2045), x.Time));
    }

    [Fact]
    public void An_ended_battle_is_unknown_and_others_go_on()
    {
        var battles = Begin(Duel).Start(Duel with { Id = "b2" }).Next;
        Assert.Equal(["b1", "b2"], battles.Running.Keys);
        var after = battles.Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 0])).Next;
        Assert.Equal(["b2"], after.Running.Keys);
        Assert.Equal(["UNKNOWN_BATTLE"], after.Advance("b1", Latest, [], NoDraws).Result.Codes);
        Assert.Equal("QUIET", after.Advance("b2", Latest, [], new ListedDraws([500, 500, 0, 0], "battle.b2.hit")).Result.EndReason);
    }

    [Fact]
    public void The_latest_end_can_come_first()
    {
        var ended = Begin(Duel with { LatestEnd = new(2020) }).Advance("b1", new(2020), [], new ListedDraws([500, 500, 0, 0])).Result;
        Assert.Equal("MAX_END", ended.EndReason);
        // 20 minutes at 55 kg, and a salvo a minute.
        Assert.StartsWith("1 2020 RELEASED n-1 at 18000,21000 exit - BATTLE_ENDED: hull 150 fuel 168900 salvos 1:90,2:20 ", Lines(ended.Records)[0]);
        Assert.Contains("north 2020 OVER TIME_LIMIT n-1", Lines(ended.News));
    }

    [Theory]
    [InlineData(2001, 169_945)]
    [InlineData(2045, 167_525)] // The minute of the result: no result is drawn.
    public void Force_ends_a_battle_without_damage_or_draw(long minute, long fuel)
    {
        var (battles, draws, ended) = Begin(Duel).Advance("b1", Latest, [Force(1, minute)], NoDraws);
        Assert.Same(NoDraws, draws);
        Assert.Empty(battles.Running);
        Assert.Equal([
            $"1 {minute} RELEASED n-1 at 18000,21000 exit - BATTLE_ENDED: hull 150 fuel {fuel} salvos 1:110,2:20 aircraft - cargo -",
            $"2 {minute} RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 150 fuel {fuel} salvos 1:110,2:20 aircraft - cargo -",
            $"3 {minute} ENDED FORCE_END after {minute - 2000}: n-1=0/0/0/0 s-1=0/0/0/0"], Lines(ended.Records));
        Assert.Contains($"north {minute} OVER NOT_KNOWN n-1", Lines(ended.News));
    }

    [Fact]
    public void The_first_of_several_forced_ends_counts_and_one_after_the_result_is_too_late()
    {
        var first = Begin(Duel).Advance("b1", Latest, [Force(1, 2030), Force(2, 2010)], NoDraws).Result;
        Assert.Equal(("FORCE_END", new SimTime(2010)), (first.EndReason, first.Now));
        var late = Begin(Duel).Advance("b1", Latest, [Force(1, 2046)], new ListedDraws([500, 500, 0, 0])).Result;
        Assert.Equal(("QUIET", new SimTime(2045)), (late.EndReason, late.Now));
    }

    [Fact]
    public void A_change_already_applied_is_ignored()
    {
        // Changes count from 1, so 0 is behind every battle. Neither its kind nor its minute is looked at.
        var (next, _, result) = Begin(Duel).Advance("b1", new(2020), [new(0, "PAUSE", new(1))], NoDraws);
        Assert.Equal([], result.Codes);
        Assert.Equal((new SimTime(2020), 0L), (next.Running["b1"].Now, next.Running["b1"].LastChange));
        Assert.Equal("FORCE_END", next.Advance("b1", new(2030), [new(0, "PAUSE", new(1)), Force(1, 2025)], NoDraws).Result.EndReason);
    }

    public static TheoryData<string, Engagement> BrokenSaves => new()
    {
        { "BATTLE_NOW", new(Duel, new(1999), 0) },
        { "BATTLE_NOW", new(Duel, new(2045), 0) },
        { "BATTLE_NOW", new(Duel with { LatestEnd = new(2020) }, new(2020), 0) },
        { "BATTLE_CHANGE", new(Duel, Start, -1) },
        { "BATTLE_CHANGE", new(Duel, Start, 1) },
        { "HP_NOT_POSITIVE", new(Condition(x => x with { HullPoints = 0 }), Start, 0) },
        { "DUPLICATE_ID", new(Duel with { Id = "running" }, Start, 0) },
        { "REQUEST_INCOMPLETE", new(null!, Start, 0) },
        { "REQUEST_INCOMPLETE", null! },
    };

    [Theory]
    [MemberData(nameof(BrokenSaves), DisableDiscoveryEnumeration = true)]
    public void A_battle_that_cannot_be_running_is_not_restored(string code, Engagement saved) =>
        Assert.StartsWith(code, Assert.Throws<ArgumentException>(() => Engagements.Restore(Rules, [new(Duel with { Id = "running" }, Start, 0), saved])).Message);

    public static TheoryData<BattleRules> BrokenRules => [
        null!,
        Rules with { Minutes = 0 }, Rules with { AircraftFire = -1 }, Rules with { AircraftFire = 100_001 }, Rules with { AircraftLayers = default }, Rules with { AircraftLayers = [null!] }, Rules with { LuckLeast = -1 }, Rules with { LuckMost = 799 },
        Rules with { LuckMost = 100_001 }, Rules with { LossMost = 101 }, Rules with { LossEven = 91 }, Rules with { LossEven = -1 }, Rules with { Layers = null! },
        Rules with { Layers = Rules.Layers.SetItem("heavy", default) }, Rules with { Minutes = 100_001 }];

    [Theory]
    [MemberData(nameof(BrokenRules), DisableDiscoveryEnumeration = true)]
    public void Impossible_rules_are_refused(BattleRules rules) =>
        Assert.StartsWith("BATTLE_RULES", Assert.Throws<ArgumentException>(() => Engagements.Open(rules)).Message);

    [Fact]
    public void Every_figure_of_the_rule_is_data()
    {
        var rules = Rules with { Minutes = 10, LuckLeast = 100, LuckMost = 1100, LossMost = 80, LossEven = 20 };
        var ended = Begin(Duel, rules).Advance("b1", Latest, [], new ListedDraws([0, 900, 500, 500])).Result;
        // 80 against 804: ratio 9. North loses 80 - 5 = 75 percent, south 1 percent.
        Assert.StartsWith("1 2010 RELEASED n-1 at 0,17000 exit x-north WITHDREW: hull 38 ", Lines(ended.Records)[0]);
        Assert.StartsWith("2 2010 RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 149 ", Lines(ended.Records)[1]);

        // One aircraft is worth 5,000: root of 150 x 5,000 is 866, against 804 of the escort. With 700 she would be weaker.
        var carrier = Request(Ship("n-1", "carrier", hull: 150, aircraft: 1, role: "line") with { Capabilities = Ship("n-1", "carrier").Capabilities with { Weapons = [] } }, Ship("s-1", "escort"));
        Assert.Contains("south 2045 LEFT s-1 at 60000,17000", Lines(Begin(carrier, Rules with { AircraftFire = 5000 }).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 0])).Result.News));
    }

    [Fact]
    public void An_end_by_the_clock_comes_before_a_side_that_is_gone()
    {
        var ended = Begin(Request(Ship("n-1", "cruiser"), Ship("s-1", "merchant", role: "convoy")) with { LatestEnd = new(2045) }).Advance("b1", new(2045), [], new ListedDraws([500, 500, 0, 999])).Result;
        Assert.Single(ended.Records.OfType<UnitSunk>());
        Assert.Equal("MAX_END", ended.EndReason);
    }

    [Fact]
    public void An_enemy_is_seen_by_class_and_not_by_kind()
    {
        var disguised = Duel with { Units = [Duel.Units[0], Duel.Units[1] with { Class = "unremarkable" }] };
        Assert.Contains("north 2000 CONTACT 1 surface 43000,21000 unremarkable", Lines(Engagements.Open(Rules).Start(disguised).Result.News));
    }

    /// <summary>Capitals come before small letters and '-' before letters, whatever the language of the computer.</summary>
    [Fact]
    public void Names_are_ordered_by_their_characters()
    {
        BattleUnit Of(string id, string side) => Ship("n-1", "escort") with { Id = id, Side = side };
        var request = Request(Of("a", "a"), Of("B", "a"), Of("a-b", "a"), Of("aa", "B")) with
        {
            Sides = [Side("a"), Side("B")],
            Exits = [new("x-a", "a", 0, 0, "way"), new("x-B", "B", 0, 0, "way")],
        };
        var (battles, begun) = Engagements.Open(Rules).Start(request);
        Assert.Equal(["B 2000 BEGUN aa", "a 2000 BEGUN B a a-b"], Lines(begun.News.OfType<BattleBegun>()));
        // The draws go to B, a, then aa, then B, a and a-b. Only side B is out of luck.
        var ended = battles.Advance("b1", Latest, [], new ListedDraws([0, 999, 0, 100, 200, 300])).Result;
        Assert.Equal(["B", "a", "a-b", "aa"], ended.Records.OfType<UnitReleased>().Select(x => x.Unit));
        // Ratio 22: 11 percent on average of 150, so 3, 6 and 9 lost.
        Assert.Equal([147L, 144, 141, 150], ended.Records.OfType<UnitReleased>().Select(x => x.Remaining.HullPoints));
    }

    [Fact]
    public void Of_two_equally_strong_enemies_the_first_by_name_is_credited()
    {
        var ended = Begin(Request(Ship("n-2", "escort"), Ship("n-1", "escort"), Ship("s-1", "merchant"))).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 0, 999])).Result;
        Assert.Equal("n-1", Assert.Single(ended.Records.OfType<UnitSunk>()).Credited);
    }

    [Fact]
    public void Of_several_exits_the_first_by_name_is_taken()
    {
        var request = Request(Ship("n-1", "merchant", role: "convoy"), Ship("s-1", "escort"));
        var ended = Begin(request with { Exits = [.. request.Exits, new("a-north", "north", 1, 2, "way")] }).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 0])).Result;
        Assert.StartsWith("1 2045 RELEASED n-1 at 1,2 exit a-north WITHDREW", Lines(ended.Records)[0]);
    }

    [Fact]
    public void Fuel_and_salvos_run_out_and_never_go_below_nothing()
    {
        var ended = Begin(Condition(x => x with { Fuel = 100, Salvos = x.Salvos.SetItem(1, 7) })).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 0])).Result;
        Assert.Contains("fuel 0 salvos 1:0,2:20 ", Lines(ended.Records)[0]);
        // Without salvos she counts as unarmed.
        var empty = Begin(Condition(x => x with { Salvos = x.Salvos.SetItem(1, 0) })).Advance("b1", Latest, [], new ListedDraws([999, 0, 500, 999])).Result;
        Assert.StartsWith("1 2045 RELEASED n-1 at 0,17000 exit x-north WITHDREW: hull 15 ", Lines(empty.Records)[0]);
        Assert.Contains("hull 150 ", Lines(empty.Records)[1]);
    }

    [Fact]
    public void Weapons_of_one_group_share_its_salvos()
    {
        var request = Able(x => x with { Weapons = [Weapon("a", "gun", "surface", 1, 240, 18, 1), Weapon("b", "gun", "surface", 2, 240, 18, 1)] });
        Assert.Contains("salvos 1:43,2:20 ", Lines(Begin(request).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 0])).Result.Records)[0]);
    }

    [Fact]
    public void Two_sides_that_cannot_fight_part_unharmed()
    {
        var request = Request(Ship("n-1", "merchant", role: "convoy"), Ship("s-1", "merchant", role: "convoy"));
        var ended = Begin(request).Advance("b1", Latest, [], new ListedDraws([999, 0, 999, 999])).Result;
        Assert.Equal("QUIET", ended.EndReason);
        Assert.Equal("3 2045 ENDED QUIET after 45: n-1=0/0/0/0 s-1=0/0/0/0", Lines(ended.Records)[2]);
    }

    [Fact]
    public void An_armed_ship_in_a_convoy_does_not_fight()
    {
        var ended = Begin(Request(Ship("n-1", "escort"), Ship("s-1", "escort", role: "convoy"))).Advance("b1", Latest, [], new ListedDraws([0, 999, 999, 500])).Result;
        Assert.Contains("hull 150 ", Lines(ended.Records)[0]);
        Assert.Contains("hull 15 fuel 167525 salvos 1:110,2:20 ", Lines(ended.Records)[1]);
    }

    [Fact]
    public void Aircraft_can_be_what_sinks_a_ship()
    {
        var request = Request(Ship("n-1", "carrier", aircraft: 24), Ship("s-1", "merchant", role: "convoy"));
        var ended = Begin(request).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 999])).Result;
        Assert.Contains(" SUNK s-1 at 43000,21000 by aircraft of n-1 ", Lines(ended.Records)[0]);
        Assert.Contains("south 2045 SUNK s-1 at 43000,21000 by bomb", Lines(ended.News));
    }

    [Fact]
    public void A_sinking_names_the_contact_reported_at_the_start()
    {
        var request = Request(Ship("n-1", "cruiser"), Ship("s-1", "escort", role: "convoy"), Ship("s-2", "merchant", role: "convoy"));
        var (battles, begun) = Engagements.Open(Rules).Start(request);
        Assert.Contains("north 2000 CONTACT 2 surface 43000,21000 merchant", Lines(begun.News));
        var ended = battles.Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 0, 999])).Result;
        Assert.Equal(["north 2045 ENEMY_SUNK 2"], Lines(ended.News.OfType<EnemySunkObserved>()));
    }

    [Fact]
    public void The_longest_battle_of_the_largest_ships_does_not_overflow()
    {
        var gun = Weapon("gun", "gun", "surface", 1, 100_000, 100_000, 1);
        BattleUnit Huge(string id) => Ship(id, "heavy") with
        {
            Capabilities = Ship(id, "heavy").Capabilities with { HullPoints = 100_000, Weapons = [.. Enumerable.Repeat(gun, 1000)], Burn = new(0, 100_000, 0) },
            Condition = Ship(id, "heavy").Condition with { HullPoints = 100_000, Fuel = long.MaxValue },
        };
        var rules = Rules with { Minutes = 100_000, LuckMost = 100_000, LossMost = 100, LossEven = 100 };
        var request = Request(Huge("n-1"), Huge("s-1")) with { LatestEnd = SimTime.Limit, Start = new(0) };
        var ended = Begin(request, rules).Advance("b1", SimTime.Limit, [], new ListedDraws([999, 999, 250, 499])).Result;
        Assert.Contains($"hull 50000 fuel {long.MaxValue - 10_000_000_000} salvos 1:0 ", Lines(ended.Records)[0]);
        Assert.Contains("hull 200 ", Lines(ended.Records)[1]);
    }

    /// <summary>Ships of every kind in any state, on two sides.</summary>
    private static BattleRequest AnyRequest(ulong seed)
    {
        var random = new RandomStreams(seed);
        int Next(int bound)
        {
            (var value, random) = random.Draw("test", bound);
            return value;
        }
        string[] kinds = [.. Rules.Layers.Keys];
        var ships = new List<BattleUnit>();
        foreach (var side in new[] { 'n', 's' })
            for (var n = Next(6) + 1; n > 0; n--)
            {
                var ship = Ship($"{side}-{n}", kinds[Next(kinds.Length)], role: Next(4) == 0 ? "convoy" : "line", stores: Next(3) == 0 ? Next(9000) : null, aircraft: Next(5) == 0 ? Next(40) : 0);
                var condition = ship.Condition;
                ships.Add(ship with
                {
                    X = Next(60001),
                    Y = Next(40001),
                    Condition = condition with
                    {
                        HullPoints = Next((int)condition.HullPoints) + 1,
                        Fuel = Next(3) == 0 ? Next(9000) : condition.Fuel,
                        Salvos = condition.Salvos.ToImmutableSortedDictionary(x => x.Key, x => Next(3) == 0 ? Next(20) : x.Value),
                    },
                });
            }
        return Request([.. ships]) with { LatestEnd = new(2001 + Next(90)) };
    }

    private static readonly ulong[] Seeds = [.. Enumerable.Range(1, 3000).Select(x => (ulong)x)];

    [Fact]
    public void Every_ship_ends_in_one_record_with_no_more_than_she_brought()
    {
        var seen = new SortedSet<string>(StringComparer.Ordinal);
        foreach (var seed in Seeds)
        {
            var request = AnyRequest(seed);
            var ended = Begin(request).Advance("b1", request.LatestEnd, [], new StreamDraws(new(seed))).Result;
            Assert.Equal(Enumerable.Range(1, request.Units.Length + 1), ended.Records.Select(x => x.Seq));
            var last = Assert.IsType<BattleEnded>(ended.Records[^1]);
            Assert.Equal(ended.EndReason, last.Reason);
            seen.Add(last.Reason);
            var after = ended.Records[..^1].ToDictionary(x => x is UnitSunk sunk ? sunk.Unit : ((UnitReleased)x).Unit, x => x is UnitSunk sunk ? (sunk.Lost, sunk.Cargo) : (((UnitReleased)x).Remaining, ((UnitReleased)x).Cargo));
            Assert.Equal(request.Units.Length, after.Count);
            foreach (var unit in request.Units)
            {
                var (left, cargo) = after[unit.Id];
                Assert.Same(unit.Cargo, cargo);
                Assert.InRange(left.HullPoints, 0, unit.Condition.HullPoints);
                Assert.InRange(left.Fuel, 0, unit.Condition.Fuel);
                Assert.All(left.Salvos, x => Assert.InRange(x.Value, 0, unit.Condition.Salvos[x.Key]));
                Assert.Equal(unit.Condition.Salvos.Keys, left.Salvos.Keys);
                Assert.Same(unit.Condition.Aircraft, left.Aircraft);
                Assert.Equal(unit.Condition.HullPoints - left.HullPoints, last.Totals[unit.Id].DamageTaken);
                Assert.Equal(unit.Condition.Salvos.Values.Sum() - left.Salvos.Values.Sum(), last.Totals[unit.Id].SalvosFired);
            }
            // All sinkings, then all releases, each by identifier.
            var order = ended.Records[..^1].Select(x => x is UnitSunk sunk ? "1" + sunk.Unit : "2" + ((UnitReleased)x).Unit).ToArray();
            Assert.Equal(order.Order(StringComparer.Ordinal), order);
        }
        Assert.Equal(["MAX_END", "QUIET", "SIDE_ABSENT"], seen);
    }

    [Fact]
    public void One_call_or_one_a_minute_with_a_save_between_is_the_same()
    {
        foreach (var seed in Seeds[..200])
        {
            var request = AnyRequest(seed);
            var (_, drawn, whole) = Begin(request).Advance("b1", request.LatestEnd, [], new StreamDraws(new(seed)));
            var battles = Begin(request);
            IBattleDraws draws = new StreamDraws(new(seed));
            BattleAdvanced step;
            var minute = request.Start;
            do
            {
                minute = minute.Plus(1);
                (battles, draws, step) = Engagements.Restore(Rules, [.. battles.Running.Values.Select(x => x with { })]).Advance("b1", minute, [], draws);
                Assert.Equal([], step.Codes);
            } while (step.NextWake is not null);
            Assert.Equal(whole.Now, step.Now);
            Assert.Equal(Lines(whole.Records), Lines(step.Records));
            Assert.Equal(Lines(whole.News), Lines(step.News));
            Assert.Equal(((StreamDraws)drawn).Streams.Positions, ((StreamDraws)draws).Streams.Positions);
        }
    }

    [Fact]
    public void The_order_of_lists_does_not_matter()
    {
        foreach (var seed in Seeds[..500])
        {
            var request = AnyRequest(seed) with { Exits = [.. Duel.Exits, new("a-north", "north", 1, 1, "way")] };
            var turned = request with
            {
                Sides = [.. request.Sides.Reverse()],
                Exits = [.. request.Exits.Reverse()],
                Units = [.. request.Units.Reverse().Select(x => x with { Capabilities = x.Capabilities with { Weapons = [.. x.Capabilities.Weapons.Reverse()] } })],
            };
            var (one, begun) = Engagements.Open(Rules).Start(request);
            var (other, begunTurned) = Engagements.Open(Rules).Start(turned);
            Assert.Equal(Lines(begun.News), Lines(begunTurned.News));
            var ended = one.Advance("b1", request.LatestEnd, [], new StreamDraws(new(seed))).Result;
            var endedTurned = other.Advance("b1", request.LatestEnd, [], new StreamDraws(new(seed))).Result;
            Assert.Equal(Lines(ended.Records), Lines(endedTurned.Records));
            Assert.Equal(Lines(ended.News), Lines(endedTurned.News));
        }
    }

    [Fact]
    public void Of_two_equally_strong_weapons_the_first_by_name_is_the_cause()
    {
        string Cause(params BattleWeapon[] weapons) => ((UnitSunk)Begin(Request(Ship("n-1", "escort") with { Capabilities = Ship("n-1", "escort").Capabilities with { Weapons = [.. weapons] } },
            Ship("s-1", "merchant"))).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 999])).Result.Records[0]).Cause;
        BattleWeapon a = Weapon("a", "gun", "surface", 1, 240, 18, 1), b = Weapon("b", "gun", "surface", 1, 240, 18, 2);
        Assert.Equal(("a", "a"), (Cause(a, b), Cause(b, a)));

        // The same kind twice: then the type decides. Equal aircraft come last.
        string Type(params BattleWeapon[] weapons) => Begin(Request(Ship("n-1", "escort", aircraft: 1) with { Capabilities = Ship("n-1", "escort").Capabilities with { Weapons = [.. weapons] } },
            Ship("s-1", "merchant")), Rules with { AircraftFire = 4320 }).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 999])).Result.News.OfType<OwnUnitSunk>().Single().WeaponType;
        var torpedo = a with { Type = "torpedo", Group = 2 };
        Assert.Equal(("gun", "gun"), (Type(a, torpedo), Type(torpedo, a)));
        // By kind alone "aircraft" would come before "b".
        Assert.Equal("gun", Type(b with { Group = 1 }));
    }

    /// <summary>The enemy's names, his damage and his leaving are the campaign's to know.</summary>
    [Fact]
    public void News_tells_a_side_nothing_it_did_not_see()
    {
        foreach (var seed in Seeds[..500])
        {
            var request = AnyRequest(seed);
            var (battles, begun) = Engagements.Open(Rules).Start(request);
            var ended = battles.Advance("b1", request.LatestEnd, [], new StreamDraws(new(seed))).Result;
            foreach (var side in request.Sides)
            {
                var own = Lines(begun.News.AddRange(ended.News).Where(x => x.Side == side.Id));
                Assert.All(request.Units.Where(x => x.Side != side.Id), enemy => Assert.DoesNotContain(own, line => line.Contains(enemy.Id)));

                var over = Assert.Single(ended.News.Where(x => x.Side == side.Id).OfType<BattleOver>());
                var enemyLeft = ended.Records.OfType<UnitReleased>().Any(x => x.Exit is not null && request.Units.Single(u => u.Id == x.Unit).Side != side.Id);
                if (enemyLeft && !over.OwnUnits.IsEmpty && ended.EndReason == "SIDE_ABSENT") Assert.Equal("NOT_KNOWN", over.AsKnown);
            }
        }
    }

    [Fact]
    public void Aircraft_count_only_against_a_layer_they_can_reach()
    {
        var request = Request(Ship("n-1", "carrier", aircraft: 24), Ship("s-1", "submarine"));
        // Neither her gun nor her aircraft reach the submarine, so only the carrier can be hurt.
        var ended = Begin(request).Advance("b1", Latest, [], new ListedDraws([500, 500, 100, 999])).Result;
        Assert.Equal(["n-1"], ended.Records.OfType<UnitReleased>().Where(x => x.Exit is not null).Select(x => x.Unit));
        Assert.Contains("RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 90 ", Lines(ended.Records)[1]);
        // With other rules they do.
        var reached = Begin(request, Rules with { AircraftLayers = ["surface", "submerged"] }).Advance("b1", Latest, [], new ListedDraws([500, 500, 100, 999])).Result;
        Assert.Equal(("s-1", "aircraft"), reached.Records.OfType<UnitSunk>().Select(x => (x.Unit, x.Cause)).Single());
    }

    [Fact]
    public void Guns_ashore_of_the_weaker_side_are_silenced_whatever_the_draw_and_nobody_is_told_that_they_sank()
    {
        // No loss is drawn for them at all, or the greatest.
        foreach (var draw in new[] { 0, 999 })
        {
            var (_, left, ended) = Begin(Request(Ship("n-1", "heavy"), Ship("s-1", "battery"))).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, draw]));
            Assert.Empty(((ListedDraws)left).Left);
            Assert.Empty(ended.Records.OfType<UnitSunk>());
            Assert.Equal("2 2045 RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 0 fuel 170000 salvos 1:128 aircraft - cargo -", Lines(ended.Records)[1]);
            Assert.Equal(200, ended.Records.OfType<BattleEnded>().Single().Totals["s-1"].DamageTaken);
            Assert.Equal("SIDE_ABSENT", ended.EndReason);
            Assert.Equal(["north 2045 REPORT n-1 BATTLE_OVER: hull 840 fuel 159200 salvos 1:75", "north 2045 OVER NOT_KNOWN n-1",
                "south 2045 REPORT s-1 BATTLE_OVER: hull 0 fuel 170000 salvos 1:128", "south 2045 OVER OWN_FORCE_GONE -"], Lines(ended.News));
        }
    }

    [Fact]
    public void Guns_ashore_of_the_stronger_side_can_be_silenced_and_the_battle_still_won()
    {
        // 2,490 against 2,378: ratio 95, so the winners lose 47 percent of 200 on average, and at most 187.
        var weak = Ship("s-1", "battery") with { Condition = Ship("s-1", "battery").Condition with { HullPoints = 170 } };
        var ended = Begin(Request(Ship("n-1", "cruiser"), weak, Ship("s-2", "battery"))).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 999, 0])).Result;
        Assert.Equal([("n-1", "x-north", 420L), ("s-1", null, 0), ("s-2", null, 200)], ended.Records.OfType<UnitReleased>().Select(x => (x.Unit, x.Exit, x.Remaining.HullPoints)));
        Assert.Contains("south 2045 OVER NOT_KNOWN s-2", Lines(ended.News));
    }

    [Fact]
    public void Guns_ashore_stay_as_they_are_after_a_tie_or_a_forced_end()
    {
        var request = Request(Ship("n-1", "battery"), Ship("s-1", "battery"));
        var tie = Begin(request).Advance("b1", Latest, [], new ListedDraws([500, 500, 100, 200])).Result;
        Assert.Equal(("QUIET", "180 160"), (tie.EndReason, string.Join(' ', tie.Records.OfType<UnitReleased>().Select(x => x.Remaining.HullPoints))));
        var forced = Begin(request).Advance("b1", Latest, [Force(1, 2010)], NoDraws).Result;
        Assert.All(forced.Records.OfType<UnitReleased>(), x => Assert.Equal((200L, null), (x.Remaining.HullPoints, x.Exit)));
    }

    [Fact]
    public void Guns_ashore_are_credited_before_a_weaker_ship_beside_them()
    {
        var ended = Begin(Request(Ship("n-1", "escort"), Ship("s-1", "escort"), Ship("s-2", "battery"))).Advance("b1", Latest, [], new ListedDraws([500, 500, 999, 0, 0])).Result;
        var sunk = Assert.Single(ended.Records.OfType<UnitSunk>());
        Assert.Equal(("n-1", "s-2", "coast_gun"), (sunk.Unit, sunk.Credited, sunk.Cause));
    }

    [Fact]
    public void Guns_ashore_silenced_at_the_latest_end_end_the_battle_by_the_clock()
    {
        var ended = Begin(Request(Ship("n-1", "heavy"), Ship("s-1", "battery")) with { LatestEnd = new(2045) }).Advance("b1", new(2045), [], new ListedDraws([500, 500, 0, 0])).Result;
        Assert.Equal("MAX_END", ended.EndReason);
        Assert.Contains("south 2045 OVER OWN_FORCE_GONE -", Lines(ended.News));
    }

    /// <summary>Losses are those of a whole side. A layer of their own does not save the guns.</summary>
    [Fact]
    public void Guns_ashore_that_nothing_can_reach_are_silenced_with_the_ship_beside_them()
    {
        var rules = Rules with { Layers = Rules.Layers.SetItem("battery", ["shore"]) };
        var guns = Ship("s-1", "battery") with { Layer = "shore" };
        long Left(params BattleUnit[] units) => Begin(Request(units), rules).Advance("b1", Latest, [], new ListedDraws([.. Enumerable.Repeat(500, units.Length + 2)])).Result
            .Records.OfType<UnitReleased>().Single(x => x.Unit == "s-1").Remaining.HullPoints;
        Assert.Equal(200, Left(Ship("n-1", "heavy"), guns));
        Assert.Equal(0, Left(Ship("n-1", "heavy"), guns, Ship("s-2", "merchant", role: "convoy")));
    }

    /// <summary>What counts is that it cannot move, not its kind.</summary>
    [Theory]
    [InlineData(0, 0, "RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 0 ")]
    [InlineData(0, 1, "SUNK s-1 ")]
    [InlineData(1, 0, "SUNK s-1 ")]
    public void Only_what_cannot_move_at_all_cannot_sink(int cruise, int flank, string expected)
    {
        var target = Ship("s-1", "escort") with { Capabilities = Ship("s-1", "escort").Capabilities with { Speed = new(cruise, flank) } };
        var ended = Begin(Request(Ship("n-1", "heavy"), target)).Advance("b1", Latest, [], new ListedDraws([500, 500, 0, 999])).Result;
        Assert.Contains(Lines(ended.Records), x => x.Contains(expected, StringComparison.Ordinal));
    }
}
