using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>What the page of a station reads besides the stocks. The examples are those of docs/plans/station-figures.md.</summary>
public class StationFiguresTests
{
    private const string Leader = "leader:gov-a", Harbor = "po-a2", Fleet = "po-af";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2");

    /// <summary>The sample, whose news take 360 minutes. The leader is at st-a1.</summary>
    private static ScenarioV2 Sample()
    {
        using var file = File.OpenRead(Repo.PathTo("samples/supply.json"));
        return new JsonScenarioSource(allowFixture: true).Load(file).Details!;
    }

    private static Campaign Start(ScenarioV2 file) => Campaign.Start(Scenario.From(file), 7);

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    private static void Give(Campaign campaign, string office, Command command) =>
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command)).Rejection);

    private static GoodReading Fuel(Campaign campaign, string office = Leader) => campaign.Read(office, Away)!.Goods.Single(x => x.IsShipFuel);

    private static ScenarioV2 With(ScenarioV2 file, string station, Func<EconomyStation, EconomyStation> change) => file with
    {
        Economy = file.Economy! with { Stations = [.. file.Economy.Stations.Select(x => x.Id == station ? change(x) : x)] }
    };

    private static ScenarioV2 With(ScenarioV2 file, Func<EconomyPlan, EconomyPlan> change) => file with { Economy = file.Economy! with { Plan = change(file.Economy.Plan) } };

    [Fact]
    public void F1_the_page_tells_on_which_day_a_good_runs_short()
    {
        var campaign = Start(Sample());
        // 80 of supplies at 7 a day, and 120 of fuel at 3 a day, which lasts for 40 whole days.
        Assert.Equal([new("supplies", 12), new("fuel", 41)], campaign.ShortDays(Leader, Away)!);
        Assert.Equal([new("supplies", 12), new("fuel", 41)], At(campaign, 11 * Day + 360).ShortDays(Leader, Away)!);
        // Day 12 closes short. She reads of it six hours later, and the day stays.
        Assert.Empty(At(campaign, 12 * Day + 359).Read(Leader, Away)!.Troubles);
        Assert.Equal(12, campaign.ShortDays(Leader, Away)![0].Day);
        Assert.Equal(12, Assert.Single(At(campaign, 12 * Day + 360).Read(Leader, Away)!.Troubles).Since);
        Assert.Equal([new("supplies", 12), new("fuel", 41)], At(campaign, 20 * Day).ShortDays(Leader, Away)!);
    }

    [Fact]
    public void F2_the_page_tells_what_the_works_do_and_where_a_yard_is()
    {
        var campaign = Start(Sample());
        var (home, away) = (campaign.Read(Leader, Home)!, campaign.Read(Leader, Away)!);
        Assert.Equal([("iron", 10, 0), ("steel", 0, 4)], home.Goods.Where(x => x.WorksTake + x.WorksPut > 0).Select(x => (x.Good, (int)x.WorksTake, (int)x.WorksPut)));
        Assert.All(away.Goods, x => Assert.Equal((0, 0), (x.WorksTake, x.WorksPut)));
        Assert.Equal((true, false), (home.HasYard, away.HasYard));
        Assert.Equal("fuel", Assert.Single(home.Goods, x => x.IsShipFuel).Good);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void F3_what_a_station_keeps_back_is_heard_like_other_news(bool hasEconomy)
    {
        var file = hasEconomy ? Sample() : VoyageTests.TwoFleets() with { NewsDelay = 360 };
        var scenario = Scenario.From(file);
        var campaign = At(Campaign.Start(scenario, 7), 14410);
        Give(campaign, Harbor, new SetFuelReserve(Away, 25));
        At(campaign, 14421);
        Give(campaign, Harbor, new SetFuelReserve(Away, 25));
        Give(campaign, Harbor, new SetFuelReserve(Away, 27));
        At(campaign, 14422);
        foreach (var (minute, told) in new[] { (14422L, 20L), (14770L, 20L), (14771L, 25L), (14781L, 25L), (14782L, 27L), (20000L, 27L) })
        {
            // A reload does not make her forget what she has not heard.
            campaign = Campaign.Load(scenario, At(campaign, minute).Save());
            Assert.Equal((told, 27), (Fuel(campaign).Reserve, Fuel(campaign, Harbor).Reserve));
        }
        // The next change drops the old ones.
        Give(campaign, Harbor, new SetFuelReserve(Away, 30));
        At(campaign, 20001);
        Assert.Equal([new ReserveChange(Away.Value, "fuel", 20001, 27, Harbor)], campaign.State.Daybook.ReserveChanges);
    }

    /// <summary>A leader who sees the port reads the present, and without a delay nothing is remembered.</summary>
    [Fact]
    public void What_is_kept_back_is_read_at_once_in_the_port_and_without_a_delay()
    {
        var file = Sample();
        var there = file with { Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = Away.Value, Escort = null, Abilities = null } : x)], Fixture = null };
        foreach (var world in new[] { there, file with { NewsDelay = 0 } })
        {
            var campaign = Start(world);
            Give(campaign, Harbor, new SetFuelReserve(Away, 77));
            Assert.Equal(77, Fuel(At(campaign, 1)).Reserve);
            Assert.Equal(world.NewsDelay == 0, campaign.State.Daybook.ReserveChanges.IsEmpty);
        }
    }

    /// <summary>One more thing that a check before an order must not give away.</summary>
    [Fact]
    public void A_refusal_does_not_tell_of_a_reserve_that_is_still_news()
    {
        var campaign = Start(Sample());
        Give(campaign, Harbor, new SetFuelReserve(Away, 120));
        var order = new Order(Fleet, 1, new DispatchEscort(new("sh-a4"), Home)) { InstructedBy = Leader };
        Assert.Null(At(campaign, 360).Preview(order));
        Assert.Equal(OrderCodes.FuelReserve, At(campaign, 361).Preview(order));
    }

    /// <summary>The leader orders 120, and then the port goes to 60 on its own. She knows her own order at once, and the other when its news arrive.</summary>
    [Fact]
    public void A_leader_knows_what_she_ordered_a_port_to_keep_back()
    {
        var campaign = Start(Sample());
        Assert.Null(campaign.Submit(new(Harbor, 1, new SetFuelReserve(Away, 120)) { InstructedBy = Leader }).Rejection);
        At(campaign, 1);
        var order = new Order(Fleet, 1, new DispatchEscort(new("sh-a4"), Home)) { InstructedBy = Leader };
        Assert.Equal((120, OrderCodes.FuelReserve), (Fuel(campaign).Reserve, campaign.Preview(order)));
        At(campaign, 9);
        Give(campaign, Harbor, new SetFuelReserve(Away, 60));
        Assert.Equal((120, 60), (Fuel(At(campaign, 10)).Reserve, Fuel(campaign, Harbor).Reserve));
        Assert.Equal(120, Fuel(At(campaign, 369)).Reserve);
        Assert.Equal((60, null), (Fuel(At(campaign, 370)).Reserve, campaign.Preview(order)));
        // Her desk says the same.
        Give(campaign, Harbor, new SetFuelReserve(Away, 77));
        At(campaign, 371);
        var file = Sample();
        var facts = new Desk.LeaderFacts(campaign, Desk.Demonstration.Convoy(Scenario.From(file), campaign.Save()));
        Assert.Equal((60, campaign.Read(Leader, Away)!.Goods.Single(x => x.IsShipFuel).Stock), (facts.Stock(Away.Value)!.Reserve, facts.Stock(Away.Value)!.Fuel));
    }

    /// <summary>The port keeps back 120 on its own, and before she hears of it she orders the same.</summary>
    [Fact]
    public void A_leader_knows_her_order_even_if_it_changes_nothing()
    {
        var campaign = Start(Sample());
        Give(campaign, Harbor, new SetFuelReserve(Away, 120));
        Assert.Equal(20, Fuel(At(campaign, 5)).Reserve);
        Assert.Null(campaign.Submit(new(Harbor, 2, new SetFuelReserve(Away, 120)) { InstructedBy = Leader }).Rejection);
        Assert.Equal(120, Fuel(At(campaign, 6)).Reserve);
        Assert.Equal(OrderCodes.FuelReserve, campaign.Preview(new Order(Fleet, 1, new DispatchEscort(new("sh-a4"), Home)) { InstructedBy = Leader }));
        // The same amount again, when nothing is on its way, is not kept.
        At(campaign, 1000);
        Give(campaign, Harbor, new SetFuelReserve(Away, 120));
        Assert.Equal(2, At(campaign, 1001).State.Daybook.ReserveChanges.Count);
    }

    /// <summary>The port uses 5 iron a day and makes 5 for the next, but opens with none. So only day 1 is short.</summary>
    [Fact]
    public void The_days_start_from_the_troubles_she_has_heard_of()
    {
        static Dictionary<string, long> And(IReadOnlyDictionary<string, long>? goods, long iron) => new(goods ?? new Dictionary<string, long>()) { ["iron"] = iron };
        var file = With(Sample(), plan => plan with
        {
            Classes = [.. plan.Classes.Select(x => x.Id != "port" ? x : x with { Uses = And(x.Uses, 5), Makes = And(x.Makes, 5), Full = And(x.Full, 50) })]
        });
        var campaign = At(Start(With(file, Away.Value, x => x with { Opening = new Dictionary<string, long> { ["iron"] = 0, ["supplies"] = 80 } }) with { NewsDelay = 1440 }), 2 * Day);
        Assert.DoesNotContain(campaign.State.Daybook.Troubles, x => x.Station == Away.Value && x.Good == "iron");
        Assert.Equal(1, campaign.Read(Leader, Away)!.Day);
        Assert.Equal(1, campaign.ShortDays(Leader, Away)!.Single(x => x.Good == "iron").Day);
        // Day 12 has no supplies, so nothing is made for day 13.
        Assert.Equal([new("supplies", 12), new("iron", 13)], At(campaign, 3 * Day).ShortDays(Leader, Away)!.Take(2));
    }

    [Fact]
    public void The_works_put_out_no_more_than_the_full_mark_allows()
    {
        var file = With(Sample(), plan => plan with { Classes = [.. plan.Classes.Select(x => x with { WorksPerDay = x.HasYard ? 9 : 0, Full = x.Full.ToDictionary(y => y.Key, y => y.Key == "steel" ? 5 : y.Value) })] });
        var goods = Start(file).Read(Leader, Home)!.Goods;
        // Two whole batches of 2 fit under 5.
        Assert.Equal((4, 10), (goods.Single(x => x.Good == "steel").WorksPut, goods.Single(x => x.Good == "iron").WorksTake));
    }

    [Fact]
    public void F4_the_day_is_played_and_not_only_summed()
    {
        // Stock 30, use 10, make 5, full mark 12: 20, then 10, then 5 after the use of day 3, which is not enough on day 4.
        var file = With(With(Sample(), Away.Value, x => x with { Opening = new Dictionary<string, long> { ["fuel"] = 30 } }), plan => plan with
        {
            Classes = [.. plan.Classes.Select(x => x.Id != "port" ? x : x with
            {
                Makes = new Dictionary<string, long> { ["fuel"] = 5 },
                Uses = new Dictionary<string, long> { ["fuel"] = 10 },
                Full = new Dictionary<string, long> { ["fuel"] = 12 }
            })]
        });
        var campaign = Start(file);
        Assert.Equal([new("fuel", 4)], campaign.ShortDays(Leader, Away)!);
        Assert.Equal(4, Assert.Single(At(campaign, 4 * Day).State.Daybook.Troubles, x => x.Station == Away.Value).Since);
    }

    [Fact]
    public void F5_a_station_can_open_with_a_stock_of_its_own()
    {
        var goods = Start(With(Sample(), Away.Value, x => x with { Opening = new Dictionary<string, long> { ["supplies"] = 40 } })).Read(Leader, Away)!.Goods;
        Assert.Equal((40, 120), (goods.Single(x => x.Good == "supplies").Stock, goods.Single(x => x.Good == "fuel").Stock));
    }

    /// <summary>The leader sails from st-a2 herself after the close of day 2, and the news of that close reach her later.</summary>
    [Fact]
    public void A_stock_says_the_day_that_is_in_it_and_the_days_go_on_from_there()
    {
        var file = Sample() with { Fixture = null };
        file = file with
        {
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = null, Escort = "sh-a4", Abilities = new(9, 9, 9) }
                : x.Id == "ch-a3" ? x with { Escort = "sh-a2" } : x)]
        };
        var campaign = At(Start(file), 2 * Day + 4);
        Give(campaign, Fleet, new DispatchEscort(new("sh-a4"), Home));
        At(campaign, 2 * Day + 10);
        var read = campaign.Read(Leader, Away)!;
        Assert.Equal((false, 1L, 1L, 2L), (read.IsPresent, read.Day, read.Goods.Single(x => x.Good == "supplies").Day, Fuel(campaign).Day));
        var left = campaign.State.Stores.Stations[Away].Stock["fuel"];
        Assert.Equal(left, Fuel(campaign).Stock);
        // 3 a day from day 3 on. Counted from day 1 it would be a day too early.
        var day = 2 + left / 3 + 1;
        Assert.Equal(day, campaign.ShortDays(Leader, Away)!.Single(x => x.Good == "fuel").Day);
        Assert.Equal(day, campaign.ShortDays(Harbor, Away)!.Single(x => x.Good == "fuel").Day);
        Assert.Equal((2L, 2L), (At(campaign, 2 * Day + 360).Read(Leader, Away)!.Day, Fuel(campaign).Day));
    }

    [Fact]
    public void Nobody_else_reads_the_days()
    {
        var campaign = Start(Sample());
        foreach (var other in new[] { "leader:gov-b", Fleet, "po-a1", "ch-a0", "nobody" }) Assert.Null(campaign.ShortDays(other, Away));
        Assert.Null(campaign.ShortDays(Leader, new("st-b1")));
        Assert.Null(campaign.ShortDays(Leader, new("nowhere")));
        Assert.Equal([Home, Away], campaign.ShortDays(Leader).Keys.Order());
        Assert.Equal([Away], campaign.ShortDays(Harbor).Keys);
        foreach (var other in new[] { Fleet, "ch-a0", "nobody" }) Assert.Empty(campaign.ShortDays(other));
        Assert.Equal(campaign.ShortDays(Leader, Away)!, campaign.ShortDays(Harbor, Away)!);
    }

    /// <summary>Random figures for both stations: goods that depend on each other, full marks below the stock, works that wait.</summary>
    [Fact]
    public void The_day_that_is_told_comes_true()
    {
        int told = 0, past = 0, never = 0;
        for (var seed = 0; seed < 150; seed++)
        {
            var random = new Random(seed);
            var sample = Sample();
            string[] goods = sample.Economy!.Plan.Goods;
            Dictionary<string, long> Some(int most, int least = 0) => goods.ToDictionary(x => x, _ => (long)random.Next(least, most));
            var file = With(sample, plan => plan with
            {
                Classes = [.. plan.Classes.Select(x => x with
                {
                    Makes = Some(9), Uses = Some(12), Opening = Some(150), Full = Some(120, 8), WorksPerDay = x.HasYard ? 2 * random.Next(1, 5) : 0
                })]
            }) with
            { NewsDelay = new[] { 0, 360, 1440 }[seed % 3], Fixture = null };
            var campaign = Start(file);
            var asked = new List<(long Told, StationId Station, IReadOnlyList<ShortDay> Days)>();
            var troubles = new List<Trouble[]>();
            for (var day = 0; day <= 100; day++)
            {
                At(campaign, day * Day);
                troubles.Add([.. campaign.State.Daybook.Troubles.Where(x => x.Code == EconomyCodes.Short)]);
                if (day % 7 == 0 && day <= 42) asked.AddRange(new[] { Home, Away }.Select(x => (campaign.Read(Leader, x)!.Day!.Value, x, campaign.ShortDays(Leader, x)!)));
            }
            foreach (var (from, station, days) in asked)
                foreach (var good in goods)
                {
                    var first = troubles.Skip((int)from).SelectMany(x => x).FirstOrDefault(x => x.Station == station.Value && x.Good == good)?.Since;
                    var said = days.FirstOrDefault(x => x.Good == good)?.Day;
                    Assert.True(first == (said > 100 ? null : said), $"{seed}: {good} at {station} from day {from}: told {said}, true {first}");
                    if (first is null) never++; else if (first <= from) past++; else told++;
                }
        }
        // The draw has to meet each of the three often.
        Assert.True(told > 1000 && past > 1000 && never > 1000, $"{told} {past} {never}");
    }

    /// <summary>Pairs of random plays that differ in one order: a sailing, or what the port keeps back. The leader is in the other port.</summary>
    [Fact]
    public void As_long_as_her_reports_are_the_same_so_is_the_page()
    {
        string[] ships = ["sh-a1", "sh-a2", "sh-a3", "sh-a4", "sh-a5"];
        int sailings = 0, reserves = 0;
        for (var seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            var file = Sample() with { NewsDelay = seed % 2 == 0 ? 360 : 1440, Fixture = null };
            var (one, two) = (Start(file), Start(file));
            var (minute, extra) = (0L, random.Next(2, 10));
            for (var round = 0; round < 16; round++)
            {
                minute += random.Next(1, 700);
                foreach (var campaign in new[] { one, two }) At(campaign, minute);
                var isReserve = random.Next(3) == 0;
                Command command = isReserve ? new SetFuelReserve(Away, random.Next(0, 60)) : new DispatchEscort(new(ships[random.Next(5)]), random.Next(2) == 0 ? Home : Away);
                var office = isReserve ? Harbor : Fleet;
                foreach (var campaign in round == extra ? [two] : new[] { one, two }) campaign.Submit(new(office, campaign.NextNumber(office), command));
                foreach (var ask in new[] { minute + 1, minute + random.Next(2, 400) })
                {
                    minute = ask;
                    foreach (var campaign in new[] { one, two }) At(campaign, minute);
                    if (Read(one) != Read(two)) continue;
                    var (left, right) = (one.Read(Leader, Away)!, two.Read(Leader, Away)!);
                    Assert.Equal(left.Goods.Select(x => (x.Good, x.Stock, x.Day)), right.Goods.Select(x => (x.Good, x.Stock, x.Day)));
                    Assert.Equal(one.ShortDays(Leader, Away)!, two.ShortDays(Leader, Away)!);
                    if (one.State.Stores.Stations[Away].Stock["fuel"] != two.State.Stores.Stations[Away].Stock["fuel"]) sailings++;
                    // What is kept back is in no report. Its news arrive after the delay all the same.
                    if (round != extra || !isReserve || minute >= two.State.Daybook.ReserveChanges.LastOrDefault()?.Time + file.NewsDelay) continue;
                    Assert.Equal(left.Goods.Select(x => x.Reserve), right.Goods.Select(x => x.Reserve));
                    if (one.State.Stores.Stations[Away].Reserve["fuel"] != two.State.Stores.Stations[Away].Reserve["fuel"]) reserves++;
                }
            }
        }
        Assert.True(sailings > 10 && reserves > 10, $"{sailings} {reserves}");

        static string Read(Campaign campaign) => string.Join('\n', campaign.Reports(Leader).Concat(campaign.Reports("ch-a0")).Select(x => $"{x.Kind} {x.Time.Minutes} {x.Told.Minutes} {x.Facts}"));
    }

    // The file

    [Fact]
    public void A_good_can_have_a_name_and_a_unit_and_a_save_does_not_depend_on_them()
    {
        var file = With(Sample(), plan => plan with { Labels = [new("steel", "Sheet steel"), new("essence", "Star essence", "vials")] });
        var goods = Start(file).Read(Leader, Home)!.Goods.ToDictionary(x => x.Good, x => (x.Name, x.Unit));
        Assert.Equal(("Sheet steel", "t"), goods["steel"]);
        Assert.Equal(("Star essence", "vials"), goods["essence"]);
        Assert.Equal(("iron", "t"), goods["iron"]);
        Assert.Equal(3 * Day, Campaign.Load(Scenario.From(Sample()), At(Start(file), 3 * Day).Save()).View().Now.Minutes);
    }

    [Theory]
    [InlineData("an unknown good", "ECONOMY_GOOD")]
    [InlineData("two labels", "ECONOMY_LABEL")]
    [InlineData("a blank name", "ECONOMY_LABEL")]
    [InlineData("a blank unit", "ECONOMY_LABEL")]
    [InlineData("no label", "ECONOMY_LABEL")]
    [InlineData("an unknown good to open with", "ECONOMY_GOOD")]
    [InlineData("less than nothing to open with", "ECONOMY_AMOUNT")]
    public void A_file_with_a_fault_in_the_new_parts_is_refused(string fault, string code)
    {
        var file = fault switch
        {
            "an unknown good" => Labelled(new GoodLabel("coal", "Coal")),
            "two labels" => Labelled(new GoodLabel("iron", "Iron"), new GoodLabel("iron", "Ore")),
            "a blank name" => Labelled(new GoodLabel("iron", " ")),
            "a blank unit" => Labelled(new GoodLabel("iron", "Iron", "")),
            "no label" => Labelled(new GoodLabel[] { null! }),
            "an unknown good to open with" => With(Sample(), Away.Value, x => x with { Opening = new Dictionary<string, long> { ["coal"] = 1 } }),
            _ => With(Sample(), Away.Value, x => x with { Opening = new Dictionary<string, long> { ["fuel"] = -1 } })
        };
        Assert.StartsWith(code, Assert.Throws<InvalidDataException>(() => ScenarioCheck.Inspect(Scenario.From(file))).Message, StringComparison.Ordinal);

        static ScenarioV2 Labelled(params GoodLabel[] labels) => With(Sample(), plan => plan with { Labels = labels });
    }

    // The save

    [Theory]
    [InlineData("station", "nowhere")]
    [InlineData("good", "coal")]
    [InlineData("time", 99999)]
    [InlineData("time", -1)]
    [InlineData("before", -1)]
    [InlineData("by", "nobody")]
    [InlineData("by", "leader:gov-b")]
    [InlineData("by", "po-af")]
    public void A_save_with_an_impossible_change_is_refused(string field, object value)
    {
        var scenario = Scenario.From(Sample());
        var campaign = Campaign.Start(scenario, 7);
        Give(campaign, Harbor, new SetFuelReserve(Away, 25));
        var save = At(campaign, 10).Save();
        Campaign.Load(scenario, Changed(_ => { }));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Changed(change => change[field] = JsonValue.Create(value)))).Message);

        byte[] Changed(Action<JsonNode> change)
        {
            var file = JsonNode.Parse(save)!;
            change(Assert.Single(file["state"]!["reserveChanges"]!.AsArray())!);
            file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
            return Encoding.UTF8.GetBytes(file.ToJsonString());
        }
    }
}
