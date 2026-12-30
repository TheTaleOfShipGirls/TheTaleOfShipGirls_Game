using System.Collections.Immutable;
using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>Standing shipments. The examples are C8 to C11 and C19 to C21 of docs/plans/cargo.md.</summary>
public class ShipmentTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", Harbor = "po-a2", Fleet = "po-af";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2"), Third = new("st-a3");

    private static Campaign Start(ScenarioV2 file) => Campaign.Start(Scenario.From(file), 7);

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

    private static ScenarioV2 With(ScenarioV2 file, params Shipment[] shipments) => file with { Economy = file.Economy! with { Shipments = shipments } };
    private static Shipment To(StationId to, long amount, string good = "supplies") => new(Home.Value, to.Value, good, amount);
    private static SetShipment Set(long amount, StationId? to = null, string good = "supplies") => new(Home, to ?? Away, good, amount);
    private static SendCargo Send(long supplies, StationId? to = null) => new(Home, to ?? Away, CargoTests.Of(("supplies", supplies)));
    private static long Stock(Campaign campaign, StationId station, string good) => campaign.State.Stores.Stations[station].Stock[good];
    private static long? Short(Campaign campaign, string office, StationId? station = null) => campaign.ShortDays(office, station ?? Away)!.SingleOrDefault(x => x.Good == "supplies")?.Day;

    /// <summary>Where to and how much, for each sailing that this minute began.</summary>
    private static string Sailed(Campaign campaign, long minute) => string.Join(" ", campaign.State.Events.All
        .Where(x => x.Kind == EventKind.CargoSailed && x.Time.Minutes == minute).Select(x => $"{x.Facts.To}: {x.Facts.Goods}"));

    // The worked examples

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void C8_a_shipment_sails_in_the_minute_of_each_close(int delay)
    {
        // An order given in the last minute of a day acts in the first of the next, before the shipments sail.
        var campaign = At(Give(At(Start(CargoTests.Sample(delay)), Day - 1), Yard, Set(5)), Day);
        Assert.Equal("st-a2: 5 supplies", Sailed(campaign, Day));
        Assert.Equal(EconomyCodes.ShippingBusy, campaign.Preview(Send(5)));
        for (var day = 2; day < 6; day++) Assert.Equal("st-a2: 5 supplies", Sailed(At(campaign, day * Day), day * Day));
        At(Give(campaign, Yard, Set(0)), 9 * Day);
        Assert.Equal(5, campaign.State.Events.All.Count(x => x.Kind == EventKind.CargoSailed));
        Assert.Empty(campaign.State.Stores.Shipments);
        Assert.All(campaign.Reports(Yard).Where(x => x.Kind == EventKind.CargoSailed), x => Assert.Equal(Reasons.Shipment, x.Reason));
    }

    [Fact]
    public void C9_it_sends_what_there_is()
    {
        var file = With(CargoTests.Sample(), To(Away, 5));
        var stock = Stock(At(Start(With(file)), Day), Home, "supplies");
        Assert.Equal("st-a2: 3 supplies", Sailed(At(Give(Start(file), Yard, new SetReserve(Home, "supplies", stock - 3)), Day), Day));
        foreach (var (good, spare) in new[] { ("supplies", 0), ("fuel", 9) })
        {
            var kept = Stock(At(Start(With(file)), Day), Home, good) - spare;
            var campaign = At(Give(Start(file), Yard, new SetReserve(Home, good, kept)), Day);
            Assert.Equal("", Sailed(campaign, Day));
            Assert.Empty(campaign.Reports(Yard));
            Assert.Empty(campaign.State.Stores.Sent);
        }
        Assert.NotEqual("", Sailed(At(Give(Start(file), Yard, new SetReserve(Home, "fuel", Stock(At(Start(With(file)), Day), Home, "fuel") - 10)), Day), Day));
    }

    [Theory]
    [InlineData(30, "st-a2: 40 supplies st-a3: 20 supplies")]
    [InlineData(75, "st-a2: 40 supplies st-a3: 10 supplies")]
    [InlineData(90, "st-a2: 35 supplies")]
    public void C10_the_first_in_the_list_has_the_first_turn(long reserve, string sailed)
    {
        var file = With(CargoTests.ThreePorts(), To(Away, 40), To(Third, 40));
        Assert.Equal(125, Stock(At(Start(With(file)), Day), Home, "supplies"));
        Assert.Equal(sailed, Sailed(At(Give(Start(file), Yard, new SetReserve(Home, "supplies", reserve)), Day), Day));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void C11_a_world_keeps_going_for_a_year(bool ships)
    {
        var file = CargoTests.Sample();
        file = With(file with
        {
            Economy = file.Economy! with { Stations = [.. file.Economy.Stations.Select(x => x.Id != Home.Value ? x : x with { Makes = new Dictionary<string, long>(x.Makes ?? new Dictionary<string, long>()) { ["supplies"] = 18, ["fuel"] = 15 } })] }
        }, ships ? [To(Away, 7)] : []);
        var campaign = Start(file);
        var isShort = false;
        for (var day = 1; day <= 365; day++) isShort |= At(campaign, day * Day).State.Daybook.Troubles.Any(x => x is { Station: "st-a2", Good: "supplies", Code: EconomyCodes.Short });
        Assert.Equal(!ships, isShort);
        // And both that ask are told so on the first day.
        campaign = Start(file);
        Assert.Equal((!ships, !ships), (Short(campaign, Leader) is not null, Short(campaign, Harbor) is not null));
    }

    /// <summary>The leader is in the port.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void C19_a_reading_says_why_nothing_sailed(int delay)
    {
        var campaign = At(Give(Start(With(CargoTests.Sample(delay, "st-a2"), To(Away, 5))), Yard, new SetReserve(Home, "fuel", 5000)), Day - 1);
        Assert.Empty(campaign.Read(Yard, Home)!.Unsent);
        UnsentReading expected = new(Away, "supplies", 1, OrderCodes.FuelReserve, 5, 0);
        Assert.Equal([expected], At(campaign, Day).Read(Yard, Home)!.Unsent);
        Assert.DoesNotContain(campaign.State.Events.All, x => x.Time.Minutes == Day);
        if (delay > 0) Assert.Empty(At(campaign, Day + delay - 1).Read(Leader, Home)!.Unsent);
        Assert.Equal([expected], At(campaign, Day + delay).Read(Leader, Home)!.Unsent);
        // The next night takes its place, for each of them when they hear of it.
        At(campaign, 2 * Day);
        Assert.Equal([expected with { Day = 2 }], campaign.Read(Yard, Home)!.Unsent);
        Assert.Equal(delay is 0 ? 2 : 1, Assert.Single(campaign.Read(Leader, Home)!.Unsent).Day);
        // The receiving port sees the shipment and never why it does not come.
        Assert.All(new[] { Harbor, Leader }, x => Assert.Equal((1, 0), (campaign.Read(x, Away)!.Shipments.Count, campaign.Read(x, Away)!.Unsent.Count)));
        Assert.Null(campaign.Read(Harbor, Home));
    }

    [Fact]
    public void C20_each_good_has_a_reason_of_its_own()
    {
        var campaign = At(Give(Start(With(CargoTests.Sample(), To(Away, 5), To(Away, 5, "steel"))), Yard, new SetReserve(Home, "steel", 5000)), Day);
        Assert.Equal("st-a2: 5 supplies", Sailed(campaign, Day));
        Assert.Equal([new(Away, "steel", 1, EconomyCodes.CargoReserve, 5, 0)], campaign.Read(Yard, Home)!.Unsent);
        // Once the shipment has ended there is nothing left to explain.
        Assert.Empty(At(Give(campaign, Yard, Set(0, good: "steel")), Day + 1).Read(Yard, Home)!.Unsent);
    }

    /// <summary>A reason that the leader misses before its time would tell her that the yard has ended the shipment.</summary>
    [Fact]
    public void She_reads_the_reason_until_she_hears_that_the_shipment_has_ended()
    {
        var campaign = At(Give(Start(With(CargoTests.Sample(360, "st-a2"), To(Away, 5, "steel"))), Yard, new SetReserve(Home, "steel", 5000)), Day + 400);
        At(Give(campaign, Yard, Set(0, good: "steel")), Day + 401);
        Assert.Empty(campaign.Read(Yard, Home)!.Unsent);
        Assert.Single(At(campaign, Day + 760).Read(Leader, Home)!.Unsent);
        Assert.Empty(At(campaign, Day + 761).Read(Leader, Home)!.Unsent);
    }

    /// <summary>Orders come before shipments in the minute of the close, and may leave them neither room nor fuel.</summary>
    [Theory]
    [InlineData(60, 0, EconomyCodes.ShippingCapacity)]
    [InlineData(7, 390, EconomyCodes.ShippingBusy)]
    public void An_order_of_that_minute_can_leave_a_shipment_behind(long sent, long kept, string code)
    {
        var world = With(CargoTests.Sample(), To(Away, 5));
        var campaign = At(Give(Start(world), Yard, new SetReserve(Home, "fuel", kept)), Day - 1);
        var spare = Stock(At(Start(With(CargoTests.Sample())), Day), Home, "fuel") - kept;
        At(Give(campaign, Yard, new SetReserve(Home, "fuel", kept == 0 ? 0 : kept + spare - 10)), Day - 1);
        At(Give(campaign, Yard, Send(sent)), Day);
        Assert.Equal($"st-a2: {sent} supplies", Sailed(campaign, Day));
        Assert.Equal([new(Away, "supplies", 1, code, 5, 0)], campaign.Read(Yard, Home)!.Unsent);
        if (kept > 0) Assert.Equal(0, campaign.State.Stores.Stations[Home].Free("fuel"));
        Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(world), campaign.Save()).Checksum());
    }

    [Fact]
    public void C21_the_reason_is_gone_when_it_sails()
    {
        var campaign = At(Give(Start(With(CargoTests.Sample(), To(Away, 5))), Yard, new SetReserve(Home, "fuel", 5000)), Day);
        Assert.Single(campaign.Read(Yard, Home)!.Unsent);
        At(Give(campaign, Yard, new SetReserve(Home, "fuel", 0)), 2 * Day);
        Assert.Equal("st-a2: 5 supplies", Sailed(campaign, 2 * Day));
        Assert.Empty(campaign.Read(Yard, Home)!.Unsent);
        // Nor does it stay when nothing stands any more.
        campaign = At(Give(At(Start(With(CargoTests.Sample(0), To(Away, 5, "steel"))), 1), Yard, new SetReserve(Home, "steel", 5000)), Day);
        Assert.Single(campaign.State.Daybook.Unsent);
        Assert.Empty(At(Give(campaign, Yard, Set(0, good: "steel")), 2 * Day).State.Daybook.Unsent);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    public void F1_a_shipment_that_sent_a_part_says_how_much(int delay)
    {
        var campaign = At(Partly(delay), Day + delay);
        UnsentReading expected = new(Away, "supplies", 1, EconomyCodes.CargoReserve, 8, 5);
        Assert.Equal("st-a2: 5 supplies", Sailed(campaign, Day));
        Assert.All(new[] { Yard, Leader }, x => Assert.Equal([expected], campaign.Read(x, Home)!.Unsent));
        Assert.Equal([new(AlertKind.SailedShort, Home, 1, "supplies", Away, EconomyCodes.CargoReserve, Amount: 8, Sent: 5)], campaign.Alerts(Leader, 0).Where(x => x.To is not null));
        Assert.Equal((1, 1), (campaign.Overview(Leader)!.Shipments, campaign.Overview(Leader)!.Sailed));
        // What was set then is what it says, whatever stands now. It is gone after a midnight with all of it.
        At(Give(campaign, Yard, Set(6)), Day + delay + 1);
        Assert.Equal([expected], campaign.Read(Yard, Home)!.Unsent);
        At(Give(campaign, Yard, new SetReserve(Home, "supplies", 0)), 2 * Day + delay);
        Assert.Empty(campaign.Read(Yard, Home)!.Unsent);
        Assert.DoesNotContain(campaign.Alerts(Leader, 0), x => x.To is not null);
    }

    [Fact]
    public void F2_the_loading_of_the_day_can_leave_a_part_behind()
    {
        // 60 can be loaded a day.
        var campaign = At(Start(With(CargoTests.ThreePorts(), To(Away, 40), To(Third, 40))), Day);
        Assert.Equal([new(Third, "supplies", 1, EconomyCodes.ShippingCapacity, 40, 20)], campaign.Read(Yard, Home)!.Unsent);
    }

    internal static ScenarioV2 PartlyWorld(int delay = 0) => With(CargoTests.Sample(delay, "st-a2"), To(Away, 8));

    /// <summary>8 supplies a day are set, and 5 are above the reserve after the first day.</summary>
    internal static Campaign Partly(int delay = 0)
    {
        var world = PartlyWorld(delay);
        var there = Stock(At(Start(CargoTests.Sample()), Day), Home, "supplies");
        return At(Give(Start(world), Yard, new SetReserve(Home, "supplies", there - 5)), 1);
    }

    // How a day is divided

    [Fact]
    public void The_turns_follow_the_orders()
    {
        var campaign = At(Start(CargoTests.ThreePorts()), 10);
        foreach (var set in new[] { Set(40), Set(40, Third), Set(30) }) At(Give(campaign, Yard, set), campaign.Now.Minutes + 1);
        Assert.Equal([To(Away, 30), To(Third, 40)], campaign.State.Stores.ShipmentsFrom(Home));
        foreach (var set in new[] { Set(0), Set(40) }) At(Give(campaign, Yard, set), campaign.Now.Minutes + 1);
        Assert.Equal([To(Third, 40), To(Away, 40)], campaign.State.Stores.ShipmentsFrom(Home));
        Assert.Equal("st-a3: 40 supplies st-a2: 20 supplies", Sailed(At(campaign, Day), Day));
    }

    [Fact]
    public void A_port_that_a_person_has_served_is_left_out_for_the_day()
    {
        // 125 less 51 and 30 that is kept back, and 5 more by the next day, are 49.
        var campaign = At(Start(With(CargoTests.ThreePorts(), To(Away, 40), To(Third, 40))), Day - 1);
        At(Give(campaign, Yard, Send(11)), Day);
        Assert.Equal("st-a2: 11 supplies st-a3: 40 supplies", Sailed(campaign, Day));
        Assert.Equal([new(Away, "supplies", 1, EconomyCodes.ShippingBusy, 40, 0)], campaign.Read(Yard, Home)!.Unsent);
        Assert.Equal("st-a2: 40 supplies st-a3: 9 supplies", Sailed(At(campaign, 2 * Day), 2 * Day));
    }

    /// <summary>Random shipments, stocks, reserves and capacities against a second calculation.</summary>
    [Fact]
    public void A_day_is_divided_as_the_plan_says()
    {
        var random = new Random(5);
        var (cut, dry, none) = (0, 0, 0);
        for (var trial = 0; trial < 400; trial++)
        {
            var miles = new Dictionary<string, int> { ["st-a2"] = random.Next(20, 900), ["st-a3"] = random.Next(20, 900) };
            var file = CargoTests.ThreePorts();
            var nothing = new Dictionary<string, long>();
            var (capacity, stock, reserve) = (random.Next(1, 90), new Dictionary<string, long>(), new Dictionary<string, long>());
            foreach (var good in new[] { "fuel", "steel", "supplies" }) (stock[good], reserve[good]) = (random.Next(100), random.Next(60));
            var all = miles.Keys.SelectMany(to => stock.Keys.Select(good => new Shipment("st-a1", to, good, random.Next(1, 50)))).ToArray();
            random.Shuffle(all);
            var shipments = all[..random.Next(1, 7)];
            file = With(file with
            {
                Routes = [.. file.Routes.Select(x => x.From == "st-a1" && miles.TryGetValue(x.To, out var way) ? x with { DistanceNm = way } : x)],
                Economy = file.Economy! with
                {
                    Plan = file.Economy.Plan with { Classes = [.. file.Economy.Plan.Classes.Select(x => x with { Makes = nothing, Uses = nothing, WorksPerDay = 0, Opening = stock, Reserve = reserve })] },
                    Stations = [.. file.Economy.Stations.Select(x => x with { Makes = null, WorksPerDay = null, Opening = null, ShippingPerDay = capacity })]
                }
            }, shipments);

            // Written apart: a sheet of what is free, from which one line after the other is crossed off.
            var sheet = stock.Keys.ToDictionary(x => x, x => stock[x] - reserve[x]);
            var expected = new List<string>();
            var why = new List<string>();
            var seen = new HashSet<string>();
            foreach (var first in shipments)
            {
                if (!seen.Add(first.To)) continue;
                var burnt = (long)Math.Ceiling(miles[first.To] * 40 / 1000m);
                if (sheet["fuel"] < burnt)
                {
                    dry++;
                    why.AddRange(shipments.Where(x => x.To == first.To).Select(x => $"{x.To} {x.Good} {(capacity == 0 ? "SHIPPING_CAPACITY" : "FUEL_RESERVE")} 0 of {x.Amount}"));
                    continue;
                }
                sheet["fuel"] -= burnt;
                var aboard = new SortedDictionary<string, long>(StringComparer.Ordinal);
                foreach (var line in shipments.Where(x => x.To == first.To))
                {
                    long loaded = 0;
                    while (loaded < line.Amount && capacity > 0 && sheet[line.Good] > 0) { loaded++; capacity--; sheet[line.Good]--; }
                    if (loaded < line.Amount) cut++;
                    if (loaded < line.Amount) why.Add($"{line.To} {line.Good} {(capacity == 0 ? "SHIPPING_CAPACITY" : "CARGO_RESERVE")} {loaded} of {line.Amount}");
                    if (loaded > 0) aboard[line.Good] = loaded;
                }
                if (aboard.Count == 0) { sheet["fuel"] += burnt; none++; }
                else expected.Add($"{first.To}: {string.Join(", ", aboard.Select(x => $"{x.Value} {x.Key}"))}");
            }
            var campaign = At(Start(file), Day);
            Assert.Equal(string.Join(" ", expected), Sailed(campaign, Day));
            Assert.Equal(why, campaign.Read(Yard, Home)!.Unsent.Select(x => $"{x.To} {x.Good} {x.Code} {x.Sent} of {x.Amount}"));
        }
        Assert.True(cut > 50 && dry > 50 && none > 50, $"{cut} {dry} {none}");
    }

    // The order

    /// <summary>The same world, but nobody holds the yard and the fleet.</summary>
    private static ScenarioV2 Vacant(params Shipment[] shipments)
    {
        var file = With(CargoTests.Sample(), shipments);
        return file with { Posts = [.. file.Posts.Select(x => x.Id is Yard or Fleet ? x with { Holder = null } : x)] };
    }

    [Fact]
    public void A_shipment_needs_nobody_at_the_post_whether_the_file_or_an_officer_set_it()
    {
        Assert.Equal("st-a2: 5 supplies", Sailed(At(Start(Vacant(To(Away, 5))), Day), Day));

        // The officer of the yard sets one and then takes the fleet, so nobody is left at the yard.
        var campaign = Give(Start(CargoTests.Sample()), Yard, Set(6));
        var officer = campaign.View().People.Posts.Single(x => x.Id == Yard).Holder!;
        At(Give(campaign, Leader, new AppointOfficer(officer, Fleet)), Day);
        Assert.Null(campaign.View().People.Posts.Single(x => x.Id == Yard).Holder);
        Assert.Equal("st-a2: 6 supplies", Sailed(campaign, Day));
    }

    public static TheoryData<string, Command> OrdersOfAPost => new()
    {
        { Yard, Set(5) }, { Yard, Set(0) }, { Yard, Send(5) }, { Yard, new SetReserve(Home, "supplies", 5) }, { Yard, new SetFuelReserve(Home, 5) },
        { Yard, new LayDownHull(Home, "escort", new("fl-a")) }, { Fleet, new DispatchEscort(new("sh-a1"), Away) },
        { Fleet, new SailConvoy(new("cv-1"), [new("sh-a1")]) }
    };

    /// <summary>The post alone gives no order. For the leader it is as if somebody were there.</summary>
    [Theory]
    [MemberData(nameof(OrdersOfAPost))]
    public void The_leader_acts_for_a_post_that_nobody_holds(string post, Command command)
    {
        var campaign = Start(Vacant(To(Away, 3)));
        Assert.Equal(OrderCodes.Vacant, campaign.Preview(new Order(post, 1, command)));
        Assert.Equal(OrderCodes.NotAuthorized, campaign.Preview(new Order(Leader, 1, command)));
        Assert.Null(campaign.Preview(new Order(post, 1, command) { InstructedBy = Leader }));
        At(Give(campaign, post, command, Leader), 1);
        Assert.Equal(Leader, Assert.Single(campaign.View().Log.OfType<OrderCarriedOut>()).Order.DecidingOffice);
        var scenario = Scenario.From(Vacant(To(Away, 3)));
        Assert.Equal(At(Campaign.Load(scenario, campaign.Save()), 3 * Day).Save(), At(campaign, 3 * Day).Save());
    }

    [Fact]
    public void A_default_cannot_be_marked_at_a_post_that_nobody_holds() =>
        Assert.Equal(OrderCodes.Vacant, Start(Vacant()).Preview(new Order(Yard, 1, Send(5)) { AskedLeader = Leader }));

    public static TheoryData<string, SetShipment> Refusals => new()
    {
        { EconomyCodes.NoShipping, new(new("st-b1"), Away, "supplies", 5) }, { OrderCodes.AlreadyThere, new(Home, Home, "supplies", 5) },
        { OrderCodes.NoRoute, new(Home, Third, "supplies", 5) }, { EconomyCodes.UnknownGood, new(Home, Away, "tea", 5) }, { OrderCodes.Amount, new(Home, Away, "supplies", -1) },
        { OrderCodes.Amount, new(Home, Away, "supplies", 1_000_001) },
        { OrderCodes.UnknownStation, new(Home, new("st-x"), "supplies", 5) }, { OrderCodes.UnknownStation, new(new("st-x"), Away, "supplies", 5) }
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Every_refusal_comes_in_the_check_and_in_the_order(string code, SetShipment set)
    {
        var file = CargoTests.ThreePorts();
        file = file with
        {
            Routes = [.. file.Routes.Where(x => x.To != Third.Value)],
            Economy = file.Economy! with { Stations = [.. file.Economy.Stations.Select(x => x.Id == "st-b1" ? x with { ShippingPerDay = 0 } : x)] }
        };
        var campaign = Start(file);
        Assert.Equal(code, campaign.Preview(set));
        if (set.From != Home) return;
        At(Give(campaign, Yard, set), 1);
        Assert.Equal(code, campaign.View().Log.OfType<OrderRefused>().Single().Code);
        Assert.Empty(campaign.State.Stores.Shipments);
    }

    /// <summary>What a station has and what it can send is asked at the sailing.</summary>
    [Fact]
    public void Only_the_office_of_the_station_sets_it_and_nothing_has_to_be_there_yet()
    {
        var campaign = Start(CargoTests.Sample());
        Assert.Null(campaign.Preview(Set(5000), Yard));
        Assert.Null(campaign.Preview(Set(0), Yard));
        Assert.All(new[] { Harbor, Fleet, Leader }, x => Assert.Equal(OrderCodes.NotAuthorized, campaign.Preview(Set(5), x)));
        // Each good and each port is an order of its own, and the newest for one of them counts.
        foreach (var set in new[] { Set(5), Set(6), Set(7, good: "fuel") }) Give(campaign, Yard, set);
        Assert.Equal([To(Away, 6), To(Away, 7, "fuel")], At(campaign, 1).State.Stores.ShipmentsFrom(Home));
    }

    [Theory]
    [InlineData("st-a1", "st-a2", "tea", 5)]
    [InlineData("st-a1", "st-a2", "supplies", 0)]
    [InlineData("st-a1", "st-a2", "supplies", 1_000_001)]
    [InlineData("st-a1", "st-x", "supplies", 5)]
    [InlineData("st-a1", "st-a1", "supplies", 5)]
    [InlineData("st-x", "st-a2", "supplies", 5)]
    [InlineData("st-a1", null, "supplies", 5)]
    [InlineData("st-a1", "st-a2", null, 5)]
    [InlineData("st-a1", "st-a2", "fuel", 5)]
    public void A_file_with_an_impossible_shipment_is_refused(string from, string? to, string? good, long amount) =>
        Assert.Equal("SHIPMENT", Assert.Throws<InvalidDataException>(() => Start(With(CargoTests.Sample(), To(Away, 5, "fuel"), new(from, to!, good!, amount)))).Message);

    /// <summary>The turns are part of the rules of a world. The order between stations is not.</summary>
    [Fact]
    public void A_save_belongs_to_a_file_with_the_same_turns()
    {
        Shipment back = new("st-a2", "st-a1", "supplies", 1);
        var file = CargoTests.Sample();
        var save = Start(With(file, To(Away, 5), To(Away, 5, "fuel"), back)).Save();
        Assert.Equal(save, Campaign.Load(Scenario.From(With(file, back, To(Away, 5), To(Away, 5, "fuel"))), save).Save());
        Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(With(file, To(Away, 5, "fuel"), To(Away, 5), back)), save));
        Assert.Equal(Start(file).Save(), Start(With(file)).Save());
    }

    // Who knows

    /// <summary>The leader is in the port. She hears of the yard after six hours, and the port hears when she does.</summary>
    [Fact]
    public void A_shipment_is_read_when_the_news_have_arrived()
    {
        var campaign = At(Give(At(Start(CargoTests.Sample(360, "st-a2")), 1500), Yard, Set(7)), 1501);
        Assert.Equal([To(Away, 7)], campaign.Read(Yard, Home)!.Shipments);
        At(campaign, 1860);
        Assert.All(new[] { (Leader, Home), (Leader, Away), (Harbor, Away) }, x => Assert.Empty(campaign.Read(x.Item1, x.Item2)!.Shipments));
        var before = Short(campaign, Harbor);
        At(campaign, 1861);
        Assert.All(new[] { (Leader, Home), (Leader, Away), (Harbor, Away) }, x => Assert.Equal([To(Away, 7)], campaign.Read(x.Item1, x.Item2)!.Shipments));
        Assert.True(Short(campaign, Harbor) is null || Short(campaign, Harbor) > before);
        // Whoever decided it knows it at once, and nothing of what the yard changed by itself a minute before.
        At(Give(campaign, Yard, Set(3, good: "fuel")), 1862);
        At(Give(campaign, Yard, Set(9), Leader), 1863);
        Assert.Equal([To(Away, 9)], campaign.Read(Leader, Home)!.Shipments);
        Assert.Equal([To(Away, 7)], campaign.Read(Harbor, Away)!.Shipments);
        Assert.Equal([To(Away, 9), To(Away, 3, "fuel")], At(campaign, 2223).Read(Leader, Home)!.Shipments);
    }

    /// <summary>Shipments and orders share the capacity of a day, and each reader sees of it what has been told.</summary>
    [Fact]
    public void What_has_left_today_is_read_as_the_news_arrive()
    {
        var campaign = At(Start(With(CargoTests.ThreePorts(), To(Away, 7)) with { Fixture = null, Characters = [.. CargoTests.ThreePorts().Characters.Select(x => x.Id == "ch-a0" ? x with { Station = "st-a2" } : x)] }), Day + 99);
        Assert.Equal((7, 0), (UsedBy(Yard), UsedBy(Leader)));
        At(Give(campaign, Yard, Send(11, Third)), Day + 100);
        Assert.Equal((18, 0), (UsedBy(Yard), UsedBy(Leader)));
        Assert.Equal((18, 7), (UsedAt(Day + 360), UsedBy(Leader)));
        Assert.Equal((18, 7), (UsedAt(Day + 459), UsedBy(Leader)));
        Assert.Equal((18, 18), (UsedAt(Day + 460), UsedBy(Leader)));
        // A new day begins empty, and what sails in its first minute is news again.
        Assert.Equal((18, 18), (UsedAt(2 * Day - 1), UsedBy(Leader)));
        Assert.Equal((7, 0), (UsedAt(2 * Day), UsedBy(Leader)));
        Assert.Equal(60, campaign.Read(Leader, Home)!.ShippingPerDay);

        long UsedAt(long minute) => At(campaign, minute).Read(Yard, Home)!.ShippingUsed;
        long UsedBy(string office) => campaign.Read(office, Home)!.ShippingUsed;
    }

    /// <summary>Pairs of plays in which one yard sets another shipment. Until the news arrive, nothing that others can ask tells of it, although it may have sailed.</summary>
    [Fact]
    public void An_unheard_shipment_shows_nowhere()
    {
        var (hidden, sailed) = (0, 0);
        for (var seed = 0; seed < 80; seed++)
        {
            var random = new Random(seed);
            var delay = seed % 2 == 0 ? 360 : 1440;
            var file = With(CargoTests.Sample(delay, "st-a2"), seed % 3 == 0 ? [] : [To(Away, random.Next(1, 9))]);
            var (one, two) = (Start(file), Start(file));
            // Near a midnight, so that the shipment sails before anyone has heard of it.
            var minute = random.Next(1, 9) * Day - random.Next(1, delay);
            for (var round = 0; round < 3; round++)
            {
                var (when, amount) = (random.Next((int)(minute * round / 3), (int)(minute * (round + 1) / 3)), random.Next(20));
                foreach (var campaign in new[] { one, two }) Give(At(campaign, when), Yard, round == 1 ? new SetReserve(Home, "supplies", amount * 6) : Set(amount, good: round == 0 ? "steel" : "supplies"));
            }
            foreach (var campaign in new[] { one, two }) At(campaign, minute);
            var last = two.State.Stores.ShipmentsFrom(Home).SingleOrDefault(x => x.Good == "supplies")?.Amount ?? 0;
            Give(two, Yard, Set(last + 1 + random.Next(20)));
            for (var ask = minute + 1; ask <= minute + delay; ask += random.Next(1, delay / 3))
            {
                Assert.Equal(Asked(At(one, ask)), Asked(At(two, ask)));
                hidden++;
                if (Sailed(one, (minute + delay) / Day * Day) != Sailed(two, (minute + delay) / Day * Day)) sailed++;
            }
            Assert.NotEqual(Asked(At(one, minute + delay + 1)), Asked(At(two, minute + delay + 1)));
        }
        Assert.True(hidden > 100 && sailed > 30, $"{hidden} {sailed}");

        static string Asked(Campaign campaign)
        {
            var text = new StringBuilder();
            foreach (var (office, station) in new[] { (Leader, Home), (Leader, Away), (Harbor, Away) })
            {
                var reading = campaign.Read(office, station)!;
                text.Append(reading.ShippingUsed).AppendJoin('|', reading.Goods).AppendJoin('|', reading.Troubles).AppendJoin('|', reading.Incoming).AppendJoin('|', reading.Shipments).AppendJoin('|', reading.Unsent).AppendJoin('|', campaign.ShortDays(office, station)!);
            }
            text.AppendJoin('|', (campaign.Shipping(Leader, Home) ?? []).Concat(campaign.Shipping(Leader, Home, CargoTests.Of(("supplies", 30)))!).Select(x => $"{x.To} {x.Way} {x.Refusal}"));
            foreach (var amount in new[] { 1, 30, 60 }) text.Append(campaign.Preview(new Order(Yard, 99, Send(amount)) { InstructedBy = Leader })).Append('|');
            foreach (var office in new[] { Leader, Harbor }) text.AppendJoin('|', campaign.Reports(office).Select(x => $"{x.Kind} {x.Told.Minutes} {x.Facts}"));
            return text.ToString();
        }
    }

    /// <summary>Between a close and the news of it the leader expects what will have sailed, and she is right if nothing else was ordered.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void What_she_expects_comes_true(int delay)
    {
        var random = new Random(delay);
        for (var trial = 0; trial < 12; trial++)
        {
            var file = CargoTests.ThreePorts() with { NewsDelay = delay };
            file = With(file, To(Away, random.Next(1, 12)), To(Third, random.Next(1, 12)), To(Away, random.Next(1, 9), "fuel"), new(Away.Value, Home.Value, "supplies", random.Next(1, 4)));
            file = file with { Fixture = null, Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = random.GetItems(["st-a1", "st-a2", "st-a3"], 1)[0] } : x)] };
            var campaign = Start(file);
            StationId[] stations = [Home, Away, Third];
            var told = stations.ToDictionary(x => x, x => string.Join('|', campaign.ShortDays(Leader, x)!.Where(day => day.Day <= 200)));
            for (var ask = 0L; ask < 40 * Day; ask += random.Next(1, 2000))
            {
                At(campaign, ask);
                foreach (var station in stations)
                {
                    // What was short once and is not any more is left out, so only the first of these can be compared for long.
                    var days = campaign.ShortDays(Leader, station)!.Where(x => x.Day <= 200).ToList();
                    if (days.Count == 0 || days[0].Day * Day > ask + 1) Assert.Equal(told[station], string.Join('|', days));
                }
                // She may not send a second cargo to a port on a day on which hers has sailed.
                Assert.Equal(campaign.State.Stores.Sent.ContainsKey((Home, Away)) && (ask + 1) % Day != 0, campaign.Preview(new Order(Yard, 99, Send(1)) { InstructedBy = Leader }) == EconomyCodes.ShippingBusy);
            }
        }
    }

    /// <summary>Three ports of which each is reached from the yard, and a leader who stands in one of them and has no script to follow.</summary>
    private static ScenarioV2 Ports(int delay, string leaderAt, int miles, params Shipment[] shipments)
    {
        var file = CargoTests.ThreePorts();
        return With(file with
        {
            NewsDelay = delay,
            Fixture = null,
            Routes = [.. file.Routes.Select(x => (x.From, x.To) == (Home.Value, Away.Value) ? x with { DistanceNm = miles } : x)],
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = leaderAt } : x)]
        }, shipments);
    }

    /// <summary>What sailed at midnight has left, whatever she has changed since. Its word is still on the way.</summary>
    [Theory]
    [InlineData("st-a2")]
    [InlineData("st-a3")]
    public void A_shipment_that_she_ends_after_its_sailing_has_still_sailed(string leaderAt)
    {
        var campaign = At(Start(Ports(360, leaderAt, 240, To(Away, 40), To(Third, 5))), 1450);
        Give(campaign, Yard, Set(0), Leader);
        At(Give(campaign, Yard, Set(0, Third), Leader), 1460);
        var before = new[] { Home, Away, Third }.Select(x => string.Join(' ', campaign.ShortDays(Leader, x)!)).ToList();
        Assert.Equal(before, [.. new[] { Home, Away, Third }.Select(x => string.Join(' ', At(campaign, 1801).ShortDays(Leader, x)!))]);
        // 80 at the start, 7 used each day, and 40 that are on their way.
        Assert.Equal(18, Short(campaign, Leader));
    }

    /// <summary>Nothing is expected of a midnight that has passed, if everything is known at once.</summary>
    [Fact]
    public void Without_a_delay_a_port_counts_only_what_has_sailed()
    {
        var campaign = At(Give(At(Start(CargoTests.Sample(0)), 7300), Yard, Set(5)), 7301);
        Assert.Equal((23, 23), (Short(campaign, Leader), Short(campaign, Harbor)));
    }

    /// <summary>On a short way the word of the landing comes first. It tells what the sender gave.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void A_landing_tells_what_its_sender_no_longer_has(int delay)
    {
        var campaign = Start(Ports(delay, Away.Value, 32, To(Away, 40)));
        At(Give(campaign, Yard, new SetReserve(Home, "supplies", 70), Leader), 1);
        for (var minute = Day; minute < 2 * Day; minute += 60)
            Assert.Equal(EconomyCodes.CargoReserve, At(campaign, minute).Preview(new Order(Yard, 99, Send(18, Third)) { InstructedBy = Leader }));
    }

    /// <summary>Whoever comes to a port sees what has left it today, and not only that something has.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void A_leader_who_comes_to_the_sender_knows_where_the_cargo_went(int delay)
    {
        var file = Ports(delay, Home.Value, 240, To(Away, 40));
        // She is aboard a ship of her own, that lies in the port at first.
        file = file with
        {
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a2" ? x with { Station = Away.Value } : x)],
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = null, Escort = "sh-a2", Abilities = new(5, 5, 5) } : x)]
        };
        var campaign = At(Give(At(Start(file), 299), Fleet, new DispatchEscort(new("sh-a2"), Home)), Day + 59);
        Assert.Null(campaign.State.Fleet.Escorts[new("sh-a2")].Station);
        var expected = Short(campaign, Leader);
        Assert.Empty(campaign.Read(Leader, Away)!.Incoming);
        At(campaign, Day + 60);
        Assert.Equal(Home, campaign.State.Fleet.Escorts[new("sh-a2")].Station);
        Assert.Equal((expected, 40), (Short(campaign, Leader), campaign.Read(Leader, Home)!.ShippingUsed));
        Assert.Single(campaign.Read(Leader, Away)!.Incoming);
        // No report has come yet.
        Assert.DoesNotContain(campaign.Reports(Leader), x => x.Kind == EventKind.CargoSailed);
    }

    /// <summary>The check of an order in a world where she knows of every shipment is right in every minute, on short ways and long ones.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void On_short_ways_too_she_knows_what_there_is(int delay)
    {
        var random = new Random(delay);
        var asked = new Dictionary<string, int>();
        for (var trial = 0; trial < 25; trial++)
        {
            var scenario = Scenario.From(Ports(delay, random.GetItems(["st-a1", "st-a2", "st-a3"], 1)[0], random.Next(10, 300), To(Away, random.Next(5, 50)), To(Third, random.Next(1, 20))));
            var campaign = Campaign.Start(scenario, 7);
            At(Give(campaign, Yard, new SetReserve(Home, "supplies", random.Next(40, 110)), Leader), 1);
            for (var ask = 1L + random.Next(500); ask < 9 * Day; ask += random.Next(1, 700))
            {
                // In the last minute of a day an order comes before the shipments of the next.
                if (ask % Day == Day - 1) continue;
                var order = new Order(Yard, 99, new SendCargo(Home, random.Next(2) == 0 ? Away : Third, CargoTests.Of((random.GetItems(["supplies", "steel"], 1)[0], random.Next(1, 30))))) { InstructedBy = Leader };
                var told = At(campaign, ask).Preview(order);
                var truth = Campaign.Load(scenario, campaign.Save());
                truth.Submit(order with { Number = truth.NextNumber(Yard), DecidedBy = Decider.Player });
                At(truth, ask + 1);
                Assert.Equal(truth.State.Log.OfType<OrderRefused>().LastOrDefault(x => x.Time.Minutes == ask + 1)?.Code, told);
                asked[told ?? "none"] = asked.GetValueOrDefault(told ?? "none") + 1;
            }
        }
        Assert.True(asked.Count >= 3 && asked.Values.All(x => x > 10), string.Join(' ', asked));
    }

    [Fact]
    public void A_leader_counts_on_what_the_sender_has_and_a_port_on_the_whole_amount()
    {
        // The yard keeps all of its supplies back.
        var campaign = At(Give(Start(With(CargoTests.Sample(), To(Away, 7))), Yard, new SetReserve(Home, "supplies", 100_000)), 1000);
        Assert.Equal(((long?)12, (long?)null), (Short(campaign, Leader), Short(campaign, Harbor)));
    }

    /// <summary>What goes to the first port is not there for the second. The days are compared with a game that is played on.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    public void Two_ports_share_what_a_yard_can_load_in_a_day(int delay)
    {
        var shared = 0;
        for (var capacity = 1; capacity <= 12; capacity++)
            foreach (var (first, second) in new[] { (3, 9), (9, 3), (6, 6), (2, 4) })
            {
                var file = With(CargoTests.Shipping(CargoTests.ThreePorts(), capacity) with { NewsDelay = delay, Fixture = null }, To(Away, first), To(Third, second));
                var played = At(Start(file), 29 * Day);
                foreach (var port in new[] { Away, Third })
                {
                    var began = played.State.Events.All.FirstOrDefault(x => x.Kind == EventKind.ShortageBegan && x.Facts.Station == port.Value && x.Facts.Good == "supplies")?.Time.Minutes / Day;
                    var told = Short(Start(file), Leader, port);
                    Assert.Equal(began, told > 29 ? null : told);
                    // Alone, the port would get more and last longer.
                    if (Short(Start(With(file, port == Away ? To(Away, first) : To(Third, second))), Leader, port) != told) shared++;
                }
            }
        Assert.InRange(shared, 10, int.MaxValue);
    }

    /// <summary>Three ports that all reach each other.</summary>
    private static ScenarioV2 Circle(int delay, params Shipment[] shipments)
    {
        var file = Ports(delay, Home.Value, 240, shipments);
        return file with { Routes = [.. file.Routes, new(Away.Value, Third.Value, 240), new(Third.Value, Away.Value, 240), new(Third.Value, Home.Value, 240)] };
    }

    /// <summary>The second port only takes its share of what the first sends. What it sends on itself is no matter of the first.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void A_port_can_count_at_the_head_of_a_chain(int delay)
    {
        var chain = Start(Circle(delay, new(Away.Value, Third.Value, "supplies", 1), new(Third.Value, Home.Value, "supplies", 1)));
        Assert.Equal(11, Short(chain, Harbor));
        Assert.Equal(11, Short(Start(Circle(delay, new Shipment(Away.Value, Third.Value, "supplies", 1))), Harbor));
    }

    /// <summary>The other port gets from the same yard, and then begins to send as well.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void A_port_does_not_count_on_a_shipment_that_it_has_not_heard_of(int delay)
    {
        var file = Circle(delay, To(Away, 1), To(Third, 1));
        var (one, two) = (At(Start(file), 100), At(Start(file), 100));
        Give(two, "po-a3", new SetShipment(Third, Away, "supplies", 20));
        for (var ask = 101L; ask <= 100 + delay; ask += 59)
            Assert.Equal(string.Join(' ', At(one, ask).ShortDays(Harbor, Away)!), string.Join(' ', At(two, ask).ShortDays(Harbor, Away)!));
        // Once it has, 20 a day are more than it uses.
        Assert.Equal(((long?)14, (long?)null), (Short(At(one, 101 + delay), Harbor), Short(At(two, 101 + delay), Harbor)));
    }

    /// <summary>The sailing burnt 10 of the yard's fuel, and only the word of the landing has arrived.</summary>
    [Fact]
    public void A_landing_tells_of_the_fuel_too()
    {
        var file = Ports(1440, Away.Value, 32, To(Away, 40));
        file = file with { Economy = file.Economy! with { Plan = file.Economy.Plan with { Shipping = new(8, 320) } } };
        var campaign = Start(file);
        var order = new Order(Yard, 99, new SendCargo(Home, Third, CargoTests.Of(("steel", 1)))) { InstructedBy = Leader };
        // 420 at the start, 5 used by the first close and 11 burnt. The next way burns 77, so one too few is left.
        At(Give(campaign, Yard, new SetReserve(Home, "fuel", 420 - 5 - 11 - 76), Leader), 1);
        At(campaign, Day + 300);
        Assert.Contains(campaign.Reports(Leader), x => x.Kind == EventKind.CargoArrived);
        Assert.DoesNotContain(campaign.Reports(Leader), x => x.Kind == EventKind.CargoSailed);
        Assert.Equal(OrderCodes.FuelReserve, campaign.Preview(order));
    }

    /// <summary>The look-ahead passes the midnights at which old days are cut, with cargo at sea that nobody has seen sail.</summary>
    [Theory]
    [InlineData("st-a2")]
    [InlineData("st-a3")]
    public void A_forecast_passes_the_cut_of_old_days_with_expected_cargo(string leaderAt)
    {
        var file = Ports(1440, leaderAt, 240, To(Away, 7));
        file = file with { Fixture = CargoTests.Sample().Fixture! with { Promises = [], Meetings = [new("me-1", leaderAt, 45 * 1440, "ch-a0", "ch-a1")] } };
        // Ships that burn little, so that the yard can still send after five weeks.
        file = file with { Economy = file.Economy! with { Plan = file.Economy.Plan with { Shipping = new(8, 1) } } };
        var campaign = At(Start(file), 35 * Day + 10);
        Assert.Equal("st-a2: 7 supplies", Sailed(campaign, 35 * Day));
        Assert.True(campaign.State.Events.First > 1);
        Assert.Single(campaign.Forecast(new Order(Yard, 99, Set(8)) { InstructedBy = Leader }));
    }

    // Saves

    internal static readonly ScenarioV2 World = With(CargoTests.Shipping(SupplyTests.World(360)), new("st-a1", "st-a2", "ore", 1), new("st-a1", "st-a2", "supplies", 3));

    /// <summary>Two shipments sail each day. The yard has changed one, and nobody has heard of it.</summary>
    internal static Campaign Busy()
    {
        var campaign = At(Start(World), 3 * Day + 100);
        Give(campaign, Yard, Set(0, good: "ore"));
        At(campaign, 3 * Day + 101);
        Give(campaign, Yard, Set(4));
        At(campaign, 3 * Day + 200);
        return Give(campaign, Yard, Set(2, good: "fuel"));
    }

    /// <summary>The steel is kept back. On the second midnight an order has already served the port.</summary>
    internal static readonly ScenarioV2 Held = With(CargoTests.Sample(), To(Away, 5), To(Away, 4, "steel"), To(Away, 3, "fuel"));
    internal static Campaign Waiting()
    {
        var campaign = At(Give(Start(Held), Yard, new SetReserve(Home, "steel", 5000)), Day + 10);
        return At(Give(At(campaign, 2 * Day - 1), Yard, Send(7)), 2 * Day + 100);
    }

    [Theory]
    [InlineData("unsent/0", "day", "0")]
    [InlineData("unsent/0", "day", "2")]
    [InlineData("unsent/3", "day", "3")]
    [InlineData("unsent/1", "code", "\"CARGO_RESERVE\"")]
    [InlineData("unsent/1", "code", "\"FUEL_RESERVE\"")]
    [InlineData("unsent/1", "code", "\"NO_ROUTE\"")]
    [InlineData("unsent/1", "code", "null")]
    [InlineData("unsent/1", "good", "\"tea\"")]
    [InlineData("unsent/1", "good", "\"steel\"")]
    [InlineData("unsent/1", "good", "null")]
    [InlineData("unsent/1", "to", "\"st-x\"")]
    [InlineData("unsent/1", "to", "\"st-b1\"")]
    [InlineData("unsent/1", "to", "null")]
    [InlineData("unsent/1", "from", "\"st-x\"")]
    [InlineData("unsent/1", "from", "null")]
    [InlineData("unsent", "1", "null")]
    public void A_damaged_reason_is_refused(string path, string field, string value)
    {
        var campaign = Waiting();
        Assert.Equal("1 steel CARGO_RESERVE, 2 supplies SHIPPING_BUSY, 2 steel SHIPPING_BUSY, 2 fuel SHIPPING_BUSY", string.Join(", ", campaign.State.Daybook.Unsent.Select(x => $"{x.Day} {x.Good} {x.Code}")));
        Refused(Held, campaign.Save(), path, field, value);
    }

    /// <summary>What sailed with the shipments of the last midnight was not left behind.</summary>
    [Theory]
    [InlineData("good", "\"supplies\"")]
    [InlineData("code", "\"SHIPPING_BUSY\"")]
    [InlineData("code", "\"FUEL_RESERVE\"")]
    public void A_reason_that_the_record_denies_is_refused(string field, string value) =>
        Refused(Held, At(Give(Start(Held), Yard, new SetReserve(Home, "steel", 5000)), Day + 10).Save(), "unsent/0", field, value);

    /// <summary>The reasons are compared with the record, which can be damaged itself.</summary>
    [Theory]
    [InlineData("goods")]
    [InlineData("from")]
    [InlineData("to")]
    [InlineData("left")]
    [InlineData(null)]
    public void A_damaged_sailing_beside_a_reason_is_refused(string? fact)
    {
        var campaign = At(Give(Start(Held), Yard, new SetReserve(Home, "steel", 5000)), Day + 10);
        Assert.Single(campaign.State.Daybook.Unsent);
        var sailed = campaign.State.Events.All.ToList().FindIndex(x => x.Kind == EventKind.CargoSailed);
        Refused(Held, campaign.Save(), fact is null ? $"events/{sailed}" : $"events/{sailed}/facts", fact ?? "facts", "null");
    }

    /// <summary>An order had served the port, so its goods stayed for want of room or a turn, and never because of a reserve. Goods that sailed were not without room.</summary>
    [Fact]
    public void The_record_of_that_midnight_decides_which_reasons_can_be()
    {
        Refused(Held, Waiting().Save(), "unsent/3", "code", "\"CARGO_RESERVE\"");
        var sailed = At(Give(Start(Held), Yard, new SetReserve(Home, "steel", 5000)), Day + 10).Save();
        Refused(Held, sailed, "", "unsent", """[{"from":"st-a1","to":"st-a2","good":"supplies","day":1,"code":"SHIPPING_CAPACITY"}]""");
    }

    /// <summary>What a shipment sent is in the record too, and it is less than was set.</summary>
    [Theory]
    [InlineData("sent", "4")]
    [InlineData("sent", "0")]
    [InlineData("sent", "8")]
    [InlineData("sent", "null")]
    [InlineData("amount", "5")]
    [InlineData("amount", "0")]
    [InlineData("amount", "null")]
    [InlineData("code", "\"FUEL_RESERVE\"")]
    [InlineData("code", "\"SHIPPING_BUSY\"")]
    public void A_damaged_part_is_refused(string field, string value) =>
        Refused(PartlyWorld(), At(Partly(), Day + 10).Save(), "unsent/0", field, value);

    /// <summary>Until the next midnight it says why nothing sailed, and not how much was set.</summary>
    [Fact]
    public void A_save_from_before_the_amounts_loads()
    {
        var file = JsonNode.Parse(Waiting().Save())!;
        foreach (var item in file["state"]!["unsent"]!.AsArray()) Assert.True(item!.AsObject().Remove("amount"));
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        var campaign = Campaign.Load(Scenario.From(Held), Encoding.UTF8.GetBytes(file.ToJsonString()));
        Assert.All(campaign.Read(Yard, Home)!.Unsent, x => Assert.Equal((null, 0), (x.Amount, x.Sent)));
        Assert.Equal(3, campaign.Read(Yard, Home)!.Unsent.Count);
        Assert.Equal(At(Waiting(), 4 * Day).Checksum(), At(campaign, 4 * Day).Checksum());
    }

    /// <summary>Of a midnight that nobody waits to hear of nothing is kept, and the first one closes day 1.</summary>
    [Theory]
    [InlineData(0, 2, 1)]
    [InlineData(360, 1, 0)]
    public void A_reason_of_a_day_that_is_not_kept_is_refused(int delay, int today, int day)
    {
        var world = Held with { NewsDelay = delay };
        Refused(world, At(Give(Start(world), Yard, new SetReserve(Home, "steel", 5000)), today * Day + 10).Save(), "unsent/0", "day", $"{day}");
    }

    /// <summary>The older midnight comes first.</summary>
    [Fact]
    public void Reasons_out_of_order_are_refused()
    {
        var unsent = JsonNode.Parse(Waiting().Save())!["state"]!["unsent"]!.AsArray();
        Refused(Held, Waiting().Save(), "", "unsent", new JsonArray([.. unsent.Skip(1).Append(unsent[0]).Select(x => x!.DeepClone())]).ToJsonString());
    }

    /// <summary>A save from before the reasons has none until the next midnight.</summary>
    [Fact]
    public void A_save_without_reasons_loads()
    {
        var file = JsonNode.Parse(Waiting().Save())!;
        Assert.True(file["state"]!.AsObject().Remove("unsent"));
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        var campaign = Campaign.Load(Scenario.From(Held), Encoding.UTF8.GetBytes(file.ToJsonString()));
        Assert.Empty(campaign.Read(Yard, Home)!.Unsent);
        Assert.Equal(At(Waiting(), 4 * Day).Checksum(), At(campaign, 4 * Day).Checksum());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void Reloads_and_steps_change_nothing(int delay)
    {
        var scenario = Scenario.From(World with { NewsDelay = delay });
        var random = new Random(delay);
        var (whole, steps) = (Campaign.Start(scenario, 7), Campaign.Start(scenario, 7));
        foreach (var campaign in new[] { whole, steps }) campaign.MostRecords = 40;
        for (var round = 0; round < 60; round++)
        {
            var set = Set(random.Next(6), good: random.GetItems(["ore", "supplies", "fuel"], 1)[0]);
            var minute = whole.Now.Minutes + random.Next(1, 900);
            foreach (var campaign in new[] { whole, steps }) Give(campaign, Yard, set, round % 2 == 0 ? Leader : null);
            while (steps.Now.Minutes < minute)
            {
                steps.AdvanceTo(new(Math.Min(minute, steps.Now.Minutes + random.Next(1, 300))));
                steps = Campaign.Load(scenario, steps.Save());
                steps.MostRecords = 40;
            }
            Assert.Equal(At(whole, minute).Checksum(), steps.Checksum());
        }
        Assert.True(whole.State.Events.First > 1);
    }

    [Fact]
    public void The_same_shipment_twice_is_refused()
    {
        var file = JsonNode.Parse(Start(World).Save())!;
        file["state"]!["shipments"]!.AsArray().Add(file["state"]!["shipments"]![0]!.DeepClone());
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(World), Encoding.UTF8.GetBytes(file.ToJsonString()))).Message);
    }

    [Theory]
    [InlineData("shipments/0", "good", "\"tea\"")]
    [InlineData("shipments/0", "to", "\"st-b1\"")]
    [InlineData("shipments/0", "to", "null")]
    [InlineData("shipments/0", "from", "\"st-x\"")]
    [InlineData("shipments/0", "amount", "0")]
    [InlineData("shipments/0", "amount", "5")]
    [InlineData("shipments", "0", "null")]
    [InlineData("", "shipments", null)]
    [InlineData("shipmentChanges", "0", "null")]
    [InlineData("shipmentChanges/0", "set", "null")]
    [InlineData("shipmentChanges/0", "before", "null")]
    [InlineData("shipmentChanges/0", "before", "[]")]
    [InlineData("shipmentChanges/0", "by", "\"po-a2\"")]
    [InlineData("shipmentChanges/0", "by", "null")]
    [InlineData("shipmentChanges/0", "time", "-1")]
    [InlineData("shipmentChanges/0", "time", "4423")]
    [InlineData("shipmentChanges/1", "time", "5000")]
    [InlineData("shipmentChanges/1/set", "amount", "3")]
    [InlineData("shipmentChanges/1/set", "good", "\"tea\"")]
    [InlineData("shipmentChanges/0/set", "good", "null")]
    public void A_damaged_save_is_refused(string path, string field, string? value)
    {
        Refused(World, Busy().Save(), path, field, value);
    }

    private static void Refused(ScenarioV2 world, byte[] save, string path, string field, string? value)
    {
        var scenario = Scenario.From(world);
        var file = JsonNode.Parse(save)!;
        var state = file["state"]!;
        var part = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Aggregate(state, (node, name) => int.TryParse(name, out var index) ? node[index]! : node[name]!);
        if (part is JsonArray list) list[int.Parse(field, System.Globalization.CultureInfo.InvariantCulture)] = JsonNode.Parse(value!);
        else if (value is null) Assert.True(part.AsObject().Remove(field));
        else part[field] = JsonNode.Parse(value);
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(state.ToJsonString()));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Encoding.UTF8.GetBytes(file.ToJsonString()))).Message);
    }
}
