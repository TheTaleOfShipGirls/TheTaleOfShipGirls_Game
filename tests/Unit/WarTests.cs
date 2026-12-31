using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>A war that begins on a date. The examples W1, W2 and W14 are those of docs/plans/war.md, with 480 miles between the yards of the two sides.</summary>
public class WarTests
{
    private const string Leader = "leader:gov-a", Host = "leader:gov-b", Third = "leader:gov-c", FleetPost = "po-af", Yard = "po-a1", HostYard = "po-b1";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId A = new("st-a1"), B = new("st-a2"), X = new("st-b1"), Y = new("st-b2"), C = new("st-c1");
    private static readonly FleetId Own = new("fl-a");
    private static readonly EscortId Ship = new("sh-a1");
    private static readonly Agreement Ours = new("gov-b", "gov-a"), Theirs = new("gov-a", "gov-b");

    /// <summary>The first two governments are at war from this day on.</summary>
    internal static ScenarioV2 World(int day = 2, int delay = 360, params Agreement[] agreements) => With(AccessTests.World(delay, agreements), day);

    /// <summary>The same for another world.</summary>
    internal static ScenarioV2 With(ScenarioV2 file, int day) => Zoned(file) with { Wars = [new(["gov-b", "gov-a"], day)] };

    private static ScenarioV2 Zoned(ScenarioV2 file) => file with
    {
        Stations = [.. file.Stations.Select(x => x with { Zone = $"zone-{x.Government[^1]}" })],
        Escorts = [.. file.Escorts.Select(x => x with { Class = "escort" })],
        Economy = file.Economy! with { Plan = file.Economy.Plan with { Hulls = [.. file.Economy.Plan.Hulls.Select(x => x.SpeedKnots is null ? x : x with { Battle = "escort" })] } }
    };

    /// <summary>For the stored save: the war has begun, a ship has left the port of an enemy, one is still on her way there, and a shipment waits.</summary>
    internal static ScenarioV2 Saved() => With(NewShipTests.Sailing(AccessTests.World(360, Ours)), 3) is var file ? file with
    {
        Governments = [.. file.Governments.Select(x => x with { ShipNames = ["Alder"] })],
        Economy = file.Economy! with { Shipments = [new("st-a1", "st-b1", "supplies", 5)] }
    } : file;

    internal static Campaign Busy()
    {
        var campaign = At(Give(Start(Saved()), FleetPost, Send(X)), 1000);
        return At(Give(campaign, FleetPost, Send(X, "sh-a2")), 3000);
    }

    private static Campaign Start(ScenarioV2 file, ulong seed = 7) => Campaign.Start(Scenario.From(file), seed);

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

    private static DispatchEscort Send(StationId to, string ship = "sh-a1") => new(new(ship), to);
    private static GoodAmounts Goods(long amount) => new([KeyValuePair.Create("supplies", amount)]);
    private static SendCargo Cargo(StationId from, StationId to) => new(from, to, Goods(5));
    private static string? Refusal(Campaign campaign) => campaign.State.Log.OfType<OrderRefused>().LastOrDefault()?.Code;
    private static string? Asked(Campaign campaign, Command command, string office, string? instructed = null) => campaign.Preview(new Order(office, campaign.NextNumber(office), command) { InstructedBy = instructed });
    private static string Error(ScenarioV2 file) => Assert.Throws<InvalidDataException>(() => Start(file)).Message;
    private static (long Minute, StationId From, StationId To, long Fuel)[] Sailings(Campaign campaign, string ship = "sh-a1") =>
        [.. campaign.State.Log.OfType<EscortDeparted>().Where(x => x.Escort.Value == ship).Select(x => (x.Time.Minutes, x.From, x.To, x.Fuel))];

    private static Campaign Reloaded(Campaign campaign, ScenarioV2 file)
    {
        var loaded = Campaign.Load(Scenario.From(file), campaign.Save());
        Assert.Equal(campaign.Checksum(), loaded.Checksum());
        return loaded;
    }

    // W1 and W2: cargo

    [Fact]
    public void W1_cargo_sails_until_the_war_begins_and_no_longer()
    {
        var campaign = At(Start(World()), 1399);
        Assert.Null(Asked(campaign, Cargo(A, X), Yard));
        At(Give(campaign, Yard, Cargo(A, X)), 1500);
        Assert.Null(Refusal(campaign));
        // An hour into the war.
        Assert.Equal(OrderCodes.ForeignDestination, Asked(campaign, Cargo(A, X), Yard));
        Assert.Equal((OrderCodes.ForeignDestination, OrderCodes.ForeignDestination),
            (campaign.Shipping(Yard, A)!.Single(x => x.To == X).Refusal, Assert.Single(campaign.ForecastCargo(Yard, new CargoPlan(A, X, Goods(5), true))!).Code));
        At(Give(campaign, Yard, Cargo(A, X)), 1501);
        Assert.Equal(OrderCodes.ForeignDestination, Refusal(campaign));
        Assert.Null(Asked(campaign, Cargo(A, B), Yard));
        // What was at sea lands.
        var landed = Assert.Single(At(campaign, 1400 + 3600).State.Events.All, x => x.Kind == EventKind.CargoArrived);
        Assert.Equal(("st-b1", 5000), (landed.Facts.Station, landed.Time.Minutes));
    }

    /// <summary>The first minute of the war is that of the close before it, and the war comes first.</summary>
    [Fact]
    public void An_order_of_the_first_minute_finds_the_war()
    {
        foreach (var (given, code) in new[] { (Day - 2, null), (Day - 1, OrderCodes.ForeignDestination) })
            Assert.Equal(code, Refusal(At(Give(At(Start(World()), given), Yard, Cargo(A, X)), given + 1)));
    }

    [Fact]
    public void W2_without_a_war_nothing_changes()
    {
        var plain = AccessTests.World(360, Ours);
        var (one, other) = (Start(plain), Start(plain with { Wars = [] }));
        foreach (var campaign in new[] { one, other }) At(Give(Give(campaign, FleetPost, Send(X)), Yard, Cargo(A, X)), 1500);
        for (var day = 2; day < 8; day++) Assert.Equal(At(one, day * Day).Checksum(), At(other, day * Day).Checksum());
        Assert.Empty(one.Enemies(Leader));
        Assert.Null(Asked(one, Cargo(A, X), Yard));
        // Zones and classes alone do nothing either, but they are part of what a save belongs to.
        var zoned = At(Give(Give(Start(Zoned(plain)), FleetPost, Send(X)), Yard, Cargo(A, X)), 7 * Day);
        Assert.Equal(one.State.Events.All.Select(x => (x.Id, x.Kind, x.Time)), zoned.State.Events.All.Select(x => (x.Id, x.Kind, x.Time)));
        Assert.Equal(SaveCodes.Scenario, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(plain), zoned.Save())).Message);
    }

    [Fact]
    public void A_shipment_to_an_enemy_waits_until_it_is_ended()
    {
        var file = World(3);
        file = file with { Economy = file.Economy! with { Shipments = [new("st-a1", "st-b1", "supplies", 5), new("st-a1", "st-a2", "supplies", 5)] } };
        var campaign = At(Start(file), 2 * Day);
        Assert.Equal([(Day, "st-a2"), (Day, "st-b1"), (2 * Day, "st-a2")], campaign.State.Events.All.Where(x => x.Kind == EventKind.CargoSailed).Select(x => (x.Time.Minutes, x.Facts.To!)).Order());
        Assert.Equal(new UnsentReading(X, "supplies", 2, OrderCodes.ForeignDestination, 5, 0), Assert.Single(campaign.Read(Yard, A)!.Unsent));
        Assert.Contains(campaign.Alerts(Yard, 7), x => x.Code == OrderCodes.ForeignDestination);
        Reloaded(campaign, file);
        Assert.Equal(OrderCodes.ForeignDestination, Asked(campaign, new SetShipment(A, X, "supplies", 6), Yard));
        At(Give(campaign, Yard, new SetShipment(A, X, "supplies", 0)), 3 * Day);
        Assert.Empty(campaign.Read(Yard, A)!.Unsent);
        Reloaded(campaign, file);
    }

    /// <summary>A leader who is not there counts the days since the last news once more, without the cargo that the war stopped.</summary>
    [Fact]
    public void Whoever_has_no_news_yet_does_not_count_on_cargo_that_waits()
    {
        foreach (var start in new[] { 3, 4, 5 })
        {
            var (slow, fast) = (World2(start, 1440), World2(start, 0));
            for (var minute = 2 * Day + 10; minute < 7 * Day; minute += 700)
                Assert.Equal(At(fast, minute).ShortDays(Leader)[A], At(slow, minute).ShortDays(Leader)[A]);
        }

        static Campaign World2(int day, int delay)
        {
            var file = World(day, delay);
            file = file with
            {
                Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = "st-a2" } : x)],
                Economy = file.Economy! with { Shipments = [new("st-a1", "st-b1", "fuel", 20)] }
            };
            return Start(file);
        }
    }

    /// <summary>Whoever looks ahead does not count on cargo that will wait. It is as if the shipment had been ended.</summary>
    [Fact]
    public void A_shipment_that_waits_takes_nothing_in_a_look_ahead()
    {
        var file = World(3, 0);
        var campaign = At(Start(file with { Economy = file.Economy! with { Shipments = [new("st-a1", "st-b1", "fuel", 20)] } }), 2 * Day - 1);
        var before = campaign.ShortDays(Yard)[A];
        var waits = At(campaign, 2 * Day + 1).ShortDays(Yard)[A];
        var ended = At(Give(campaign, Yard, new SetShipment(A, X, "fuel", 0)), 2 * Day + 2).ShortDays(Yard)[A];
        Assert.Equal(ended, waits);
        Assert.NotEqual(before, waits);
    }

    // Agreements

    [Fact]
    public void Agreements_between_the_two_end_and_what_is_owed_stays()
    {
        var campaign = Start(World(5, 360, Ours, Theirs, new("gov-b", "gov-c")));
        At(Give(campaign, FleetPost, Send(X)), 2500);
        At(Give(campaign, FleetPost, Send(A)), 4 * Day - 1);
        Assert.Equal(new("gov-b", true, true, 24, 0), campaign.Access(Leader).Single(x => x.Government == "gov-b"));
        At(campaign, 4 * Day);
        Assert.Equal(new("gov-b", false, false, 24, 0), campaign.Access(Leader).Single(x => x.Government == "gov-b"));
        Assert.Equal((false, 24), (campaign.Access(Host).Single(x => x.Government == "gov-a").AdmitsTheirs, campaign.Access(Host).Single(x => x.Government == "gov-a").TheyOwe));
        Assert.True(campaign.Access(Third).Single(x => x.Government == "gov-b").AdmitsOurs);

        Assert.Equal((OrderCodes.AtWar, null, null), (Asked(campaign, new SetAccess("gov-b", true), Leader), Asked(campaign, new SetAccess("gov-b", false), Leader), Asked(campaign, new SetAccess("gov-c", true), Leader)));
        Assert.Equal(OrderCodes.ForeignDestination, Asked(campaign, Send(X, "sh-a2"), FleetPost));
        At(Give(campaign, Leader, new SetAccess("gov-b", true)), 4 * Day + 1);
        Assert.Equal(OrderCodes.AtWar, Refusal(campaign));
    }

    /// <summary>The word that an agreement ended is still on its way when the war begins. Nobody may take that for an open port.</summary>
    [Fact]
    public void An_older_end_that_is_still_news_opens_no_port()
    {
        var campaign = At(Give(At(Start(World(2, 360, Ours)), 1300), Host, new SetAccess("gov-a", false)), 1400);
        Assert.True(campaign.Access(Leader).Single(x => x.Government == "gov-b").AdmitsOurs);
        At(campaign, 1450);
        Assert.False(campaign.Access(Leader).Single(x => x.Government == "gov-b").AdmitsOurs);
        Assert.Equal(OrderCodes.ForeignDestination, Asked(campaign, Send(X), FleetPost, Leader));
    }

    // W14: a port that has become an enemy's

    [Fact]
    public void W14_whoever_is_on_her_way_there_docks_and_leaves_in_the_same_minute()
    {
        var file = World(2, 360, Ours);
        var campaign = At(Give(Start(file), FleetPost, Send(X)), 2400);
        var fuel = campaign.State.Stores.Stations[X].Stock["fuel"];
        At(campaign, 2401);
        Assert.Equal([(1, A, X, 24), (2401, X, A, 0)], Sailings(campaign));
        Assert.Equal((fuel, 0), (campaign.State.Stores.Stations[X].Stock["fuel"], campaign.State.Agreements.Between("gov-b", "gov-a").Owed));
        Assert.Single(campaign.State.Log.OfType<EscortArrived>(), x => x.Station == X);
        Assert.Equal(A, At(Reloaded(campaign, file), 4801).State.Fleet.Escorts[Ship].Station);
        // The office counts on with its numbers.
        Assert.Equal(3, campaign.NextNumber(FleetPost));
    }

    [Fact]
    public void Whoever_lies_there_leaves_when_the_war_begins_and_nobody_else_does()
    {
        var file = World(4, 360, Ours, new("gov-b", "gov-c"), Theirs);
        var campaign = Give(Give(Start(file), FleetPost, Send(X)), FleetPost, Send(X, "sh-a5"));
        At(Give(Give(campaign, "po-cf", Send(X, "sh-c1")), "po-bf", Send(A, "sh-b1")), 3 * Day);
        Assert.Equal((X, A), (Sailings(campaign)[^1].From, Sailings(campaign)[^1].To));
        Assert.Equal([(1, A, X, 24), (3 * Day, X, A, 0)], Sailings(campaign, "sh-a5"));
        Assert.Equal([(1, X, A, 24), (3 * Day, A, X, 0)], Sailings(campaign, "sh-b1"));
        Assert.Equal(X, campaign.State.Fleet.Escorts[new("sh-c1")].Station);
        // In the minute before nothing told of it.
        Assert.Null(Asked(At(Give(Start(file), FleetPost, Send(X)), 3 * Day - 1), Send(A), FleetPost));
        Reloaded(campaign, file);
    }

    /// <summary>She sails to the nearest, not to where she came from. Two that are as near are told apart by identifier.</summary>
    [Fact]
    public void She_goes_to_the_nearest_station_of_her_own()
    {
        foreach (var (miles, home) in new[] { (100, B), (480, A), (500, A) })
        {
            var file = World(4, 0, Ours);
            var campaign = Give(Start(file with { Routes = [.. file.Routes, new("st-b1", "st-a2", miles)] }), FleetPost, Send(X));
            Assert.Equal(home, At(campaign, 3 * Day).State.Fleet.Escorts[Ship].Voyage!.To);
        }
    }

    /// <summary>Her stay began in the port of a friend, who is an enemy when she comes back.</summary>
    [Fact]
    public void A_stay_that_began_there_ends_at_home()
    {
        foreach (var isCalled in new[] { false, true })
        {
            var file = World(4, 0, Ours);
            var campaign = At(Give(Start(file), FleetPost, Send(X)), 2500);
            // In the waters of that port itself, so a recall docks her in the same minute.
            At(Give(campaign, FleetPost, new StayAt(Own, X, X, 3)), 3 * Day + 100);
            Assert.NotNull(campaign.State.Fleet.Escorts[Ship].Voyage!.Stay);
            if (isCalled) Give(campaign, FleetPost, new RecallFleet(Own, X));
            At(campaign, isCalled ? 3 * Day + 101 : 5 * Day);
            Assert.Equal((X, A, 0), (Sailings(campaign)[^1].From, Sailings(campaign)[^1].To, Sailings(campaign)[^1].Fuel));
            Assert.Null(campaign.State.Fleet.Escorts[Ship].Voyage!.Stay);
            Reloaded(campaign, file);
        }
    }

    [Fact]
    public void Without_a_way_home_she_stays_and_every_order_says_so()
    {
        var file = World(4, 0, Ours, new("gov-c", "gov-a"));
        file = file with { Routes = [.. file.Routes.Where(x => (x.From, x.To) != ("st-b1", "st-a1"))] };
        var campaign = At(Give(Start(file), FleetPost, Send(X)), 3 * Day);
        Assert.Equal(X, campaign.State.Fleet.Escorts[Ship].Station);
        // A friend's port would even be open.
        foreach (var command in new Command[] { Send(C), new MoveFleet(Own, X, C), new StayAt(Own, X, Y, 2) }) Assert.Equal(OrderCodes.NoStation, Asked(campaign, command, FleetPost));
        At(Give(Reloaded(campaign, file), FleetPost, Send(C)), 3 * Day + 1);
        Assert.Equal(X, campaign.State.Fleet.Escorts[Ship].Station);
    }

    /// <summary>A check for the minute in which she lands says what the order then finds.</summary>
    [Fact]
    public void Nobody_can_order_her_while_she_is_there()
    {
        var campaign = At(Give(Start(World(2, 0, Ours)), FleetPost, Send(X)), 2400);
        Assert.Empty(campaign.Moves(FleetPost, Own, X)!.Ships);
        var said = campaign.Preview(Send(B), FleetPost);
        At(Give(campaign, FleetPost, Send(B)), 2401);
        Assert.Equal(OrderCodes.UnderWay, said);
        Assert.Equal((OrderCodes.Committed, A), (Refusal(campaign), campaign.State.Fleet.Escorts[Ship].Voyage!.To));
    }

    /// <summary>The news of her sailing take a while, but the leader knows of the war and that nobody stays there.</summary>
    [Fact]
    public void A_leader_without_news_knows_that_she_has_left()
    {
        // She lay there when it began, and she docks there after it began.
        foreach (var (day, asked) in new[] { (4, 3 * Day), (4, 3 * Day + 359), (2, 2401), (2, 2500) })
        {
            var campaign = At(Give(Start(World(day, 360, Ours)), FleetPost, Send(X)), asked);
            Assert.Equal((OrderCodes.UnderWay, OrderCodes.UnderWay), (Asked(campaign, Send(A), FleetPost, Leader), Asked(campaign, Send(A), FleetPost)));
            Assert.Empty(campaign.Moves(Leader, Own, X)!.Ships);
        }
        // She sailed for home in the last minutes of peace. Whoever has not heard of it knows all the same that she is gone.
        var gone = At(Give(At(Give(Start(World(4, 360, Ours)), FleetPost, Send(X)), 3 * Day - 100), FleetPost, Send(A)), 3 * Day - 1);
        Assert.Single(gone.Moves(Leader, Own, X)!.Ships);
        Assert.Empty(At(gone, 3 * Day).Moves(Leader, Own, X)!.Ships);
    }

    /// <summary>The war has begun when she docks, so her way home begins then.</summary>
    [Fact]
    public void A_leader_without_news_knows_when_she_is_home()
    {
        // 200 minutes home.
        var file = World(2, 1440, Ours);
        file = file with { Routes = [.. file.Routes.Where(x => (x.From, x.To) != ("st-b1", "st-a1")), new("st-b1", "st-a1", 40)] };
        var campaign = Give(Start(file), FleetPost, Send(X));
        // She docks at 2,401 and at 2,601. An order that is given in the minute before finds her there.
        foreach (var (minute, isHome) in new[] { (2401, false), (2599, false), (2600, true), (2601, true), (3000, true) })
        {
            Assert.Equal(isHome, At(campaign, minute).Moves(Leader, Own, A)!.Ships.Contains(Ship));
            Assert.Equal(isHome ? null : OrderCodes.UnderWay, Asked(campaign, Send(B), FleetPost, Leader));
        }
    }

    /// <summary>
    /// She was in that port when the leader last heard, and her fleet's office sent her off without a word reaching the leader. Whatever
    /// she did, every answer is the one for a ship that stayed until the war began.
    /// </summary>
    [Fact]
    public void A_leader_without_news_does_not_learn_where_she_went_instead()
    {
        var file = World(4, 1440, Ours, new("gov-c", "gov-a"));
        file = file with { Routes = [.. file.Routes.Where(x => (x.From, x.To) != ("st-b1", "st-c1")), new("st-b1", "st-c1", 40), new("st-b1", "st-a2", 40)] };
        (long, Command)[][] moves = [[(400, Send(C))], [(400, new StayAt(Own, X, Y, 5))], [(400, Send(B)), (100, Send(A))]];
        var minutes = new[] { 0L, 100, 198, 199, 200, 201, 900, 1039 };
        var stayed = Answers([]);
        // Home is 200 minutes away, and she is counted there from the minute before on, as every ship that lands.
        Assert.Equal([0, 0, 0, 1, 1, 1, 1, 1], stayed.Select(x => x.Ships));
        foreach (var orders in moves) Assert.Equal(stayed, Answers(orders));

        (int Ships, string Codes)[] Answers((long Before, Command Command)[] orders)
        {
            var campaign = Give(Start(file), FleetPost, Send(X));
            foreach (var (before, command) in orders) Give(At(campaign, 3 * Day - before), FleetPost, command);
            return [.. minutes.Select(minute =>
            {
                At(campaign, 3 * Day + minute);
                Command[] asked = [Send(A), Send(B), Send(C), new RecallFleet(Own, Y), new MoveFleet(Own, X, A), new MoveFleet(Own, C, B)];
                int Ships(StationId port) => campaign.Moves(Leader, Own, port)!.Ships.Count(x => x == Ship);
                Assert.Equal(0, Ships(X) + Ships(A) + Ships(C) + Ships(Y));
                return (Ships(B), string.Join(' ', asked.Select(x => Asked(campaign, x, FleetPost, Leader) ?? "yes")) + campaign.Forecast(new(FleetPost, campaign.NextNumber(FleetPost), Send(A)) { InstructedBy = Leader }).Count);
            })];
        }
    }

    /// <summary>The leader answers for a post that nobody holds.</summary>
    [Fact]
    public void A_fleet_without_a_commander_leaves_too()
    {
        var file = World(4, 0, Ours);
        file = file with { Posts = [.. file.Posts.Select(x => x.Id == FleetPost ? x with { Holder = null } : x)] };
        var campaign = At(Give(Start(file), FleetPost, Send(X), Leader), 3 * Day);
        Assert.Equal((A, 0), (Sailings(campaign)[^1].To, Sailings(campaign)[^1].Fuel));
        Assert.Equal((Leader, Decider.Ai), campaign.State.Log.OfType<OrderCarriedOut>().Last().Order is var order ? (order.InstructedBy, order.DecidedBy) : default);
        Reloaded(campaign, file);
    }

    /// <summary>
    /// The commander took another post after she sent the ship there, so the ship leaves in the leader's name. The leader has not heard yet
    /// where she is, and does not learn it from that.
    /// </summary>
    [Fact]
    public void A_ship_that_leaves_in_the_name_of_a_leader_is_news_for_the_leader()
    {
        const int Delay = 1440;
        // She docks at 2,401, and the war begins at 2,880.
        var file = World(3, Delay, Ours);
        var campaign = At(Give(Start(file), FleetPost, Send(X)), 2500);
        var commander = campaign.State.Posts.Holders[FleetPost];
        At(Give(campaign, Leader, new AppointOfficer(commander, Yard)), 2 * Day);
        Assert.False(campaign.State.Posts.Holders.ContainsKey(FleetPost));
        Assert.Equal((X, A), (new StationId(Left(campaign.State.Events.All.Select(x => (x.Kind, x.Time, x.Facts))).From!), Sailings(campaign)[^1].To));
        Assert.Equal(Leader, campaign.State.Log.OfType<OrderCarriedOut>().Last().Order.InstructedBy);
        Assert.DoesNotContain(Read(), x => x.From == "st-b1");
        At(campaign, 2 * Day + Delay - 1);
        Assert.DoesNotContain(Read(), x => x.From == "st-b1");
        At(campaign, 2 * Day + Delay);
        Assert.Single(Read(), x => x.From == "st-b1");
        Reloaded(campaign, file);

        List<EventFacts> Read() => [.. campaign.Reports(Leader).Where(x => x.Kind == EventKind.Departed).Select(x => x.Facts)];
        static EventFacts Left(IEnumerable<(EventKind Kind, SimTime Time, EventFacts Facts)> all) => all.Last(x => x.Kind == EventKind.Departed).Facts;
    }

    // Who hears of it

    [Fact]
    public void Everyone_hears_of_the_war_in_its_first_minute()
    {
        var file = World(3) with { Wars = [new(["gov-b", "gov-a"], 3), new(["gov-c", "gov-b"], 5)] };
        var campaign = At(Start(file), 2 * Day - 1);
        Assert.Empty(campaign.Enemies(Leader));
        At(campaign, 2 * Day);
        Assert.Equal([new("gov-b", 3)], campaign.Enemies(Leader));
        Assert.Equal([new("gov-a", 3)], campaign.Enemies(HostYard));
        Assert.Empty(campaign.Enemies(Third));
        Assert.Empty(campaign.Enemies("nobody"));
        foreach (var office in new[] { Leader, Host, Third, FleetPost, Yard, HostYard, "po-c2", "ch-a4", "ch-c0" })
        {
            var told = Assert.Single(campaign.Reports(office), x => x.Kind == EventKind.WarBegan);
            Assert.Equal((2 * Day, 2 * Day, "gov-a", "gov-b", Reasons.WarBegan), (told.Time.Minutes, told.Told.Minutes, told.Facts.Subject, told.Facts.Against, told.Reason));
        }
        Assert.Equal([new("gov-a", 3), new("gov-c", 5)], At(campaign, 4 * Day).Enemies(Host));
    }

    /// <summary>Two campaigns, one of them with a war to come. Until it begins every answer is the same.</summary>
    [Fact]
    public void Nothing_that_anybody_can_ask_tells_of_a_war_to_come()
    {
        var file = World(4, 360, Ours, Theirs);
        file = file with { Economy = file.Economy! with { Shipments = [new("st-a1", "st-b1", "supplies", 5), new("st-b1", "st-a1", "fuel", 5)] } };
        var campaigns = new[] { Start(file), Start(file with { Wars = null }) };
        foreach (var campaign in campaigns) Give(Give(campaign, FleetPost, Send(X)), "po-bf", Send(A, "sh-b1"));
        foreach (var minute in new[] { 1, 1000, 2000, 2 * Day, 3 * Day - 2, 3 * Day - 1 })
        {
            var said = campaigns.Select(x => Answers(At(x, minute))).ToArray();
            Assert.Equal(said[1], said[0]);
        }
        Assert.NotEqual(Answers(At(campaigns[1], 3 * Day)), Answers(At(campaigns[0], 3 * Day)));

        static string Answers(Campaign campaign)
        {
            var text = new StringBuilder();
            foreach (var office in new[] { Leader, Host, Third, FleetPost, Yard, HostYard })
            {
                foreach (var x in campaign.Reports(office)) text.AppendLine($"{x}");
                foreach (var x in campaign.Enemies(office)) text.AppendLine($"{x}");
                foreach (var x in campaign.Access(office)) text.AppendLine($"{x}");
                foreach (var x in campaign.Ships(office)) text.AppendLine($"{x}");
                foreach (var x in campaign.Alerts(office, 30)) text.AppendLine($"{x}");
                foreach (var (station, days) in campaign.ShortDays(office)) text.AppendLine($"{station} {string.Join(' ', days)}");
                foreach (var x in campaign.Shipping(office, A) ?? []) text.AppendLine($"{x.To} {x.Refusal}");
                foreach (var x in campaign.Moves(office, Own, A)?.Offers ?? []) text.AppendLine($"{x.To} {x.Refusal}");
                foreach (var x in campaign.ForecastCargo(office, new CargoPlan(A, X, Goods(5), true), new CargoPlan(A, X, Goods(5), false)) ?? [])
                    text.AppendLine($"{x.Code} {x.Lands} {x.Fails} {string.Join(' ', x.Receiver)} {string.Join(' ', x.Sender)} {string.Join(' ', x.SenderShipments)}");
            }
            foreach (var (office, command) in new (string, Command)[] { (FleetPost, Send(X, "sh-a2")), (FleetPost, Send(A)), (Yard, Cargo(A, X)), (Leader, new SetAccess("gov-b", true)), (Yard, new SetShipment(A, X, "steel", 1)) })
            {
                text.AppendLine($"{command}: {Asked(campaign, command, office)} {campaign.Preview(command, office)}");
                foreach (var x in campaign.Forecast(new(office, campaign.NextNumber(office), command))) text.AppendLine($"{x}");
            }
            return text.ToString();
        }
    }

    // Orders by date

    /// <summary>Tried at the midnight at which the war begins, and it has begun by then.</summary>
    [Fact]
    public void No_dated_order_sails_to_a_new_enemy()
    {
        DatedOrder Visit(int day) => new("or-visit", Host, day, new("Operations", "move-fleet", new Dictionary<string, string> { ["fleet"] = "fl-b", ["from"] = "st-b1", ["to"] = "st-a1" }));
        Assert.Equal(4, At(Start(World(5, 360, Theirs) with { Orders = [Visit(3)] }), 3 * Day).State.Fleet.Escorts.Values.Count(x => x.Voyage?.To == A));
        // Nor does a fleet leave an enemy's port by such an order.
        Assert.Equal("ORDERS", Error(World(5, 360, Ours) with { Orders = [new("or-back", Leader, 5, new("Operations", "move-fleet", new Dictionary<string, string> { ["fleet"] = "fl-a", ["from"] = "st-b1", ["to"] = "st-a1" }))] }));
        // From day 4 on it never could, and that is a mistake in the file.
        Assert.Equal("ORDERS", Error(World(5, 360, Theirs) with { Orders = [Visit(4)] }));
        Assert.Equal("ORDERS", Error(World(5) with { Orders = [new("or-open", Host, 4, new("Government", "admit", new Dictionary<string, string> { ["guest"] = "gov-a" }))] }));
        // The port opens after the last midnight of peace. In the next one the war comes first, and without it they would have sailed.
        foreach (var (day, given) in new[] { (5, 0), (6, 1) })
        {
            var waits = At(Start(World(day) with { Orders = [Visit(3)] }), 3 * Day + 100);
            Assert.Equal(given, At(Give(waits, Leader, new SetAccess("gov-b", true)), 4 * Day + 1).State.Written.Count);
        }
    }

    // Ships

    [Fact]
    public void A_finished_ship_takes_the_next_name_of_her_government()
    {
        var file = Saved();
        file = file with
        {
            Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { ShipNames = ["Alder", "Birch"] } : x with { ShipNames = null })],
            Economy = file.Economy! with
            {
                Shipments = null,
                Plan = file.Economy.Plan with
                {
                    Classes = [.. file.Economy.Plan.Classes.Select(x => x.HasYard ? x with { Opening = new Dictionary<string, long>(x.Opening) { ["steel"] = 60 } } : x)],
                    Hulls = [new("sloop", "steel", new(1, 1), new(1, 1), 12, 50, "escort")]
                }
            }
        };
        var campaign = Start(file);
        for (var day = 0; day < 6; day += 2)
            foreach (var letter in "ab") Give(At(campaign, day * Day + 10), $"po-{letter}1", new LayDownHull(new($"st-{letter}1"), "sloop", new($"fl-{letter}")));
        At(campaign, 7 * Day);
        string?[] Names(string office) => [.. campaign.Ships(office).Where(x => x.Hull is not null).OrderBy(x => x.Day).Select(x => x.Name)];
        Assert.Equal(["Alder", "Birch", null], Names(Leader));
        Assert.Equal([null, null, null], Names(Host));
        Assert.All(campaign.Ships(Leader), x => Assert.Equal("escort", x.Class));
        Assert.Null(campaign.Ships(Leader).Single(x => x.Id == Ship).Name);
        Assert.Equal(campaign.Ships(Leader), Reloaded(campaign, file).Ships(Leader));
        // Names can still change under a save.
        campaign = Reloaded(campaign, file with { Governments = [.. file.Governments.Select(x => x with { ShipNames = ["Cedar"] })] });
        Assert.Equal(["Cedar", null, null], Names(Leader));
    }

    /// <summary>Two yards of one government finish a ship at the same close. The first name goes to the yard that is first by identifier.</summary>
    [Fact]
    public void Two_ships_of_one_day_take_their_names_in_the_order_of_the_yards()
    {
        var file = Saved();
        file = file with
        {
            Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { ShipNames = ["Alder", "Birch"] } : x with { ShipNames = null })],
            Economy = file.Economy! with
            {
                Shipments = null,
                Stations = [.. file.Economy.Stations.Select(x => x.Id == "st-a2" ? x with { Class = "yard" } : x)],
                Plan = file.Economy.Plan with { Hulls = [new("sloop", "steel", new(1, 1), new(1, 1), 12, 50, "escort")] }
            }
        };
        var campaign = Start(file);
        // The second yard is told first.
        foreach (var yard in "21") Give(campaign, $"po-a{yard}", new LayDownHull(new($"st-a{yard}"), "sloop", Own));
        At(campaign, 4 * Day);
        var built = campaign.Ships(Leader).Where(x => x.Hull is not null).ToList();
        Assert.Equal(2, built.Count);
        Assert.Single(built.Select(x => x.Day).Distinct());
        Assert.Equal([("st-a1", "Alder"), ("st-a2", "Birch")], built.Select(x => (x.BuiltAt!.Value.Value, x.Name)).Order());
    }

    // Files

    /// <summary>A shipment that did not sail because of the war needs an enemy, also in a save.</summary>
    [Fact]
    public void A_save_with_a_shipment_that_no_war_stopped_is_refused()
    {
        var file = World(3) is var world ? world with { Economy = world.Economy! with { Shipments = [new("st-a1", "st-b1", "supplies", 5)] } } : null!;
        var campaign = At(Start(file), 2 * Day);
        Assert.Equal(OrderCodes.ForeignDestination, Assert.Single(campaign.State.Daybook.Unsent).Code);
        Moved(campaign, file);
        var save = JsonNode.Parse(campaign.Save())!;
        var unsent = save["state"]!["unsent"]!.AsArray().Single()!;
        // It names a port of her own government, to which no war stops a shipment.
        unsent["to"] = "st-a2";
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(file), AccessTests.Sealed(save))).Message);
    }

    [Fact]
    public void What_a_war_needs_is_checked_at_loading()
    {
        var file = World();
        Start(file);
        War[][] wrong = [[new(["gov-a"], 2)], [new(["gov-a", "gov-a"], 2)], [new(["gov-a", "gov-x"], 2)], [new(["gov-a", null!], 2)], [new(null!, 2)], [null!], [new(["gov-a", "gov-b"], 1)],
            [new(["gov-a", "gov-b", "gov-c"], 2)], [new(["gov-a", "gov-b"], 2), new(["gov-b", "gov-a"], 9)]];
        foreach (var wars in wrong) Assert.Equal("WAR", Error(file with { Wars = wars }));
        Assert.Equal("WAR", Error(file with { Economy = null, Stations = [.. file.Stations.Select(x => x with { Fuel = 5, FuelReserve = 0 })] }));
        Assert.Equal("ZONE", Error(file with { Stations = [.. file.Stations.Select((x, index) => index == 2 ? x with { Zone = null } : x)] }));
        Assert.Equal("ZONE", Error(file with { Stations = [.. file.Stations.Select(x => x with { Zone = " " })], Wars = null }));
        Assert.Equal("CLASS", Error(file with { Escorts = [.. file.Escorts.Select((x, index) => index == 2 ? x with { Class = null } : x)] }));
        Assert.Equal("CLASS", Error(NewShipTests.Sailing(file)));
        Assert.Equal("CLASS", Error(file with { Economy = file.Economy! with { Plan = file.Economy.Plan with { Hulls = [.. file.Economy.Plan.Hulls.Select(x => x with { Battle = "escort" })] } } }));
        foreach (var names in new string[][] { ["Alder", "Alder"], [""], [null!] })
            Assert.Equal("SHIP_NAMES", Error(file with { Governments = [.. file.Governments.Select(x => x with { ShipNames = names })] }));
        Assert.Equal("SHIP_NAMES", Error(file with { Governments = [.. file.Governments.Select(x => x with { ShipNames = ["Alder", file.Names["sh-a1"]] })] }));
    }

    [Fact]
    public void A_leader_aboard_a_ship_and_a_war_do_not_go_together()
    {
        var file = World();
        // The leader of the third, who has no part in it, takes the ship that is free.
        var aboard = file with { Characters = [.. file.Characters.Select(x => x.Id == "ch-c0" ? x with { Station = null, Escort = "sh-c2", Abilities = new(5, 5, 5) } : x)] };
        Assert.Equal("LEADER_ABOARD", Error(aboard));
        Start(aboard with { Wars = null });
        Start(aboard with { Wars = [] });
    }

    [Fact]
    public void How_a_file_lists_its_wars_means_nothing()
    {
        War[] wars = [new(["gov-a", "gov-b"], 3), new(["gov-b", "gov-c"], 4)];
        var save = At(Start(World() with { Wars = wars }), 5 * Day).Save();
        Campaign.Load(Scenario.From(World() with { Wars = [new(["gov-c", "gov-b"], 4), new(["gov-b", "gov-a"], 3)] }), save);
        Assert.Equal(SaveCodes.Scenario, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(World() with { Wars = [wars[0], wars[1] with { Day = 5 }] }), save)).Message);
    }

    [Theory]
    [InlineData("subject", "\"gov-c\"")]
    [InlineData("against", "\"gov-c\"")]
    [InlineData("against", null)]
    public void A_save_that_tells_of_another_war_is_refused(string field, string? value)
    {
        var scenario = Scenario.From(World());
        var file = JsonNode.Parse(At(Campaign.Start(scenario, 7), 2 * Day).Save())!;
        var facts = file["state"]!["events"]!.AsArray().Select(x => x!["facts"]!).Single(x => x["against"] is not null).AsObject();
        if (value is null) facts.Remove(field);
        else facts[field] = JsonNode.Parse(value);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, AccessTests.Sealed(file))).Message);
    }

    /// <summary>A save in which there is one war more or less than the scenario has, and everything else fits.</summary>
    [Fact]
    public void A_save_tells_of_every_war_and_of_no_other()
    {
        var (one, two) = (World(), World() with { Wars = [new(["gov-a", "gov-b"], 2), new(["gov-b", "gov-c"], 2)] });
        foreach (var (played, loaded) in new[] { (one, two), (two, one) })
            Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Moved(At(Start(played), 2 * Day), loaded)).Message);
        Moved(At(Start(one), 2 * Day), one);
    }

    [Fact]
    public void A_save_with_a_port_open_to_an_enemy_is_refused()
    {
        var file = World() with { Wars = [new(["gov-a", "gov-c"], 2)] };
        var campaign = At(Give(At(Start(file), Day + 10), Host, new SetAccess("gov-a", true)), 2 * Day);
        Assert.True(campaign.State.Agreements.Admits("gov-b", "gov-a"));
        Moved(campaign, file);
        // The same with the war between the two.
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Moved(campaign, World(), facts => facts["against"] = "gov-b")).Message);
    }

    [Fact]
    public void A_save_with_a_ship_or_cargo_that_a_war_forbids_is_refused()
    {
        // She could not leave because no way led home, and now one does.
        var file = World(4, 0, Ours);
        var stuck = At(Give(Start(file with { Routes = [.. file.Routes.Where(x => (x.From, x.To) != ("st-b1", "st-a1"))] }), FleetPost, Send(X)), 3 * Day);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Moved(stuck, file)).Message);

        // The day on which the war began was cut, so nothing in the record tells that it was missing.
        file = World(2, 0) with { HistoryDays = 1 };
        var other = file with { Wars = [new(["gov-b", "gov-c"], 2)] };
        foreach (var (sails, isRefused) in new[] { (Day - 100, false), (Day + 100, true) })
        {
            var campaign = At(Give(At(Start(other), sails), Yard, Cargo(A, X)), 3 * Day);
            Assert.DoesNotContain(campaign.State.Events.All, x => x.Kind == EventKind.WarBegan);
            if (isRefused) Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Moved(campaign, file)).Message);
            else Moved(campaign, file);
        }
    }

    /// <summary>Loads it as a save of another scenario.</summary>
    private static Campaign Moved(Campaign campaign, ScenarioV2 to, Action<JsonNode>? change = null)
    {
        var file = JsonNode.Parse(campaign.Save())!;
        file["state"]!["scenario"] = JsonNode.Parse(Start(to).Save())!["state"]!["scenario"]!.DeepClone();
        if (change is not null) change(file["state"]!["events"]!.AsArray().Select(x => x!["facts"]!).Single(x => x["against"] is not null));
        return Campaign.Load(Scenario.From(to), AccessTests.Sealed(file));
    }

    // Many plays

    /// <summary>
    /// Every government grants, sends and sails, and a war begins on some day. However a play is cut, saved and stepped, it ends the same.
    /// Once it has begun nobody lies in an enemy's port, no port is open to an enemy and no cargo leaves for one.
    /// </summary>
    [Theory]
    [InlineData(0, null)]
    [InlineData(360, null)]
    [InlineData(1440, 1)]
    public void Random_campaigns_with_a_war_end_the_same_however_they_are_played(int delay, int? days)
    {
        var (left, waited) = (0, 0);
        var ports = new[] { A, B, X, Y, C, new StationId("st-c2") };
        for (var seed = 0; seed < 12; seed++)
        {
            var random = new Random(seed);
            var scenario = Scenario.From(World(random.Next(3, 7), delay, Ours, Theirs) with { HistoryDays = days });
            var begins = (scenario.Details!.Wars![0].Day - 1) * Day;
            var (one, other) = (Campaign.Start(scenario, 7), Campaign.Start(scenario, 7));
            for (var minute = 0L; minute < 10 * Day;)
            {
                for (var count = random.Next(1, 4); count > 0; count--)
                {
                    var letter = "abc"[random.Next(3)];
                    var ships = one.State.Fleet.Escorts.Keys.Where(x => x.Value.StartsWith($"sh-{letter}", StringComparison.Ordinal)).ToArray();
                    var (from, to) = (random.GetItems(ports, 1)[0], random.GetItems(ports, 1)[0]);
                    var (office, command) = random.Next(8) switch
                    {
                        0 => ($"leader:gov-{letter}", (Command)new SetAccess($"gov-{"abc"[random.Next(3)]}", random.Next(3) > 0)),
                        1 => ($"po-{letter}f", new MoveFleet(new($"fl-{letter}"), from, to)),
                        2 => ($"po-{letter}f", new StayAt(new($"fl-{letter}"), from, to, random.Next(1, 3))),
                        3 => ($"po-{letter}f", new RecallFleet(new($"fl-{letter}"), to)),
                        4 => ($"po-{letter}1", new SetShipment(new($"st-{letter}1"), to, "supplies", random.Next(0, 4))),
                        5 => ($"po-{letter}1", new SendCargo(new($"st-{letter}1"), to, Goods(random.Next(1, 4)))),
                        _ => ($"po-{letter}f", new DispatchEscort(random.GetItems(ships, 1)[0], to))
                    };
                    var order = new Order(office, one.NextNumber(office), command);
                    var said = one.Preview(order);
                    // Her leader may know less, and has an answer too.
                    if (office.EndsWith('f'))
                    {
                        var asked = order with { InstructedBy = $"leader:gov-{letter}" };
                        Assert.Equal(one.Preview(asked), other.Preview(asked));
                        Assert.Equal(one.Forecast(asked), other.Forecast(asked));
                    }
                    // The check of an order for the minute of the war cannot know of it.
                    if (count == 1 && delay == 0 && one.State.Waiting.IsEmpty && one.Now.Minutes + 1 != begins)
                    {
                        var truth = Campaign.Load(scenario, one.Save());
                        truth.Submit(order);
                        truth.AdvanceTo(truth.Now.Plus(1));
                        var code = truth.State.Log.OfType<OrderRefused>().LastOrDefault(x => x.Order == order)?.Code;
                        Assert.True(said == code || said is null && code == OrderCodes.FuelReserve, $"{command}: {said} but {code}");
                    }
                    one.Submit(order);
                    other.Submit(order);
                }
                var until = minute + random.Next(1, 900);
                At(one, until);
                while (minute < until) At(other, minute = Math.Min(until, minute + random.Next(1, 400)));
                other = Campaign.Load(scenario, other.Save());
                Assert.Equal(one.Checksum(), other.Checksum());
                foreach (var leader in new[] { Leader, Host, Third }) foreach (var _ in one.Alerts(leader, 30)) { }
                if (until < begins) continue;
                Assert.DoesNotContain(one.State.Fleet.Escorts, x => x.Value.Station is { } port && IsEnemy(x.Key.Value[3], port.Value[3]));
                Assert.False(one.State.Agreements.Admits("gov-a", "gov-b") || one.State.Agreements.Admits("gov-b", "gov-a"));
                Assert.DoesNotContain(one.State.Events.All, x => x.Kind == EventKind.CargoSailed && x.Time.Minutes >= begins && IsEnemy(x.Facts.From![3], x.Facts.To![3]));
                waited += one.State.Daybook.Unsent.Count(x => x.Code == OrderCodes.ForeignDestination);
            }
            left += one.State.Log.OfType<EscortDeparted>().Count(x => x.Fuel == 0 && IsEnemy(x.From.Value[3], x.To.Value[3]));
        }
        Assert.True(waited > 0 && (days is not null || left >= 10), $"{left} {waited}");

        static bool IsEnemy(char one, char other) => (one, other) is ('a', 'b') or ('b', 'a');
    }
}
