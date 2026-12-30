using System.Collections.Immutable;
using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>The economy inside a campaign. See docs/plans/economy-wiring.md, whose examples W1 to W6 are the first tests.</summary>
public class SupplyTests
{
    private const string Fleet = "po-af", Leader = "leader:gov-a", Port = "po-a2";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2");

    private static Dictionary<string, long> Of(params (string Good, long Amount)[] goods) => goods.ToDictionary(x => x.Good, x => x.Amount);

    /// <summary>The yard's works wait for ore on some days and not on others. The port runs out of supplies on day 3.</summary>
    internal static ScenarioV2 World(int delay = 0, int? days = null, long fuel = 500)
    {
        var file = VoyageTests.TwoFleets();
        var plan = new EconomyPlan(["fuel", "ore", "plate", "supplies"], "fuel", "supplies",
        [
            new("yard", Of(("ore", 4), ("supplies", 9)), Of(("fuel", 4), ("supplies", 6)), Of(("fuel", fuel), ("supplies", 50)), Of(("fuel", 60)),
                Of(("ore", 90), ("plate", 900), ("supplies", 200)), true, 1),
            new("port", Of(), Of(("fuel", 2), ("supplies", 5)), Of(("fuel", fuel), ("supplies", 13)), Of(("fuel", 20)), Of(("supplies", 90)), false, 0)
        ], [new("escort", "plate", new(9, 5), new(6, 8))], new("ore", 9, "plate", 1));
        return file with
        {
            NewsDelay = delay,
            HistoryDays = days,
            Stations = [.. file.Stations.Select(x => x with { Fuel = null, FuelReserve = null })],
            Economy = new(plan, [.. file.Stations.Select(x => new EconomyStation(x.Id, x.Id.EndsWith('1') ? "yard" : "port"))])
        };
    }

    private static Campaign Start(int delay = 0) => Campaign.Start(Scenario.From(World(delay)), 7);

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    private static void Give(Campaign campaign, string office, Command command, string? instructed = null) =>
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command) { InstructedBy = instructed }).Rejection);

    private static DispatchEscort Send(string ship, string to = "st-a2") => new(new(ship), new(to));
    private static long Stock(Campaign campaign, StationId station, string good) => campaign.State.Stores.Stations[station].Stock[good];
    private static long? Seen(Campaign campaign, string office, StationId station, string good = "fuel") =>
        campaign.Read(office, station)?.Goods.Single(x => x.Good == good).Stock;

    // The worked examples

    [Fact]
    public void W1_a_quiet_day_uses_what_the_class_says()
    {
        var campaign = At(Start(), Day - 1);
        Assert.Equal(500, Stock(campaign, Home, "fuel"));
        Assert.Equal(496, Stock(At(campaign, Day), Home, "fuel"));
        Assert.Equal(492, Stock(At(campaign, 2 * Day), Home, "fuel"));
        Assert.Equal(56, Stock(campaign, Home, "supplies"));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void W2_steps_of_the_clock_and_reloads_change_nothing(int delay)
    {
        var whole = At(Start(delay), 10 * Day + 7);
        var steps = Start(delay);
        for (var minute = 1L; minute <= 10 * Day + 7; minute++)
        {
            At(steps, minute);
            if (minute % 97 == 0 || minute % Day is 0 or 360 or 359) steps = Campaign.Load(Scenario.From(World(delay)), steps.Save());
        }
        Assert.Equal(whole.Checksum(), steps.Checksum());
    }

    [Fact]
    public void W3_in_the_minute_of_the_close_ships_arrive_first_and_leave_last()
    {
        // 240 miles at 12 knots take 1,200 minutes.
        var campaign = Start(360);
        Give(At(campaign, Day - 1201), Fleet, Send("sh-a4", "st-a1"));
        Give(At(campaign, Day - 1), Fleet, Send("sh-a2"));
        At(campaign, Day);
        Assert.Equal(Home, campaign.View().Escorts.Single(x => x.Id.Value == "sh-a4").Station);
        // The works begin to wait on day 1, and the office of the port reads that after the arrival.
        Assert.Equal([EventKind.Arrived, EventKind.ShortageBegan, EventKind.Departed], campaign.Reports("po-a1").Where(x => x.Time.Minutes == Day).Select(x => x.Kind));
        // The day has closed without the sailing, which took its fuel after it.
        Assert.Equal(500 - 4, campaign.State.Daybook.Closings[^1].Stock[Home]["fuel"]);
        Assert.Equal(500 - 4 - 12, Stock(campaign, Home, "fuel"));
        Assert.Equal(500 - 4 - 12, campaign.Reports(Leader).Last(x => x.Kind == EventKind.Departed && x.Facts.Ship == "sh-a2").Facts.FuelLeft);
    }

    [Fact]
    public void W4_a_shortage_has_a_first_and_a_last_day()
    {
        EconomyEntry[] Missing(long day, params (string Code, string Good, long Amount)[] lacks) => [.. lacks.Select(x => new EconomyEntry(day, x.Code, "st-a2", x.Good, x.Amount))];
        var book = new Daybook();
        var found = new List<string>();
        void Close(long day, params (string, string, long)[] lacks)
        {
            (book, var begun, var ended) = book.After(day, Missing(day, lacks), "supplies");
            found.AddRange(begun.Select(x => $"{day} begins {x.Trouble.Code} {x.Trouble.Good} {x.Missing}"));
            found.AddRange(ended.Select(x => $"{day} ends {x.Code} {x.Good} after {day - x.Since}"));
        }
        Close(1);
        Close(2, ("WORKS_WAITING", "ore", 0));
        foreach (var day in new[] { 3, 4, 5, 6 }) Close(day, ("SHORT", "supplies", 2));
        // With supplies the works can go again.
        Close(7, ("SHORT", "fuel", 1));
        Close(8);
        Assert.Equal(["2 begins WORKS_WAITING ore 0", "3 begins SHORT supplies 2", "7 begins SHORT fuel 1", "7 ends SHORT supplies after 4", "7 ends WORKS_WAITING ore after 5", "8 ends SHORT fuel after 1"], found);
        Assert.Empty(book.Troubles);
    }

    [Fact]
    public void A_shortage_is_told_on_its_first_day_only()
    {
        var campaign = At(Start(), 8 * Day);
        var told = campaign.Reports(Leader).Where(x => x.Facts.Station == "st-a2").ToList();
        var began = Assert.Single(told);
        Assert.Equal((EventKind.ShortageBegan, 3 * Day, "SHORT", "supplies", 2L), (began.Kind, began.Time.Minutes, began.Reason, began.Facts.Good, began.Facts.Missing!.Value));
        Assert.Equal([new TroubleReading("SHORT", "supplies", 3)], campaign.Read(Leader, Away)!.Troubles);
        // The works need 9 ore, 4 come a day, and they start before the day's ore is in.
        Assert.Equal(["ShortageBegan day 1 ", "ShortageEnded day 4 3", "ShortageBegan day 5 ", "ShortageEnded day 6 1", "ShortageBegan day 7 ", "ShortageEnded day 8 1"],
            campaign.Reports("po-a1").Where(x => x.Facts.Station == "st-a1" && x.Facts.Good is not null).Select(x => $"{x.Kind} day {x.Time.Minutes / Day} {x.Facts.Days}"));
        Assert.DoesNotContain(campaign.Reports("leader:gov-b"), x => x.Facts.Station is "st-a1" or "st-a2");
    }

    [Fact]
    public void W5_the_office_of_the_port_reads_at_once_and_the_leader_when_the_news_arrive()
    {
        var campaign = At(Start(360), Day);
        Assert.Equal((498, 500), (Seen(campaign, Port, Away), Seen(campaign, Leader, Away)));
        Assert.Equal((1L, true, 0L, false), (campaign.Read(Port, Away)!.Day, campaign.Read(Port, Away)!.IsPresent, campaign.Read(Leader, Away)!.Day, campaign.Read(Leader, Away)!.IsPresent));
        At(campaign, Day + 359);
        Assert.Equal((0L, 500), (campaign.Read(Leader, Away)!.Day, Seen(campaign, Leader, Away)));
        At(campaign, Day + 360);
        Assert.Equal((1L, 498), (campaign.Read(Leader, Away)!.Day, Seen(campaign, Leader, Away)));
        // The leader lives in the yard's port and sees it.
        Assert.True(campaign.Read(Leader, Home)!.IsPresent);
        // Nobody else, and not of a station that is not there.
        foreach (var other in new[] { "leader:gov-b", "po-b1", Fleet, "po-a1", "ch-a0", "nobody" }) Assert.Null(campaign.Read(other, Away));
        Assert.Null(campaign.Read(Leader, new("st-x")));
    }

    [Fact]
    public void The_leader_counts_a_sailing_once_she_has_heard_of_it_and_a_newer_close_takes_its_place()
    {
        var campaign = Start(1440);
        Give(At(campaign, 100), Fleet, Send("sh-a4", "st-a1"));
        Assert.Equal((500, 488), (Seen(At(campaign, 101), Leader, Away), Seen(campaign, Port, Away)));
        Assert.Equal(500, Seen(At(campaign, 1540), Leader, Away));
        Assert.Equal((488, 0L), (Seen(At(campaign, 1541), Leader, Away), campaign.Read(Leader, Away)!.Day));
        Assert.Equal((486, 1L), (Seen(At(campaign, 2880), Leader, Away), campaign.Read(Leader, Away)!.Day));
        Assert.Equal(484, Seen(campaign, Port, Away));
    }

    [Fact]
    public void News_of_a_shortage_take_as_long_as_all_others()
    {
        bool Knows(long minute, string office) => At(Start(360), minute).Reports(office).Any(x => x.Kind == EventKind.ShortageBegan && x.Facts.Station == "st-a2");
        Assert.Equal((true, false, true), (Knows(3 * Day, Port), Knows(3 * Day + 359, Leader), Knows(3 * Day + 360, Leader)));
    }

    [Fact]
    public void A_sailing_in_the_minute_of_a_close_counts_on_top_of_it()
    {
        var campaign = Start(360);
        Give(At(campaign, Day - 1), Fleet, Send("sh-a4", "st-a1"));
        At(campaign, Day + 359);
        Assert.Equal((0L, 500), (campaign.Read(Leader, Away)!.Day, Seen(campaign, Leader, Away)));
        At(campaign, Day + 360);
        Assert.Equal((1L, 500 - 2 - 12), (campaign.Read(Leader, Away)!.Day, Seen(campaign, Leader, Away)));
    }

    [Fact]
    public void W6_a_world_without_an_economy_closes_no_day()
    {
        var campaign = Campaign.Start(Scenario.From(VoyageTests.TwoFleets() with { NewsDelay = 360 }), 7);
        Give(campaign, Fleet, Send("sh-a4", "st-a1"));
        At(campaign, 5 * Day);
        Assert.Equal((28, 0L), (Stock(campaign, Away, "fuel"), campaign.State.Stores.Day));
        Assert.True(campaign.State.Daybook is { Troubles.IsEmpty: true, Closings.IsEmpty: true });
        var read = campaign.Read(Leader, Away)!;
        Assert.Null(read.Day);
        Assert.Equal(new GoodReading("fuel", "fuel", "t", 28, null, 20, null, 0, 0, 0, 0, true), Assert.Single(read.Goods));
        Assert.Empty(campaign.ShortDays(Leader, Away)!);
    }

    // Orders

    [Fact]
    public void Ships_and_the_reserve_use_the_good_that_the_plan_names()
    {
        var campaign = Start();
        Give(campaign, Port, new SetFuelReserve(Away, 495));
        At(campaign, 1);
        Assert.Equal(OrderCodes.FuelReserve, campaign.Preview(Send("sh-a4", "st-a1")));
        Assert.Equal(495, campaign.Read(Port, Away)!.Goods.Single(x => x.Good == "fuel").Reserve);
        Give(campaign, Port, new SetFuelReserve(Away, 488));
        At(campaign, 2);
        Assert.Null(campaign.Preview(Send("sh-a4", "st-a1")));
    }

    /// <summary>The yard has little fuel and keeps 60 back. The convoy needs 24.</summary>
    private static Campaign Scarce(string leaderAt, bool hasEconomy, long fuel, int delay = 360)
    {
        var file = hasEconomy ? World(delay, fuel: fuel) : VoyageTests.TwoFleets() with { NewsDelay = delay };
        return Campaign.Start(Scenario.From(file with
        {
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = leaderAt } : x)],
            // The holder of the fleet's office, aboard sh-a5, is in the other port.
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a5" ? x with { Station = "st-a2" } : x)],
            Stations = [.. file.Stations.Select(x => hasEconomy || x.Id != "st-a1" ? x : x with { Fuel = (int)fuel, FuelReserve = 60 })],
            Fixture = file.Fixture! with { Meetings = [], Convoys = [file.Fixture.Convoys[0]] }
        }), 7);
    }

    /// <summary>What the leader, if she instructs, or else the fleet's office expects of the convoy's promise.</summary>
    private static string Ahead(Campaign campaign, bool isLeader) => string.Join(' ', campaign.Forecast(
        new(Fleet, campaign.NextNumber(Fleet), new SailConvoy(new("cv-1"), [new("sh-a1"), new("sh-a2")])) { InstructedBy = isLeader ? Leader : null }).Select(x => $"{x.Id} {x.Outcome}"));

    private const string Kept = "pr-1 Kept", Missed = "pr-1 Missed";

    /// <summary>90 of fuel, of which 30 may leave. A ship of the other fleet takes 12, so the convoy cannot sail.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_look_ahead_does_not_show_a_sailing_that_is_still_news_to_come(bool hasEconomy)
    {
        var campaign = Scarce("st-a2", hasEconomy, 90);
        Give(campaign, "po-ad", Send("sh-a3"));
        At(campaign, 1);
        Assert.Equal((Kept, Kept), (Ahead(campaign, true), Ahead(campaign, false)));
        At(campaign, 360);
        Assert.Equal((Kept, Kept), (Ahead(campaign, true), Ahead(campaign, false)));
        Assert.Equal(Missed, Ahead(At(campaign, 361), true));
        // Nobody tells the fleet's office of a ship of another fleet.
        Assert.Equal(Kept, Ahead(campaign, false));
        Assert.Equal(OrderCodes.FuelReserve, campaign.Preview(new SailConvoy(new("cv-1"), [new("sh-a1"), new("sh-a2")])));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void In_a_look_ahead_an_office_counts_the_ships_that_it_sent_itself(bool hasEconomy)
    {
        var campaign = Scarce("st-a2", hasEconomy, 90);
        Give(campaign, Fleet, Send("sh-a4", "st-a1"));
        Give(At(campaign, 1300), Fleet, Send("sh-a4"));
        At(campaign, 1301);
        Assert.Equal((Kept, Missed), (Ahead(campaign, true), Ahead(campaign, false)));
    }

    [Fact]
    public void Whoever_is_in_the_port_or_holds_its_office_looks_ahead_with_the_stock_that_is_there()
    {
        var campaign = Scarce("st-a1", true, 90);
        Give(campaign, "po-ad", Send("sh-a3"));
        Assert.Equal(Missed, Ahead(At(campaign, 1), true));
        // The holder of the yard's office is aboard a ship in the other port.
        var file = World(360, fuel: 90);
        campaign = Campaign.Start(Scenario.From(file with { Posts = [.. file.Posts.Select(x => x.Id switch { "po-a1" => x with { Holder = "ch-a3" }, "po-a2" => x with { Holder = null }, _ => x })] }), 7);
        Give(campaign, "po-ad", Send("sh-a3"));
        Assert.Equal(78, Known(At(campaign, 1), file, "ch-a3"));
        // Without the office she does not know.
        campaign = Start(360);
        Give(campaign, "po-ad", Send("sh-a3"));
        Assert.Equal(500, Known(At(campaign, 1), World(360), "ch-a3"));
    }

    /// <summary>She is aboard a ship in the other port and holds the office of the yard herself.</summary>
    [Fact]
    public void A_leader_with_the_office_of_a_port_reads_what_is_there()
    {
        var file = World(360);
        var campaign = Campaign.Start(Scenario.From(file with
        {
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = null, Escort = "sh-a4", Abilities = new(10, 10, 10) }
                : x.Escort == "sh-a4" ? x with { Escort = "sh-a2" } : x)],
            Posts = [.. file.Posts.Select(x => x.Id == "po-a1" ? x with { Holder = "ch-a0" } : x.Holder == "ch-a0" ? x with { Holder = null } : x)]
        }), 7);
        Give(campaign, "po-ad", Send("sh-a3"));
        var reading = At(campaign, 1).Read(Leader, Home)!;
        Assert.Equal((true, 488L), (reading.IsPresent, reading.Goods.Single(x => x.Good == "fuel").Stock));
    }

    /// <summary>The stock of the yard with which this person looks ahead.</summary>
    internal static long Known(Campaign campaign, ScenarioV2 file, string person, string good = "fuel")
    {
        var scenario = Scenario.From(file);
        var offices = new Offices(file);
        var news = new NewsRules(scenario, offices);
        return new SupplyRules(scenario, offices, new PeopleRules(scenario, offices, news), news, new(new(scenario), offices, new(scenario, offices, news), new(scenario, offices))).AsKnownTo(campaign.State, person).Stores.Stations[Home].Stock[good];
    }

    /// <summary>Her own ship leaves the yard and that day is cut. Later a ship of the other fleet leaves, which nobody tells her.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(30)]
    public void What_an_officer_read_of_the_fuel_outlives_the_cut(int days)
    {
        var file = VoyageTests.TwoFleets();
        file = file with { NewsDelay = 360, HistoryDays = days, Stations = [.. file.Stations.Select(x => x with { Fuel = 200, FuelReserve = 20 })] };
        // The holder of the fleet's office is in the other port.
        file = file with
        {
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a5" ? x with { Station = "st-a2" } : x)],
            Fixture = file.Fixture! with { Meetings = [], Convoys = [file.Fixture.Convoys[0]] }
        };
        var campaign = Campaign.Start(Scenario.From(file), 7);
        foreach (var (minute, to) in new[] { (0L, "st-a1"), (1300L, "st-a2"), (2600L, "st-a1") }) Give(At(campaign, minute), Fleet, Send("sh-a4", to));
        Give(At(campaign, 3 * Day), "po-ad", Send("sh-a3"));
        At(campaign, 6 * Day);
        Assert.Equal(days == 1, campaign.State.Events.Since > 2);
        Assert.Equal((176, 188, 176), (Stock(campaign, Home, "fuel"), Known(campaign, file, "ch-a4"), Known(campaign, file, "ch-a0")));
    }

    /// <summary>
    /// Where days close, only the sailings since yesterday's close count. With a cut by number even yesterday can go. Her ship leaves
    /// the yard on that day and then leaves the other port too, before the eyes of the leader, so nothing else keeps the first sailing.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(30_000)]
    public void With_an_economy_too_what_an_officer_read_of_the_fuel_outlives_the_cut(int most)
    {
        var file = World(360);
        file = file with
        {
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = "st-a2" } : x)],
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a5" ? x with { Station = "st-a2" } : x)],
            Fixture = file.Fixture! with { Meetings = [], Convoys = [file.Fixture.Convoys[0]] }
        };
        var campaign = Campaign.Start(Scenario.From(file), 7);
        campaign.MostRecords = most;
        Give(At(campaign, Day), Fleet, Send("sh-a1"));
        Give(At(campaign, Day + 900), "po-ad", Send("sh-a3"));
        Give(At(campaign, Day + 1210), Fleet, Send("sh-a1", "st-a1"));
        At(campaign, 2 * Day);
        Assert.Equal(most == 0 ? 2 : 0, campaign.State.Events.Since);
        Assert.Equal((500 - 8 - 24, 500 - 8 - 12), (Stock(campaign, Home, "fuel"), Known(campaign, file, "ch-a4")));
        Assert.Equal(campaign.Save(), Campaign.Load(Scenario.From(file), campaign.Save()).Save());
    }

    [Fact]
    public void A_look_ahead_puts_a_sailing_in_the_minute_of_a_close_after_it()
    {
        var file = World(360);
        file = file with { Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a5" ? x with { Station = "st-a2" } : x)], Fixture = file.Fixture! with { Convoys = [file.Fixture.Convoys[0]] } };
        var campaign = Campaign.Start(Scenario.From(file), 7);
        Give(At(campaign, Day - 1), Fleet, Send("sh-a2"));
        At(campaign, Day);
        Assert.Equal((500 - 4 - 12, 500 - 4 - 12), (Stock(campaign, Home, "fuel"), Known(campaign, file, "ch-a4")));
    }

    /// <summary>87 of fuel, of which 27 may leave. The yard uses 4 a day, so from the close of day 1 on 24 are too much. Everyone can count that.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_look_ahead_counts_the_days_that_have_closed_since(bool isLeader)
    {
        var campaign = Scarce("st-a2", true, 87);
        foreach (var (minute, outcome) in new[] { (1438L, Kept), (Day - 1, Missed), (Day, Missed), (Day + 1, Missed), (Day + 359, Missed), (Day + 360, Missed) })
            Assert.Equal((minute, outcome), (minute, Ahead(At(campaign, minute), isLeader)));
    }

    [Fact]
    public void A_shortage_stays_out_of_the_reading_until_its_news_arrive()
    {
        var campaign = At(Start(360), 3 * Day + 359);
        Assert.Equal((0, 1), (campaign.Read(Leader, Away)!.Troubles.Count, campaign.Read(Port, Away)!.Troubles.Count));
        Assert.Equal([new TroubleReading("SHORT", "supplies", 3)], At(campaign, 3 * Day + 360).Read(Leader, Away)!.Troubles);
    }

    [Fact]
    public void The_desk_reads_what_the_leader_was_told()
    {
        var scenario = Scenario.From(World(360));
        var campaign = At(Campaign.Start(scenario, 7), Day);
        var facts = new LeaderFacts(campaign, new(scenario, default, "gov-a", 14400, "di-1", 14999, 43200));
        Assert.Equal((500, 20), (facts.Stock("st-a2")!.Fuel, facts.Stock("st-a2")!.Reserve));
        Assert.Equal(0, facts.Read("st-a2")!.Day);
        Assert.Null(facts.Stock("st-b1"));
        Assert.Null(facts.Read("st-b1"));
        At(campaign, Day + 360);
        Assert.Equal(498, facts.Stock("st-a2")!.Fuel);
    }

    // Scenarios

    public static TheoryData<string, string> Faults => new()
    {
        { "version", "INVALID" }, { "fuel", "FUEL" }, { "no fuel", "FUEL" }, { "station missing", "ECONOMY_STATIONS" }, { "station unknown", "ECONOMY_STATIONS" },
        { "class", "ECONOMY_CLASS Station 'st-a1' has the unknown class 'town'." }, { "good", "ECONOMY_GOOD Ships burn the unknown good 'coal'." }
    };

    [Theory]
    [MemberData(nameof(Faults))]
    public void A_faulty_economy_is_refused(string fault, string code)
    {
        var file = World();
        var economy = file.Economy!;
        file = fault switch
        {
            "version" => VoyageTests.TwoFleets() with { SchemaVersion = 2, Fitness = null, NewsDelay = null, Characters = [.. file.Characters.Select(x => x with { Abilities = null })], Economy = economy },
            "fuel" => file with { Stations = VoyageTests.TwoFleets().Stations },
            "no fuel" => file with { Economy = null },
            "station missing" => file with { Economy = economy with { Stations = economy.Stations[1..] } },
            "station unknown" => file with { Economy = economy with { Stations = [.. economy.Stations, new("st-x", "port")] } },
            "class" => file with { Economy = economy with { Stations = [.. economy.Stations.Select(x => x.Id == "st-a1" ? x with { Class = "town" } : x)] } },
            _ => file with { Economy = economy with { Plan = economy.Plan with { ShipGood = "coal" } } }
        };
        Assert.Equal(code == "INVALID" ? "ECONOMY" : code, Assert.Throws<InvalidDataException>(() => ScenarioCheck.Inspect(Scenario.From(file))).Message);
    }

    [Fact]
    public void The_order_of_the_file_does_not_matter_and_every_figure_does()
    {
        var file = World();
        var (plan, stations) = (file.Economy!.Plan, file.Economy.Stations);
        static IReadOnlyDictionary<string, long> Back(IReadOnlyDictionary<string, long> goods) => goods.Reverse().ToDictionary();
        string Name(EconomyBlock economy) => StateCodec.Fingerprint(Scenario.From(file with { Economy = economy }));
        var name = Name(new(plan, stations));
        Assert.Equal(name, Name(new(plan with
        {
            Goods = [.. plan.Goods.Reverse()],
            Classes = [.. plan.Classes.Reverse().Select(x => x with { Makes = Back(x.Makes), Uses = Back(x.Uses), Opening = Back(x.Opening), Reserve = Back(x.Reserve), Full = Back(x.Full) })]
        }, [.. stations.Reverse()])));
        Assert.NotEqual(name, Name(new(plan with { Works = plan.Works! with { InputAmount = 8 } }, stations)));
        Assert.NotEqual(name, Name(new(plan, [stations[0] with { WorksPerDay = 2 }, .. stations[1..]])));
        Assert.NotEqual(name, Name(new(plan with { Classes = [plan.Classes[0] with { Makes = Of(("ore", 5), ("supplies", 9)) }, plan.Classes[1]] }, stations)));
    }

    [Fact]
    public void The_sample_shows_works_that_wait_and_a_port_that_runs_out()
    {
        using var file = File.OpenRead(Repo.PathTo("samples/supply.json"));
        var scenario = new JsonScenarioSource(allowFixture: true).Load(file);
        Assert.EndsWith("Goods=5", ScenarioCheck.Inspect(scenario));
        var campaign = At(Campaign.Start(scenario, 7), 13 * Day);
        Assert.Equal(["st-a1 WORKS_WAITING iron 7", "st-a2 SHORT supplies 12"], campaign.State.Daybook.Troubles.Where(x => x.Station.StartsWith("st-a")).Select(x => $"{x.Station} {x.Code} {x.Good} {x.Since}"));
    }

    // Saves

    public static TheoryData<string> Damages => ["stock below 0", "stock missing", "good missing", "trouble without a beginning", "trouble of the future", "trouble of a good nobody uses",
        "no closing", "closing of another day", "closing with a stock below 0", "closing without a station", "closing with other troubles", "no end of the day", "end of the day twice", "end of another day", "another phase",
        "shortages forgotten", "shortage twice", "shortages in another order", "beginning at another minute"];

    [Theory]
    [MemberData(nameof(Damages))]
    public void A_damaged_save_is_refused(string what)
    {
        var scenario = Scenario.From(World(360));
        var save = At(Campaign.Start(scenario, 7), 4 * Day + 10).Save();
        Campaign.Load(scenario, Changed(_ => { }));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Changed(state =>
        {
            var pending = state["pending"]!.AsArray();
            var end = pending.Single(x => x!["dayEnd"] is not null)!;
            var closings = state["closings"]!.AsArray();
            switch (what)
            {
                case "stock below 0": state["stocks"]![0]!["stock"]![0] = -1; break;
                case "stock missing": state["stocks"]!.AsArray().RemoveAt(0); break;
                case "good missing": state["stocks"]![0]!["stock"]!.AsArray().RemoveAt(0); break;
                case "trouble without a beginning": state["troubles"]![0]!["since"] = 2; closings[1]!["troubles"]![0]!["since"] = 2; closings[0]!["troubles"]![0]!["since"] = 2; break;
                case "trouble of the future": state["troubles"]![0]!["since"] = 5; closings[1]!["troubles"]![0]!["since"] = 5; break;
                case "trouble of a good nobody uses": state["troubles"]![0]!["good"] = "plate"; closings[1]!["troubles"]![0]!["good"] = "plate"; break;
                case "no closing": state.AsObject().Remove("closings"); break;
                case "closing of another day": closings[0]!["day"] = 2; break;
                case "closing with a stock below 0": closings[0]!["stock"]![0]![0] = -1; break;
                case "closing without a station": closings[0]!["stock"]!.AsArray().RemoveAt(0); break;
                case "closing with other troubles": closings[1]!.AsObject().Remove("troubles"); break;
                case "no end of the day": pending.Remove(end); break;
                case "end of the day twice":
                    var copy = end.DeepClone();
                    copy["sequence"] = (long)state["lastSequence"]! + 1;
                    state["lastSequence"] = (long)state["lastSequence"]! + 1;
                    pending.Insert(pending.IndexOf(end) + 1, copy);
                    break;
                case "end of another day": end["time"] = 6 * Day; break;
                case "another phase": end["phase"] = 20; break;
                case "shortages forgotten": state.AsObject().Remove("troubles"); closings[1]!.AsObject().Remove("troubles"); break;
                case "shortage twice":
                    foreach (var list in new[] { state["troubles"]!.AsArray(), closings[1]!["troubles"]!.AsArray() }) list.Insert(1, list[0]!.DeepClone());
                    break;
                case "shortages in another order":
                    foreach (var list in new[] { state["troubles"]!.AsArray(), closings[1]!["troubles"]!.AsArray() })
                    {
                        var first = list[0]!;
                        list.RemoveAt(0);
                        list.Add(first);
                    }
                    break;
                // The last events are those of the close, so the times stay in order.
                case "beginning at another minute": state["events"]!.AsArray()[^1]!["time"] = 4 * Day + 1; break;
            }
        }))).Message);

        byte[] Changed(Action<JsonNode> change)
        {
            var file = JsonNode.Parse(save)!;
            change(file["state"]!);
            file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
            return Encoding.UTF8.GetBytes(file.ToJsonString());
        }
    }

    /// <summary>Whoever hears of a sailing counts from what it left, so a departure without that figure would stop a reading.</summary>
    [Theory]
    [InlineData(true, null)]
    [InlineData(true, -1)]
    [InlineData(false, null)]
    [InlineData(false, -1)]
    public void A_save_with_a_departure_that_left_no_fuel_figure_is_refused(bool hasEconomy, int? left)
    {
        var scenario = Scenario.From(hasEconomy ? World(360) : VoyageTests.TwoFleets() with { NewsDelay = 360 });
        var campaign = Campaign.Start(scenario, 7);
        Give(campaign, Fleet, Send("sh-a4", "st-a1"));
        var file = JsonNode.Parse(At(campaign, 500).Save())!;
        Campaign.Load(scenario, Encoding.UTF8.GetBytes(file.ToJsonString()));
        var facts = Assert.Single(file["state"]!["events"]!.AsArray(), x => x!["facts"]?["fuelLeft"] is not null)!["facts"]!.AsObject();
        if (left is { } number) facts["fuelLeft"] = number; else facts.Remove("fuelLeft");
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Encoding.UTF8.GetBytes(file.ToJsonString()))).Message);
    }

    /// <summary>33 of fuel, 20 kept back, 12 for the ship, and the close of the day takes 2.</summary>
    [Fact]
    public void A_check_in_the_last_minute_of_a_day_counts_its_close()
    {
        var campaign = At(Campaign.Start(Scenario.From(World(0, fuel: 33)), 7), Day - 2);
        Assert.Null(campaign.Preview(Send("sh-a4", "st-a1")));
        Assert.Equal(OrderCodes.FuelReserve, At(campaign, Day - 1).Preview(Send("sh-a4", "st-a1")));
        Give(campaign, Fleet, Send("sh-a4", "st-a1"));
        Assert.Equal(OrderCodes.FuelReserve, Assert.IsType<OrderRefused>(At(campaign, Day).View().Log[^1]).Code);
    }

    /// <summary>The report of her own order says what is left. Another ship took fuel before it, and she has not heard of that one.</summary>
    [Fact]
    public void A_leader_learns_the_stock_from_the_report_of_her_own_order()
    {
        var file = World(1440);
        file = file with
        {
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a5" ? x with { Station = "st-a2" } : x)],
            Fixture = file.Fixture! with { Meetings = [], Convoys = [file.Fixture.Convoys[0]] }
        };
        var campaign = Campaign.Start(Scenario.From(file), 7);
        Give(At(campaign, 99), Fleet, Send("sh-a4", "st-a1"));
        Assert.Equal(500, Seen(At(campaign, 199), Leader, Away));
        Give(campaign, "po-ad", Send("sh-a5", "st-a1"), Leader);
        Assert.Equal(500 - 24, Seen(At(campaign, 200), Leader, Away));
    }
}
