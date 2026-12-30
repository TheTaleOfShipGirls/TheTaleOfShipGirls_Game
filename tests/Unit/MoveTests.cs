using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Operations;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.World;
using Xunit;

namespace Maritime.Tests;

/// <summary>Voyages over several routes, and the order to move a fleet. The examples are M1 to M6 of docs/plans/fleet-moves.md.</summary>
public class MoveTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", Post3 = "po-a3", FleetPost = "po-af";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId A = new("st-a1"), B = new("st-a2"), C = new("st-a3"), Island = new("st-a4"), X = new("st-b1");
    private static readonly FleetId Own = new("fl-a");

    /// <summary>A lies 240 miles from B, B 300 from C, and nothing joins A and C or reaches the island. Three ships of 12, 15 and 20 knots lie in A, and one in B.</summary>
    internal static ScenarioV2 World(int delay = 360, params Route[] routes)
    {
        var file = CargoTests.Sample(delay);
        return file with
        {
            Fixture = null,
            Stations = [.. file.Stations, new(C.Value, "gov-a"), new(Island.Value, "gov-a")],
            Routes = [.. file.Routes, new(B.Value, C.Value, 300), new(C.Value, B.Value, 300), .. routes],
            Posts = [.. file.Posts, new(Post3, Post.StationKind, C.Value, null), new("po-a4", Post.StationKind, Island.Value, null)],
            Economy = file.Economy! with { Stations = [.. file.Economy.Stations, new(C.Value, "port"), new(Island.Value, "port")] },
            Escorts = [.. file.Escorts.Select(x => x.Id switch { "sh-a2" => x with { SpeedKnots = 15 }, "sh-a3" => x with { SpeedKnots = 20 }, "sh-a5" => x with { Station = B.Value }, _ => x })]
        };
    }

    private static Campaign Start(ScenarioV2 file) => Campaign.Start(Scenario.From(file), 7);
    private static MoveFleet Move(StationId to, StationId? from = null) => new(Own, from ?? A, to);
    private static EscortId Ship(string id) => new(id);

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    private static Campaign Give(Campaign campaign, string office, Command command, string? instructed = null)
    {
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command) { InstructedBy = instructed, DecidedBy = Decider.Player }).Rejection);
        return campaign;
    }

    private static string? Refusal(Campaign campaign) => campaign.State.Log.OfType<OrderRefused>().LastOrDefault()?.Code;
    private static long Fuel(Campaign campaign, StationId station) => campaign.State.Stores.Stations[station].Stock["fuel"];
    private static string Places(Campaign campaign) => string.Join(" ", campaign.View().Escorts.Where(x => x.Id.Value.StartsWith("sh-a", StringComparison.Ordinal)).Select(x => x.Station?.Value ?? $"{x.Voyage!.To}@{x.Voyage.Arrives.Minutes}"));

    // The worked examples

    [Fact]
    public void M1_a_ship_takes_two_routes_in_one_voyage()
    {
        var campaign = Start(World());
        var before = Fuel(campaign, A);
        At(Give(campaign, FleetPost, new DispatchEscort(Ship("sh-a1"), C)), 1);
        Assert.Equal((before - 27, 2701), (Fuel(campaign, A), campaign.State.Fleet.Escorts[Ship("sh-a1")].Voyage!.Arrives.Minutes));
        At(campaign, 2700);
        Assert.DoesNotContain(campaign.Reports("po-a2"), x => x.Kind is EventKind.Departed or EventKind.Arrived);
        Assert.Equal(C, At(campaign, 2701).State.Fleet.Escorts[Ship("sh-a1")].Station);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(Leader)]
    public void M2_a_fleet_sails_together_as_fast_as_the_slowest(string? instructed)
    {
        var campaign = Start(World());
        var before = Fuel(campaign, A);
        At(Give(campaign, FleetPost, Move(C), instructed), 1);
        Assert.Equal("st-a3@2701 st-a3@2701 st-a3@2701 st-a2 st-a2", Places(campaign));
        Assert.Equal(before - 81, Fuel(campaign, A));
        Assert.Equal(["sh-a1", "sh-a2", "sh-a3"], campaign.Reports(FleetPost).Where(x => x.Kind == EventKind.Departed).Select(x => x.Facts.Ship));
        Assert.Equal("st-a3 st-a3 st-a3 st-a2 st-a2", Places(At(campaign, 2701)));
    }

    [Fact]
    public void M3_with_too_little_fuel_for_all_none_sails()
    {
        foreach (var (spare, code) in new[] { (80, OrderCodes.FuelReserve), (81, null) })
        {
            // Without a delay, so that whoever leads the fleet knows of the reserve.
            var campaign = Start(World(0));
            At(Give(campaign, Yard, new SetReserve(A, "fuel", Fuel(campaign, A) - spare)), 1);
            var before = Fuel(campaign, A);
            Assert.Equal(code, campaign.Preview(new Order(FleetPost, 1, Move(C))));
            At(Give(campaign, FleetPost, Move(C)), 2);
            Assert.Equal((code, code is null ? before - 81 : before), (Refusal(campaign), Fuel(campaign, A)));
        }
    }

    [Theory]
    [InlineData(600, 540, "st-a2")]
    [InlineData(540, 540, "")]
    [InlineData(500, 500, "")]
    public void M4_the_shortest_way_counts(int direct, int miles, string past)
    {
        var campaign = Start(World(360, new Route(A.Value, C.Value, direct)));
        var way = campaign.Moves(FleetPost, Own, A)!.Offers.Single(x => x.To == C).Way!;
        Assert.Equal((miles, past), (way.Miles, string.Join(" ", way.Past)));
        At(Give(campaign, FleetPost, new DispatchEscort(Ship("sh-a1"), C)), 1);
        Assert.Equal(1 + miles * 5, campaign.State.Fleet.Escorts[Ship("sh-a1")].Voyage!.Arrives.Minutes);
    }

    [Fact]
    public void M5_an_officer_sails_to_a_vacant_post_and_takes_it()
    {
        var campaign = At(Give(Start(World()), Leader, new AppointOfficer("ch-a1", Post3)), 1);
        At(Give(campaign, FleetPost, new DispatchEscort(Ship("sh-a1"), C), Leader), 2701);
        Assert.Null(campaign.State.Posts.Holders.GetValueOrDefault(Post3));
        Assert.Equal("ch-a1", At(campaign, 2702).State.Posts.Holders.GetValueOrDefault(Post3));
    }

    [Fact]
    public void M6_the_offer_lists_every_station_the_nearest_first()
    {
        var campaign = Start(World());
        var moves = campaign.Moves(Leader, Own, A)!;
        Assert.Equal(["sh-a1", "sh-a2", "sh-a3"], moves.Ships.Select(x => x.Value));
        Assert.Equal(["st-a2 240 1200 36 ", "st-b1 480 2400 72 FOREIGN_DESTINATION", "st-a3 540 2700 81 "], moves.Offers.Take(3).Select(x => $"{x.To} {x.Way!.Miles} {x.Way.Minutes} {x.Way.Fuel} {x.Refusal}"));
        Assert.Equal([B], moves.Offers[2].Way!.Past);
        Assert.Equal(Fuel(campaign, A) - 81, moves.Offers[2].Way!.FuelLeft);
        Assert.Equal(new(Island, null, OrderCodes.NoRoute), moves.Offers[^1]);
        Assert.Equal(campaign.View().Stations.Count - 1, moves.Offers.Count);
        Assert.Empty(campaign.Moves(FleetPost, Own, C)!.Offers);
        foreach (var (office, fleet, from) in new[] { (Yard, Own, A), ("leader:gov-b", Own, A), ("ch-a1", Own, A), ("nobody", Own, A), (Leader, new FleetId("fl-x"), A), (Leader, Own, new StationId("st-x")) })
            Assert.Null(campaign.Moves(office, fleet, from));
    }

    [Fact]
    public void Cargo_and_daily_shipments_take_several_routes_too()
    {
        var file = World();
        var campaign = At(Start(file with { Economy = file.Economy! with { Shipments = [new(A.Value, C.Value, "supplies", 5)] } }), Day);
        var cargo = Assert.Single(campaign.State.Stores.Cargo.Values);
        // 540 miles at 8 knots.
        Assert.Equal((C, Day + 4050), (cargo.To, cargo.Voyage!.Arrives.Minutes));
        At(Give(campaign, Yard, new SendCargo(A, B, CargoTests.Of(("supplies", 1)))), Day + 1);
        Assert.Equal(2, campaign.State.Stores.Cargo.Count);
        Assert.Contains(At(campaign, Day + 4050).Reports(Post3), x => x.Kind == EventKind.CargoArrived);
    }

    // The rules

    public static TheoryData<string, MoveFleet, string> Refusals => new()
    {
        { OrderCodes.UnknownFleet, new(new("fl-x"), A, B), FleetPost },
        { OrderCodes.UnknownStation, new(Own, new("st-x"), B), FleetPost },
        { OrderCodes.UnknownStation, new(Own, A, new("st-x")), FleetPost },
        { OrderCodes.NotAuthorized, new(Own, A, B), Yard },
        { OrderCodes.NotAuthorized, new(new("fl-b"), A, B), FleetPost },
        { OrderCodes.AlreadyThere, new(Own, A, A), FleetPost },
        { OrderCodes.NoShips, new(Own, C, A), FleetPost },
        { OrderCodes.NoRoute, new(Own, A, Island), FleetPost },
        { OrderCodes.ForeignDestination, new(Own, A, X), FleetPost },
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Every_refusal_comes_in_the_check_and_in_the_order(string code, MoveFleet move, string office)
    {
        foreach (var instructed in new[] { null, Leader })
        {
            var campaign = Start(World());
            Assert.Equal(code, campaign.Preview(new Order(office, 1, move) { InstructedBy = instructed }));
            At(Give(campaign, office, move, instructed), 1);
            Assert.Equal((code, 0), (Refusal(campaign), campaign.State.Log.OfType<EscortDeparted>().Count()));
        }
    }

    [Fact]
    public void Two_orders_of_one_minute()
    {
        // The newer order for the same port replaces the older. For another port both act.
        var campaign = Start(World());
        Give(Give(Give(campaign, FleetPost, Move(C)), FleetPost, Move(B)), FleetPost, Move(A, B));
        At(campaign, 1);
        Assert.Single(campaign.State.Log.OfType<OrderReplaced>());
        Assert.Equal("st-a2@1201 st-a2@1201 st-a2@1201 st-a1@1201 st-a1@1201", Places(campaign));

        // A ship that sailed first by an order of her own is not waited for, and the others then keep their own pace.
        campaign = Start(World());
        At(Give(Give(campaign, FleetPost, new DispatchEscort(Ship("sh-a1"), B)), FleetPost, Move(C)), 1);
        Assert.Equal("st-a2@1201 st-a3@2161 st-a3@2161 st-a2 st-a2", Places(campaign));

        // If all have sailed, it says why none is there.
        campaign = Start(World());
        foreach (var ship in new[] { "sh-a4", "sh-a5" }) Give(campaign, FleetPost, new DispatchEscort(Ship(ship), A));
        At(Give(campaign, FleetPost, Move(C, B)), 1);
        Assert.Equal(OrderCodes.Committed, Refusal(campaign));
        At(Give(campaign, FleetPost, Move(C, B)), 2);
        Assert.Equal(OrderCodes.NoShips, Refusal(campaign));
    }

    /// <summary>Only a ship of this fleet that has just left this port explains why none is there.</summary>
    [Fact]
    public void Ships_of_another_port_or_fleet_do_not_explain_an_empty_one()
    {
        var campaign = Start(World());
        At(Give(Give(campaign, FleetPost, new DispatchEscort(Ship("sh-a1"), B)), FleetPost, Move(A, C)), 1);
        Assert.Equal(OrderCodes.NoShips, Refusal(campaign));

        campaign = Start(TwoFleets("sh-a1", "sh-a2", "sh-a3"));
        At(Give(Give(campaign, OtherPost, new DispatchEscort(Ship("sh-a3"), B), Leader), FleetPost, Move(C)), 1);
        Assert.Equal(OrderCodes.NoShips, Refusal(campaign));
    }

    private const string OtherPost = "po-ae";

    /// <summary>These ships belong to a second fleet of the same government, with a post that nobody holds.</summary>
    private static ScenarioV2 TwoFleets(params string[] ships)
    {
        var file = World(0);
        return file with
        {
            Fleets = [.. file.Fleets, new("fl-e", "gov-a")],
            Posts = [.. file.Posts, new(OtherPost, Post.FleetKind, "fl-e", null)],
            Escorts = [.. file.Escorts.Select(x => ships.Contains(x.Id) ? x with { Fleet = "fl-e" } : x)]
        };
    }

    /// <summary>One fleet wants 12 for one ship and 27 for the other, the second fleet 27. Of 45 not everyone can have a share.</summary>
    [Fact]
    public void A_ship_with_an_order_of_her_own_does_not_hide_that_fuel_is_scarce()
    {
        var winners = new HashSet<string>();
        for (ulong seed = 0; seed < 20; seed++)
        {
            var campaign = Campaign.Start(Scenario.From(TwoFleets("sh-a3")), seed);
            At(Give(campaign, Yard, new SetReserve(A, "fuel", Fuel(campaign, A) - 45)), 1);
            Give(Give(campaign, FleetPost, new DispatchEscort(Ship("sh-a1"), B)), FleetPost, Move(C));
            At(Give(campaign, OtherPost, new MoveFleet(new("fl-e"), A, C), Leader), 2);
            winners.Add(Assert.Single(campaign.State.Log.OfType<LotsDrawn>()).Offices[0]);
        }
        Assert.Equal([OtherPost, FleetPost], winners.Order());
    }

    [Fact]
    public void Nobody_is_offered_anything_at_a_vacant_post()
    {
        var campaign = Start(TwoFleets("sh-a3"));
        Assert.Null(campaign.Moves(OtherPost, new("fl-e"), A));
        var moves = campaign.Moves(Leader, new("fl-e"), A)!;
        Assert.Equal(["sh-a3"], moves.Ships.Select(x => x.Value));

        // What she is offered is what the check and the order say, also where nobody holds the post.
        foreach (var offer in moves.Offers)
        {
            var order = new Order(OtherPost, 1, new MoveFleet(new("fl-e"), A, offer.To)) { InstructedBy = Leader };
            Assert.Equal((offer.To, offer.Refusal), (offer.To, campaign.Preview(order)));
            var truth = Start(TwoFleets("sh-a3"));
            At(Give(truth, OtherPost, order.Command, Leader), 1);
            Assert.Equal((offer.To, offer.Refusal), (offer.To, Refusal(truth)));
        }
        Assert.Contains(moves.Offers, x => x.Refusal is null);
        Assert.Contains(moves.Offers, x => x.Refusal == OrderCodes.ForeignDestination);
    }

    /// <summary>The convoy is late, and the leader reads of it six hours later. Until then neither the offer nor the check tells.</summary>
    [Fact]
    public void An_unheard_delay_shows_in_no_offer_and_in_no_check()
    {
        var (late, punctual) = (Start(CargoTests.Sample()), Start(CargoTests.Sample()));
        foreach (var campaign in new[] { late, punctual }) At(Give(campaign, FleetPost, new SailConvoy(new("cv-1"), [Ship("sh-a1"), Ship("sh-a2")]), Leader), 1100);
        Assert.Null(late.Disrupt("di-1").Rejection);
        for (var ask = 1101L; ask <= 1460; ask += 13) Assert.Equal(Asked(At(punctual, ask)), Asked(At(late, ask)));
        Assert.Contains("sh-a1", Asked(At(punctual, 1461)), StringComparison.Ordinal);
        Assert.NotEqual(Asked(punctual), Asked(At(late, 1461)));

        static string Asked(Campaign campaign) => string.Join(' ', campaign.Moves(Leader, Own, B)!.Ships) + "|"
            + campaign.Preview(new Order(FleetPost, 99, Move(A, B)) { InstructedBy = Leader }) + "|"
            + campaign.Preview(new Order(FleetPost, 99, new DispatchEscort(Ship("sh-a1"), A)) { InstructedBy = Leader });
    }

    // Ways

    /// <summary>What a page shows of a way is what a ship then sails, and time and fuel count for all its miles at once.</summary>
    [Fact]
    public void The_way_that_is_told_is_the_one_that_is_sailed()
    {
        var campaign = Start(World());
        var way = campaign.Way(A, C)!;
        Assert.Equal((540, "st-a2"), (way.Miles, string.Join(' ', way.Past)));
        Assert.Empty(campaign.Way(A, B)!.Past);
        Assert.Equal((null, null, null), (campaign.Way(A, Island), campaign.Way(A, A), campaign.Way(A, new("st-x"))));
        At(Give(campaign, FleetPost, new DispatchEscort(Ship("sh-a1"), C)), 1);
        var sailed = campaign.State.Log.OfType<EscortDeparted>().Single();
        Assert.Equal((Fleet.FuelFor(50, way.Miles), 1 + Fleet.TravelMinutes(way.Miles, 12)), (sailed.Fuel, sailed.Planned.Minutes));
    }

    /// <summary>A file of version 1 keeps direct routes.</summary>
    [Fact]
    public void An_old_world_has_no_way_over_two_routes()
    {
        var map = new WorldMap(new(1, ["a", "b", "c"], [new("a", "b", 100), new("b", "c", 100)], []));
        Assert.Equal((100, null), (map.Distance(new("a"), new("b")), map.Distance(new("a"), new("c"))));
    }

    [Fact]
    public void A_way_longer_than_every_number_is_none()
    {
        var file = World();
        var map = new WorldMap(Scenario.From(file with { Routes = [new(A.Value, B.Value, int.MaxValue), new(B.Value, C.Value, 1)] }));
        Assert.Equal((int.MaxValue, null), (map.Distance(A, B), map.Distance(A, C)));
    }

    /// <summary>Against every walk of a small map, tried one after another.</summary>
    [Fact]
    public void A_way_is_the_shortest_of_all_walks()
    {
        var random = new Random(5);
        var (reached, detours, ties) = (0, 0, 0);
        for (var trial = 0; trial < 60; trial++)
        {
            string[] stations = ["a", "b", "c", "d", "e", "f"];
            var routes = (from x in stations from y in stations where x != y && random.Next(3) == 0 select new Route(x, y, random.Next(1, 6))).ToArray();
            var world = Scenario.From(World() with { Stations = [.. stations.Select(x => new Station(x, "gov-a"))], Routes = routes });
            var (map, again) = (new WorldMap(world), new WorldMap(Scenario.From(world.Details! with { Routes = [.. routes.Reverse()] })));
            foreach (var from in stations)
            {
                var walks = Walks([from], 0, routes).Where(x => x.Path.Count > 1).ToList();
                foreach (var to in stations)
                {
                    var best = walks.Where(x => x.Path[^1] == to).OrderBy(x => x.Miles).ThenBy(x => x.Path.Count).ThenBy(x => string.Concat(x.Path), StringComparer.Ordinal).FirstOrDefault();
                    var way = map.Way(new(from), new(to));
                    Assert.Equal(best.Path is null ? "none" : $"{best.Miles} {string.Concat(best.Path[1..^1])}", way is null ? "none" : $"{way.Miles} {string.Concat(way.Past)}");
                    Assert.Equal(way?.Past ?? [], again.Way(new(from), new(to))?.Past ?? []);
                    if (way is null) continue;
                    reached++;
                    if (!way.Past.IsEmpty) detours++;
                    if (walks.Count(x => x.Path[^1] == to && x.Miles == best.Miles) > 1) ties++;
                }
            }
        }
        Assert.True(reached > 500 && detours > 200 && ties > 50, $"{reached} {detours} {ties}");

        static IEnumerable<(List<string> Path, int Miles)> Walks(List<string> path, int miles, Route[] routes) => routes
            .Where(x => x.From == path[^1] && !path.Contains(x.To)).SelectMany(x => Walks([.. path, x.To], miles + x.DistanceNm, routes)).Prepend((path, miles));
    }

    [Fact]
    public void No_published_sample_has_a_way_that_is_shorter_than_its_route()
    {
        foreach (var name in new[] { "convoy", "supply" })
        {
            using var stream = File.OpenRead(Repo.PathTo($"samples/{name}.json"));
            var scenario = new JsonScenarioSource(allowFixture: true).Load(stream);
            var map = new WorldMap(scenario);
            Assert.All(scenario.Routes, x => Assert.Equal(x.DistanceNm, map.Distance(new(x.From), new(x.To))));
        }
    }

    // What an office has heard

    /// <summary>Two plays that differ in one move of which the leader has not heard show her the same offers.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void An_unheard_move_shows_in_no_offer(int delay)
    {
        var random = new Random(delay);
        var file = World(delay);
        for (var trial = 0; trial < 30; trial++)
        {
            var (one, two) = (Start(file), Start(file));
            var (minute, first) = (random.Next(1, 4000), random.Next(2) == 0 ? B : C);
            foreach (var campaign in new[] { one, two }) At(Give(At(campaign, minute / 3), FleetPost, Move(first), Leader), minute);
            var from = two.State.Fleet.Escorts.Where(x => x.Value.Station is { } port && x.Key.Value.StartsWith("sh-a", StringComparison.Ordinal)).Select(x => x.Value.Station!.Value).First();
            // The leader is in A, where she would see them sail.
            if (from == A) continue;
            Give(two, FleetPost, Move(from == C ? B : C, from));
            At(two, minute + 1);
            Assert.NotEqual(Places(At(one, minute + 1)), Places(two));
            for (var ask = minute + 1; ask <= minute + delay; ask += random.Next(1, delay / 4)) Assert.Equal(Asked(At(one, ask)), Asked(At(two, ask)));
            Assert.NotEqual(Asked(At(one, minute + delay + 1)), Asked(At(two, minute + delay + 1)));
        }

        static string Asked(Campaign campaign) => string.Join('|', new[] { A, B, C }.Select(x => campaign.Moves(Leader, Own, x)!)
            .SelectMany(x => x.Ships.Select(ship => ship.Value).Concat(x.Offers.Select(offer => $"{offer.To} {offer.Way?.Fuel} {offer.Way?.FuelLeft} {offer.Refusal}"))));
    }

    /// <summary>
    /// A campaign keeps where the ships will be in the next minute from one question to the next. One that was just loaded has kept
    /// nothing, and must say the same: in the minutes around each landing, after an order, and for whoever has heard less.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    public void What_was_asked_before_changes_no_answer(int delay)
    {
        var (random, file, changes) = (new Random(delay + 1), World(delay), 0);
        Func<Campaign, string>[] kinds =
        [
            x => string.Join(' ', from ship in Enumerable.Range(1, 5) from port in new[] { A, B, C } select x.Preview(new DispatchEscort(Ship($"sh-a{ship}"), port)) ?? "yes"),
            x => string.Join(' ', new[] { A, B, C }.Select(port => x.Moves(FleetPost, Own, port)?.Ships.Count)),
            x => string.Join(' ', new[] { A, B, C }.Select(port => x.Moves(Leader, Own, port)?.Ships.Count))
        ];
        var campaign = Start(file);
        for (var step = 0; step < 40; step++)
        {
            // Before the fuel runs out.
            if (step % 5 == 0) campaign = Start(file);
            var port = new[] { A, B, C }[random.Next(3)];
            Give(campaign, FleetPost, random.Next(2) == 0 ? Move(new[] { A, B, C }[random.Next(3)], port) : new DispatchEscort(Ship($"sh-a{random.Next(1, 6)}"), port));
            At(campaign, campaign.Now.Minutes + 1);
            var landing = campaign.State.Fleet.Escorts.Values.Where(x => x.Voyage is not null).Select(x => x.Voyage!.Arrives.Minutes).Order().FirstOrDefault(campaign.Now.Minutes + 10);
            string? last = null;
            foreach (var minute in new[] { campaign.Now.Minutes, landing - 2, landing - 1, landing }.Where(x => x >= campaign.Now.Minutes).Distinct())
            {
                At(campaign, minute);
                // All of them in one campaign, and each kind in its own.
                var answer = string.Join('|', kinds.Select(x => x(campaign)));
                Assert.Equal(string.Join('|', kinds.Select(x => x(Campaign.Load(Scenario.From(file), campaign.Save())))), answer);
                if (last is not null && answer != last) changes++;
                last = answer;
            }
        }
        Assert.True(changes > 10, $"{changes}");
    }

    /// <summary>Whoever is aboard one ship sees the others of her fleet sail beside her.</summary>
    [Fact]
    public void Ships_of_one_move_see_each_other_sail()
    {
        // The leader is an officer of the fleet, and somebody else gives the order.
        var file = World(1440);
        file = file with { Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { Leader = "ch-a1" } : x)], Characters = [.. file.Characters.Where(x => x.Id != "ch-a0")], Names = file.Names.Where(x => x.Key != "ch-a0").ToDictionary(x => x.Key, x => x.Value) };
        var campaign = At(Give(Start(file), FleetPost, Move(C)), 1);
        Assert.Equal(["sh-a1", "sh-a2", "sh-a3"], campaign.Reports(Leader).Where(x => x.Kind == EventKind.Departed).Select(x => x.Facts.Ship));
        campaign = At(Give(Start(file), FleetPost, new DispatchEscort(Ship("sh-a4"), A)), 1);
        Assert.DoesNotContain(campaign.Reports(Leader), x => x.Kind == EventKind.Departed);
    }

    /// <summary>Two orders are no move, even with the same way in the same minute.</summary>
    [Fact]
    public void Ships_of_single_orders_hear_of_each_other_as_news()
    {
        var file = World(1440);
        file = file with
        {
            Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { Leader = "ch-a1" } : x)],
            Characters = [.. file.Characters.Where(x => x.Id != "ch-a0")],
            Names = file.Names.Where(x => x.Key != "ch-a0").ToDictionary(x => x.Key, x => x.Value),
            Escorts = [.. file.Escorts.Select(x => x with { SpeedKnots = 12 })]
        };
        var campaign = At(Give(Give(Start(file), FleetPost, new DispatchEscort(Ship("sh-a1"), C)), FleetPost, new DispatchEscort(Ship("sh-a2"), C)), 1);
        Assert.Equal(["sh-a1"], campaign.Reports(Leader).Where(x => x.Kind == EventKind.Departed).Select(x => x.Facts.Ship));
    }

    // Many moves

    /// <summary>With no news on the way an offer keeps its word. Reloads, other steps of the clock and days that are cut change nothing.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void Random_moves_do_what_was_offered_and_reload_the_same(int delay)
    {
        var random = new Random(delay);
        // Fuel for the whole play, though now and then too little for all.
        var file = World(delay);
        var plan = file.Economy!.Plan;
        var scenario = Scenario.From(file with
        {
            HistoryDays = 2,
            Economy = file.Economy with
            {
                Plan = plan with
                {
                    Classes = [.. plan.Classes.Select(x => x with
                    {
                        Opening = new Dictionary<string, long>(x.Opening) { ["fuel"] = 3000 }, Full = new Dictionary<string, long>(x.Full) { ["fuel"] = 5000 }
                    })]
                }
            }
        });
        var (whole, reloaded) = (Campaign.Start(scenario, 7), Campaign.Start(scenario, 7));
        var (sailed, refused) = (0, 0);
        for (var round = 0; round < (delay == 0 ? 300 : 150); round++)
        {
            var (from, to) = (random.GetItems([A, B, C], 1)[0], random.GetItems([A, B, C, X, Island], 1)[0]);
            if (from == to) continue;
            var offered = whole.Moves(FleetPost, Own, from)!;
            foreach (var campaign in new[] { whole, reloaded }) Give(campaign, FleetPost, Move(to, from), round % 2 == 0 ? Leader : null);
            var minute = whole.Now.Minutes;
            At(whole, minute + 1);
            if (delay == 0)
            {
                var gone = whole.State.Log.OfType<EscortDeparted>().Where(x => x.Time.Minutes == minute + 1).ToList();
                var offer = offered.Offers.SingleOrDefault(x => x.To == to);
                if (offer is null) Assert.Empty(offered.Ships);
                Assert.Equal(offer is null ? OrderCodes.NoShips : offer.Refusal, whole.State.Log.OfType<OrderRefused>().LastOrDefault(x => x.Time.Minutes == minute + 1)?.Code);
                if (gone.Count > 0)
                    Assert.Equal((string.Join(" ", offered.Ships), offer!.Way!.Fuel, offer.Way.Minutes, offer.Way.FuelLeft),
                        (string.Join(" ", gone.Select(x => x.Escort)), gone.Sum(x => x.Fuel), gone[0].Planned.Minutes - minute - 1, Fuel(whole, from)));
                if (gone.Count > 0) sailed++;
                else refused++;
            }
            var next = minute + random.Next(1, 1500);
            At(whole, next);
            while (reloaded.Now.Minutes < next)
            {
                At(reloaded, Math.Min(next, reloaded.Now.Minutes + random.Next(1, 700)));
                reloaded = Campaign.Load(scenario, reloaded.Save());
            }
            Assert.Equal(whole.Checksum(), reloaded.Checksum());
        }
        Assert.True(delay > 0 || sailed > 25 && refused > 25, $"{sailed} {refused}");
        Assert.NotNull(whole.View().History.FromDay);
    }

    // Saves

    /// <summary>Three ships are under way together, two of them slower than they could be, and an order for the others waits.</summary>
    internal static Campaign Busy() => Give(At(Give(Start(World()), FleetPost, Move(C)), 400), FleetPost, Move(A, B), Leader);

    [Theory]
    [InlineData("pace", "13")]
    [InlineData("pace", "0")]
    [InlineData("pace", "-12")]
    [InlineData("pace", "15")]
    [InlineData("pace", null)]
    [InlineData("arrives", "2700")]
    [InlineData("to", "\"st-a4\"")]
    [InlineData("convoy", "\"cv-1\"")]
    public void A_damaged_move_is_refused(string field, string? value)
    {
        var file = JsonNode.Parse(Busy().Save())!;
        var voyage = file["state"]!["escorts"]!.AsArray().Single(x => (string)x!["id"]! == "sh-a2")!["voyage"]!.AsObject();
        Assert.Equal(12, (int)voyage["pace"]!);
        if (value is null) voyage.Remove(field);
        else voyage[field] = JsonNode.Parse(value);
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(World()), Encoding.UTF8.GetBytes(file.ToJsonString()))).Message);
    }

    /// <summary>The ship and the clock agree on an earlier landing. The record of her sailing does not.</summary>
    [Fact]
    public void A_landing_other_than_the_planned_one_is_refused()
    {
        var file = JsonNode.Parse(Busy().Save())!;
        var voyage = file["state"]!["escorts"]!.AsArray().Single(x => (string)x!["id"]! == "sh-a3")!["voyage"]!.AsObject();
        // 540 miles at her own 20 knots.
        voyage.Remove("pace");
        voyage["arrives"] = 1621;
        var pending = file["state"]!["pending"]!.AsArray();
        var due = pending.Single(x => (string?)x!["escort"] == "sh-a3")!;
        due["time"] = 1621;
        pending.Remove(due);
        pending.Insert(2, due);
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(World()), Encoding.UTF8.GetBytes(file.ToJsonString()))).Message);
    }
}
