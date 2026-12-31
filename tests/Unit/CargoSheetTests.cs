using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>Cargo that a leader sends in a scenario of her own. The numbers F1 and so on are those of docs/plans/first-order.md.</summary>
public class CargoSheetTests
{
    private const string Quay = "st-a1", Salt = "st-a2", Haven = "st-b1";

    /// <summary>The invented sample without its script and with news that arrive at once. Fuel is no concern in it.</summary>
    internal static Scenario Scenario(Action<JsonNode>? change = null)
    {
        var sample = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/supply.json")))!;
        sample.AsObject().Remove("fixture");
        sample["newsDelay"] = 0;
        change?.Invoke(sample);
        return new JsonScenarioSource().Load(new MemoryStream(Encoding.UTF8.GetBytes(sample.ToJsonString())));
    }

    private static Watch Open(Action<JsonNode>? change = null) => Watch.Open(Scenario(change), "gov-a");
    private static CargoDraft Supplies(long amount, bool isDaily = false) => new(Quay, Salt, "supplies", amount, isDaily);
    private static IReadOnlyList<Notice> ToMinute(Watch run, long minute) => run.Advance(minute - run.Now.Minutes);
    private static long? ShortDay(Watch run) => run.Campaign.ShortDays("leader:gov-a", new(Salt))!.SingleOrDefault(x => x.Good == "supplies")?.Day;

    [Fact]
    public void F1_cargo_that_is_sent_once_leaves_in_the_next_minute_and_ends_the_need()
    {
        var run = Open();
        ToMinute(run, 1440);
        Assert.Equal(12, ShortDay(run));
        var sheet = run.SheetOf(Supplies(60));
        Assert.Null(sheet.Refusal);
        Assert.Equal("It lands on Day 3.", sheet.Results[0]);
        Assert.Equal("Saltmere then has supplies for 19 days instead of 10 days.", sheet.Results[1]);
        Assert.True(run.Give(sheet.Draft).IsQueued);
        Assert.Equal(["Waiting"], run.CargoOrders.Given.Select(x => x.State));
        Assert.DoesNotContain(run.Advance(1), x => x.IsUrgent);
        Assert.Equal(["Done"], run.CargoOrders.Given.Select(x => x.State));
        Assert.Single(run.Map.Cargo);
        Assert.Equal(21, ShortDay(run));
        ToMinute(run, 3 * 1440);
        Assert.Empty(run.Map.Cargo);
    }

    [Fact]
    public void F2_more_than_may_leave_is_refused_on_the_sheet_with_a_reason_and_no_result()
    {
        var run = Open();
        var sheet = run.SheetOf(Supplies(61));
        Assert.StartsWith("More than may still leave the port today.", sheet.Refusal, StringComparison.Ordinal);
        Assert.Empty(sheet.Results);
        Assert.Equal(EconomyCodes.ShippingCapacity, run.Give(sheet.Draft).Rejection);
        Assert.Empty(run.CargoOrders.Given);
    }

    [Fact]
    public void F3_to_F5_a_daily_shipment_is_set_changed_and_ended()
    {
        var run = Open();
        Assert.True(run.Give(Supplies(10, true)).IsQueued);
        run.Advance(1);
        Assert.Equal("Supplies 10 t to Saltmere", run.CargoOrders.Daily.Single().What);
        Assert.Empty(run.Map.Cargo);
        ToMinute(run, 1441);
        Assert.Single(run.Map.Cargo);

        Assert.StartsWith("10 t go there every day now. This takes their place.", run.SheetOf(Supplies(20, true)).Standing, StringComparison.Ordinal);
        Assert.True(run.Give(Supplies(20, true)).IsQueued);
        Assert.Equal("Changes to Supplies 20 t in the next minute.", run.CargoOrders.Daily.Single().Waits);
        run.Advance(1);
        Assert.Equal("Supplies 20 t to Saltmere", run.CargoOrders.Daily.Single().What);

        Assert.True(run.End(run.CargoOrders.Daily.Single().Change).IsQueued);
        Assert.StartsWith("Ends in the next minute.", run.CargoOrders.Daily.Single().Waits, StringComparison.Ordinal);
        run.Advance(1);
        Assert.Empty(run.CargoOrders.Daily);
        Assert.Single(run.Map.Cargo);
        Assert.Equal(["Done", "Done", "Done"], run.CargoOrders.Given.Select(x => x.State));
        Assert.StartsWith("No more Supplies every day", run.CargoOrders.Given[0].What, StringComparison.Ordinal);
    }

    [Fact]
    public void F4_the_last_of_two_orders_for_one_way_in_the_same_minute_counts()
    {
        var run = Open();
        Assert.True(run.Give(Supplies(10, true)).IsQueued);
        Assert.True(run.Give(Supplies(20, true)).IsQueued);
        Assert.Equal(["Waiting", "Replaced"], run.CargoOrders.Given.Select(x => x.State));
        run.Advance(1);
        Assert.Equal(["Done", "Replaced"], run.CargoOrders.Given.Select(x => x.State));
        Assert.Equal("Supplies 20 t to Saltmere", run.CargoOrders.Daily.Single().What);
    }

    /// <summary>For the core two single cargoes for one port in one minute are one order. The player hears that before she gives the second.</summary>
    [Fact]
    public void A_second_cargo_for_the_same_port_in_one_minute_says_that_it_replaces_the_first()
    {
        var run = Open();
        CargoDraft fuel = new(Quay, Salt, "fuel", 5, false);
        Assert.Null(run.SheetOf(fuel).Standing);
        // All that may leave in a day. The second needs none of it beside the first.
        run.Give(Supplies(60));
        Assert.Equal("Still waiting: Supplies 60 t from Amber Quay to Saltmere, once. This takes its place.", run.SheetOf(fuel).Standing);
        Assert.Null(run.SheetOf(fuel with { To = Haven }).Standing);
        Assert.Null(run.SheetOf(fuel with { IsDaily = true }).Standing);
        Assert.True(run.Give(fuel).IsQueued);
        Assert.Equal(["Waiting", "Replaced"], run.CargoOrders.Given.Select(x => x.State));
        run.Advance(1);
        Assert.Equal(["Done", "Replaced"], run.CargoOrders.Given.Select(x => x.State));
        Assert.Single(run.Map.Cargo);
    }

    /// <summary>What waits at one port takes no room from another.</summary>
    [Fact]
    public void Two_ports_can_each_have_an_order_that_waits()
    {
        var run = Open();
        CargoDraft back = new(Salt, Quay, "fuel", 60, false);
        Assert.True(run.Give(Supplies(60)).IsQueued);
        Assert.StartsWith("More than may still leave", run.SheetOf(new(Quay, Haven, "supplies", 1, false)).Refusal, StringComparison.Ordinal);
        Assert.Null(run.SheetOf(back).Refusal);
        Assert.True(run.Give(back).IsQueued);
        Assert.DoesNotContain(run.Advance(1), x => x.IsUrgent);
        Assert.Equal(["Done", "Done"], run.CargoOrders.Given.Select(x => x.State));
    }

    [Fact]
    public void F6_an_order_that_is_refused_in_its_minute_is_told_and_stays_in_the_list()
    {
        // The day closes in between, and a standing shipment serves the port first.
        var run = Open(x => x["economy"]!["shipments"] = JsonNode.Parse("""[{"from":"st-a1","to":"st-a2","good":"steel","amount":1}]"""));
        ToMinute(run, 1441);
        Assert.StartsWith("A cargo has left for that port today.", run.SheetOf(Supplies(5)).Refusal, StringComparison.Ordinal);
        // What the check cannot know: another order for the same port that the office got in between.
        run = Open();
        Assert.True(run.Give(Supplies(5)).IsQueued);
        var order = run.Campaign.View().Pending.Single();
        Assert.True(run.Campaign.Submit(order with { Number = order.Number + 1, Command = new SetFuelReserve(new(Quay), 420) }).IsQueued);
        var told = run.Advance(1);
        Assert.Contains(told, x => x.IsUrgent && x.Text.StartsWith("Order refused: Supplies 5 t from Amber Quay to Saltmere, once. The station has too little fuel", StringComparison.Ordinal));
        Assert.Equal("Refused", run.CargoOrders.Given.Single().State);
        Assert.NotNull(run.CargoOrders.Given.Single().Why);
    }

    [Fact]
    public void F7_of_a_port_of_another_nation_only_the_landing_is_said()
    {
        var run = Open();
        var draft = run.CargoTo(Haven)!;
        Assert.Equal(Haven, draft.To);
        var sheet = run.SheetOf(draft);
        Assert.Contains("What Birch Haven has is not known.", sheet.Results);
        Assert.DoesNotContain(sheet.Results, x => x.StartsWith("Birch Haven then has", StringComparison.Ordinal) || x.StartsWith("Birch Haven is", StringComparison.Ordinal));
    }

    /// <summary>What a port abroad has is told to nobody, so nothing on the sheet may depend on it.</summary>
    [Fact]
    public void Other_stocks_abroad_change_no_word_of_the_sheet()
    {
        string[] Words(long opening)
        {
            var run = Open(x =>
            {
                foreach (var station in x["economy"]!["stations"]!.AsArray().Where(y => !((string)y!["id"]!).StartsWith("st-a", StringComparison.Ordinal)))
                    station!["opening"] = JsonNode.Parse($$"""{"fuel":{{opening}},"supplies":{{opening}}}""");
            });
            ToMinute(run, 2 * 1440);
            return [.. new[] { run.CargoTo(Haven)!, run.CargoTo(Salt)!, run.CargoFrom(Quay)!, new(Quay, Haven, "supplies", 20, false) }.Select(run.SheetOf)
                .SelectMany(x => new[] { x.Draft.ToString(), x.Refusal ?? "" }.Concat(x.Results).Concat(x.From.Concat(x.To).Concat(x.Goods).Select(y => y.Text)))];
        }
        Assert.Equal(Words(200), Words(0));
    }

    [Fact]
    public void The_sheet_is_filled_in_with_what_is_missing_from_a_port_that_can_keep_it_up()
    {
        var run = Open();
        // Seven a day are used and none comes. The only other port of hers sends.
        Assert.Equal(new(Quay, Salt, "supplies", 10, true), run.CargoTo(Salt));
        Assert.Equal((Quay, Salt), (run.CargoFrom(Quay)!.From, run.CargoFrom(Quay)!.To));
        // A third port of hers lies nearer and has little. The farther one can keep it up.
        run = Open(x =>
        {
            x["stations"]!.AsArray().Single(y => (string?)y!["id"] == "st-c2")!["government"] = "gov-a";
            foreach (var (from, to) in new[] { ("st-c2", Salt), (Salt, "st-c2") }) x["routes"]!.AsArray().Add(JsonNode.Parse($$"""{"from":"{{from}}","to":"{{to}}","distanceNm":50}"""));
            // Nobody of another nation may hold its post.
            foreach (var post in x["posts"]!.AsArray().Where(y => (string?)y!["of"] == "st-c2")) post!["holder"] = null;
            foreach (var ship in x["escorts"]!.AsArray().Where(y => (string?)y!["station"] == "st-c2")) ship!["station"] = "st-c1";
            x["economy"]!["plan"]!["classes"]!.AsArray().Single(y => (string?)y!["id"] == "yard")!["makes"]!["supplies"] = 60;
            x["economy"]!["plan"]!["classes"]!.AsArray().Single(y => (string?)y!["id"] == "yard")!["makes"]!["fuel"] = 60;
        });
        Assert.Equal(Quay, run.CargoTo(Salt)!.From);
        Assert.Equal(["st-c2", Quay], run.SheetOf(run.CargoTo(Salt)!).From.Select(x => x.Id));
    }

    /// <summary>The sheet promises days. They are those that then come, if nothing else is ordered.</summary>
    [Theory]
    [InlineData(60, false)]
    [InlineData(5, true)]
    [InlineData(20, true)]
    public void The_days_on_the_sheet_come_true(long amount, bool isDaily)
    {
        var run = Open();
        var would = run.Campaign.ForecastCargo("leader:gov-a", new CargoPlan(new(Quay), new(Salt), new([new("supplies", amount)]), isDaily))![0];
        var sheet = run.SheetOf(Supplies(amount, isDaily));
        Assert.Contains($"on Day {would.Lands}.", sheet.Results[0], StringComparison.Ordinal);
        run.Give(Supplies(amount, isDaily));
        ToMinute(run, (would.Lands!.Value - 1) * 1440 - 1);
        Assert.DoesNotContain(run.Campaign.Reports("ch-a0"), x => x.Kind == EventKind.CargoArrived);
        ToMinute(run, would.Lands.Value * 1440);
        Assert.Contains(run.Campaign.Reports("ch-a0"), x => x.Kind == EventKind.CargoArrived);
        var first = would.Receiver.Single().With!.Value;
        ToMinute(run, first * 1440 - 1);
        Assert.DoesNotContain(run.Panel(Place.Station, Salt)!.Lines, x => x.Label == "Supplies" && x.Text.Contains("! Short", StringComparison.Ordinal));
        run.Advance(1);
        Assert.Contains(run.Panel(Place.Station, Salt)!.Lines, x => x.Label == "Supplies" && x.Text.Contains($"! Short since Day {first}", StringComparison.Ordinal));
    }

    /// <summary>The port has been short for three days. What the sheet then says is held against what comes.</summary>
    [Theory]
    [InlineData(6, true, "Saltmere stays short of supplies. This is too little.")]
    [InlineData(3, false, "Saltmere stays short of supplies. This is too little.")]
    [InlineData(7, false, "From Day 17 Saltmere has supplies for 1 day. Until then it stays short.")]
    [InlineData(7, true, "From Day 18 Saltmere has supplies for ")]
    public void A_port_that_is_short_already(long amount, bool isDaily, string says)
    {
        var run = Open();
        ToMinute(run, 15 * 1440);
        var would = run.Campaign.ForecastCargo("leader:gov-a", new CargoPlan(new(Quay), new(Salt), new([new("supplies", amount)]), isDaily))![0];
        Assert.StartsWith(says, run.SheetOf(Supplies(amount, isDaily)).Results[1], StringComparison.Ordinal);
        run.Give(Supplies(amount, isDaily));
        var covered = 0;
        for (var day = would.Lands!.Value; day < would.Lands + 5; day++)
        {
            ToMinute(run, day * 1440 + 1);
            if (!run.Panel(Place.Station, Salt)!.Lines.Any(x => x.Label == "Supplies" && x.Text.Contains("! Short", StringComparison.Ordinal))) covered++;
        }
        Assert.Equal(says.Contains("too little", StringComparison.Ordinal) ? 0 : isDaily ? 5 : 1, covered);
    }

    /// <summary>It sends in full for some weeks, which is not a month, and not nothing.</summary>
    [Fact]
    public void A_port_that_should_send_on_is_said_to_or_not_for_a_month()
    {
        Watch Late(long fuel)
        {
            var run = Open(x =>
            {
                foreach (var kind in x["economy"]!["plan"]!["classes"]!.AsArray()) kind!["opening"]!["fuel"] = fuel;
                x["economy"]!["shipments"] = JsonNode.Parse("""[{"from":"st-a2","to":"st-b1","good":"supplies","amount":5}]""");
            });
            ToMinute(run, 20 * 1440);
            return run;
        }
        var results = Late(9000).SheetOf(Supplies(20, true)).Results;
        Assert.Contains("Saltmere still cannot send all of its Supplies 5 t a day to Birch Haven for a whole month on end within a year.", results);
        // What it has itself is said all the same.
        Assert.Contains(results, x => x.StartsWith("From Day 23 Saltmere has supplies for ", StringComparison.Ordinal));
        Assert.DoesNotContain(results, x => x.Contains("oo little", StringComparison.Ordinal));
    }

    [Fact]
    public void A_port_that_can_send_on_again_is_said_to_and_does()
    {
        var run = Open(x =>
        {
            foreach (var kind in x["economy"]!["plan"]!["classes"]!.AsArray()) kind!["opening"]!["fuel"] = 9000;
            x["economy"]!["plan"]!["classes"]!.AsArray().Single(y => (string?)y!["id"] == "yard")!["makes"]!["supplies"] = 60;
            x["economy"]!["shipments"] = JsonNode.Parse("""[{"from":"st-a2","to":"st-b1","good":"supplies","amount":5}]""");
        });
        ToMinute(run, 20 * 1440);
        var said = run.SheetOf(Supplies(20, true)).Results.Single(x => x.Contains("can send its", StringComparison.Ordinal));
        var from = run.Campaign.ForecastCargo("leader:gov-a", new CargoPlan(new(Quay), new(Salt), new([new("supplies", 20)]), true))![0].ReceiverShipments.Single().With.From!.Value;
        Assert.Equal($"From Day {from} Saltmere can send its Supplies 5 t a day to Birch Haven in full again, for about 270 days.", said);
        run.Give(Supplies(20, true));
        int Sent() => run.Campaign.Reports("ch-a0").Count(x => x.Kind == EventKind.CargoSailed && x.Facts.From == Salt && x.Facts.Goods!.Amounts["supplies"] == 5);
        ToMinute(run, (from - 1) * 1440 + 1);
        var before = Sent();
        ToMinute(run, (from + 4) * 1440 + 1);
        Assert.Equal(before + 5, Sent());
    }

    /// <summary>A second cargo a day after the first. The first can end the shortage before the second lands.</summary>
    [Fact]
    public void Cargo_that_is_on_its_way_can_end_the_shortage_sooner()
    {
        var run = Open();
        ToMinute(run, 15 * 1440);
        Assert.EndsWith("Until then it stays short.", run.SheetOf(Supplies(10)).Results[1], StringComparison.Ordinal);
        run.Give(Supplies(60));
        ToMinute(run, 16 * 1440);
        Assert.EndsWith("Until then it can stay short.", run.SheetOf(Supplies(10)).Results[1], StringComparison.Ordinal);
    }

    [Fact]
    public void The_sheet_says_what_the_sender_loses_and_not_what_stays_the_same()
    {
        var run = Open();
        var results = run.SheetOf(new(Quay, Salt, "fuel", 50, true)).Results;
        Assert.Contains("Amber Quay itself then has fuel for only 18 days instead of about 80 days.", results);
        // The ship of one cargo burns a little. In full tens that is nothing.
        Assert.DoesNotContain(run.SheetOf(Supplies(60)).Results, x => x.StartsWith("Amber Quay itself", StringComparison.Ordinal));
        run = Open(x => x["economy"]!["shipments"] = JsonNode.Parse("""[{"from":"st-a1","to":"st-b1","good":"supplies","amount":5}]"""));
        Assert.Contains(run.SheetOf(Supplies(20, true)).Results, x => x.StartsWith("Its Supplies 5 t a day to Birch Haven then sail in full for only ", StringComparison.Ordinal));
    }

    [Fact]
    public void The_sheet_is_asked_again_later_on_the_same_day()
    {
        var run = Open();
        ToMinute(run, 1440);
        Assert.Equal("It lands on Day 3.", run.SheetOf(Supplies(60)).Results[0]);
        run.Advance(1100);
        Assert.Equal("It lands on Day 4.", run.SheetOf(Supplies(60)).Results[0]);
    }

    [Fact]
    public void Each_reason_that_can_refuse_cargo_has_a_text_of_its_own()
    {
        string[] codes = [EconomyCodes.NoShipping, OrderCodes.NoRoute, OrderCodes.AlreadyThere, EconomyCodes.UnknownGood, OrderCodes.Amount, EconomyCodes.ShippingCapacity,
            EconomyCodes.ShippingBusy, OrderCodes.FuelReserve, EconomyCodes.CargoReserve,
            OrderCodes.ForeignDestination, OrderCodes.AtWar, OrderCodes.NoStation];
        // Cargo may go abroad, so only an enemy's port is refused.
        Assert.Equal(("That port belongs to an enemy.", "The station belongs to another government."), (CargoDesk.Refusal(OrderCodes.ForeignDestination), Words.Refusal(OrderCodes.ForeignDestination)));
        Assert.Equal(codes.Length, codes.Select(Words.Refusal).Append(Words.Refusal("something else")).Distinct().Count() - 1);
    }

    [Theory]
    [InlineData(1, "1 day")]
    [InlineData(20, "20 days")]
    [InlineData(21, "about 20 days")]
    [InlineData(127, "about 130 days")]
    public void Days_far_ahead_read_as_an_estimate(long days, string text) => Assert.Equal(text, CargoDesk.Days(days));

    [Fact]
    public void A_page_offers_cargo_only_where_merchant_ships_can_go()
    {
        string[] Of(Watch run, string station) => [.. run.Panel(Place.Station, station)!.Orders.Select(x => x.Text)];
        var run = Open();
        Assert.Equal(["Bring cargo here", "Send cargo from here"], Of(run, Salt));
        Assert.Equal(["Send cargo here"], Of(run, Haven));
        run = Open(x =>
        {
            x["economy"]!["plan"]!.AsObject().Remove("shipping");
            foreach (var kind in x["economy"]!["plan"]!["classes"]!.AsArray()) kind!.AsObject().Remove("shippingPerDay");
        });
        Assert.Empty(Of(run, Salt));
    }

    [Fact]
    public void The_page_says_what_is_on_its_way_and_what_leaves_every_day()
    {
        var run = Open();
        run.Give(Supplies(10, true));
        ToMinute(run, 2 * 1440 + 1);
        Assert.Contains(new("On its way", "2 cargoes from Amber Quay: Supplies 20 t. The next is due Day 3 · 06:00"), run.Panel(Place.Station, Salt)!.Lines);
        Assert.Contains(new("Every day", "Supplies 10 t to Saltmere"), run.Panel(Place.Station, Quay)!.Lines);
    }
}
