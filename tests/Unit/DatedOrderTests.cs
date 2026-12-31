using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.World;
using Xunit;

namespace Maritime.Tests;

/// <summary>Orders that a scenario gives by date. The examples D1 to D12 are those of docs/plans/dated-orders.md.</summary>
public class DatedOrderTests
{
    private const string Leader = "leader:gov-a", Friend = "leader:gov-b", FriendYard = "po-b1", FriendFleet = "po-bf";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId A = new("st-a1"), B = new("st-a2"), X = new("st-b1"), Y = new("st-b2");
    private static readonly FleetId Theirs = new("fl-b");

    private static DatedOrder Written(string id, string office, int from, int? until, string module, string command, params (string Name, string Value)[] values) =>
        new(id, office, from, new(module, command, values.ToDictionary(x => x.Name, x => x.Value)), until);

    /// <summary>Four ships of 12 knots lie in their yard, 480 miles from ours. The way takes 40 hours.</summary>
    private static DatedOrder Visit(int? until = null) => Written("or-visit", Friend, 10, until, "Operations", "move-fleet", ("fleet", "fl-b"), ("from", "st-b1"), ("to", "st-a1"));

    internal static ScenarioV2 World(params DatedOrder[] orders) => AccessTests.World() with { Orders = orders.Length == 0 ? null : orders };

    /// <summary>For the stored save: an agreement that is made, and a visit that waits.</summary>
    internal static ScenarioV2 Saved() => World(Written("or-open", Friend, 2, null, "Government", "admit", ("guest", "gov-a")), Visit(40));

    private static Campaign Start(ScenarioV2 file) => Campaign.Start(Scenario.From(file), 7);

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    private static Campaign Give(Campaign campaign, string office, Command command)
    {
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command) { DecidedBy = Decider.Player }).Rejection);
        return campaign;
    }

    private static Campaign Admit(Campaign campaign, bool isAllowed = true) => Give(campaign, Leader, new SetAccess("gov-b", isAllowed));

    /// <summary>The minutes in which ships of theirs left their yard for ours, and how many.</summary>
    private static (long Minute, int Ships)[] Visits(Campaign campaign) => [.. campaign.State.Log.OfType<EscortDeparted>().Where(x => x.From == X && x.To == A).GroupBy(x => x.Time.Minutes).Select(x => (x.Key, x.Count()))];

    private static void AssertNoTrace(Campaign campaign)
    {
        Assert.Empty(campaign.State.Written);
        Assert.DoesNotContain(campaign.State.Log, x => x is OrderRefused or OrderCarriedOut { Order.Command: MoveFleet });
        Assert.DoesNotContain(campaign.State.LastOrders.Keys, x => x == FriendFleet);
    }

    // The worked examples

    [Fact]
    public void D1_the_fleet_sails_once_on_the_first_day_that_counts()
    {
        var campaign = At(Admit(Start(World(Visit()))), 10 * Day - 1);
        AssertNoTrace(campaign);
        At(campaign, 10 * Day);
        Assert.Equal([(10 * Day, 4)], Visits(campaign));
        var order = campaign.State.Log.OfType<OrderCarriedOut>().Last().Order;
        Assert.Equal((FriendFleet, 1, Friend, Decider.Ai, 2), (order.Issuer, order.Number, order.InstructedBy, order.DecidedBy, campaign.NextNumber(FriendFleet)));
        Assert.Equal([(10 * Day, 4)], Visits(At(campaign, 29 * Day)));
        Assert.Equal(["or-visit"], campaign.State.Written);
    }

    [Fact]
    public void D2_it_waits_for_the_port_to_open()
    {
        var campaign = At(Start(World(Visit())), 14 * Day - 720);
        AssertNoTrace(campaign);
        // Waiting has changed nothing at all.
        var without = At(Start(World()), 14 * Day - 720);
        Assert.Equal(Record(without), Record(campaign));
        Assert.Equal([(14 * Day, 4)], Visits(At(Admit(campaign), 20 * Day)));

        static string Record(Campaign campaign)
        {
            var state = JsonNode.Parse(campaign.Save())!["state"]!.AsObject();
            Assert.True(state.Remove("scenario"));
            return state.ToJsonString();
        }
    }

    [Fact]
    public void D3_opened_and_closed_before_midnight_is_not_enough()
    {
        var campaign = At(Admit(At(Start(World(Visit())), 14 * Day - 720)), 14 * Day - 660);
        AssertNoTrace(At(Admit(campaign, false), 25 * Day));
    }

    [Fact]
    public void D4_it_waits_for_fuel()
    {
        var campaign = At(Give(Admit(Start(World(Visit()))), FriendYard, new SetFuelReserve(X, 9999)), 12 * Day - 720);
        AssertNoTrace(campaign);
        Assert.Equal([(12 * Day, 4)], Visits(At(Give(campaign, FriendYard, new SetFuelReserve(X, 0)), 20 * Day)));
    }

    [Fact]
    public void D5_it_waits_for_the_ships()
    {
        var campaign = At(Give(At(Admit(Start(World(Visit()))), 8 * Day), FriendFleet, new MoveFleet(Theirs, X, Y)), 9 * Day + 720);
        At(Give(campaign, FriendFleet, new MoveFleet(Theirs, Y, X)), 10 * Day);
        Assert.Empty(campaign.State.Written);
        Assert.All(campaign.State.Fleet.ShipsIn(X, Theirs), _ => Assert.Fail("Nobody is home."));
        // The fifth ship of the fleet came along from the other port.
        Assert.Equal([(11 * Day, 5)], Visits(At(campaign, 20 * Day)));
        Assert.DoesNotContain(campaign.State.Log, x => x is OrderRefused);
    }

    [Fact]
    public void D6_home_again_it_does_not_sail_a_second_time()
    {
        var campaign = At(Admit(Start(World(Visit()))), 13 * Day);
        Assert.Equal(4, campaign.State.Fleet.ShipsIn(A, Theirs).Length);
        At(Give(campaign, FriendFleet, new MoveFleet(Theirs, A, X)), 15 * Day);
        Assert.Equal(4, campaign.State.Fleet.ShipsIn(X, Theirs).Length);
        Assert.Equal([(10 * Day, 4)], Visits(At(campaign, 25 * Day)));
    }

    [Fact]
    public void D7_the_host_hears_of_it_when_they_land()
    {
        var campaign = At(Admit(Start(World(Visit()))), 10 * Day + 2399);
        Assert.DoesNotContain(campaign.Reports(Leader), x => x.Facts.Ship?.StartsWith("sh-b", StringComparison.Ordinal) == true);
        Assert.Equal(4, At(campaign, 10 * Day + 2400).Reports(Leader).Count(x => x.Kind == EventKind.Arrived && x.Facts.Ship!.StartsWith("sh-b", StringComparison.Ordinal)));
        // Their own leader has it as her own order.
        Assert.Equal(4, campaign.Reports(Friend).Count(x => x.Kind == EventKind.Departed && x.Reason == Reasons.ByLeader));
    }

    /// <summary>If the trial played the visit, the ships would be at sea and the order refused.</summary>
    [Theory]
    [InlineData(FriendFleet, null)]
    [InlineData(FriendFleet, Friend)]
    public void D8_nothing_that_is_asked_before_tells_of_it(string office, string? instructed)
    {
        string Asked(ScenarioV2 file)
        {
            var campaign = At(Admit(Start(file)), 10 * Day - 1);
            var order = new Order(office, 1, new DispatchEscort(new("sh-b1"), A)) { InstructedBy = instructed };
            Assert.Null(campaign.Preview(order));
            return $"{campaign.Preview(order.Command)} {campaign.Forecast(order).Count} "
                + string.Join(",", campaign.Moves(Friend, Theirs, X)!.Offers) + string.Join(",", campaign.Access(Friend)) + string.Join(",", campaign.Alerts(Friend, 30));
        }
        Assert.Equal(Asked(World()), Asked(World(Visit())));
    }

    /// <summary>A forecast plays on for days, past the day of a written order. The leader has a meeting to keep.</summary>
    [Fact]
    public void A_forecast_of_many_days_does_not_play_it()
    {
        var file = CargoTests.Sample();
        file = file with { Orders = [Written("or-away", Leader, 1, null, "Operations", "move-fleet", ("fleet", "fl-a"), ("from", "st-a1"), ("to", "st-a2"))] };
        string Asked(ScenarioV2 world)
        {
            var campaign = At(Start(world), 100);
            var forecast = campaign.Forecast(new Order("po-a1", 1, new SetFuelReserve(A, 61)) { InstructedBy = Leader });
            Assert.NotEmpty(forecast);
            return string.Join(",", forecast);
        }
        Assert.Equal(Asked(file with { Orders = null }), Asked(file));
        Assert.Equal(["or-away"], At(Start(file), Day).State.Written);
    }

    [Theory]
    [InlineData(-2)]
    [InlineData(-1)]
    [InlineData(0)]
    [InlineData(1)]
    [InlineData(2000)]
    public void D9_a_save_changes_nothing(int minutes)
    {
        var file = World(Visit());
        var whole = At(Admit(Start(file)), 20 * Day);
        var part = At(Admit(Start(file)), 10 * Day + minutes);
        part = Campaign.Load(Scenario.From(file), part.Save());
        Assert.Equal(whole.Checksum(), At(part, 20 * Day).Checksum());
    }

    [Fact]
    public void D10_all_effects_or_none()
    {
        var file = World();
        var (campaign, rules) = (At(Start(file), 100), Rules(file));
        EventEffect ship = Written("x", Friend, 1, null, "Economy", "set-shipment", ("from", "st-b1"), ("to", "st-b2"), ("good", "supplies"), ("amount", "4")).Effect.AsWritten(),
            move = Visit().Effect.AsWritten(), open = Written("x", Friend, 1, null, "Government", "admit", ("guest", "gov-a")).Effect.AsWritten();
        // Nobody admits them.
        var (state, refusal) = rules.TryAll(campaign.State, new(101), Friend, [ship, move]);
        Assert.Equal(OrderCodes.ForeignDestination, refusal);
        Assert.Same(campaign.State, state);
        // The second sees what the first left: the same ships cannot sail twice.
        At(Admit(campaign), 102);
        (state, refusal) = rules.TryAll(campaign.State, new(103), Friend, [move, move]);
        Assert.Equal(OrderCodes.NoShips, refusal);
        Assert.Same(campaign.State, state);
        (state, refusal) = rules.TryAll(campaign.State, new(103), Friend, [ship, move, open]);
        Assert.Null(refusal);
        Assert.Equal((1, 0, true), (state.Stores.ShipmentsFrom(X).Count, state.Fleet.ShipsIn(X, Theirs).Length, state.Agreements.Admits("gov-b", "gov-a")));
        Assert.Equal(OrderCodes.Command, rules.TryAll(campaign.State, new(103), Friend, [ship with { Command = "sink" }]).Refusal);
        Assert.Equal((campaign.State, null), rules.TryAll(campaign.State, new(103), Friend, []));
    }

    /// <summary>Only a midnight sends shipments. Whoever answers an event at another time gets what a player gets who sets one then.</summary>
    [Fact]
    public void A_shipment_that_is_set_during_a_day_waits_for_its_close()
    {
        var file = World();
        file = file with { Economy = file.Economy! with { Shipments = [new("st-a1", "st-a2", "supplies", 4)] } };
        var campaign = At(Start(file), 2000);
        var (sent, waiting) = (campaign.State.Stores.Sent, campaign.State.Schedule.Pending.Count);
        var set = Written("x", Leader, 1, null, "Economy", "set-shipment", ("from", "st-a1"), ("to", "st-b1"), ("good", "supplies"), ("amount", "4")).Effect.AsWritten();
        var (state, refusal) = Rules(file).TryAll(campaign.State, new(2001), Leader, [set]);
        Assert.Null(refusal);
        Assert.Equal((2, waiting), (state.Stores.ShipmentsFrom(A).Count, state.Schedule.Pending.Count));
        Assert.Equal(sent, state.Stores.Sent);
    }

    private static WrittenOrders Rules(ScenarioV2 file)
    {
        var scenario = Scenario.From(file);
        var offices = new Offices(file);
        var news = new NewsRules(scenario, offices);
        var people = new PeopleRules(scenario, offices, news);
        var map = new WorldMap(scenario);
        var duty = new DutyRules(scenario, offices);
        var cargo = new CargoRules(map, offices, people, duty);
        var supply = new SupplyRules(scenario, offices, people, news, cargo);
        return new(scenario, offices, new(map, offices, people, supply, cargo, new(scenario, people), duty), supply);
    }

    [Fact]
    public void D11_the_written_order_goes_before_any_other_of_that_minute()
    {
        var campaign = At(Admit(Start(World(Visit()))), 10 * Day - 1);
        At(Give(campaign, FriendFleet, new MoveFleet(Theirs, X, Y)), 10 * Day);
        Assert.Equal([(10 * Day, 4)], Visits(campaign));
        Assert.Equal((OrderCodes.Committed, 1, 3), (campaign.State.Log.OfType<OrderRefused>().Single().Code, campaign.State.Log.OfType<OrderRefused>().Single().Order.Number, campaign.NextNumber(FriendFleet)));
        Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(World(Visit())), campaign.Save()).Checksum());
    }

    [Theory]
    [InlineData(40, true)]
    [InlineData(41, false)]
    public void D12_after_its_last_day_it_has_lapsed(int opened, bool sails)
    {
        var campaign = At(Admit(At(Start(World(Visit(40))), opened * Day - 720)), 60 * Day);
        if (sails) Assert.Equal(["or-visit"], campaign.State.Written);
        else AssertNoTrace(campaign);
    }

    // The other commands

    [Fact]
    public void A_shipment_sails_in_the_minute_in_which_it_is_written()
    {
        var campaign = At(Start(World(Written("or-1", Leader, 3, null, "Economy", "set-shipment", ("from", "st-a1"), ("to", "st-a2"), ("good", "supplies"), ("amount", "4")))), 3 * Day);
        Assert.Equal((4, 1), (campaign.State.Stores.Sent.Values.Single().Amount, campaign.State.Stores.Cargo.Count));
        Assert.Equal(4, At(campaign, 4 * Day).State.Stores.Sent.Values.Single().Amount);
    }

    /// <summary>One shipment stands already and two more are written, so three are due at that midnight, each once.</summary>
    [Fact]
    public void Shipments_that_are_written_sail_with_those_that_stand()
    {
        DatedOrder Ship(string id, string good) => Written(id, Leader, 3, null, "Economy", "set-shipment", ("from", "st-a1"), ("to", "st-a2"), ("good", good), ("amount", "4"));
        var file = World(Ship("or-1", "steel"), Ship("or-2", "iron"));
        file = file with { Economy = file.Economy! with { Shipments = [new("st-a1", "st-a2", "supplies", 4)] } };
        var campaign = At(Start(file), 3 * Day);
        Assert.Equal(12, campaign.State.Stores.Sent.Values.Single().Amount);
        Assert.Empty(campaign.State.Daybook.Unsent);
        Assert.Equal(1, campaign.State.Events.All.Count(x => x.Kind == EventKind.CargoSailed && x.Time.Minutes == 3 * Day));
    }

    /// <summary>Both want the same ships on the same day. The name decides, and not the place in the file.</summary>
    [Fact]
    public void Of_two_for_the_same_ships_the_first_name_goes_first()
    {
        var home = Visit() with { Id = "or-home", Effect = Visit().Effect with { Values = new Dictionary<string, string>(Visit().Effect.Values) { ["to"] = "st-b2" } } };
        foreach (var file in new[] { World(home, Visit()), World(Visit(), home) })
        {
            var campaign = At(Admit(Start(file)), 10 * Day);
            Assert.Equal(["or-home"], campaign.State.Written);
            Assert.Empty(Visits(campaign));
        }
    }

    [Fact]
    public void Cargo_a_hull_and_an_agreement()
    {
        var file = World(
            Written("or-1", Leader, 3, null, "Economy", "send-cargo", ("from", "st-a1"), ("to", "st-b1"), ("good", "supplies"), ("amount", "12")),
            Written("or-2", Leader, 3, null, "Economy", "lay-down", ("station", "st-a1"), ("hull", "escort"), ("fleet", "fl-a")),
            Written("or-3", Leader, 3, null, "Government", "admit", ("guest", "gov-c")));
        // Her orders do not need anyone at the post.
        file = file with { Posts = [.. file.Posts.Select(x => x.Of == "st-a1" ? x with { Holder = null } : x)] };
        var campaign = At(Start(file), 3 * Day);
        Assert.Equal(["or-1", "or-2", "or-3"], campaign.State.Written);
        Assert.Equal((12, "escort", true), (campaign.State.Stores.Cargo.Values.Single().Goods.Amounts["supplies"], campaign.State.Stores.Stations[A].Job!.Hull, campaign.State.Agreements.Admits("gov-a", "gov-c")));
        Assert.Equal([(Leader, 1L), ("po-a1", 2L)], campaign.State.LastOrders.Values.Select(x => (x.Issuer, x.Number)));
        Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(file), campaign.Save()).Checksum());
    }

    /// <summary>What is possible is asked of the rules for single orders just before midnight. No two of these orders need the same thing.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void Each_is_carried_out_on_the_first_day_on_which_it_is_possible(int seed)
    {
        DatedOrder[] orders =
        [
            Visit(25), Written("or-cargo", Leader, 2, 12, "Economy", "send-cargo", ("from", "st-a1"), ("to", "st-a2"), ("good", "supplies"), ("amount", "50")),
            Written("or-hull", "leader:gov-c", 4, null, "Economy", "lay-down", ("station", "st-c1"), ("hull", "escort"), ("fleet", "fl-c")),
            Written("or-call", "leader:gov-c", 1, null, "Operations", "move-fleet", ("fleet", "fl-c"), ("from", "st-c2"), ("to", "st-b1"))
        ];
        var (random, file, days) = (new Random(seed), World(orders), new Dictionary<string, int>());
        var campaign = Start(file);
        for (var day = 1; day <= 40; day++)
        {
            while (campaign.Now.Minutes < day * Day - 1)
            {
                Command command = random.Next(5) switch
                {
                    0 => new SetAccess("gov-b", random.Next(3) == 0),
                    1 => new SetReserve(A, "supplies", random.Next(200)),
                    2 => new SetFuelReserve(X, random.Next(2) * 9999),
                    3 => new SetAccess("gov-c", random.Next(4) == 0),
                    _ => new MoveFleet(Theirs, random.Next(2) == 0 ? X : Y, random.Next(2) == 0 ? X : Y)
                };
                Give(campaign, command switch { SetAccess { Guest: "gov-b" } => Leader, SetAccess => Friend, SetReserve => "po-a1", SetFuelReserve => FriendYard, _ => FriendFleet }, command);
                At(campaign, Math.Min(day * Day - 1, campaign.Now.Minutes + random.Next(1, 900)));
            }
            // The last order has acted. None waits that could change the answer.
            Assert.Empty(campaign.State.Waiting);
            var possible = orders.Where(x => !days.ContainsKey(x.Id) && x.FromDay <= day && (x.UntilDay ?? 99) >= day && campaign.Preview(WrittenOrders.CommandOf(x.Effect.AsWritten())!) is null).ToList();
            foreach (var x in possible) days.Add(x.Id, day);
            campaign = Campaign.Load(Scenario.From(file), At(campaign, day * Day).Save());
            Assert.Equal(string.Join(" ", days.Keys.Order(StringComparer.Ordinal)), string.Join(" ", campaign.State.Written));
        }
        Assert.Contains(days.Values, x => x > 4);
    }

    // The file and the save

    [Fact]
    public void The_place_in_the_file_means_nothing_and_the_rest_does()
    {
        var hull = Written("or-hull", Leader, 4, null, "Economy", "lay-down", ("station", "st-a1"), ("hull", "escort"), ("fleet", "fl-a"));
        string Print(params DatedOrder[] orders) => StateCodec.Fingerprint(Scenario.From(World(orders)));
        var turned = hull with { Effect = hull.Effect with { Values = new Dictionary<string, string>(hull.Effect.Values.Reverse()) } };
        Assert.Equal(Print(Visit(), hull), Print(turned, Visit()));
        Assert.Equal(6, new[] { Print(), Print(hull), Print(Visit()), Print(Visit(30)), Print(Visit() with { FromDay = 11 }), Print(Visit() with { Id = "or-other" }) }.Distinct().Count());
        Assert.Equal(Print(), StateCodec.Fingerprint(Scenario.From(World() with { Orders = [] })));
    }

    private const string Stay = """{ "id": "or-1", "office": "leader:gov-b", "fromDay": 10, "effect": { "module": "Operations", "command": "stay", "values": { "fleet": "fl-b", "from": "st-b1", "waters": "st-a1", "days": "3" } } }""";
    private const string Good = """{ "id": "or-1", "office": "leader:gov-b", "fromDay": 10, "untilDay": 40, "effect": { "module": "Operations", "command": "move-fleet", "values": { "fleet": "fl-b", "from": "st-b1", "to": "st-a1" } } }""";
    private const string Cargo = """{ "id": "or-1", "office": "leader:gov-a", "fromDay": 1, "effect": { "module": "Economy", "command": "send-cargo", "values": { "from": "st-a1", "to": "st-a2", "good": "steel", "amount": "5" } } }""";
    private const string Hull = """{ "id": "or-1", "office": "leader:gov-a", "fromDay": 1, "effect": { "module": "Economy", "command": "lay-down", "values": { "station": "st-a1", "hull": "escort", "fleet": "fl-a" } } }""";
    private const string Open = """{ "id": "or-1", "office": "leader:gov-a", "fromDay": 1, "effect": { "module": "Government", "command": "admit", "values": { "guest": "gov-b" } } }""";

    private static Campaign FromFile(string order)
    {
        var file = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/supply.json")))!;
        file["orders"] = new JsonArray(JsonNode.Parse(order));
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(file.ToJsonString()));
        return Campaign.Start(new JsonScenarioSource(allowFixture: true).Load(stream), 7);
    }

    [Fact]
    public void It_is_read_from_a_file()
    {
        foreach (var order in new[] { Good, Cargo, Hull, Open, Cargo.Replace("send-cargo", "set-shipment", StringComparison.Ordinal) }) FromFile(order);
        Assert.Equal(["or-1"], At(FromFile(Hull), Day).State.Written);
    }

    [Theory]
    [InlineData(Good, "leader:gov-b", "po-bf")]
    [InlineData(Good, "leader:gov-b", "leader:gov-a")]
    [InlineData(Good, "leader:gov-b", "leader:gov-x")]
    [InlineData(Good, "\"fromDay\": 10", "\"fromDay\": 0")]
    [InlineData(Good, "\"untilDay\": 40", "\"untilDay\": 9")]
    [InlineData(Good, "Operations", "Economy")]
    [InlineData(Good, "move-fleet", "sink")]
    [InlineData(Good, "\"fleet\": \"fl-b\", ", "")]
    [InlineData(Good, "\"fleet\": \"fl-b\"", "\"fleet\": \"fl-b\", \"days\": \"3\"")]
    [InlineData(Good, "\"fleet\": \"fl-b\"", "\"fleet\": null")]
    [InlineData(Good, "fl-b", "fl-x")]
    [InlineData(Good, "st-b1", "st-x")]
    [InlineData(Good, "st-a1", "st-x")]
    [InlineData(Good, "st-a1", "st-b1")]
    [InlineData(Stay, "\"3\"", "\"0\"")]
    [InlineData(Stay, "\"3\"", "\"366\"")]
    [InlineData(Stay, "\"3\"", "\"three\"")]
    [InlineData(Stay, ", \"days\": \"3\"", "")]
    [InlineData(Stay, "fl-b", "fl-a")]
    [InlineData(Stay, "st-b1", "st-x")]
    [InlineData(Stay, "st-a1", "st-x")]
    [InlineData(Cargo, "\"5\"", "\"0\"")]
    [InlineData(Cargo, "\"5\"", "\"-5\"")]
    [InlineData(Cargo, "\"5\"", "\"five\"")]
    [InlineData(Cargo, "\"5\"", "\"99999999999999999999\"")]
    [InlineData(Cargo, "steel", "gold")]
    [InlineData(Cargo, "st-a1", "st-b1")]
    [InlineData(Hull, "escort", "raft")]
    [InlineData(Hull, "st-a1", "st-a2")]
    [InlineData(Hull, "fl-a", "fl-b")]
    [InlineData(Open, "\"gov-b\"", "\"gov-a\"")]
    [InlineData(Open, "\"gov-b\"", "\"gov-x\"")]
    public void One_that_could_never_be_carried_out_is_refused(string order, string was, string becomes)
    {
        Assert.Contains(was, order, StringComparison.Ordinal);
        Assert.Equal("ORDERS", Assert.Throws<InvalidDataException>(() => FromFile(order.Replace(was, becomes, StringComparison.Ordinal))).Message);
    }

    /// <summary>No route leads to the fourth station, and nothing may leave the first one.</summary>
    [Fact]
    public void One_without_a_way_or_without_loading_is_refused()
    {
        var file = MoveTests.World();
        Refuse(file with { Orders = [Written("or-1", Leader, 1, null, "Operations", "move-fleet", ("fleet", "fl-a"), ("from", "st-a1"), ("to", "st-a4"))] });
        file = file with { Economy = file.Economy! with { Stations = [.. file.Economy.Stations.Select(x => x.Id == "st-a1" ? x with { ShippingPerDay = 0 } : x)] } };
        foreach (var command in new[] { "send-cargo", "set-shipment" })
            Refuse(file with { Orders = [Written("or-1", Leader, 1, null, "Economy", command, ("from", "st-a1"), ("to", "st-a2"), ("good", "steel"), ("amount", "4"))] });

        // Nobody may give the orders of a government without a leader.
        file = World(Visit());
        Refuse(file with { Governments = [.. file.Governments.Select(x => x.Id == "gov-b" ? x with { Leader = null } : x)] });
        // The port may load 60 a day, and 69 with the best commander that this world could have.
        DatedOrder Send(int amount) => Written("or-1", Leader, 1, null, "Economy", "send-cargo", ("from", "st-a1"), ("to", "st-a2"), ("good", "steel"), ("amount", $"{amount}"));
        Start(World(Send(60)));
        Refuse(World(Send(61)));
        var able = World() with { Fitness = World().Fitness! with { Effect = new(100, 20, 20, 150) } };
        Start(able with { Orders = [Send(69)] });
        Refuse(able with { Orders = [Send(70)] });
        var absurd = able with { Fitness = able.Fitness! with { Effect = new(100, 20, 20, int.MaxValue) }, Orders = [Send(60)] };
        Assert.Equal("FITNESS", Assert.Throws<InvalidDataException>(() => Start(absurd)).Message);
        // A shipment sends what it can.
        Start(World(Send(61) with { Effect = Send(61).Effect with { Command = "set-shipment" } }));

        static void Refuse(ScenarioV2 file) => Assert.Equal("ORDERS", Assert.Throws<InvalidDataException>(() => Start(file)).Message);
    }

    [Fact]
    public void Names_are_unique_and_days_have_to_close()
    {
        Assert.Equal("ID", Assert.Throws<InvalidDataException>(() => Start(World(Visit(), Visit()))).Message);
        Assert.Equal("ID", Assert.Throws<InvalidDataException>(() => Start(World(Visit() with { Id = "fl-b" }))).Message);
        Assert.Equal("ORDERS", Assert.Throws<InvalidDataException>(() => Start(VoyageTests.TwoFleets() with { Orders = [Visit()] })).Message);
    }

    [Theory]
    [InlineData("""["or-other"]""", 12)]
    [InlineData("""["or-visit","or-visit"]""", 12)]
    [InlineData("""[null]""", 12)]
    [InlineData("""[]""", 12)]
    // Its first day has not closed.
    [InlineData("""["or-visit"]""", 9)]
    public void A_save_with_other_names_is_refused(string written, int day)
    {
        var world = Scenario.From(World(Visit()));
        var file = JsonNode.Parse(At(Admit(Start(World(Visit()))), day * Day + 5).Save())!;
        byte[] Sealed()
        {
            file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
            return Encoding.UTF8.GetBytes(file.ToJsonString());
        }
        Campaign.Load(world, Sealed());
        file["state"]!["written"] = JsonNode.Parse(written);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(world, Sealed())).Message);
    }
}
