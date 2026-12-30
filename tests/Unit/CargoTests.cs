using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>One sailing of cargo. The examples are C1 to C7 and C16 to C18 of docs/plans/cargo.md.</summary>
public class CargoTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", Harbor = "po-a2", Fleet = "po-af";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2"), Third = new("st-a3");

    /// <summary>Merchant ships for the world of the supply tests, which has none.</summary>
    internal static ScenarioV2 Shipping(ScenarioV2 file, long perDay = 9) => file with
    {
        Economy = file.Economy! with
        {
            Plan = file.Economy.Plan with { Shipping = new(8, 40), Classes = [.. file.Economy.Plan.Classes.Select(x => x with { ShippingPerDay = perDay })] }
        }
    };

    internal static ScenarioV2 Sample(int delay = 360, string leaderAt = "st-a1")
    {
        using var stream = File.OpenRead(Repo.PathTo("samples/supply.json"));
        var file = new JsonScenarioSource(allowFixture: true).Load(stream).Details!;
        return file with { NewsDelay = delay, Fixture = leaderAt == "st-a1" ? file.Fixture : null, Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = leaderAt } : x)] };
    }

    /// <summary>A second port of the same government, as far from the yard as the first. The two ports have no route between them.</summary>
    internal static ScenarioV2 ThreePorts()
    {
        var file = Sample();
        return file with
        {
            Stations = [.. file.Stations, new(Third.Value, "gov-a")],
            Routes = [.. file.Routes, new("st-a1", Third.Value, 240)],
            Posts = [.. file.Posts, new("po-a3", Post.StationKind, Third.Value, "ch-a1")],
            Economy = file.Economy! with { Stations = [.. file.Economy.Stations, new(Third.Value, "port")] }
        };
    }

    private static Campaign Start(ScenarioV2? file = null) => Campaign.Start(Scenario.From(file ?? Sample()), 7);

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

    internal static GoodAmounts Of(params (string Good, long Amount)[] goods) => new(goods.Select(x => KeyValuePair.Create(x.Good, x.Amount)));
    private static SendCargo Send(long supplies, StationId? to = null) => new(Home, to ?? Away, Of(("supplies", supplies)));
    private static long Stock(Campaign campaign, StationId station, string good) => campaign.State.Stores.Stations[station].Stock[good];
    private static string? Refusal(Campaign campaign) => campaign.View().Log.OfType<OrderRefused>().LastOrDefault()?.Code;
    private static long Short(Campaign campaign, string office) => campaign.ShortDays(office, Away)!.Single(x => x.Good == "supplies").Day;

    // The worked examples

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void C1_cargo_ends_a_shortage(int delay)
    {
        var campaign = At(Start(Sample(delay)), Day);
        Assert.Equal(12, Short(campaign, Harbor));
        At(Give(campaign, Yard, Send(60)), Day + 1);
        Assert.Equal((65L, 405L), (Stock(campaign, Home, "supplies"), Stock(campaign, Home, "fuel")));
        Assert.Equal(66, Stock(At(campaign, 3240), Away, "supplies"));
        Assert.Equal(126, Stock(At(campaign, 3241), Away, "supplies"));
        Assert.Equal(119, Stock(At(campaign, 3 * Day), Away, "supplies"));
        At(campaign, 20 * Day);
        Assert.DoesNotContain(campaign.State.Daybook.Troubles, x => x.Station == "st-a2");
        At(campaign, 21 * Day);
        Assert.Contains(campaign.State.Daybook.Troubles, x => x is { Station: "st-a2", Good: "supplies", Since: 21 });
    }

    private static string Offers(IReadOnlyList<MoveOffer>? offers) => string.Join("; ", offers!.Select(x => $"{x.To} {x.Way?.Miles} {x.Way?.Minutes} {x.Way?.Fuel} {x.Way?.FuelLeft} {x.Refusal}"));

    /// <summary>One port cannot be reached at all.</summary>
    [Fact]
    public void C16_an_offer_says_what_a_sailing_would_take()
    {
        var file = Sample();
        file = file with { Routes = [.. file.Routes.Where(x => !new[] { x.From, x.To }.Any(y => y.StartsWith("st-c", StringComparison.Ordinal)))] };
        var campaign = At(Start(file), Day);
        var offers = campaign.Shipping(Yard, Home)!;
        Assert.StartsWith("st-a2 240 1800 10 405 ; st-b1 480 3600 20 395 ;", Offers(offers), StringComparison.Ordinal);
        Assert.EndsWith("st-c1     NO_ROUTE; st-c2     NO_ROUTE", Offers(offers), StringComparison.Ordinal);
        Assert.Equal(Offers(offers), Offers(campaign.Shipping(Leader, Home)));
    }

    [Fact]
    public void C17_an_offer_for_chosen_goods_counts_them()
    {
        var campaign = At(Start(), Day);
        Assert.All(campaign.Shipping(Yard, Home, Of(("supplies", 61)))!, x => Assert.Equal(EconomyCodes.ShippingCapacity, x.Refusal));
        var offer = campaign.Shipping(Yard, Home, Of(("fuel", 60)))![0];
        Assert.Equal((Away, 10L, 345L, null), (offer.To, offer.Way!.Fuel, offer.Way.FuelLeft, offer.Refusal));
        At(Give(campaign, Yard, new SendCargo(Home, Away, Of(("fuel", 60)))), Day + 1);
        Assert.Equal(345, Stock(campaign, Home, "fuel"));
        // A page can ask for any number. The port has less than the way takes, and the answer must not turn round.
        var file = Sample();
        campaign = At(Start(file with { Economy = file.Economy! with { Stations = [.. file.Economy.Stations.Select(x => x.Id == Home.Value ? x with { Opening = Of(("fuel", 5)).Amounts } : x)] } }), Day);
        Assert.Equal(0, Stock(campaign, Home, "fuel"));
        Assert.True(campaign.Shipping(Yard, Home, Of(("fuel", long.MaxValue)))![0].Way!.FuelLeft < 0);
        Assert.All(campaign.Shipping(Yard, Home, Of())!, x => Assert.Equal(OrderCodes.Amount, x.Refusal));
    }

    [Fact]
    public void C18_only_the_sender_and_its_leader_may_ask()
    {
        var campaign = At(Start(), Day);
        Assert.All(new[] { Harbor, Fleet, "leader:gov-b", "ch-a0", "nobody" }, x => Assert.Null(campaign.Shipping(x, Home)));
        Assert.Null(campaign.Shipping(Yard, new("st-x")));
        Assert.Null(Start(SupplyTests.World(360)).Shipping(Yard, Home));
    }

    /// <summary>Without goods the code says what stops every cargo: a good that may still go is enough for none.</summary>
    [Fact]
    public void An_offer_without_goods_says_what_stops_every_cargo()
    {
        var campaign = At(Start(), Day);
        var goods = campaign.State.Stores.Rules.Goods;
        string? Code() => campaign.Shipping(Yard, Home)![0].Refusal;
        foreach (var good in goods.Where(x => x != "supplies")) Give(campaign, Yard, new SetReserve(Home, good, good == "fuel" ? 405 : 5000));
        At(campaign, Day + 1);
        Assert.Null(Code());
        At(Give(campaign, Yard, new SetReserve(Home, "supplies", 5000)), Day + 2);
        Assert.Equal(EconomyCodes.CargoReserve, Code());
        At(Give(campaign, Yard, new SetReserve(Home, "fuel", 406)), Day + 3);
        Assert.Equal(OrderCodes.FuelReserve, Code());
    }

    [Fact]
    public void The_nearest_port_comes_first()
    {
        var file = Sample();
        file = file with { Routes = [.. file.Routes.Select(x => (x.From, x.To) == ("st-a1", "st-a2") ? x with { DistanceNm = 700 } : x)] };
        Assert.Equal(["st-b1", "st-a2"], Start(file).Shipping(Yard, Home)!.Select(x => x.To.Value).Where(x => x is "st-a2" or "st-b1"));
    }

    /// <summary>At a vacant post nobody has heard anything. The leader acts for it, and is offered what she may order.</summary>
    [Fact]
    public void The_leader_is_answered_for_a_vacant_post()
    {
        var file = Sample();
        var campaign = Start(file with { Posts = [.. file.Posts.Select(x => x.Id == Yard ? x with { Holder = null } : x)] });
        Assert.Null(campaign.Shipping(Yard, Home));
        Assert.Null(campaign.Shipping(Leader, Home)![0].Refusal);
    }

    /// <summary>An order that is given in the last minute of a day acts on the next one, and an offer counts with that.</summary>
    [Fact]
    public void An_offer_is_for_the_minute_in_which_the_order_acts()
    {
        var campaign = At(Give(At(Start(), Day), Yard, Send(20)), 2 * Day - 2);
        Assert.Equal(EconomyCodes.ShippingBusy, campaign.Shipping(Yard, Home)![0].Refusal);
        Assert.Null(At(campaign, 2 * Day - 1).Shipping(Yard, Home)![0].Refusal);
    }

    /// <summary>At any moment an offer has the code of the check, for the station and for the leader wherever she is.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void An_offer_and_the_check_of_the_order_agree(int delay)
    {
        var random = new Random(delay);
        var codes = new HashSet<string>();
        for (var trial = 0; trial < 12; trial++)
        {
            var campaign = Start(Sample(delay, trial % 2 == 0 ? "st-a1" : "st-a2"));
            for (var round = 0; round < 25; round++)
            {
                At(campaign, campaign.Now.Minutes + random.Next(1, 700));
                foreach (var goods in new[] { Of(("supplies", random.Next(1, 70))), Of(("fuel", random.Next(1, 70))), Of(("tea", 1)) })
                    foreach (var (office, leader) in new[] { (Yard, (string?)null), (Leader, Leader) })
                        foreach (var offer in campaign.Shipping(office, Home, goods)!)
                        {
                            Assert.Equal(campaign.Preview(new Order(Yard, 99, new SendCargo(Home, offer.To, goods)) { InstructedBy = leader }), offer.Refusal);
                            codes.Add(offer.Refusal ?? "");
                        }
                Give(campaign, Yard, random.Next(3) == 0 ? new SetReserve(Home, random.Next(2) == 0 ? "fuel" : "supplies", random.Next(450)) : Send(random.Next(1, 50)));
            }
        }
        Assert.Superset(new HashSet<string> { "", EconomyCodes.ShippingCapacity, EconomyCodes.ShippingBusy, EconomyCodes.CargoReserve, OrderCodes.FuelReserve, EconomyCodes.UnknownGood }, codes);
    }

    [Fact]
    public void C2_all_sailings_of_a_day_share_the_capacity()
    {
        var campaign = At(Start(ThreePorts()), Day);
        Assert.Equal(EconomyCodes.ShippingCapacity, campaign.Preview(Send(61)));
        Assert.Equal(EconomyCodes.ShippingCapacity, campaign.Preview(new SendCargo(Home, Away, Of(("supplies", 40), ("steel", 21)))));
        Assert.Null(campaign.Preview(new SendCargo(Home, Away, Of(("supplies", 40), ("steel", 20)))));
        // Two orders of one minute for two ports both act.
        Give(campaign, Yard, Send(40));
        Give(campaign, Yard, Send(21, Third));
        At(campaign, Day + 1);
        Assert.Equal((EconomyCodes.ShippingCapacity, 1), (Refusal(campaign), campaign.State.Stores.Cargo.Count));
        At(Give(campaign, Yard, Send(20, Third)), Day + 2);
        Assert.Equal(2, campaign.State.Stores.Cargo.Count);
        Assert.Equal(EconomyCodes.ShippingCapacity, campaign.Preview(Send(1, Third)));
    }

    [Fact]
    public void C3_the_reserve_stays()
    {
        var campaign = At(Give(Start(), Yard, new SetReserve(Home, "supplies", 70)), Day);
        Assert.Equal(EconomyCodes.CargoReserve, campaign.Preview(Send(56)));
        Assert.Null(campaign.Preview(Send(55)));
        // The fuel for the way comes first, and what is left above the reserve may go as cargo.
        campaign = At(Give(Start(), Yard, new SetReserve(Home, "fuel", 390)), 1);
        SendCargo Fuel(long amount) => new(Home, Away, Of(("fuel", amount)));
        Assert.Equal((EconomyCodes.CargoReserve, null), (campaign.Preview(Fuel(21)), campaign.Preview(Fuel(20))));
        At(Give(campaign, Yard, new SetReserve(Home, "fuel", 411)), 2);
        Assert.Equal(OrderCodes.FuelReserve, campaign.Preview(Send(5)));
    }

    [Fact]
    public void C4_one_sailing_a_day_to_each_port()
    {
        var campaign = At(Give(At(Start(), Day), Yard, Send(20)), 1500);
        At(Give(campaign, Yard, Send(20)), 1501);
        Assert.Equal((EconomyCodes.ShippingBusy, 1), (Refusal(campaign), campaign.State.Stores.Cargo.Count));
        At(campaign, 2 * Day - 2);
        Assert.Equal(EconomyCodes.ShippingBusy, campaign.Preview(Send(20)));
        // An order that is given in the last minute acts on the next day.
        Assert.Null(At(campaign, 2 * Day - 1).Preview(Send(20)));
        At(Give(At(campaign, 2 * Day), Yard, Send(20)), 2 * Day + 1);
        Assert.Equal(2, campaign.State.Stores.Cargo.Count);
    }

    [Fact]
    public void C5_each_hears_when_the_news_arrive()
    {
        var campaign = At(Give(At(Start(), Day), Yard, Send(60)), Day + 1);
        CargoReading[] coming = [new(Home, Of(("supplies", 60)), new(3241))];
        Assert.Equal(coming, campaign.Read(Leader, Away)!.Incoming);
        Assert.Equal((21, 12), (Short(campaign, Leader), Short(campaign, Harbor)));
        At(campaign, 1800);
        Assert.Empty(campaign.Read(Harbor, Away)!.Incoming);
        Assert.Equal(12, Short(campaign, Harbor));
        At(campaign, 1801);
        Assert.Equal(coming, campaign.Read(Harbor, Away)!.Incoming);
        Assert.Equal(21, Short(campaign, Harbor));
        At(campaign, 3241);
        Assert.Empty(campaign.Read(Harbor, Away)!.Incoming);
        Assert.Equal(126, campaign.Read(Harbor, Away)!.Goods.Single(x => x.Good == "supplies").Stock);
        // For her it is due and not yet there, and that changes nothing in what she expects.
        Assert.Equal(coming, At(campaign, 3600).Read(Leader, Away)!.Incoming);
        Assert.Equal(21, Short(campaign, Leader));
        Assert.DoesNotContain(campaign.Reports(Leader), x => x.Kind == EventKind.CargoArrived);
        var arrived = Assert.Single(At(campaign, 3601).Reports(Leader), x => x.Kind == EventKind.CargoArrived);
        Assert.Equal((3241, 3601, Of(("supplies", 60)), Of(("supplies", 126))), (arrived.Time.Minutes, arrived.Told.Minutes, arrived.Facts.Goods!, arrived.Facts.Left!));
        var reading = campaign.Read(Leader, Away)!;
        Assert.Empty(reading.Incoming);
        Assert.Equal((126, 2), (reading.Goods.Single(x => x.Good == "supplies").Stock, reading.Goods.Single(x => x.Good == "supplies").Day));
        Assert.Equal(21, Short(campaign, Leader));
        // What a station holds is for the leader's office. The port reads its own stock in its reading.
        Assert.All(campaign.Reports(Harbor), x => Assert.Null(x.Facts.Left));
    }

    [Fact]
    public void C6_it_sails_to_another_government_too() => Assert.Null(At(Start(), Day).Preview(Send(5, new("st-b1"))));

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void C7_reloads_at_sea_change_nothing(int delay)
    {
        var scenario = Scenario.From(Sample(delay, "st-a2"));
        var (whole, reloaded) = (Campaign.Start(scenario, 7), Campaign.Start(scenario, 7));
        for (var minute = 700L; minute < 12 * Day; minute += 700)
        {
            foreach (var campaign in new[] { whole, reloaded })
                if (campaign.Preview(Send(9), Yard) is null) Give(campaign, Yard, Send(9));
            At(whole, minute);
            reloaded = Campaign.Load(scenario, At(reloaded, minute).Save());
            Assert.Equal(whole.Checksum(), reloaded.Checksum());
            foreach (var office in new[] { Leader, Harbor })
            {
                Assert.Equal(whole.Read(office, Away)!.Incoming, reloaded.Read(office, Away)!.Incoming);
                Assert.Equal(whole.ShortDays(office, Away)!, reloaded.ShortDays(office, Away)!);
            }
        }
        Assert.InRange(whole.State.Events.All.Count(x => x.Kind == EventKind.CargoArrived), 5, 12);
    }

    // The rules

    public static TheoryData<string, SendCargo> Refusals => new()
    {
        { EconomyCodes.NoShipping, new(new("st-a3"), Home, Of(("supplies", 1))) },
        { OrderCodes.AlreadyThere, Send(5, Home) },
        { OrderCodes.NoRoute, Send(1, new("st-a4")) },
        { OrderCodes.UnknownStation, Send(5, new("st-x")) },
        { OrderCodes.UnknownStation, new(new("st-x"), Away, Of(("supplies", 1))) },
        { EconomyCodes.UnknownGood, new(Home, Away, Of(("supplies", 1), ("tea", 1))) },
        { OrderCodes.Amount, Send(0) },
        { OrderCodes.Amount, Send(-1) },
        { OrderCodes.Amount, new(Home, Away, Of()) },
        { EconomyCodes.ShippingCapacity, new(Home, Away, Of(("supplies", long.MaxValue), ("steel", long.MaxValue))) },
        { EconomyCodes.CargoReserve, new(Home, Away, Of(("steel", 41))) }
    };

    /// <summary>The check before an order says the same as the order, alone and on the leader's word.</summary>
    [Theory]
    [MemberData(nameof(Refusals))]
    public void Every_refusal_comes_in_the_check_and_in_the_order(string code, SendCargo send)
    {
        // No route reaches the last port.
        var file = ThreePorts();
        file = file with
        {
            Stations = [.. file.Stations, new("st-a4", "gov-a")],
            Posts = [.. file.Posts, new("po-a4", Post.StationKind, "st-a4", null)],
            Economy = file.Economy! with { Stations = [.. file.Economy.Stations.Select(x => x.Id == "st-a3" ? x with { ShippingPerDay = 0 } : x), new("st-a4", "port")] }
        };
        var office = send.From.Value switch { "st-a2" => Harbor, "st-a3" => "po-a3", _ => Yard };
        foreach (var instructed in new[] { null, Leader })
        {
            var campaign = Start(file);
            Assert.Equal(code, campaign.Preview(new Order(office, 1, send) { InstructedBy = instructed }));
            At(Give(campaign, office, send, instructed), 1);
            Assert.Equal((code, 0), (Refusal(campaign), campaign.State.Stores.Cargo.Count));
        }
    }

    [Fact]
    public void Only_the_office_of_the_station_sends()
    {
        var campaign = Start();
        Assert.All(new[] { Harbor, Fleet, Leader, "po-b1" }, office => Assert.Equal(OrderCodes.NotAuthorized, campaign.Preview(Send(5), office)));
        Assert.Null(campaign.Preview(Send(5), Yard));
        Assert.Equal(OrderCodes.Text, campaign.Submit(new(Yard, 1, new SendCargo(Home, Away, null!))).Rejection);
        // Each is refused on the record too, whatever kind of office gave it.
        string[] others = [Harbor, Fleet, Leader, "ch-a1"];
        foreach (var office in others)
        {
            Assert.Equal(OrderCodes.NotAuthorized, campaign.Preview(new Order(office, 1, Send(5))));
            Give(campaign, office, Send(5));
        }
        At(campaign, 1);
        Assert.Equal(others.Order(), campaign.View().Log.OfType<OrderRefused>().Where(x => x.Code == OrderCodes.NotAuthorized).Select(x => x.Order.Issuer).Order());
    }

    /// <summary>Without a plan for shipping a station sends nothing, and older files stay as they are.</summary>
    [Fact]
    public void A_world_without_merchant_ships_sends_nothing()
    {
        Assert.Equal(EconomyCodes.NoShipping, Start(SupplyTests.World()).Preview(Send(1)));
        Assert.Equal(EconomyCodes.NoShipping, Start(VoyageTests.TwoFleets()).Preview(Send(1)));
    }

    [Theory]
    [InlineData(-1, 8, 40)]
    [InlineData(1_000_001, 8, 40)]
    [InlineData(5, 0, 40)]
    [InlineData(5, 8, 0)]
    [InlineData(5, null, 40)]
    public void A_file_with_impossible_shipping_is_refused(long perDay, int? speed, int burn)
    {
        var file = Shipping(SupplyTests.World(), perDay);
        file = file with { Economy = file.Economy! with { Plan = file.Economy.Plan with { Shipping = speed is { } knots ? new(knots, burn) : null } } };
        Assert.ThrowsAny<InvalidDataException>(() => Start(file));
    }

    /// <summary>12 of fuel for the ship and 10 for the cargo, and there is enough for one of them.</summary>
    [Fact]
    public void A_warship_takes_her_fuel_before_the_cargo()
    {
        var file = Sample();
        var campaign = Start(file with { Economy = file.Economy! with { Stations = [.. file.Economy.Stations.Select(x => x.Id == "st-a1" ? x with { Opening = new Dictionary<string, long> { ["fuel"] = 75 } } : x)] } });
        Give(campaign, Yard, Send(5));
        Give(campaign, Fleet, new DispatchEscort(new("sh-a1"), Away));
        At(campaign, 1);
        Assert.Equal((OrderCodes.FuelReserve, 63), (Refusal(campaign), Stock(campaign, Home, "fuel")));
        Assert.Null(campaign.View().Escorts.Single(x => x.Id.Value == "sh-a1").Station);
    }

    /// <summary>The way takes 1,800 minutes, so what leaves at 1,080 lands in the minute in which day 2 closes, and counts for that day.</summary>
    [Fact]
    public void In_the_minute_of_the_close_cargo_lands_first_and_leaves_last()
    {
        var campaign = At(Give(At(Start(), 1079), Yard, Send(20)), 2 * Day - 1);
        Give(campaign, Yard, Send(7));
        At(campaign, 2 * Day);
        Assert.Equal(80 - 14 + 20, campaign.State.Daybook.Closings[^1].Stock[Away]["supplies"]);
        Assert.Equal(120 - 20 + 10, campaign.State.Daybook.Closings[^1].Stock[Home]["supplies"]);
        Assert.Equal(120 - 20 + 10 - 7, Stock(campaign, Home, "supplies"));
        Assert.Equal((1, 1), (campaign.State.Stores.Cargo.Count, campaign.State.Stores.Sent.Count));
    }

    /// <summary>Nothing is made or used here, so stocks, cargo at sea and burnt fuel always add up to the start.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void Nothing_is_lost(int seed)
    {
        var file = ThreePorts();
        var none = new Dictionary<string, long>();
        file = file with
        {
            // The burnt fuel is counted from the record, so nothing of it may be cut.
            HistoryDays = 3650,
            Routes = [.. file.Routes.Where(x => x.To != "st-a3"), new("st-a1", "st-a3", 77), new("st-a3", "st-a2", 13)],
            Economy = file.Economy! with
            {
                Plan = file.Economy.Plan with { Classes = [.. file.Economy.Plan.Classes.Select(x => x with { Makes = none, Uses = none, WorksPerDay = 0, Opening = new Dictionary<string, long> { ["fuel"] = 700, ["steel"] = 90, ["supplies"] = 200 } })] },
                Stations = [.. file.Economy.Stations.Select(x => x with { Makes = null, WorksPerDay = null })]
            }
        };
        var campaign = Start(file);
        var start = Total();
        var random = new Random(seed);
        var sailed = 0;
        for (var round = 0; round < 400; round++)
        {
            var (from, office) = random.GetItems([(Home, Yard), (Away, Harbor), (Third, "po-a3")], 1)[0];
            var send = new SendCargo(from, random.GetItems([Home, Away, Third], 1)[0], Of(("fuel", random.Next(1, 30)), ("supplies", random.Next(1, 30)), ("steel", random.Next(1, 9))));
            var expected = campaign.Preview(send);
            var before = campaign.State.Stores.Cargo.Count;
            var next = campaign.Now.Minutes + 1;
            var due = campaign.State.Stores.Cargo.Values.Count(x => x.Voyage!.Arrives.Minutes == next);
            At(Give(campaign, office, send), next);
            Assert.Equal(before - due + (expected is null ? 1 : 0), campaign.State.Stores.Cargo.Count);
            if (expected is null) sailed++;
            Assert.Equal(start, Total());
            At(campaign, next + random.Next(500));
            Assert.Equal(start, Total());
            Assert.All(campaign.State.Stores.Sent.GroupBy(x => x.Key.From), x => Assert.InRange(x.Sum(y => y.Value.Amount), 1, 60));
        }
        Assert.InRange(sailed, 40, 400);

        string Total()
        {
            var stores = campaign.State.Stores;
            return string.Join(' ', stores.Rules.Goods.Select(good => $"{good} {stores.Stations.Values.Sum(x => x.Stock[good]) + stores.Cargo.Values.Sum(x => x.Goods.Amounts.GetValueOrDefault(good))
                + (good == stores.ShipGood ? campaign.State.Events.All.Sum(x => x.Facts.Fuel ?? 0) : 0)}"));
        }
    }

    // Who knows

    /// <summary>Pairs of random plays of which one has a sailing more. As long as neither the leader nor the port has heard of it, nothing that they can ask tells of it.</summary>
    [Fact]
    public void An_unheard_sailing_shows_nowhere()
    {
        var hidden = 0;
        for (var seed = 0; seed < 80; seed++)
        {
            var random = new Random(seed);
            var delay = seed % 2 == 0 ? 360 : 1440;
            var file = Sample(delay, "st-a2");
            var (one, two) = (Start(file), Start(file));
            var minute = 0L;
            for (var round = 0; round < random.Next(1, 9); round++)
            {
                minute += random.Next(1, 2000);
                Command command = random.Next(4) switch { 0 => new SetReserve(Home, "supplies", random.Next(40)), 1 => new DispatchEscort(new("sh-a1"), Away), _ => Send(random.Next(1, 40)) };
                foreach (var campaign in new[] { one, two }) Give(At(campaign, minute), command is DispatchEscort ? Fleet : Yard, command);
            }
            minute += random.Next(1, 3000);
            foreach (var campaign in new[] { one, two }) At(campaign, minute);
            if (two.Preview(Send(5), Yard) is not null) continue;
            Give(two, Yard, Send(5));
            for (var ask = minute + 1; ask <= minute + delay; ask += random.Next(1, delay / 3))
            {
                At(one, ask);
                At(two, ask);
                Assert.Equal(Asked(one), Asked(two));
                if (one.Checksum() != two.Checksum()) hidden++;
            }
            Assert.NotEqual(Asked(At(one, minute + delay + 1)), Asked(At(two, minute + delay + 1)));
        }
        Assert.InRange(hidden, 100, int.MaxValue);

        static string Asked(Campaign campaign)
        {
            var text = new StringBuilder();
            foreach (var (office, station) in new[] { (Leader, Home), (Leader, Away), (Harbor, Away) })
            {
                var reading = campaign.Read(office, station)!;
                text.Append(reading.ShippingUsed).AppendJoin('|', reading.Goods).AppendJoin('|', reading.Troubles).AppendJoin('|', reading.Incoming).AppendJoin('|', campaign.ShortDays(office, station)!);
            }
            text.AppendJoin('|', (campaign.Shipping(Leader, Home) ?? []).Concat(campaign.Shipping(Leader, Home, Of(("supplies", 30)))!).Select(x => $"{x.To} {x.Way} {x.Refusal}"));
            foreach (var amount in new[] { 1, 30, 60 }) text.Append(campaign.Preview(new Order(Yard, 99, Send(amount)) { InstructedBy = Leader })).Append('|');
            foreach (var office in new[] { Leader, Harbor }) text.AppendJoin('|', campaign.Reports(office).Select(x => $"{x.Kind} {x.Told.Minutes} {x.Facts}"));
            return text.ToString();
        }
    }

    /// <summary>What an office expects is what comes, once it has heard of all that sailed.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void The_day_that_is_told_stays_the_same_from_the_news_of_the_sailing_on(int delay)
    {
        var campaign = At(Give(At(Start(Sample(delay)), Day), Yard, Send(60)), Day + 1 + delay);
        for (var minute = campaign.Now.Minutes; minute < 18 * Day; minute += 111)
        {
            At(campaign, minute);
            Assert.Equal((minute, 21, 21), (minute, Short(campaign, Leader), Short(campaign, Harbor)));
        }
    }

    /// <summary>Without cargo the port is short on day 12. This one lands in the minute in which that day closes, and counts for it.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void Cargo_that_lands_at_the_close_is_in_time(int delay)
    {
        var campaign = At(Give(At(Start(Sample(delay)), 12 * Day - 1801), Yard, Send(60)), 12 * Day - 1800 + delay);
        for (var minute = campaign.Now.Minutes; minute < 15 * Day; minute += 60)
            Assert.Equal((minute, 21, 21), (minute, Short(At(campaign, minute), Leader), Short(campaign, Harbor)));
    }

    /// <summary>
    /// Random sailings, some of which land in the minute of a close. Once an office has heard of all of them, each good runs short on
    /// the day that it was told.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void The_days_that_are_told_come_true(int delay)
    {
        const int days = 45;
        var (landedAtClose, asked) = (0, 0);
        for (var seed = 0; seed < 25; seed++)
        {
            var random = new Random(seed);
            var miles = random.Next(20, 700);
            var way = (miles * 60L + 7) / 8;
            var file = Sample(delay, random.Next(2) == 0 ? "st-a1" : "st-a2");
            var scenario = Scenario.From(file with { Routes = [.. file.Routes.Select(x => x with { DistanceNm = miles })] });
            var (campaign, truth) = (Campaign.Start(scenario, 7), Campaign.Start(scenario, 7));
            var minute = 0L;
            for (var round = 0; round < 4; round++)
            {
                minute += random.Next(1, 1500);
                // One that lands in the first minute of a day.
                if (random.Next(2) == 0) minute = ((minute + way) / Day + 1) * Day - way - 1;
                foreach (var play in new[] { campaign, truth })
                    Give(At(play, minute), Yard, new SendCargo(Home, Away, Of(("supplies", 5 + round), ("fuel", 3))));
            }
            minute += delay + 1;
            At(campaign, minute);
            landedAtClose += campaign.State.Events.All.Count(x => x.Kind == EventKind.CargoSailed && x.Facts.Planned!.Value.Minutes % Day == 0);
            var first = new Dictionary<(string Office, StationId Station, string Good), long>();
            var stations = new[] { (Leader, Home), (Leader, Away), (Yard, Home), (Harbor, Away) };
            var from = stations.ToDictionary(x => x, x => campaign.Read(x.Item1, x.Item2)!.Day!.Value);
            foreach (var (office, station) in stations)
                foreach (var trouble in campaign.Read(office, station)!.Troubles.Where(x => x.Code == EconomyCodes.Short)) first.Add((office, station, trouble.Good), trouble.Since);
            var closings = truth.State.Stores.Day;
            for (var day = 1L; day <= days; day++)
            {
                // Closed days before now are those of the record.
                if (day > closings) At(truth, day * Day);
                foreach (var pair in stations.Where(x => day > from[x]))
                    foreach (var trouble in truth.State.Daybook.Troubles.Where(x => x.Station == pair.Item2.Value && x.Code == EconomyCodes.Short && x.Since == day))
                        first.TryAdd((pair.Item1, pair.Item2, trouble.Good), day);
            }
            foreach (var (office, station) in stations)
            {
                Assert.Equal(first.Where(x => x.Key.Office == office && x.Key.Station == station).Select(x => (x.Key.Good, x.Value)).Order(),
                    campaign.ShortDays(office, station)!.Where(x => x.Day <= days).Select(x => (x.Good, x.Day)).Order());
                asked++;
            }
        }
        Assert.Equal(100, asked);
        Assert.InRange(landedAtClose, 10, 100);
    }

    /// <summary>The way takes 60 minutes and the news 360. Who has seen the landing knows that something sailed on this day.</summary>
    [Fact]
    public void A_landing_tells_of_its_sailing()
    {
        var file = Sample(360, "st-a2");
        var campaign = Start(file with { Routes = [.. file.Routes.Select(x => x with { DistanceNm = 8 })] });
        string? Check(long amount) => campaign.Preview(new Order(Yard, 99, Send(amount)) { InstructedBy = Leader });
        At(Give(At(campaign, 1500), Yard, Send(50)), 1560);
        Assert.Null(Check(20));
        At(campaign, 1561);
        Assert.Equal((EconomyCodes.ShippingCapacity, EconomyCodes.ShippingBusy), (Check(20), Check(5)));
        Assert.Null(At(campaign, 2 * Day).Preview(new Order(Yard, 99, Send(20)) { InstructedBy = Leader }));
    }

    [Fact]
    public void The_check_counts_cargo_that_lands_in_the_minute_of_the_order()
    {
        var campaign = At(Give(Start(), Yard, new SendCargo(Home, Away, Of(("steel", 5)))), 1799);
        var back = new SendCargo(Away, Home, Of(("steel", 5)));
        Assert.Equal(EconomyCodes.CargoReserve, campaign.Preview(back));
        Assert.Null(At(campaign, 1800).Preview(back));
        At(Give(campaign, Harbor, back), 1801);
        Assert.Equal((0L, 1), (Stock(campaign, Away, "steel"), campaign.State.Stores.Cargo.Count));
    }

    private static ScenarioV2 LeaderAboard(int delay = 360)
    {
        var file = Sample(delay);
        return file with
        {
            Fixture = null,
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = null, Escort = "sh-a4", Abilities = new(10, 10, 10) } : x.Escort == "sh-a4" ? x with { Escort = "sh-a2" } : x)]
        };
    }

    /// <summary>The cargo lands in the minute in which day 2 closes. The leader sees that and leaves, so for her the stock is the one before the close.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void Whoever_leaves_after_a_landing_at_the_close_reads_the_day_before(int delay)
    {
        var campaign = At(Give(At(Start(LeaderAboard(delay)), 1079), Yard, Send(20)), 2 * Day);
        At(Give(campaign, Fleet, new DispatchEscort(new("sh-a4"), Home)), 2 * Day + 1);
        (long, long?) Supplies() => campaign.Read(Leader, Away)!.Goods.Where(x => x.Good == "supplies").Select(x => (x.Stock, x.Day)).Single();
        Assert.Equal((93, 1), Supplies());
        At(campaign, 2 * Day + delay - 1);
        Assert.Equal((93, 1), Supplies());
        At(campaign, 2 * Day + delay);
        Assert.Equal((86, 2), Supplies());
    }

    /// <summary>The leader saw the cargo sail, and enters the port after it landed and before the news of that reach her.</summary>
    [Fact]
    public void Whoever_comes_into_the_port_sees_the_cargo_ashore()
    {
        var campaign = Start(LeaderAboard());
        Give(campaign, Fleet, new DispatchEscort(new("sh-a4"), Home));
        Give(At(campaign, 1440), Yard, Send(60));
        Give(At(campaign, 2099), Fleet, new DispatchEscort(new("sh-a4"), Away));
        Assert.Single(At(campaign, 3270).Read(Leader, Away)!.Incoming);
        var reading = At(campaign, 3300).Read(Leader, Away)!;
        Assert.True(reading.IsPresent);
        Assert.Empty(reading.Incoming);
        Assert.Equal((126, 21), (reading.Goods.Single(x => x.Good == "supplies").Stock, Short(campaign, Leader)));
    }

    // Saves

    /// <summary>One cargo has landed, one is at sea since yesterday and one since today.</summary>
    internal static Campaign Busy(Scenario scenario)
    {
        var campaign = Campaign.Start(scenario, 7);
        foreach (var (minute, good) in new[] { (100, "fuel"), (Day + 1400, "ore"), (2 * Day + 5, "ore") })
            Give(At(campaign, minute), Yard, new SendCargo(Home, Away, Of(("supplies", 4), (good, 3))));
        At(campaign, 2 * Day + 10);
        Assert.Equal((2, 1), (campaign.State.Stores.Cargo.Count, campaign.State.Stores.Sent.Count));
        return campaign;
    }

    private static readonly Scenario Stored = Scenario.From(Shipping(SupplyTests.World(360)));

    public static TheoryData<string, string, string?> Damages => new()
    {
        { "cargo/0", "from", "\"st-b1\"" }, { "cargo/0", "from", "\"st-x\"" }, { "cargo/0", "from", null }, { "cargo/0", "to", "\"st-b1\"" }, { "cargo/0", "to", "\"st-x\"" },
        { "cargo/0", "departed", "2842" }, { "cargo/0", "arrives", "2000" }, { "cargo/0", "arrives", "9000" }, { "cargo/0", "event", "1" }, { "cargo/0", "event", "999" },
        { "cargo/0", "goods", null }, { "cargo/0", "goods", "{}" }, { "cargo/0/goods", "ore", "4" }, { "cargo/0/goods", "ore", null }, { "cargo/0/goods", "tea", "1" }, { "cargo/0/goods", "ore", "-3" },
        { "cargo", "0", "null" }, { "", "cargo", null }, { "sent/0", "from", "\"st-a2\"" }, { "sent/0", "to", "\"st-x\"" }, { "sent/0", "to", null }, { "sent/0", "amount", "6" }, { "sent/0", "event", "1" },
        { "sent", "0", "null" }, { "", "sent", null }
    };

    [Theory]
    [MemberData(nameof(Damages))]
    public void A_damaged_save_is_refused(string path, string field, string? value) => Refused(state =>
    {
        var part = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Aggregate(state, (node, name) => int.TryParse(name, out var index) ? node[index]! : node[name]!);
        if (part is JsonArray list) list[int.Parse(field, System.Globalization.CultureInfo.InvariantCulture)] = JsonNode.Parse(value!);
        else if (value is null) Assert.True(part.AsObject().Remove(field));
        else part[field] = JsonNode.Parse(value);
    });

    /// <summary>What sailed and what landed stands in the record too, and has to agree with the way and with each other.</summary>
    [Theory]
    [InlineData("goods", "{}")]
    [InlineData("goods", null)]
    [InlineData("left", "{\"ore\":1}")]
    [InlineData("left", null)]
    [InlineData("from", "\"st-x\"")]
    [InlineData("from", "\"st-b1\"")]
    [InlineData("subject", "\"cargo:st-a1:st-a2:9\"")]
    [InlineData("fuel", "9")]
    public void A_damaged_record_is_refused(string field, string? value)
    {
        foreach (var isArrival in new[] { false, true })
            Refused(state =>
            {
                var facts = state["events"]!.AsArray().Select(x => x!["facts"]).OfType<JsonObject>().First(x => x["goods"] is not null && x["station"] is null != isArrival);
                if (value is null) Assert.True(facts.Remove(field)); else facts[field] = JsonNode.Parse(value);
            });
    }

    /// <summary>9 may leave in a day. The three places agree with each other, and not with that.</summary>
    [Fact]
    public void More_than_the_capacity_is_refused() => Refused(state =>
    {
        var sent = state["sent"]![0]!;
        sent["amount"] = 10;
        foreach (var goods in new[] { state["cargo"]!.AsArray().Single(x => (long)x!["event"]! == (long)sent["event"]!)!["goods"]!, state["events"]!.AsArray().Single(x => (long)x!["id"]! == (long)sent["event"]!)!["facts"]!["goods"]! })
            goods["ore"] = 6;
    });

    /// <summary>No cargo is needed for this one, only news on the way.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(7)]
    [InlineData(999)]
    public void News_of_an_event_that_is_not_there_are_refused(int item) => Refused(state => state["news"]![0]!["event"] = item);

    [Fact]
    public void Cargo_that_was_due_needs_its_landing() => Refused(state =>
        state["events"]!.AsArray().Single(x => (int)x!["kind"]! == (int)EventKind.CargoArrived)!["kind"] = (int)EventKind.HullFinished);

    /// <summary>
    /// The leader told the port to send, and saw the cargo land an hour later where she is. The office that receives it knew at
    /// once, because its holder is in the other port. So no news are on the way that would hold the sailing when midnight cuts its day.
    /// </summary>
    [Fact]
    public void What_a_sailing_left_is_known_after_its_day_was_cut()
    {
        var file = Sample(1440);
        file = file with
        {
            Fixture = null,
            Routes = [.. file.Routes.Select(x => x with { DistanceNm = 8 })],
            Posts = [.. file.Posts.Select(x => x.Id switch { "po-a1" => x with { Holder = "ch-a3" }, "po-a2" => x with { Holder = "ch-a2" }, _ => x })]
        };
        var campaign = Start(file);
        campaign.MostRecords = 0;
        Give(At(campaign, 2000), Harbor, new SendCargo(Away, Home, Of(("supplies", 5))), Leader);
        Assert.Equal(68, Left(At(campaign, 2061)));
        Assert.Equal(68, Left(At(campaign, 2 * Day - 1)));
        Assert.Equal(68, Left(At(campaign, 2 * Day + 10)));
        campaign = Campaign.Load(Scenario.From(file), campaign.Save());
        Assert.Equal(68, Left(campaign));

        static long Left(Campaign campaign) => campaign.Read(Leader, Away)!.Goods.Single(x => x.Good == "supplies").Stock;
    }

    /// <summary>The record, the cargo and the schedule agree on the hour, and not with the way.</summary>
    [Fact]
    public void Cargo_that_is_faster_than_its_way_is_refused() => Refused(state =>
    {
        var cargo = state["cargo"]![0]!;
        var sailed = state["events"]!.AsArray().Single(x => (long)x!["id"]! == (long)cargo["event"]!)!["facts"]!;
        var due = state["pending"]!.AsArray().Single(x => x!["cargo"] is { } name && (string)name! == (string)sailed["subject"]!)!;
        Assert.Equal((long)cargo["arrives"]!, (long)due["time"]!);
        var sooner = (long)due["time"]! - 1;
        sailed["planned"] = sooner;
        cargo["arrives"] = sooner;
        due["time"] = sooner;
    });

    /// <summary>More than there can be would break the sum when she thinks of an order.</summary>
    [Theory]
    [InlineData(1_000_000_000_000_000_001)]
    [InlineData(long.MaxValue)]
    public void Too_much_in_a_remembered_day_or_a_report_is_refused(long amount)
    {
        Refused(state => state["closings"]![0]!["stock"]![0]![1] = amount);
        foreach (var isArrival in new[] { false, true })
            Refused(state => state["events"]!.AsArray().Select(x => x!["facts"]).OfType<JsonObject>().First(x => x["left"] is not null && x["station"] is null != isArrival)["left"]!["supplies"] = amount);
    }

    [Fact]
    public void Cargo_needs_its_minute_in_the_schedule() => Refused(state =>
    {
        var pending = state["pending"]!.AsArray();
        Assert.True(pending.Remove(pending.First(x => x!["cargo"] is not null)));
    });

    private static void Refused(Action<JsonNode> damage)
    {
        var file = JsonNode.Parse(Busy(Stored).Save())!;
        _ = Campaign.Load(Stored, Encoding.UTF8.GetBytes(file.ToJsonString()));
        damage(file["state"]!);
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Stored, Encoding.UTF8.GetBytes(file.ToJsonString()))).Message);
    }
}
