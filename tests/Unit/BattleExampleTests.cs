using System.Collections.Immutable;
using Xunit;
using static Maritime.Tests.BattleFixture;

namespace Maritime.Tests;

/// <summary>The examples of docs/plans/battle.md. Their results come from a calculator written apart from this code.</summary>
public class BattleExampleTests
{
    [Fact]
    public void Two_fleets_and_the_weaker_loses_a_ship_and_leaves() => Fight(
        [Ship("n-1", "heavy"), Ship("n-2", "escort"), Ship("s-1", "cruiser"), Ship("s-2", "escort")],
        [450, 520, 300, 640, 820, 280],
        """
            north 2000 BEGUN n-1 n-2
            north 2000 CONTACT 1 surface 43000,21000 cruiser
            north 2000 CONTACT 2 surface 43000,21000 escort
            south 2000 BEGUN s-1 s-2
            south 2000 CONTACT 1 surface 18000,21000 heavy
            south 2000 CONTACT 2 surface 18000,21000 escort
            """,
        """
            1 2045 SUNK s-1 at 43000,21000 by heavy_gun of n-1 until 2000: hull 0 fuel 164150 salvos 1:95,2:3 aircraft - cargo -
            2 2045 RELEASED n-1 at 18000,21000 exit - BATTLE_ENDED: hull 674 fuel 159200 salvos 1:75 aircraft - cargo -
            3 2045 RELEASED n-2 at 18000,21000 exit - BATTLE_ENDED: hull 87 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            4 2045 RELEASED s-2 at 60000,17000 exit x-south WITHDREW: hull 97 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            5 2045 ENDED SIDE_ABSENT after 45: n-1=15/0/0/166 n-2=45/0/0/63 s-1=48/0/0/420 s-2=45/0/0/53
            """,
        """
            north 2045 ENEMY_SUNK 1
            north 2045 REPORT n-1 BATTLE_OVER: hull 674 fuel 159200 salvos 1:75
            north 2045 REPORT n-2 BATTLE_OVER: hull 87 fuel 167525 salvos 1:65,2:20
            north 2045 OVER NOT_KNOWN n-1 n-2
            south 2045 SUNK s-1 at 43000,21000 by gun
            south 2045 LEFT s-2 at 60000,17000
            south 2045 REPORT s-2 LEFT: hull 97 fuel 167525 salvos 1:65,2:20
            south 2045 OVER OWN_FORCE_GONE -
            """);

    [Fact]
    public void An_even_fight_drives_nobody_off() => Fight(
        [Ship("n-1", "escort"), Ship("n-2", "escort"), Ship("s-1", "escort"), Ship("s-2", "escort")],
        [500, 500, 200, 700, 980, 400],
        """
            north 2000 BEGUN n-1 n-2
            north 2000 CONTACT 1 surface 43000,21000 escort
            north 2000 CONTACT 2 surface 43000,21000 escort
            south 2000 BEGUN s-1 s-2
            south 2000 CONTACT 1 surface 18000,21000 escort
            south 2000 CONTACT 2 surface 18000,21000 escort
            """,
        """
            1 2045 RELEASED n-1 at 18000,21000 exit - BATTLE_ENDED: hull 120 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            2 2045 RELEASED n-2 at 18000,21000 exit - BATTLE_ENDED: hull 45 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            3 2045 RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 3 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            4 2045 RELEASED s-2 at 43000,21000 exit - BATTLE_ENDED: hull 90 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            5 2045 ENDED QUIET after 45: n-1=45/0/0/30 n-2=45/0/0/105 s-1=45/0/0/147 s-2=45/0/0/60
            """,
        """
            north 2045 REPORT n-1 BATTLE_OVER: hull 120 fuel 167525 salvos 1:65,2:20
            north 2045 REPORT n-2 BATTLE_OVER: hull 45 fuel 167525 salvos 1:65,2:20
            north 2045 OVER QUIET n-1 n-2
            south 2045 REPORT s-1 BATTLE_OVER: hull 3 fuel 167525 salvos 1:65,2:20
            south 2045 REPORT s-2 BATTLE_OVER: hull 90 fuel 167525 salvos 1:65,2:20
            south 2045 OVER QUIET s-1 s-2
            """);

    [Fact]
    public void Cargo_ships_without_an_escort_do_no_harm() => Fight(
        [Ship("n-1", "cruiser"), Ship("s-1", "merchant", role: "convoy", stores: 7000), Ship("s-2", "merchant", role: "convoy", stores: 7000)],
        [500, 500, 350, 730, 310],
        """
            north 2000 BEGUN n-1
            north 2000 CONTACT 1 surface 43000,21000 merchant
            north 2000 CONTACT 2 surface 43000,21000 merchant
            south 2000 BEGUN s-1 s-2
            south 2000 CONTACT 1 surface 18000,21000 cruiser
            """,
        """
            1 2045 SUNK s-1 at 43000,21000 by medium_gun of n-1 until 2000: hull 0 fuel 168875 salvos - aircraft - cargo stores:7000
            2 2045 RELEASED n-1 at 18000,21000 exit - BATTLE_ENDED: hull 420 fuel 164150 salvos 1:95,2:3 aircraft - cargo -
            3 2045 RELEASED s-2 at 60000,17000 exit x-south WITHDREW: hull 54 fuel 168875 salvos - aircraft - cargo stores:7000
            4 2045 ENDED SIDE_ABSENT after 45: n-1=48/0/0/0 s-1=0/0/0/120 s-2=0/0/0/66
            """,
        """
            north 2045 ENEMY_SUNK 1
            north 2045 REPORT n-1 BATTLE_OVER: hull 420 fuel 164150 salvos 1:95,2:3
            north 2045 OVER NOT_KNOWN n-1
            south 2045 SUNK s-1 at 43000,21000 by gun
            south 2045 LEFT s-2 at 60000,17000
            south 2045 REPORT s-2 LEFT: hull 54 fuel 168875 salvos -
            south 2045 OVER OWN_FORCE_GONE -
            """);

    [Fact]
    public void Luck_beats_the_stronger_side() => Fight(
        [Ship("n-1", "cruiser"), Ship("s-1", "escort"), Ship("s-2", "escort"), Ship("s-3", "escort", hull: 100)],
        [40, 960, 610, 520, 150, 700],
        """
            north 2000 BEGUN n-1
            north 2000 CONTACT 1 surface 43000,21000 escort
            north 2000 CONTACT 2 surface 43000,21000 escort
            north 2000 CONTACT 3 surface 43000,21000 escort
            south 2000 BEGUN s-1 s-2 s-3
            south 2000 CONTACT 1 surface 18000,21000 cruiser
            """,
        """
            1 2045 RELEASED n-1 at 0,17000 exit x-north WITHDREW: hull 103 fuel 164150 salvos 1:95,2:3 aircraft - cargo -
            2 2045 RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 94 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            3 2045 RELEASED s-2 at 43000,21000 exit - BATTLE_ENDED: hull 134 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            4 2045 RELEASED s-3 at 43000,21000 exit - BATTLE_ENDED: hull 25 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            5 2045 ENDED SIDE_ABSENT after 45: n-1=48/0/0/317 s-1=45/0/0/56 s-2=45/0/0/16 s-3=45/0/0/75
            """,
        """
            north 2045 LEFT n-1 at 0,17000
            north 2045 REPORT n-1 LEFT: hull 103 fuel 164150 salvos 1:95,2:3
            north 2045 OVER OWN_FORCE_GONE -
            south 2045 REPORT s-1 BATTLE_OVER: hull 94 fuel 167525 salvos 1:65,2:20
            south 2045 REPORT s-2 BATTLE_OVER: hull 134 fuel 167525 salvos 1:65,2:20
            south 2045 REPORT s-3 BATTLE_OVER: hull 25 fuel 167525 salvos 1:65,2:20
            south 2045 OVER NOT_KNOWN s-1 s-2 s-3
            """);

    [Fact]
    public void A_ship_that_cannot_reach_the_enemy_fires_nothing() => Fight(
        [Ship("n-1", "submarine"), Ship("s-1", "cruiser"), Ship("s-2", "escort")],
        [300, 600, 500, 810, 450],
        """
            north 2000 BEGUN n-1
            north 2000 CONTACT 1 surface 43000,21000 cruiser
            north 2000 CONTACT 2 surface 43000,21000 escort
            south 2000 BEGUN s-1 s-2
            south 2000 CONTACT 1 submerged 18000,21000 submarine
            """,
        """
            1 2045 RELEASED n-1 at 0,17000 exit x-north WITHDREW: hull 37 fuel 169100 salvos 1:6 aircraft - cargo -
            2 2045 RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 155 fuel 164150 salvos 1:140,2:6 aircraft - cargo -
            3 2045 RELEASED s-2 at 43000,21000 exit - BATTLE_ENDED: hull 98 fuel 167525 salvos 1:110,2:11 aircraft - cargo -
            4 2045 ENDED SIDE_ABSENT after 45: n-1=4/0/0/53 s-1=0/0/0/265 s-2=9/0/0/52
            """,
        """
            north 2045 LEFT n-1 at 0,17000
            north 2045 REPORT n-1 LEFT: hull 37 fuel 169100 salvos 1:6
            north 2045 OVER OWN_FORCE_GONE -
            south 2045 REPORT s-1 BATTLE_OVER: hull 155 fuel 164150 salvos 1:140,2:6
            south 2045 REPORT s-2 BATTLE_OVER: hull 98 fuel 167525 salvos 1:110,2:11
            south 2045 OVER NOT_KNOWN s-1 s-2
            """);

    [Fact]
    public void Aircraft_count_and_all_come_back() => Fight(
        [Ship("n-1", "carrier", aircraft: 24), Ship("s-1", "heavy")],
        [500, 500, 850, 620],
        """
            north 2000 BEGUN n-1
            north 2000 CONTACT 1 surface 43000,21000 heavy
            south 2000 BEGUN s-1
            south 2000 CONTACT 1 surface 18000,21000 carrier
            """,
        """
            1 2045 RELEASED n-1 at 0,17000 exit x-north WITHDREW: hull 29 fuel 158300 salvos 1:55 aircraft bomber:24 cargo -
            2 2045 RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 393 fuel 159200 salvos 1:75 aircraft - cargo -
            3 2045 ENDED SIDE_ABSENT after 45: n-1=45/0/0/571 s-1=15/0/0/447
            """,
        """
            north 2045 LEFT n-1 at 0,17000
            north 2045 REPORT n-1 LEFT: hull 29 fuel 158300 salvos 1:55
            north 2045 OVER OWN_FORCE_GONE -
            south 2045 REPORT s-1 BATTLE_OVER: hull 393 fuel 159200 salvos 1:75
            south 2045 OVER NOT_KNOWN s-1
            """);

    [Fact]
    public void Guns_ashore_drive_off_a_force_though_no_ship_defends() => Fight(
        [Ship("n-1", "cruiser"), Ship("n-2", "escort"), Ship("s-1", "battery"), Ship("s-2", "battery"), Ship("s-3", "battery")],
        [480, 510, 350, 420, 260, 610, 130],
        """
            north 2000 BEGUN n-1 n-2
            north 2000 CONTACT 1 surface 43000,21000 battery
            north 2000 CONTACT 2 surface 43000,21000 battery
            north 2000 CONTACT 3 surface 43000,21000 battery
            south 2000 BEGUN s-1 s-2 s-3
            south 2000 CONTACT 1 surface 18000,21000 cruiser
            south 2000 CONTACT 2 surface 18000,21000 escort
            """,
        """
            1 2045 RELEASED n-1 at 0,17000 exit x-north WITHDREW: hull 250 fuel 164150 salvos 1:95,2:3 aircraft - cargo -
            2 2045 RELEASED n-2 at 0,17000 exit x-north WITHDREW: hull 77 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            3 2045 RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 159 fuel 170000 salvos 1:128 aircraft - cargo -
            4 2045 RELEASED s-2 at 43000,21000 exit - BATTLE_ENDED: hull 103 fuel 170000 salvos 1:128 aircraft - cargo -
            5 2045 RELEASED s-3 at 43000,21000 exit - BATTLE_ENDED: hull 180 fuel 170000 salvos 1:128 aircraft - cargo -
            6 2045 ENDED SIDE_ABSENT after 45: n-1=48/0/0/170 n-2=45/0/0/73 s-1=22/0/0/41 s-2=22/0/0/97 s-3=22/0/0/20
            """,
        """
            north 2045 LEFT n-1 at 0,17000
            north 2045 REPORT n-1 LEFT: hull 250 fuel 164150 salvos 1:95,2:3
            north 2045 LEFT n-2 at 0,17000
            north 2045 REPORT n-2 LEFT: hull 77 fuel 167525 salvos 1:65,2:20
            north 2045 OVER OWN_FORCE_GONE -
            south 2045 REPORT s-1 BATTLE_OVER: hull 159 fuel 170000 salvos 1:128
            south 2045 REPORT s-2 BATTLE_OVER: hull 103 fuel 170000 salvos 1:128
            south 2045 REPORT s-3 BATTLE_OVER: hull 180 fuel 170000 salvos 1:128
            south 2045 OVER NOT_KNOWN s-1 s-2 s-3
            """);

    [Fact]
    public void Guns_ashore_are_silenced_and_the_ship_beside_them_leaves() => Fight(
        [Ship("n-1", "heavy"), Ship("n-2", "cruiser"), Ship("s-1", "battery"), Ship("s-2", "escort")],
        [530, 470, 410, 290, 150, 380],
        """
            north 2000 BEGUN n-1 n-2
            north 2000 CONTACT 1 surface 43000,21000 battery
            north 2000 CONTACT 2 surface 43000,21000 escort
            south 2000 BEGUN s-1 s-2
            south 2000 CONTACT 1 surface 18000,21000 heavy
            south 2000 CONTACT 2 surface 18000,21000 cruiser
            """,
        """
            1 2045 RELEASED n-1 at 18000,21000 exit - BATTLE_ENDED: hull 737 fuel 159200 salvos 1:75 aircraft - cargo -
            2 2045 RELEASED n-2 at 18000,21000 exit - BATTLE_ENDED: hull 384 fuel 164150 salvos 1:95,2:3 aircraft - cargo -
            3 2045 RELEASED s-1 at 43000,21000 exit - BATTLE_ENDED: hull 0 fuel 170000 salvos 1:128 aircraft - cargo -
            4 2045 RELEASED s-2 at 60000,17000 exit x-south WITHDREW: hull 62 fuel 167525 salvos 1:65,2:20 aircraft - cargo -
            5 2045 ENDED SIDE_ABSENT after 45: n-1=15/0/0/103 n-2=48/0/0/36 s-1=22/0/0/200 s-2=45/0/0/88
            """,
        """
            north 2045 REPORT n-1 BATTLE_OVER: hull 737 fuel 159200 salvos 1:75
            north 2045 REPORT n-2 BATTLE_OVER: hull 384 fuel 164150 salvos 1:95,2:3
            north 2045 OVER NOT_KNOWN n-1 n-2
            south 2045 REPORT s-1 BATTLE_OVER: hull 0 fuel 170000 salvos 1:128
            south 2045 LEFT s-2 at 60000,17000
            south 2045 REPORT s-2 LEFT: hull 62 fuel 167525 salvos 1:65,2:20
            south 2045 OVER OWN_FORCE_GONE -
            """);

    private static void Fight(BattleUnit[] ships, ImmutableArray<int> draws, string begun, string records, string news)
    {
        var (battles, started) = Simulation.Battle.Engagements.Open(Rules).Start(Request(ships));
        Assert.Equal([], started.Codes);
        Assert.Equal(begun.Split('\n'), Lines(started.News));
        var (after, left, ended) = battles.Advance("b1", new(3440), [], new ListedDraws(draws));
        Assert.Equal([], ended.Codes);
        Assert.Equal(records.Split('\n'), Lines(ended.Records));
        Assert.Equal(news.Split('\n'), Lines(ended.News));
        Assert.Empty(((ListedDraws)left).Left);
        Assert.Empty(after.Running);
    }
}
