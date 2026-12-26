using System.Collections.Immutable;
using System.Globalization;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Planning;
using Xunit;
using static Maritime.Tests.PlanningFixture;

namespace Maritime.Tests;

public class PlanningTests
{
    // The examples of docs/plans/planning.md.

    private static readonly OwnStation[] LowBase = [Station("base", 300, 400), Station("near", 950, 300), Station("port", 2000, 300)];

    [Fact]
    public void P1_a_base_runs_low()
    {
        var proposals = Decide(Known(LowBase, [Fleet("home", Ship("wren", 70), Ship("lark", 40))]));
        Assert.Equal(["post-home: convoy port > base 900 t with lark"], Lines(proposals));
        Assert.Equal("base has 300 t, 0 t of it promised, and 0 t on the way for a reserve of 400 t, told on day 12. port, 60 miles away, is the nearest that can spare enough. lark is the weakest free escort there.",
            proposals[0].Reason);
    }

    [Fact]
    public void P2_help_is_on_the_way() => Assert.Empty(Decide(Known(LowBase, convoys: [new("port", "base", 400, true)])));

    [Fact]
    public void P3_two_need_the_same_source()
    {
        var proposals = Decide(Known([Station("base", 300, 400), Station("east", 100, 400), Station("port", 1900, 300)]));
        Assert.Equal(["post-port: convoy port > east 900 t with nobody", "post-port: convoy port > base 300 t with nobody"], Lines(proposals));
        Assert.EndsWith(" No escort there is free to go so far.", proposals[0].Reason);
    }

    [Fact]
    public void P4_an_attack()
    {
        var proposals = Decide(Known(fleets: [Fleet("first", Ship("a", 500))], foreign: [Enemy("cape", 200)], seen: [Seen("x", "cape-waters", 150, day: 10)]));
        Assert.Equal(["post-first: attack cape with first for 7 days"], Lines(proposals));
        Assert.Equal("first has a strength of 500. cape-waters is defended by 350 as far as known, with news of guns there from day 4, so 455 is enough. cape is 200 miles away.", proposals[0].Reason);
    }

    private static Briefing TwoFleets(long seen, long day) => Known(fleets: [Fleet("first", Ship("a", 500)), Fleet("second", Ship("b", 300, reach: 800))],
        foreign: [Enemy("cape", 200), Enemy("isle", 100)], seen: [Seen("x", "cape-waters", seen, day)]);

    [Fact]
    public void P5_too_strong() => Assert.Equal(["post-second: attack isle with second for 7 days"], Lines(Decide(TwoFleets(250, 10))));

    [Fact]
    public void P6_an_old_sighting() => Assert.Equal(["post-first: attack cape with first for 7 days"], Lines(Decide(TwoFleets(250, 7))));

    [Fact]
    public void A_sighting_counts_on_the_last_of_its_days() => Assert.Equal(["post-second: attack isle with second for 7 days"], Lines(Decide(TwoFleets(250, 8))));

    [Fact]
    public void P7_a_landing()
    {
        var proposals = Decide(Held(6));
        Assert.Equal(["post-first: landing at cape by first"], Lines(proposals));
        Assert.Equal("first holds cape-waters and stays 6 more days. A landing at cape takes 5.", proposals[0].Reason);
    }

    [Fact]
    public void P8_too_late_for_a_landing() => Assert.Empty(Decide(Held(5)));

    /// <summary>The fleet lies in the waters of the cape. Another could attack.</summary>
    private static Briefing Held(long daysLeft) => Known(fleets: [Fleet("first", Ship("a", 500, station: null, free: false)), Fleet("second", Ship("b", 900, reach: 200))],
        foreign: [Enemy("cape", 200)], holding: [new("first", "cape-waters", daysLeft)]);

    // Fuel.

    [Theory]
    [InlineData(599, 601)] // Up to the full mark of 1,200.
    [InlineData(600, null)] // The low mark itself is enough.
    public void A_station_needs_fuel_only_below_its_low_mark(long fuel, int? sent) =>
        Assert.Equal(sent, Decide(Known([Station("base", fuel, 400), Station("port", 5000, 300)])).OfType<ProposeConvoy>().SingleOrDefault()?.Fuel is { } x ? (int)x : null);

    /// <summary>150 percent of 333 is 499.5, and of 335 502.5. 130 percent of 101 is 131.3.</summary>
    [Fact]
    public void Marks_are_rounded_up()
    {
        Assert.Single(Decide(Known([Station("base", 499, 333), Station("port", 5000, 300)])));
        Assert.Contains("so 132 is enough", Decide(Known(fleets: [Fleet("first", Ship("a", 500))], foreign: [Enemy("cape", 101)]))[0].Reason);
    }

    /// <summary>The base lacks 700 t to its full mark. Both others have a full mark of 900.</summary>
    [Theory]
    [InlineData(1600, 5000, "port 700", "port, 60 miles away, is the nearest that can spare enough.")]
    [InlineData(1599, 5000, "far 700", "far, 61 miles away, is the nearest that can spare enough.")]
    [InlineData(1599, 1598, "port 699", "port, 60 miles away, can spare the most, if not enough.")]
    [InlineData(1598, 1599, "far 699", "far, 61 miles away, can spare the most, if not enough.")]
    [InlineData(1500, 1500, "port 600", "port, 60 miles away, can spare the most, if not enough.")]
    [InlineData(999, 1000, "far 100", "far, 61 miles away, can spare the most, if not enough.")]
    [InlineData(999, 999, null, null)]
    public void The_nearest_that_can_give_all_goes_before_the_one_that_can_give_most(long port, long far, string? sent, string? reason)
    {
        var sea = new Sea(["base", "port", "far"], [("port", "base", 60), ("far", "base", 61)]);
        var convoy = Planner.Decide(Rules, Known([Station("base", 500, 400), Station("port", port, 300), Station("far", far, 300)]), sea).Proposals.OfType<ProposeConvoy>().SingleOrDefault();
        Assert.Equal(sent, convoy is null ? null : $"{convoy.From} {convoy.Fuel}");
        if (reason is not null) Assert.Contains(reason, convoy!.Reason);
    }

    [Fact]
    public void Fuel_promised_to_a_convoy_that_has_not_sailed_is_gone_from_its_source()
    {
        // 1,000 above the full mark. 950 are promised elsewhere, so 50 are left.
        OwnStation[] stations = [Station("base", 450, 400), Station("port", 1900, 300)];
        Assert.Empty(Decide(Known(stations, convoys: [new("port", "east", 950, false)])));
        Assert.Single(Decide(Known(stations, convoys: [new("port", "east", 950, true)])));
        // What is promised can make the source itself needy.
        Assert.Equal(["post-near: convoy near > base 900 t with nobody"],
            Lines(Decide(Known([Station("base", 700, 400), Station("near", 5000, 300)], convoys: [new("base", "east", 400, false)]))));
        Assert.StartsWith("base has 700 t, 400 t of it promised, and 50 t on the way for a reserve of 400 t, told on day 11. ",
            Decide(Known([Station("base", 700, 400) with { Learned = 10 }, Station("near", 5000, 300)], convoys: [new("base", "east", 400, false), new("east", "base", 50, true)]))[0].Reason);
    }

    [Fact]
    public void The_emptiest_in_proportion_comes_first_and_equals_go_by_name()
    {
        // 40 percent of 100 before 50 percent of 1,000, which lacks more tonnes.
        string[] To(params OwnStation[] needy) => [.. Decide(Known([.. needy, Station("port", 50_000, 300)])).OfType<ProposeConvoy>().Select(x => x.To)];
        Assert.Equal(["base", "east"], To(Station("east", 500, 1000), Station("base", 40, 100)));
        Assert.Equal(["base", "east"], To(Station("east", 50, 100), Station("base", 500, 1000)));
    }

    [Fact]
    public void Fuel_ordered_for_a_station_counts_before_it_sails() => Assert.Empty(Decide(Known(LowBase, convoys: [new("port", "base", 400, false)])));

    [Fact]
    public void One_that_nobody_can_supply_does_not_keep_the_next_from_its_fuel()
    {
        var sea = new Sea(["alone", "base", "port"], [("port", "base", 60)]);
        var result = Planner.Decide(Rules, Known([Station("alone", 0, 400), Station("base", 300, 400), Station("port", 5000, 300)]), sea);
        Assert.Equal(["post-port: convoy port > base 900 t with nobody"], Lines(result.Proposals));
    }

    /// <summary>Nobody has fuel above the full mark of 1,200. Below its reserve a station is helped all the same, up to its low mark.</summary>
    [Theory]
    [InlineData(399, 1199, 201)]
    [InlineData(400, 1199, null)]
    [InlineData(0, 1199, 599)] // The giver keeps its low mark of 600.
    [InlineData(0, 700, 100)]
    [InlineData(0, 699, null)]
    public void Below_its_reserve_a_station_gets_fuel_that_others_would_keep(long fuel, long other, int? sent) =>
        Assert.Equal(sent, (int?)Decide(Known([Station("base", fuel, 400), Station("port", other, 400)])).OfType<ProposeConvoy>().SingleOrDefault()?.Fuel);

    /// <summary>The nearer one has nothing above its full mark of 1,200, and 300 t above its low mark. The base lacks 300 t to its low mark.</summary>
    [Theory]
    [InlineData(1500, "port 300", false)]
    [InlineData(1499, "near 300", true)]
    [InlineData(1300, "near 300", true)]
    public void Fuel_that_others_would_keep_is_taken_only_if_it_is_more(long port, string sent, bool kept)
    {
        var convoy = Decide(Known([Station("base", 300, 400), Station("near", 900, 400), Station("port", port, 400)])).OfType<ProposeConvoy>().Single(x => x.To == "base");
        Assert.Equal((sent, kept), ($"{convoy.From} {convoy.Fuel}", convoy.Reason.Contains(" It gives what it would rather keep, because the other is below its reserve. ", StringComparison.Ordinal)));
    }

    [Fact]
    public void Proportions_are_compared_exactly()
    {
        // The first is fuller by 9 tonnes in 100,000.
        var needy = Decide(Known([Station("base", 110_009, 100_000), Station("east", 110_000, 100_000), Station("port", 1000, 300)]));
        Assert.Equal("east", needy.OfType<ProposeConvoy>().Single().To);
    }

    [Fact]
    public void What_is_on_the_way_is_not_sent_again() =>
        Assert.Equal(700, Decide(Known(LowBase, convoys: [new("east", "base", 200, true)])).OfType<ProposeConvoy>().Single().Fuel);

    [Fact]
    public void Of_equally_near_stations_the_first_by_name_gives_and_is_attacked()
    {
        var sea = new Sea(["base", "a", "b", "x", "y"], [("a", "base", 60), ("b", "base", 60), ("a", "x", 9), ("a", "y", 9)]);
        var briefing = Known([Station("base", 300, 400), Station("b", 5000, 300), Station("a", 5000, 300)], [Fleet("home", Ship("s", 9, "a", canEscort: false))], [Enemy("y", 0), Enemy("x", 0)]);
        Assert.Equal(["post-a: convoy a > base 900 t with nobody", "post-home: attack x with home for 7 days"], Lines(Planner.Decide(Rules, briefing, sea).Proposals));
    }

    [Fact]
    public void A_station_without_a_reserve_never_needs_fuel() => Assert.Empty(Decide(Known([Station("base", 0, 0), Station("port", 5000, 300)], convoys: [new("base", "east", 10, false)])));

    [Fact]
    public void A_small_need_still_gets_the_least_cargo() =>
        Assert.Equal(100, Decide(Known([Station("base", 59, 40), Station("port", 5000, 300)]), Rules with { FillPercent = 160 }).OfType<ProposeConvoy>().Single().Fuel);

    // Escorts.

    [Fact]
    public void Only_a_free_ship_at_the_source_that_may_escort_and_reaches_the_destination_goes()
    {
        string? With(params OwnShip[] ships) => Decide(Known(LowBase, [Fleet("home", ships)])).OfType<ProposeConvoy>().Single().Escort;
        Assert.Equal("z", With(Ship("a", 1, free: false), Ship("b", 1, canEscort: false), Ship("c", 1, station: "near"), Ship("d", 1, station: null), Ship("e", 1, reach: 59), Ship("z", 9, reach: 60)));
        Assert.Equal("a", With(Ship("b", 5), Ship("a", 5)));
        Assert.Null(With());
        // The two reaches are not the same.
        Assert.Equal("a", With(Ship("a", 5) with { AttackReach = 0 }));
        Assert.Null(With(Ship("a", 5) with { EscortReach = 0 }));
    }

    [Fact]
    public void A_ship_escorts_one_convoy_and_her_fleet_does_not_attack_that_day()
    {
        OwnStation[] stations = [Station("base", 300, 400), Station("east", 100, 400), Station("port", 5000, 300)];
        var briefing = Known(stations, [Fleet("home", Ship("a", 500), Ship("b", 900, canEscort: false))], [Enemy("cape", 0)]);
        Assert.Equal(["post-home: convoy port > east 900 t with a", "post-port: convoy port > base 900 t with nobody"], Lines(Decide(briefing)));
        Assert.Equal(["post-home: attack cape with home for 7 days"], Lines(Decide(briefing with { Stations = [] })));
    }

    // Returns.

    [Fact]
    public void A_free_ship_goes_back_to_where_most_of_her_fleet_lies()
    {
        string[] Of(params OwnShip[] ships) => Lines(Decide(Known(fleets: [Fleet("home", ships)])));
        Assert.Equal(["post-home: return of c to port"], Of(Ship("a", 5), Ship("b", 5), Ship("c", 9, station: "near")));
        // Strength counts, not the number of ships.
        Assert.Equal(["post-home: return of a to near", "post-home: return of b to near"], Of(Ship("b", 5), Ship("a", 5), Ship("c", 11, station: "near")));
        // Of two equal halves the first station by name.
        Assert.Equal(["post-home: return of a to near"], Of(Ship("a", 5), Ship("c", 5, station: "near")));
        Assert.Empty(Of(Ship("a", 5), Ship("c", 9, station: null)));
        Assert.Empty(Of(Ship("a", 5), Ship("c", 9, station: "near", free: false)));
        Assert.Empty(Of(Ship("a", 5), Ship("c", 4, station: "near", reach: 29)));
        Assert.Single(Of(Ship("a", 5), Ship("c", 4, station: "near", reach: 30) with { AttackReach = 0 }));
        Assert.Equal("No station has more of the free ships of home than port, by strength. c is free at near, 30 miles away.",
            Decide(Known(fleets: [Fleet("home", Ship("a", 5), Ship("c", 4, station: "near"))]))[0].Reason);
    }

    [Fact]
    public void An_escort_does_not_also_go_back_and_a_fleet_on_an_attack_or_a_stay_is_left_alone()
    {
        var split = Fleet("home", Ship("a", 5), Ship("c", 9, station: "near"));
        Assert.Equal(["post-home: convoy port > base 900 t with a"], Lines(Decide(Known(LowBase, [split]))));
        Assert.Empty(Decide(Known(fleets: [split], attacks: [new("home", "cape")])));
        Assert.Empty(Decide(Known(fleets: [split], holding: [new("home", "cape-waters", 3)])));
    }

    // Many days in a row. A voyage takes two days, and its escort stays where she arrives.

    private static List<(long Day, Proposal Order)> Days(int count, long use, long escortFuel, Dictionary<string, long> stock, OwnFleet fleet,
        ForeignStation[]? foreign = null, Dictionary<string, long>? income = null, List<long>? dry = null)
    {
        var given = new List<(long, Proposal)>();
        var at = fleet.Ships.ToDictionary(x => x.Id, x => (Station: x.Station!, From: 0L));
        var cargo = new List<(long Arrives, ConvoyInFlight Convoy)>();
        for (long day = 0; day < count; day++)
        {
            foreach (var x in cargo.Where(x => x.Arrives == day)) stock[x.Convoy.To] += x.Convoy.Fuel;
            cargo.RemoveAll(x => x.Arrives == day);
            foreach (var (id, fuel) in income ?? []) stock[id] += fuel;
            if (stock["base"] < use) dry?.Add(day);
            stock["base"] = Math.Max(0, stock["base"] - use);
            var briefing = Known([.. stock.Select(x => Station(x.Key, x.Value, 400) with { Learned = day })],
                [fleet with { Ships = [.. fleet.Ships.Select(x => at[x.Id].From > day ? x with { Station = null, IsFree = false } : x with { Station = at[x.Id].Station })] }],
                foreign, convoys: [.. cargo.Select(x => x.Convoy)]) with
            { Today = day };
            foreach (var order in Decide(briefing))
            {
                given.Add((day, order));
                if (order is ProposeConvoy convoy)
                {
                    stock[convoy.From] -= convoy.Fuel + (convoy.Escort is null ? 0 : escortFuel);
                    cargo.Add((day + 2, new(convoy.From, convoy.To, convoy.Fuel, true)));
                    if (convoy.Escort is { } ship) at[ship] = (convoy.To, day + 2);
                }
                else if (order is ProposeReturn back) at[back.Ship] = (back.Station, day + 2);
                else return given;
            }
        }
        return given;
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(10, 0)]
    [InlineData(0, 5)]
    [InlineData(10, 30)]
    public void Two_stations_never_send_each_other_the_same_fuel(long use, long escortFuel)
    {
        var orders = Days(60, use, escortFuel, new() { ["port"] = 1500, ["base"] = 100 }, Fleet("home", Ship("a", 5), Ship("b", 5)));
        Assert.All(orders.Select(x => x.Order).OfType<ProposeConvoy>(), x => Assert.Equal("port", x.From));
        Assert.InRange(orders.Count(x => x.Order is ProposeConvoy), 1, 4);
    }

    [Fact]
    public void No_station_stays_dry_while_another_has_more_than_it_needs()
    {
        var stock = new Dictionary<string, long> { ["port"] = 1299, ["near"] = 1299, ["base"] = 0 };
        var orders = Days(60, 5, 0, stock, Fleet("home", Ship("a", 5)));
        Assert.True(stock["base"] > 0);
        Assert.InRange(orders.Count(x => x.Order is ProposeConvoy), 1, 5);
        Assert.All(orders.Select(x => x.Order).OfType<ProposeConvoy>(), x => Assert.Equal("base", x.To));
    }

    /// <summary>The base uses more than the nearer station gains. The farther one has plenty.</summary>
    [Theory]
    [InlineData(100)]
    [InlineData(140)]
    [InlineData(300)]
    public void A_nearer_station_with_a_small_income_does_not_starve_a_base_beside_a_full_depot(long gain)
    {
        var dry = new List<long>();
        var orders = Days(200, 150, 0, new() { ["base"] = 600, ["near"] = 1200, ["port"] = 50_000 }, Fleet("home", Ship("a", 5)), income: new() { ["near"] = gain }, dry: dry);
        Assert.Empty(dry);
        Assert.Contains(orders, x => x.Order is ProposeConvoy { From: "port", To: "base" });
    }

    /// <summary>Together they lose 50 t a day, so the base runs dry in the end, but not while the port has fuel above its low mark.</summary>
    [Fact]
    public void A_small_income_does_not_keep_help_from_a_base_below_its_reserve()
    {
        var dry = new List<long>();
        var stock = new Dictionary<string, long> { ["base"] = 600, ["near"] = 1200, ["port"] = 1190 };
        var orders = Days(200, 150, 0, stock, Fleet("home", Ship("a", 5)), income: new() { ["near"] = 100 }, dry: dry);
        var help = orders.Where(x => x.Order is ProposeConvoy { From: "port" }).Select(x => x.Day).ToArray();
        Assert.NotEmpty(help);
        Assert.InRange(stock["port"], 600, 699);
        Assert.DoesNotContain(dry, day => day <= help[^1]);
    }

    [Fact]
    public void Escorting_does_not_keep_a_fleet_from_attacking_for_ever()
    {
        // Alone none of the three is strong enough.
        var orders = Days(60, 60, 0, new() { ["port"] = 90_000, ["base"] = 100 }, Fleet("home", Ship("a", 500), Ship("b", 500), Ship("c", 500)), [Enemy("cape", 1100) with { Learned = 0 }]);
        Assert.Contains(orders, x => x.Order is ProposeConvoy { Escort: not null });
        Assert.Contains(orders, x => x.Order is ProposeReturn);
        Assert.IsType<ProposeAttack>(orders[^1].Order);
    }

    // Attacks.

    private static string? Target(OwnFleet[] fleets, ForeignStation[] foreign, Sighting[]? seen = null, AttackInFlight[]? attacks = null) =>
        Decide(Known(fleets: fleets, foreign: foreign, seen: seen, attacks: attacks)).OfType<ProposeAttack>().Select(x => $"{x.Fleet} {x.Station}").SingleOrDefault();

    private static readonly OwnFleet[] Strong = [Fleet("first", Ship("a", 1000, reach: 900))];

    [Theory]
    [InlineData(455, "first cape")]
    [InlineData(454, null)]
    public void A_fleet_attacks_only_with_enough(long strength, string? expected) =>
        Assert.Equal(expected, Target([Fleet("first", Ship("a", strength))], [Enemy("cape", 350)]));

    [Fact]
    public void Nobody_attacks_a_government_at_peace_and_its_ships_do_not_count()
    {
        Assert.Null(Target(Strong, [Enemy("cape", 0, government: "green")]));
        Assert.Equal("first cape", Target(Strong, [Enemy("cape", 0), Enemy("isle", 5000, "green", "cape-waters")], [Seen("x", "cape-waters", 5000, government: "green")]));
    }

    [Fact]
    public void Guns_count_however_old_the_news_is_and_the_reason_names_the_oldest()
    {
        ForeignStation Told(string id, long day) => Enemy(id, 100, zone: "cape-waters") with { Learned = day };
        var attack = Decide(Known(fleets: Strong, foreign: [Told("cape", 9), Told("isle", 1), Enemy("base", 900) with { Learned = 0 }])).OfType<ProposeAttack>().Single();
        Assert.Contains("is defended by 200 as far as known, with news of guns there from day 2, so 260 is enough.", attack.Reason);
    }

    [Fact]
    public void All_guns_of_a_zone_count_together_and_unknown_ones_keep_it_safe()
    {
        ForeignStation Second(long? guns) => Enemy("isle", guns, zone: "cape-waters");
        Assert.Equal("first cape", Target(Strong, [Enemy("cape", 400), Second(300)]));
        Assert.Null(Target(Strong, [Enemy("cape", 400), Second(400)]));
        Assert.Null(Target(Strong, [Enemy("cape", 0), Second(null)]));
        // Another zone is still open.
        Assert.Equal("first isle", Target(Strong, [Enemy("cape", null), Enemy("isle", 700)]));
    }

    [Fact]
    public void The_weakest_zone_in_reach_is_chosen_then_the_nearest_station()
    {
        Assert.Equal("first isle", Target(Strong, [Enemy("cape", 200), Enemy("isle", 100)]));
        Assert.Equal("first cape", Target(Strong, [Enemy("isle", 100), Enemy("cape", 100)]));
        Assert.Equal("first cape", Target([Fleet("first", Ship("a", 1000, reach: 200))], [Enemy("cape", 200), Enemy("isle", 100)]));
        Assert.Null(Target([Fleet("first", Ship("a", 1000, reach: 199))], [Enemy("cape", 200)]));
    }

    [Fact]
    public void Of_equally_weak_stations_the_nearer_comes_before_the_first_by_name()
    {
        var sea = new Sea(["port", "cape", "isle"], [("port", "cape", 200), ("port", "isle", 199)]);
        Assert.Equal("isle", Assert.IsType<ProposeAttack>(Assert.Single(Planner.Decide(Rules, Known(fleets: Strong, foreign: [Enemy("cape", 100), Enemy("isle", 100)]), sea).Proposals)).Station);
    }

    [Fact]
    public void A_fleet_goes_whole_or_not_at_all()
    {
        ForeignStation[] cape = [Enemy("cape", 500)];
        Assert.Equal("first cape", Target([Fleet("first", Ship("a", 350), Ship("b", 300))], cape));
        Assert.Null(Target([Fleet("first", Ship("a", 700), Ship("b", 300, free: false))], cape));
        Assert.Null(Target([Fleet("first", Ship("a", 700), Ship("b", 300, station: "near"))], cape));
        Assert.Null(Target([Fleet("first", Ship("a", 700), Ship("b", 300, station: null))], cape));
        Assert.Null(Target([Fleet("first", Ship("a", 700), Ship("b", 300, reach: 199))], cape));
        Assert.Null(Target([Fleet("first", Ship("a", 700, station: null))], cape));
        Assert.Null(Target([Fleet("first")], [Enemy("cape", 0)]));
        Assert.Null(Target([Fleet("first", Ship("a", 0))], [Enemy("cape", 0)]));
        Assert.Null(Target([Fleet("first", Ship("a", 700) with { AttackReach = 0 })], cape));
    }

    [Fact]
    public void Of_several_fleets_the_strongest_goes_and_equals_by_name() =>
        Assert.Equal(["c cape", "a cape"], new[] { 800L, 700 }.Select(c => Target([Fleet("b", Ship("s1", 700)), Fleet("a", Ship("s2", 700)), Fleet("c", Ship("s3", c, reach: c == 700 ? 0 : 300))], [Enemy("cape", 0)])));

    [Fact]
    public void Nobody_is_sent_where_a_fleet_already_goes_and_that_fleet_does_nothing_else()
    {
        OwnFleet[] two = [Fleet("first", Ship("a", 1000, reach: 900)), Fleet("second", Ship("b", 900, reach: 900))];
        ForeignStation[] foreign = [Enemy("cape", 100), Enemy("isle", 200)];
        Assert.Equal("second isle", Target(two, foreign, attacks: [new("first", "cape")]));
        // The zone counts, not the station.
        Assert.Null(Target(two, [Enemy("cape", 100), Enemy("isle", 100, zone: "cape-waters")], attacks: [new("first", "isle")]));
        Assert.Equal(["post-port: convoy port > base 900 t with nobody"], Lines(Decide(Known(LowBase, two, attacks: [new("first", "cape"), new("second", "isle")]))));
    }

    // Landings.

    [Fact]
    public void One_landing_at_a_time_in_a_zone_and_by_name()
    {
        var two = Held(7) with { Foreign = [Enemy("isle", null, zone: "cape-waters"), Enemy("cape", 200)] };
        Assert.Equal(["post-first: landing at cape by first"], Lines(Decide(two)));
        Assert.Empty(Decide(two with { Landings = [new("isle")] }));
        // One somewhere else does not matter, nor one at a station that the briefing does not explain.
        Assert.Single(Decide(two with { Foreign = [Enemy("cape", 200), Enemy("isle", 90_000)], Landings = [new("isle")] }));
        Assert.Single(Decide(two with { Foreign = [Enemy("cape", 200)], Landings = [new("isle")] }));
    }

    [Fact]
    public void Landings_in_two_zones_go_by_the_name_of_the_zone() =>
        Assert.Equal(["post-second: landing at isle by second", "post-first: landing at cape by first"], Lines(Decide(Held(6) with
        {
            Foreign = [Enemy("cape", 0, zone: "western"), Enemy("isle", 0, zone: "eastern")],
            Holding = [new("first", "western", 9), new("second", "eastern", 6)],
        })));

    [Fact]
    public void Of_several_fleets_there_the_one_that_stays_longest_lands_and_equals_go_by_name()
    {
        string By(long second, long third) => Decide(Held(6) with
        {
            Fleets = [Fleet("third", Ship("c", 5)), Fleet("second", Ship("b", 5)), Fleet("first", Ship("a", 5))],
            Holding = [new("third", "cape-waters", third), new("second", "cape-waters", second), new("first", "cape-waters", 6)],
        }).OfType<ProposeLanding>().Single().Fleet;
        Assert.Equal(["second", "third", "second"], new[] { By(8, 7), By(7, 8), By(8, 8) });
    }

    [Fact]
    public void Nobody_lands_at_peace_or_in_a_zone_that_is_not_held()
    {
        Assert.Empty(Decide(Held(7) with { Foreign = [Enemy("cape", 0, government: "green")] }));
        Assert.Empty(Decide(Held(7) with { Foreign = [Enemy("isle", 90_000)] }));
    }

    [Fact]
    public void A_fleet_that_holds_a_zone_does_nothing_else()
    {
        var idle = Held(1) with { Fleets = [Fleet("first", Ship("a", 5000))], Foreign = [Enemy("cape", 0), Enemy("isle", 0)], Stations = [.. LowBase] };
        Assert.Equal(["post-port: convoy port > base 900 t with nobody"], Lines(Decide(idle)));
    }

    [Fact]
    public void Convoys_come_first_then_returns_then_landings_then_the_attack()
    {
        var all = Held(7) with
        {
            Stations = [LowBase[0], LowBase[2]],
            Foreign = [Enemy("cape", 200), Enemy("isle", 0)],
            Fleets = [Fleet("first", Ship("a", 5, station: null)), Fleet("second", Ship("b", 900, reach: 900, canEscort: false)), Fleet("third", Ship("c", 5, canEscort: false), Ship("d", 1, station: "near"))],
        };
        Assert.Equal(["convoy", "return", "landing", "attack"], Lines(Decide(all)).Select(x => x.Split(' ')[1]));
    }

    // What it may know.

    /// <summary>A world with enemy ships. Only those that were seen come into the briefing, at the place where they were seen.</summary>
    private sealed record Hidden((string Id, string Zone, long Strength, long? SeenOn)[] Ships)
    {
        public Briefing Told() => TwoFleets(0, 10) with { Seen = [.. Ships.Where(x => x.SeenOn is not null).Select(x => Seen(x.Id, x.Zone, x.Strength, x.SeenOn!.Value))] };
    }

    [Fact]
    public void Moving_an_enemy_that_nobody_has_seen_changes_no_choice()
    {
        var before = Decide(new Hidden([("x", "isle-waters", 100, 11), ("ghost", "isle-waters", 100, null)]).Told());
        Assert.Equal(["post-first: attack cape with first for 7 days"], Lines(before));
        Assert.Equal(before, Decide(new Hidden([("x", "isle-waters", 100, 11), ("ghost", "cape-waters", 90_000, null)]).Told()));
        // Had anyone seen her, it would.
        Assert.NotEqual(before, Decide(new Hidden([("x", "isle-waters", 100, 11), ("ghost", "cape-waters", 90_000, 11)]).Told()));
    }

    [Fact]
    public void A_name_on_the_map_that_the_briefing_does_not_explain_is_only_not_counted()
    {
        var briefing = Known([Station("base", 300, 400)], [Fleet("home", Ship("a", 5, station: "near"))], convoys: [new("port", "east", 100, false), new("near", "base", 100, true)],
            attacks: [new("home", "cape")]);
        Assert.Empty(Decide(briefing));
    }

    [Fact]
    public void The_same_knowledge_gives_the_same_proposals_in_any_order_and_language()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            foreach (var seed in Enumerable.Range(1, 400))
            {
                var briefing = AnyBriefing((ulong)seed);
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                var expected = Decide(briefing);
                foreach (var name in new[] { "tr-TR", "sv-SE", "ar-SA" })
                {
                    CultureInfo.CurrentCulture = new(name);
                    Assert.Equal(expected, Decide(new(briefing.Government, briefing.Today, Back(briefing.AtWarWith), Back(briefing.Stations),
                        [.. briefing.Fleets.Reverse().Select(x => x with { Ships = Back(x.Ships) })], Back(briefing.Foreign), Back(briefing.Seen), Back(briefing.Convoys), Back(briefing.Attacks), Back(briefing.Holding), Back(briefing.Landings))));
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
        static ImmutableArray<T> Back<T>(ImmutableArray<T> list) => [.. list.Reverse()];
    }

    /// <summary>Capitals come before small letters.</summary>
    [Fact]
    public void Names_are_ordered_by_their_characters() =>
        Assert.Equal("B", Decide(Known(LowBase, [Fleet("home", Ship("a", 5), Ship("B", 5))])).OfType<ProposeConvoy>().Single().Escort);

    private static Briefing AnyBriefing(ulong seed)
    {
        var random = new RandomStreams(seed);
        int Next(int bound)
        {
            (var value, random) = random.Draw("test", bound);
            return value;
        }
        string[] own = ["base", "east", "near", "port"], away = ["cape", "isle"];
        OwnFleet[] fleets = [.. Enumerable.Range(0, Next(5)).Select(n => Fleet($"f{n}", [.. Enumerable.Range(0, Next(4)).Select(m => Ship($"s{n}{m}", Next(5) * 100, Next(6) == 0 ? null : own[Next(2) + 2], Next(700), Next(5) > 0, Next(3) > 0))]))];
        return Known(
            [.. own.Where(_ => Next(5) > 0).Select(id => Station(id, Next(3000), Next(4) * 100))],
            fleets,
            [.. away.Select(id => Enemy(id, Next(6) == 0 ? null : Next(5) * 100, Next(5) == 0 ? "green" : "red", Next(3) == 0 ? "shared" : null))],
            [.. Enumerable.Range(0, Next(4)).Select(n => Seen($"e{n}", away[Next(2)] + "-waters", Next(500), 12 - Next(8)))],
            [.. Enumerable.Range(0, Next(3)).Select(_ => (From: Next(4), Step: Next(3) + 1)).Select(x => new ConvoyInFlight(own[x.From], own[(x.From + x.Step) % 4], Next(800), Next(2) == 0))],
            [.. fleets.Where(_ => Next(9) == 0).Select(x => new AttackInFlight(x.Id, away[Next(2)]))],
            [.. fleets.Where(x => x.Ships.Length > 0 && Next(3) == 0).Select(x => new HoldingFleet(x.Id, away[Next(2)] + "-waters", Next(9)))],
            [.. away.Where(_ => Next(4) == 0).Select(id => new LandingInFlight(id))]);
    }

    [Fact]
    public void No_random_briefing_makes_it_take_too_much_or_use_a_ship_twice()
    {
        int convoys = 0, escorted = 0, attacks = 0, landings = 0, returns = 0;
        foreach (var seed in Enumerable.Range(1, 3000))
        {
            var briefing = AnyBriefing((ulong)seed);
            var proposals = Decide(briefing);
            Assert.InRange(proposals.OfType<ProposeAttack>().Count(), 0, 1);
            var sent = proposals.OfType<ProposeConvoy>().ToArray();
            Assert.Distinct(sent.Select(x => x.To));
            foreach (var station in briefing.Stations)
            {
                var taken = sent.Where(x => x.From == station.Id).Sum(x => x.Fuel);
                var least = sent.Any(x => x.From == station.Id && x.Reason.Contains("below its reserve", StringComparison.Ordinal)) ? 150 : 300;
                var promised = briefing.Convoys.Where(x => x.From == station.Id && !x.HasSailed).Sum(x => x.Fuel);
                if (taken > 0) Assert.True(100 * (station.Fuel - promised - taken) >= least * station.Reserve);
            }
            Assert.All(sent, x => Assert.InRange(x.Fuel, 100, 900));
            var ships = briefing.Fleets.SelectMany(fleet => fleet.Ships.Select(ship => (fleet, ship))).ToDictionary(x => x.ship.Id);
            var escorts = sent.Where(x => x.Escort is not null).ToArray();
            Assert.Distinct(escorts.Select(x => x.Escort));
            Assert.All(escorts, x => Assert.Equal((x.From, true, true, x.Office), (ships[x.Escort!].ship.Station, ships[x.Escort!].ship.IsFree, ships[x.Escort!].ship.CanEscort, ships[x.Escort!].fleet.Office)));
            foreach (var attack in proposals.OfType<ProposeAttack>())
            {
                var fleet = briefing.Fleets.Single(x => x.Id == attack.Fleet);
                Assert.DoesNotContain(fleet.Ships, x => !x.IsFree || escorts.Any(y => y.Escort == x.Id));
                Assert.Equal("red", briefing.Foreign.Single(x => x.Id == attack.Station).Government);
                attacks++;
            }
            foreach (var back in proposals.OfType<ProposeReturn>())
            {
                var (fleet, ship) = ships[back.Ship];
                Assert.True(ship.IsFree && ship.Station != back.Station && escorts.All(x => x.Escort != back.Ship) && fleet.Ships.Any(x => x.Station == back.Station && x.IsFree));
                Assert.DoesNotContain(proposals.OfType<ProposeAttack>(), x => x.Fleet == fleet.Id);
                returns++;
            }
            foreach (var landing in proposals.OfType<ProposeLanding>())
            {
                var held = briefing.Holding.Single(x => x.Fleet == landing.Fleet);
                Assert.True(held.DaysLeft > 5 && briefing.Landings.All(x => briefing.Foreign.Single(y => y.Id == x.Station).Zone != held.Zone));
                Assert.Equal(("red", held.Zone), (briefing.Foreign.Single(x => x.Id == landing.Station).Government, briefing.Foreign.Single(x => x.Id == landing.Station).Zone));
                landings++;
            }
            (convoys, escorted) = (convoys + sent.Length, escorted + escorts.Length);
        }
        // Otherwise the checks above say nothing.
        Assert.True(convoys > 500 && escorted > 50 && attacks > 60 && landings > 200 && returns > 200, $"{convoys} {escorted} {attacks} {landings} {returns}");
    }

    // Refusals.

    private static readonly Briefing Whole = Known([Station("base", 700, 400), Station("port", 700, 300)], [Fleet("home", Ship("a", 5)), Fleet("other", Ship("b", 5))],
        [Enemy("cape", 9000)], [Seen("x", "cape-waters", 5), Seen("y", "cape-waters", 5)], [new("port", "base", 5, true)], [new("home", "cape")],
        [new("other", "cape-waters", 1)], [new("cape")]);

    private static Briefing First(Func<OwnStation, OwnStation> change) => Whole with { Stations = Whole.Stations.SetItem(0, change(Whole.Stations[0])) };
    private static Briefing First(Func<OwnShip, OwnShip> change) => Whole with { Fleets = Whole.Fleets.SetItem(1, Fleet("other", change(Ship("b", 5)))) };
    private static Briefing First(Func<ForeignStation, ForeignStation> change) => Whole with { Foreign = [change(Whole.Foreign[0])] };
    private static Briefing First(Func<Sighting, Sighting> change) => Whole with { Seen = Whole.Seen.SetItem(1, change(Whole.Seen[1])) };

    public static TheoryData<string, Briefing> Nonsense => new()
    {
        { "BRIEFING_INCOMPLETE", null! },
        { "BRIEFING_INCOMPLETE", Whole with { Government = " " } },
        { "BRIEFING_INCOMPLETE", Whole with { AtWarWith = default } },
        { "BRIEFING_INCOMPLETE", Whole with { AtWarWith = [null!] } },
        { "BRIEFING_INCOMPLETE", Whole with { Stations = default } },
        { "BRIEFING_INCOMPLETE", Whole with { Stations = [null!] } },
        { "BRIEFING_INCOMPLETE", First((OwnStation x) => x with { Office = "" }) },
        { "BRIEFING_INCOMPLETE", Whole with { Fleets = default } },
        { "BRIEFING_INCOMPLETE", Whole with { Fleets = [new("home", "post", default)] } },
        { "BRIEFING_INCOMPLETE", Whole with { Fleets = [new("home", null!, [])] } },
        { "BRIEFING_INCOMPLETE", First((OwnShip x) => x with { Id = null! }) },
        { "BRIEFING_INCOMPLETE", First((OwnShip x) => x with { Station = "" }) },
        { "BRIEFING_INCOMPLETE", First((ForeignStation x) => x with { Zone = null! }) },
        { "BRIEFING_INCOMPLETE", Whole with { Foreign = default } },
        { "BRIEFING_INCOMPLETE", First((Sighting x) => x with { Zone = null! }) },
        { "BRIEFING_INCOMPLETE", Whole with { Seen = default } },
        { "BRIEFING_INCOMPLETE", Whole with { Convoys = default } },
        { "BRIEFING_INCOMPLETE", Whole with { Convoys = [new("port", null!, 5, true)] } },
        { "BRIEFING_INCOMPLETE", Whole with { Attacks = default } },
        { "BRIEFING_INCOMPLETE", Whole with { Attacks = [new(null!, "cape")] } },
        { "BRIEFING_INCOMPLETE", Whole with { Holding = default } },
        { "BRIEFING_INCOMPLETE", Whole with { Holding = [new("other", null!, 1)] } },
        { "BRIEFING_INCOMPLETE", Whole with { Landings = default } },
        { "BRIEFING_INCOMPLETE", Whole with { Landings = [new(null!)] } },
        { "DUPLICATE_ID", Whole with { Holding = Whole.Holding.Add(new("other", "isle-waters", 1)) } },
        { "UNKNOWN_STATION", Whole with { Landings = [new("nowhere")] } },
        { "FIGURE_RANGE", Whole with { Today = 1_000_000_001 } },
        { "FIGURE_RANGE", Whole with { Holding = [new("other", "cape-waters", -1)] } },
        { "DUPLICATE_ID", Whole with { Stations = Whole.Stations.Add(Whole.Stations[0]) } },
        { "DUPLICATE_ID", First((ForeignStation x) => x with { Id = "base" }) },
        { "DUPLICATE_ID", Whole with { Fleets = Whole.Fleets.Add(Fleet("home")) } },
        { "DUPLICATE_ID", Whole with { Attacks = [new("home", "cape"), new("home", "isle")] } },
        { "DUPLICATE_ID", First((OwnShip x) => x with { Id = "a" }) },
        { "DUPLICATE_ID", First((Sighting x) => x with { Id = "x" }) },
        { "UNKNOWN_STATION", First((OwnStation x) => x with { Id = "nowhere" }) },
        { "UNKNOWN_STATION", First((OwnShip x) => x with { Station = "nowhere" }) },
        { "UNKNOWN_STATION", First((ForeignStation x) => x with { Id = "nowhere" }) },
        { "UNKNOWN_STATION", Whole with { Convoys = [new("nowhere", "base", 5, true)] } },
        { "UNKNOWN_STATION", Whole with { Convoys = [new("base", "nowhere", 5, true)] } },
        { "UNKNOWN_STATION", Whole with { Attacks = [new("home", "nowhere")] } },
        { "LEARNED_LATER", First((OwnStation x) => x with { Learned = 12 }) },
        { "LEARNED_LATER", First((ForeignStation x) => x with { Learned = 12 }) },
        { "LEARNED_LATER", First((Sighting x) => x with { Learned = 12 }) },
        { "FIGURE_RANGE", First((OwnStation x) => x with { Learned = -1 }) },
        { "FIGURE_RANGE", First((ForeignStation x) => x with { Learned = -1 }) },
        { "FIGURE_RANGE", First((Sighting x) => x with { Learned = -1 }) },
        { "FIGURE_RANGE", First((OwnStation x) => x with { Fuel = -1 }) },
        { "FIGURE_RANGE", First((OwnStation x) => x with { Reserve = -1 }) },
        { "FIGURE_RANGE", First((OwnStation x) => x with { Fuel = 1_000_000_001 }) },
        { "FIGURE_RANGE", First((OwnStation x) => x with { Reserve = 1_000_000_001 }) },
        { "FIGURE_RANGE", First((OwnShip x) => x with { Strength = -1 }) },
        { "FIGURE_RANGE", First((OwnShip x) => x with { EscortReach = -1 }) },
        { "FIGURE_RANGE", First((OwnShip x) => x with { AttackReach = -1 }) },
        { "FIGURE_RANGE", First((ForeignStation x) => x with { Guns = -1 }) },
        { "FIGURE_RANGE", First((Sighting x) => x with { Strength = 1_000_000_001 }) },
        { "FIGURE_RANGE", Whole with { Convoys = [new("port", "base", -1, true)] } },
        { "FIGURE_RANGE LEARNED_LATER", Whole with { Today = -1 } },
        { "UNKNOWN_FLEET", Whole with { Attacks = [new("lost", "cape")] } },
        { "UNKNOWN_FLEET", Whole with { Holding = [new("lost", "cape-waters", 1)] } },
        { "EMPTY_FLEET", Whole with { Fleets = Whole.Fleets.SetItem(1, Fleet("other")) } },
        { "SAME_STATION", Whole with { Convoys = [new("port", "port", 5, true)] } },
        { "UNREADABLE_NAME", Whole with { Fleets = Whole.Fleets.Add(Fleet("third\nfleet")) } },
        { "UNREADABLE_NAME", Whole with { Fleets = Whole.Fleets.Add(Fleet("third\u2028fleet")) } },
        { "UNREADABLE_NAME", Whole with { Fleets = Whole.Fleets.Add(Fleet("third\u2029fleet")) } },
        { "UNREADABLE_NAME", Whole with { Fleets = Whole.Fleets.Add(new("third", "post\r", [])) } },
        { "UNREADABLE_NAME", First((OwnShip x) => x with { Id = "b\t" }) },
        { "UNREADABLE_NAME", First((OwnShip x) => x with { Id = "a " }) },
        { "UNREADABLE_NAME", First((OwnShip x) => x with { Id = "b\ud800" }) },
        { "UNREADABLE_NAME", Whole with { Fleets = Whole.Fleets.Add(Fleet(" third")) } },
        { "UNREADABLE_NAME", First((Sighting x) => x with { Zone = "cape-waters " }) },
        { "UNREADABLE_NAME", First((OwnStation x) => x with { Office = "post\n" }) },
        { "UNREADABLE_NAME", Whole with { Foreign = Whole.Foreign.Add(Enemy("isle", 5, zone: "isle\nwaters")) } },
        { "UNREADABLE_NAME", Whole with { Holding = [new("other", "cape\nwaters", 1)] } },
        { "UNREADABLE_NAME", First((Sighting x) => x with { Id = "y\n" }) },
        { "UNREADABLE_NAME", Whole with { AtWarWith = ["red", "gr\u0085een"] } },
        { "OWN_GOVERNMENT", Whole with { AtWarWith = ["red", "blue"] } },
        { "OWN_GOVERNMENT", First((ForeignStation x) => x with { Government = "blue" }) },
        { "OWN_GOVERNMENT", First((Sighting x) => x with { Government = "blue" }) },
    };

    [Theory]
    [MemberData(nameof(Nonsense), DisableDiscoveryEnumeration = true)]
    public void A_briefing_that_makes_no_sense_is_refused_with_every_reason(string codes, Briefing briefing)
    {
        var result = Planner.Decide(Rules, briefing, Map);
        Assert.Equal(codes.Split(' '), result.Codes);
        Assert.Empty(result.Proposals);
    }

    [Fact]
    public void The_briefing_that_the_refusals_change_is_accepted_and_so_is_an_empty_one()
    {
        Assert.Empty(Decide(Whole));
        Assert.Empty(Decide(Known()));
    }

    public static TheoryData<PlanningRules> Impossible => [
        null!, Rules with { LowPercent = 100 }, Rules with { FillPercent = 150 }, Rules with { FillPercent = 10_001 }, Rules with { LeastCargo = 0 }, Rules with { MostCargo = 99 },
        Rules with { MostCargo = 1_000_000_001 }, Rules with { BeatPercent = 99 }, Rules with { BeatPercent = 10_001 }, Rules with { SightingDays = -1 }, Rules with { LandingDays = 0 }, Rules with { StayDays = 6 }];

    [Theory]
    [MemberData(nameof(Impossible), DisableDiscoveryEnumeration = true)]
    public void Impossible_rules_throw(PlanningRules rules) =>
        Assert.StartsWith("PLANNING_RULES", Assert.Throws<ArgumentException>(() => Planner.Decide(rules, Whole, Map)).Message);

    [Fact]
    public void The_largest_figures_do_not_overflow()
    {
        const long most = 1_000_000_000;
        var rules = new PlanningRules(9_999, 10_000, most, most, 10_000, int.MaxValue, int.MaxValue, 1);
        var briefing = Known([Station("base", 0, most), Station("port", most, 0)], [Fleet("home", Ship("a", most))], [Enemy("cape", most / 100)],
            convoys: [.. Enumerable.Repeat(new ConvoyInFlight("near", "base", most, true), 50)]);
        Assert.Equal([$"post-home: convoy port > base {most} t with a"], Lines(Decide(briefing, rules)));
        Assert.Equal([$"post-home: attack cape with home for {int.MaxValue} days"], Lines(Decide(briefing with { Stations = [] }, rules)));
    }
}
