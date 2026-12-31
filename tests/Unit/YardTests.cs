using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>The three orders for a station: keep a good back, lay down a hull, begin the project. The examples are those of docs/plans/yard-orders.md.</summary>
public class YardTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", Harbor = "po-a2";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2");
    private static readonly LayDownHull Escort = new(Home, "escort", new("fl-a"));

    internal static readonly EventKind[] OnlyWithAnEconomy =
        [EventKind.ShortageBegan, EventKind.ShortageEnded, EventKind.HullLaidDown, EventKind.HullFinished, EventKind.ProjectBegun, EventKind.ProjectEnded, EventKind.CargoSailed, EventKind.CargoArrived, EventKind.WarBegan,
            EventKind.BattleBegan, EventKind.BattleEnded, EventKind.ShipReported, EventKind.ShipSunk, EventKind.GunsReported,
            EventKind.EnemySeen, EventKind.ZoneHeld];

    /// <summary>The world of the supply tests with plate in the yard, hulls of three days and a project of five.</summary>
    internal static ScenarioV2 Building(ScenarioV2 file)
    {
        var plan = file.Economy!.Plan;
        return file with
        {
            Economy = file.Economy with
            {
                Plan = plan with
                {
                    Classes = [.. plan.Classes.Select(x => x.HasYard ? x with { Opening = new Dictionary<string, long>(x.Opening) { ["plate"] = 60 } } : x)],
                    Hulls = [new("escort", "plate", new(3, 5), new(2, 8))],
                    Project = new(5, "plate", 6)
                }
            }
        };
    }

    /// <summary>The sample, whose news take 360 minutes. The leader is where the yard is not.</summary>
    private static ScenarioV2 Sample(int delay = 360)
    {
        using var stream = File.OpenRead(Repo.PathTo("samples/supply.json"));
        var file = new JsonScenarioSource(allowFixture: true).Load(stream).Details!;
        return file with { NewsDelay = delay, Fixture = null, Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = Away.Value } : x)] };
    }

    private static Campaign Start(ScenarioV2? file = null) => Campaign.Start(Scenario.From(file ?? Sample()), 7);

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    private static Campaign Give(Campaign campaign, string office, Command command, string? instructed = null)
    {
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command) { InstructedBy = instructed }).Rejection);
        return campaign;
    }

    private static long Stock(Campaign campaign, string good) => campaign.State.Stores.Stations[Home].Stock[good];
    private static string? Refusal(Campaign campaign) => campaign.View().Log.OfType<OrderRefused>().LastOrDefault()?.Code;
    private static HullReading? Hull(Campaign campaign, string office = Leader) => campaign.Read(office, Home)!.Hull;
    private static Report? Heard(Campaign campaign, string office, EventKind kind) => campaign.Reports(office).SingleOrDefault(x => x.Kind == kind);

    // The worked examples

    [Fact]
    public void Y1_a_yard_takes_its_steel_day_by_day()
    {
        var campaign = Give(Start(), Yard, Escort);
        var steel = new List<long>();
        for (var day = 1; day <= 9; day++)
        {
            steel.Add(Stock(At(campaign, day * Day), "steel"));
            Assert.Equal(day == 9 ? null : new HullReading("escort", "fl-a", day, 9), Hull(campaign, Yard));
        }
        Assert.Equal([39, 38, 37, 36, 35, 34, 29, 24, 19], steel);
        Assert.Equal(("escort", "fl-a", "st-a1", 9 * Day), Heard(campaign, Yard, EventKind.HullFinished) is { } done ? (done.Facts.Subject, done.Facts.Fleet, done.Facts.Station, done.Time.Minutes) : default);
    }

    [Fact]
    public void Y2_a_yard_builds_one_hull_at_a_time()
    {
        var campaign = At(Give(Start(), Yard, Escort), 5 * Day);
        Assert.Equal(EconomyCodes.YardBusy, campaign.Preview(Escort, Yard));
        Assert.Equal(EconomyCodes.YardBusy, Refusal(At(Give(campaign, Yard, Escort), 5 * Day + 1)));
        // An order of the last minute of day 9 acts after its close.
        At(campaign, 9 * Day - 1);
        Assert.Null(campaign.Preview(Escort, Yard));
        Assert.Equal(new("escort", "fl-a", 0, 9), Hull(At(Give(campaign, Yard, Escort), 9 * Day), Yard));
    }

    [Fact]
    public void Y4_the_project_yields_once_and_makes_hulls_cheaper()
    {
        var campaign = Give(Start(), Leader, new BeginProject(Home));
        Assert.Null(campaign.Project(Leader));
        Assert.Equal(new(Home, 20, 21, "essence", 8), At(campaign, 21 * Day - 1).Project(Leader));
        Assert.Equal(0, Stock(campaign, "essence"));
        Assert.Equal((8, 21), (Stock(At(campaign, 21 * Day), "essence"), campaign.Project(Leader)!.DaysDone));
        Assert.Equal((21 * Day, "st-a1"), Heard(campaign, Yard, EventKind.ProjectEnded) is { } end ? (end.Time.Minutes, end.Facts.Station) : default);
        Assert.Equal(6, Hull(At(Give(campaign, Yard, Escort), 21 * Day + 1), Yard)!.Days);
        Assert.Equal(EconomyCodes.ProjectTaken, Refusal(At(Give(campaign, Leader, new BeginProject(Away)), 21 * Day + 2)));
        // Of another government's project nobody reads, and an office of a station reads of none.
        Assert.All([Yard, "ch-a0", "leader:gov-b", "nobody"], x => Assert.Null(campaign.Project(x)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Y5_the_leader_hears_of_a_hull_like_of_other_news(bool isHerOrder)
    {
        var campaign = At(Start(), 100);
        At(Give(campaign, Yard, Escort, isHerOrder ? Leader : null), 101);
        var hull = new HullReading("escort", "fl-a", 0, 9);
        Assert.Equal(hull, Hull(campaign, Yard));
        Assert.Equal(isHerOrder ? hull : null, Hull(campaign));
        var second = new Order(Yard, 9, Escort) { InstructedBy = Leader };
        Assert.Equal(isHerOrder ? EconomyCodes.YardBusy : null, campaign.Preview(second));
        Assert.Equal(isHerOrder ? hull : null, Hull(At(campaign, 460)));
        Assert.Equal(isHerOrder ? 101 : null, Heard(campaign, Leader, EventKind.HullLaidDown)?.Told.Minutes);
        // The other office of the port hears nothing of it.
        Assert.Equal(hull, Hull(At(campaign, 461)));
        Assert.Equal((isHerOrder ? 101 : 461, EconomyCodes.YardBusy), (Heard(campaign, Leader, EventKind.HullLaidDown)!.Told.Minutes, campaign.Preview(second)));
        Assert.Null(Heard(campaign, Harbor, EventKind.HullLaidDown));
        // The days are those of the last close she has heard of.
        Assert.Equal(0, Hull(At(campaign, Day + 359))!.DaysDone);
        Assert.Equal(1, Hull(At(campaign, Day + 360))!.DaysDone);
        Assert.Equal((8, null), (Hull(At(campaign, 9 * Day + 359))!.DaysDone, Hull(campaign, Yard)));
        Assert.Null(Hull(At(campaign, 9 * Day + 360)));
    }

    // Who may, and what is refused

    public static TheoryData<string, Command, string?> Orders => new()
    {
        { Yard, Escort, null },
        { Yard, Escort with { Hull = "raft" }, EconomyCodes.UnknownHullClass },
        { Yard, Escort with { Fleet = new("fl-x") }, OrderCodes.UnknownFleet },
        { Yard, Escort with { Fleet = new("fl-b") }, EconomyCodes.ForeignFleet },
        { Yard, Escort with { Station = new("st-x") }, OrderCodes.UnknownStation },
        { Harbor, Escort with { Station = Away }, EconomyCodes.NoYard },
        { Harbor, Escort, OrderCodes.NotAuthorized },
        { Leader, Escort, OrderCodes.NotAuthorized },
        { Harbor, new SetReserve(Away, "supplies", 0), null },
        { Harbor, new SetReserve(Away, "supplies", 5_000_000_000), null },
        { Harbor, new SetReserve(Away, "supplies", -1), OrderCodes.Amount },
        { Harbor, new SetReserve(Away, "coal", 1), EconomyCodes.UnknownGood },
        { Harbor, new SetReserve(new("st-x"), "supplies", 1), OrderCodes.UnknownStation },
        { Yard, new SetReserve(Away, "supplies", 1), OrderCodes.NotAuthorized },
        { Leader, new SetReserve(Away, "supplies", 1), OrderCodes.NotAuthorized },
        { Leader, new BeginProject(Away), null },
        { Leader, new BeginProject(new("st-x")), OrderCodes.UnknownStation },
        { Leader, new BeginProject(new("st-b1")), OrderCodes.NotAuthorized },
        { Yard, new BeginProject(Home), OrderCodes.NotAuthorized }
    };

    /// <summary>The check before an order and the order itself agree, for the office alone and on its leader's word.</summary>
    [Theory]
    [MemberData(nameof(Orders))]
    public void Each_order_is_carried_out_or_refused_with_its_reason(string office, Command command, string? code)
    {
        foreach (var instructed in office == Leader ? new string?[] { null } : [null, Leader])
        {
            var campaign = Start();
            Assert.Equal(code, campaign.Preview(command, office));
            Assert.Equal(code, campaign.Preview(new Order(office, 1, command) { InstructedBy = instructed }));
            At(Give(campaign, office, command, instructed), 1);
            Assert.Equal(code, Refusal(campaign));
            Assert.Equal(code is null, campaign.View().Log.OfType<OrderCarriedOut>().Any());
        }
    }

    [Fact]
    public void Without_an_economy_there_is_nothing_to_build()
    {
        var campaign = Start(VoyageTests.TwoFleets());
        Assert.Equal(EconomyCodes.UnknownHullClass, campaign.Preview(Escort, Yard));
        Assert.Equal(EconomyCodes.NoProject, campaign.Preview(new BeginProject(Home), Leader));
        // What ships burn is there, and both orders for it do the same.
        At(Give(campaign, Harbor, new SetReserve(Away, "fuel", 33)), 1);
        Assert.Equal(33, campaign.View().Stations.Single(x => x.Id == Away).Reserve);
    }

    /// <summary>In a world of the first version an order is only for a ship.</summary>
    [Fact]
    public void In_a_world_without_offices_these_orders_are_unknown()
    {
        using var stream = File.OpenRead(Repo.PathTo("samples/harbor.json"));
        var campaign = Campaign.Start(new JsonScenarioSource().Load(stream), 7);
        foreach (var command in new Command[] { Escort, new SetReserve(Away, "fuel", 1), new BeginProject(Home) })
            Assert.Equal(OrderCodes.Command, campaign.Submit(new("player", 1, command)).Rejection);
    }

    [Fact]
    public void Of_two_orders_of_one_minute_the_newer_counts_for_each_good_yard_and_project()
    {
        var campaign = Start();
        Give(campaign, Harbor, new SetFuelReserve(Away, 1));
        Give(campaign, Harbor, new SetReserve(Away, "supplies", 2));
        Give(campaign, Harbor, new SetReserve(Away, "fuel", 3));
        Give(campaign, Harbor, new SetReserve(Away, "supplies", 4));
        Give(campaign, Yard, Escort);
        Give(campaign, Yard, new LayDownHull(Home, "raft", new("fl-a")));
        Give(campaign, Leader, new BeginProject(Home));
        Give(campaign, Leader, new BeginProject(Away));
        At(campaign, 1);
        var reserve = campaign.State.Stores.Stations[Away].Reserve;
        Assert.Equal((3, 4, 0), (reserve["fuel"], reserve["supplies"], reserve["steel"]));
        Assert.Equal((null, Away), (Hull(campaign, Yard), campaign.Project(Leader)!.Station));
        Assert.Equal(4, campaign.View().Log.OfType<OrderReplaced>().Count());
    }

    // What an office hears

    /// <summary>She was in the port when the hull was laid down, or finished, and has the report. She keeps that knowledge when she sails.</summary>
    [Fact]
    public void A_leader_who_leaves_the_port_still_knows_what_she_read_of_the_yard()
    {
        var file = Sample(1440);
        file = file with
        {
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = null, Escort = "sh-a2", Abilities = new(9, 9, 9) } : x)]
        };
        var second = new Order(Yard, 9, Escort) { InstructedBy = Leader };
        var campaign = At(Start(file), 100);
        At(Give(campaign, Yard, Escort), 101);
        At(Give(campaign, "po-af", new DispatchEscort(new("sh-a2"), Away)), 110);
        Assert.Equal((new("escort", "fl-a", 0, 9), EconomyCodes.YardBusy), (Hull(campaign), campaign.Preview(second)));
        // The day of the report is cut at midnight, and it is still needed.
        campaign.MostRecords = 0;
        campaign = Campaign.Load(Scenario.From(file), At(campaign, Day + 60).Save());
        Assert.Equal(1, campaign.State.Events.Since);
        Assert.Equal((new("escort", "fl-a", 0, 9), EconomyCodes.YardBusy), (Hull(campaign), campaign.Preview(second)));

        // This time she stays until the hull is finished, and sails then. The next hull is laid down behind her back.
        campaign = At(Give(Start(file), Yard, Escort), 9 * Day);
        At(Give(campaign, "po-af", new DispatchEscort(new("sh-a2"), Away)), 9 * Day + 1);
        Assert.Equal((null, null), (Hull(campaign), campaign.Preview(second)));
        At(Give(campaign, Yard, Escort), 9 * Day + 2);
        Assert.Equal((null, null), (Hull(campaign), campaign.Preview(second)));
        Assert.Equal(0, Hull(At(campaign, 10 * Day + 2))!.DaysDone);
    }

    /// <summary>The leader was asked and did not answer. The hull then counts as her choice, and she reads of it at once.</summary>
    [Fact]
    public void A_leader_who_was_silent_knows_the_hull_that_was_laid_down_by_default()
    {
        var campaign = Start();
        Assert.Null(campaign.Submit(new(Yard, 1, Escort) { AskedLeader = Leader }).Rejection);
        Assert.Equal(new("escort", "fl-a", 0, 9), Hull(At(campaign, 1)));
    }

    /// <summary>The project yields fuel at the close of day 2. Until the news arrive, a check by the leader does not count it.</summary>
    [Fact]
    public void A_check_does_not_tell_that_a_yield_is_there()
    {
        var file = Sample();
        var plan = file.Economy!.Plan;
        file = file with
        {
            Economy = file.Economy with
            {
                Plan = plan with
                {
                    Classes = [.. plan.Classes.Select(x => x.HasYard ? x with { Opening = new Dictionary<string, long>(x.Opening) { ["fuel"] = 75 } } : x)],
                    Project = new(2, "fuel", 300)
                }
            }
        };
        var campaign = Give(Start(file), Leader, new BeginProject(Home));
        var order = new Order("po-af", 1, new DispatchEscort(new("sh-a1"), Away)) { InstructedBy = Leader };
        foreach (var (minute, code) in new[] { (Day + 100, OrderCodes.FuelReserve), (2 * Day + 359, OrderCodes.FuelReserve), (2 * Day + 360, null) })
            Assert.Equal((minute, code), (minute, At(campaign, minute).Preview(order)));
    }

    /// <summary>What a station keeps back of any good is heard like what it keeps back of fuel.</summary>
    [Fact]
    public void A_reserve_of_any_good_is_heard_when_its_news_arrive()
    {
        var campaign = At(Start(), 10);
        At(Give(campaign, Yard, new SetReserve(Home, "steel", 12)), 370);
        long Kept(string office) => campaign.Read(office, Home)!.Goods.Single(x => x.Good == "steel").Reserve;
        Assert.Equal((0, 12), (Kept(Leader), Kept(Yard)));
        At(campaign, 371);
        Assert.Equal(12, Kept(Leader));
    }

    /// <summary>The yard burns the good that a station uses, so a hull brings the day nearer on which it runs short.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void The_day_that_is_told_counts_the_hull_that_is_known(int delay)
    {
        var file = Sample(delay);
        var plan = file.Economy!.Plan;
        file = file with { Economy = file.Economy with { Plan = plan with { Hulls = [plan.Hulls[0] with { Material = "fuel" }] } } };
        var campaign = At(Start(file), 100);
        // 420 of fuel at 5 a day last for 84 days.
        Assert.Equal(85, Short(Yard));
        At(Give(campaign, Yard, Escort), 101);
        // Nine days take 5 more each, which are the last nine days.
        Assert.Equal((76, delay == 0 ? 76 : 85), (Short(Yard), Short(Leader)));
        if (delay > 0) Assert.Equal(85, Short(Leader, 100 + delay));
        for (var minute = 101L + delay; minute < 12 * Day; minute += 333)
        {
            At(campaign, minute);
            Assert.Equal((76, 76), (Short(Yard), Short(Leader)));
        }
        long Short(string office, long? at = null) => (at is { } then ? At(campaign, then) : campaign).ShortDays(office, Home)!.Single(x => x.Good == "fuel").Day;
    }

    /// <summary>Pairs of random plays of which one has a hull more, or another reserve. As long as she has not heard of it, nothing that she can ask tells of it.</summary>
    [Fact]
    public void An_unheard_order_shows_nowhere()
    {
        var hidden = 0;
        for (var seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            var delay = seed % 2 == 0 ? 360 : 1440;
            var (one, two) = (Start(Sample(delay)), Start(Sample(delay)));
            var minute = 0L;
            for (var round = 0; round < random.Next(1, 8); round++)
            {
                minute += random.Next(1, 2000);
                Command command = random.Next(3) == 0 ? Escort : new SetReserve(Home, "steel", random.Next(9));
                foreach (var campaign in new[] { one, two }) Give(At(campaign, minute), Yard, command);
            }
            minute += random.Next(1, 3000);
            foreach (var campaign in new[] { one, two }) At(campaign, minute);
            if (two.Preview(Escort, Yard) is null) Give(two, Yard, Escort); else Give(two, Yard, new SetReserve(Home, "steel", 99));
            for (var ask = minute + 1; ask <= minute + delay; ask += random.Next(1, delay / 3))
            {
                At(one, ask);
                At(two, ask);
                Assert.Equal(Asked(one), Asked(two));
                if (one.Checksum() != two.Checksum()) hidden++;
            }
        }
        Assert.InRange(hidden, 100, int.MaxValue);

        static string Asked(Campaign campaign)
        {
            var reading = campaign.Read(Leader, Home)!;
            var orders = new Command[] { Escort, new SetReserve(Home, "steel", 1) }.Select(x => campaign.Preview(new Order(Yard, 99, x) { InstructedBy = Leader }));
            return string.Join('|', reading.Goods.Cast<object?>().Concat(reading.Troubles).Append(reading.Hull).Append(campaign.Project(Leader)).Concat(orders)
                .Concat(campaign.ShortDays(Leader, Home)!).Concat(campaign.Reports(Leader).Select(x => $"{x.Kind} {x.Told.Minutes} {x.Facts}")));
        }
    }

    // Saves

    /// <summary>A hull that was laid down on day 1 and one of today, and a project, as they stand in a save.</summary>
    private static Campaign Busy(int delay = 360)
    {
        var campaign = Start(Sample(delay) with { });
        Give(campaign, Yard, Escort);
        Give(campaign, Leader, new BeginProject(Away));
        return At(campaign, 4 * Day + 10);
    }

    public static TheoryData<string, string, string?> Damages => new()
    {
        { "stocks/0/job", "hull", "\"raft\"" }, { "stocks/0/job", "hull", null }, { "stocks/0/job", "daysDone", "5" }, { "stocks/0/job", "daysDone", "-1" },
        { "stocks/0/job", "days", "10" }, { "stocks/0/job", "perDay", "0" }, { "stocks/0/job", "order", null },
        { "stocks/0/job/order", "fleet", "\"fl-b\"" }, { "stocks/0/job/order", "fleet", "\"fl-x\"" }, { "stocks/0/job/order", "fleet", null },
        { "stocks/0/job/order", "since", "0" }, { "stocks/0/job/order", "since", "5771" },
        { "stocks/0", "job", null }, { "closings/1", "jobs", null }, { "closings/1/jobs/0", "station", "\"st-a2\"" }, { "closings/1/jobs/0", "station", null }, { "closings/1/jobs/0", "job", null },
        { "closings/0/jobs/0/job", "daysDone", "4" }, { "closings/0/jobs/0/job/order", "since", "4321" }, { "closings/1/jobs", "0", "null" },
        { "projects/0", "government", "\"gov-x\"" }, { "projects/0", "government", null }, { "projects/0", "station", "\"st-b1\"" }, { "projects/0", "station", "\"st-x\"" }, { "projects/0", "station", null },
        { "projects/0", "daysDone", "-1" }, { "projects/0", "daysDone", "22" }, { "projects", "0", "null" }
    };

    [Theory]
    [MemberData(nameof(Damages))]
    public void A_damaged_save_is_refused(string path, string field, string? value)
    {
        var campaign = Busy();
        var scenario = Scenario.From(Sample());
        var file = JsonNode.Parse(campaign.Save())!;
        Campaign.Load(scenario, Sealed(file));
        var part = path.Split('/').Aggregate(file["state"]!, (node, name) => int.TryParse(name, out var index) ? node[index]! : node[name]!);
        if (part is JsonArray list) list[int.Parse(field, System.Globalization.CultureInfo.InvariantCulture)] = JsonNode.Parse(value!);
        else if (value is null) Assert.True(part.AsObject().Remove(field));
        else part[field] = JsonNode.Parse(value);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Sealed(file))).Message);

        static byte[] Sealed(JsonNode file)
        {
            file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
            return Encoding.UTF8.GetBytes(file.ToJsonString());
        }
    }

    /// <summary>Without a delay no closing is kept beside the yard, so its own check has to notice the fleet.</summary>
    [Fact]
    public void A_hull_for_a_foreign_fleet_is_refused_without_a_delay_too()
    {
        var scenario = Scenario.From(Sample(0));
        var file = JsonNode.Parse(Busy(0).Save())!;
        file["state"]!["stocks"]![0]!["job"]!["order"]!["fleet"] = "fl-b";
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Encoding.UTF8.GetBytes(file.ToJsonString()))).Message);
    }

    /// <summary>A report that is held beside the kept days names its station too, and a save can be damaged there.</summary>
    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("zz")]
    public void A_held_report_of_a_hull_needs_its_station(string? station)
    {
        var scenario = Scenario.From(Sample(1440));
        var campaign = Campaign.Start(scenario, 7);
        campaign.MostRecords = 0;
        var file = JsonNode.Parse(At(Give(campaign, Yard, Escort), Day + 60).Save())!;
        _ = Campaign.Load(scenario, Encoding.UTF8.GetBytes(file.ToJsonString()));
        var held = file["state"]!["held"]!.AsArray().Single(x => (string?)x!["facts"]!["station"] == "st-a1" && x["facts"]!["fleet"] is not null)!;
        held["facts"]!["station"] = station;
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Encoding.UTF8.GetBytes(file.ToJsonString()))).Message);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    public void A_reload_on_any_day_changes_nothing(int delay)
    {
        var scenario = Scenario.From(Sample(delay));
        var (whole, reloaded) = (Busy(delay), Busy(delay));
        for (var minute = 4 * Day + 20; minute < 24 * Day; minute += 700)
        {
            reloaded = Campaign.Load(scenario, At(reloaded, minute).Save());
            Assert.Equal(At(whole, minute).Checksum(), reloaded.Checksum());
            Assert.Equal((Hull(whole), whole.Project(Leader)), (Hull(reloaded), reloaded.Project(Leader)));
        }
        Assert.Equal(21, whole.Project(Leader)!.DaysDone);
    }
}
