using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>What needs a leader now, and how her nation stands. The examples A1 to A8 are those of docs/plans/leader-alerts.md.</summary>
public class AlertTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", Harbor = "po-a2", Fleet = "po-af";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2");

    private static Campaign Start(ScenarioV2? file = null) => Campaign.Start(Scenario.From(file ?? CargoTests.Sample()), 7);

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

    private static SetShipment Set(long amount, string good = "supplies") => new(Home, Away, good, amount);
    private static ScenarioV2 With(ScenarioV2 file, params Shipment[] shipments) => file with { Economy = file.Economy! with { Shipments = shipments } };
    private static Shipment Ship(string good, long amount) => new(Home.Value, Away.Value, good, amount);
    private static List<Alert> Of(Campaign campaign, AlertKind kind, string office = Leader, int days = 0) => [.. campaign.Alerts(office, days).Where(x => x.Kind == kind)];

    // The worked examples

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void A1_and_A5_a_shortage_is_an_alert_until_it_is_over(int delay)
    {
        var campaign = At(Start(CargoTests.Sample(delay)), 12 * Day - 1);
        Assert.Empty(Of(campaign, AlertKind.ShortNow, Harbor));
        Alert expected = new(AlertKind.ShortNow, Away, 12, "supplies");
        Assert.Equal([expected], Of(At(campaign, 12 * Day), AlertKind.ShortNow, Harbor));
        if (delay > 0)
        {
            // The leader can count that it has come before she hears it.
            At(campaign, 12 * Day + delay - 1);
            Assert.Empty(Of(campaign, AlertKind.ShortNow));
            Assert.Equal([expected with { Kind = AlertKind.ShortSoon }], Of(campaign, AlertKind.ShortSoon));
        }
        Assert.Equal([expected], Of(At(campaign, 12 * Day + delay), AlertKind.ShortNow));
        // What is short now is not said to be short soon.
        Assert.DoesNotContain(Of(campaign, AlertKind.ShortSoon, days: 300), x => (x.Station, x.Good) == (Away, "supplies"));
        // Sixty of supplies need 30 hours. The close of the next day finds enough.
        Give(campaign, Yard, new SendCargo(Home, Away, CargoTests.Of(("supplies", 30))));
        Assert.Empty(Of(At(campaign, 16 * Day), AlertKind.ShortNow, Harbor));
    }

    [Fact]
    public void A2_a_day_is_named_as_soon_as_it_is_near()
    {
        var campaign = Start();
        Assert.Empty(campaign.Alerts(Harbor, 11));
        Assert.Equal([new(AlertKind.ShortSoon, Away, 12, "supplies")], campaign.Alerts(Harbor, 12));
        At(campaign, Day);
        Assert.Single(campaign.Alerts(Harbor, 11));
        // The nearest day first, and then the next station.
        var days = Of(campaign, AlertKind.ShortSoon, days: 365).Select(x => x.Day).ToList();
        Assert.True(days.Count > 2);
        Assert.Equal(days.Order(), days);
    }

    [Fact]
    public void A3_a_shipment_that_did_not_sail_says_why()
    {
        var campaign = At(Give(Start(With(CargoTests.Sample(), Ship("supplies", 5))), Yard, new SetReserve(Home, "supplies", 5000)), Day - 1);
        Assert.Empty(Of(campaign, AlertKind.NotSailed));
        At(campaign, Day);
        Assert.Equal([new(AlertKind.NotSailed, Home, 1, "supplies", Away, EconomyCodes.CargoReserve, Amount: 5, Sent: 0)], Of(campaign, AlertKind.NotSailed));
        // The port that waits reads no reason.
        Assert.Empty(Of(campaign, AlertKind.NotSailed, Harbor));
        Assert.Empty(Of(At(Give(campaign, Yard, Set(0)), Day + 1), AlertKind.NotSailed));
    }

    [Fact]
    public void A4_a_new_ship_is_news_for_a_day()
    {
        var file = NewShipTests.Sailing(CargoTests.Sample(360, "st-a2"));
        var campaign = At(Give(Start(file), Yard, new LayDownHull(Home, "escort", new("fl-a"))), 9 * Day);
        Alert expected = new(AlertKind.ShipFinished, Home, 9, Ship: new("ship:st-a1:9"), Hull: "escort");
        Assert.Equal([expected], Of(campaign, AlertKind.ShipFinished, Yard));
        Assert.Empty(Of(At(campaign, 13_319), AlertKind.ShipFinished));
        Assert.Equal([expected], Of(At(campaign, 13_320), AlertKind.ShipFinished));
        Assert.Empty(Of(At(campaign, 14_400), AlertKind.ShipFinished, Yard));
        Assert.Single(Of(At(campaign, 14_759), AlertKind.ShipFinished));
        Assert.Empty(Of(At(campaign, 14_760), AlertKind.ShipFinished));
        // A class without a speed gives a hull and no ship.
        campaign = At(Give(Start(CargoTests.Sample(0)), Yard, new LayDownHull(Home, "escort", new("fl-a"))), 9 * Day);
        Assert.Equal([expected with { Ship = null }], Of(campaign, AlertKind.ShipFinished));
    }

    [Theory]
    [InlineData(Fleet)]
    [InlineData("ch-a0")]
    [InlineData("nobody")]
    public void A6_others_are_told_nothing(string office)
    {
        var campaign = At(Start(), 13 * Day);
        Assert.NotEmpty(campaign.Alerts(Leader, 15));
        Assert.Empty(campaign.Alerts(office, 15));
        Assert.Null(campaign.Overview(office));
        Assert.Null(campaign.Overview(Yard));
    }

    [Fact]
    public void A7_and_A8_the_overview()
    {
        // Three of the supplies are free, and none of the steel.
        var file = With(CargoTests.Sample(0), Ship("supplies", 5), Ship("steel", 5));
        var campaign = At(Give(Start(file), Yard, new SetReserve(Home, "steel", 5000)), 12 * Day - 2);
        var stock = campaign.State.Stores.Stations[Home].Stock["supplies"];
        // The day's close adds five more than it uses.
        Give(campaign, Yard, new SetReserve(Home, "supplies", stock + 5 - 3));
        Give(campaign, Harbor, new SetReserve(Away, "supplies", 0));
        At(campaign, 12 * Day);
        Assert.Equal("3 supplies", campaign.State.Events.All.Last(x => x.Kind == EventKind.CargoSailed).Facts.Goods!.ToString());
        At(Give(campaign, Fleet, new DispatchEscort(new("sh-a1"), Away)), 12 * Day + 1);
        var seen = campaign.Overview(Leader)!;
        var need = campaign.Read(Harbor, Away)!.Troubles.Any(x => x.Code == EconomyCodes.Short) ? 1 : 0;
        Assert.Equal((2, need, 2, 1, 5, 1), (seen.Stations, seen.InNeed, seen.Shipments, seen.Sailed, seen.Ships, seen.AtSea));
        Assert.Equal("steel", Assert.Single(Of(campaign, AlertKind.NotSailed)).Good);
        var supplies = seen.Goods.Single(x => x.Good == "supplies");
        Assert.Equal((campaign.State.Stores.Stations[Home].Stock["supplies"] + campaign.State.Stores.Stations[Away].Stock["supplies"], 16, 18, 12), (supplies.Stock, supplies.Makes, supplies.Uses, supplies.OldestDay));
        var iron = seen.Goods.Single(x => x.Good == "iron");
        Assert.Equal((10, 0), (iron.WorksTake, iron.WorksPut));
        Assert.Equal((0, 4), (seen.Goods.Single(x => x.Good == "steel").WorksTake, seen.Goods.Single(x => x.Good == "steel").WorksPut));
    }

    // Besides the examples

    [Fact]
    public void Those_that_did_not_sail_stand_by_station_and_good()
    {
        var third = new StationId("st-a3");
        var file = With(CargoTests.ThreePorts(), new Shipment(Home.Value, third.Value, "supplies", 5), Ship("supplies", 5), Ship("steel", 5));
        var campaign = At(Give(Start(file), Yard, new SetReserve(Home, "fuel", 5000)), Day);
        Assert.Equal([(Away, "steel"), (Away, "supplies"), (third, "supplies")], Of(campaign, AlertKind.NotSailed).Select(x => (x.To!.Value, x.Good!)));
    }

    /// <summary>An order of the last minute sails at midnight too, and before the shipment for the same port.</summary>
    [Fact]
    public void Cargo_sent_by_an_order_is_no_shipment()
    {
        var campaign = At(Start(With(CargoTests.Sample(0), Ship("supplies", 5))), Day - 1);
        At(Give(campaign, Yard, new SendCargo(Home, Away, CargoTests.Of(("supplies", 5)))), Day);
        Assert.Equal((1, 0), (campaign.Overview(Leader)!.Shipments, campaign.Overview(Leader)!.Sailed));
        Assert.Equal((1, 1), (At(campaign, 2 * Day).Overview(Leader)!.Shipments, campaign.Overview(Leader)!.Sailed));
    }

    /// <summary>The voyage takes 1,200 minutes and the news 1,440, so the leader in a third port hears of the sailing when it is over.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_ship_is_at_sea_as_late_as_the_news(bool holdsThePort)
    {
        var file = CargoTests.ThreePorts();
        file = file with
        {
            NewsDelay = 1440,
            Fixture = null,
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = null, Escort = "sh-a2", Abilities = new(10, 10, 10) } : x)],
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a2" ? x with { Station = "st-a3" } : x)],
            Posts = [.. file.Posts.Select(x => holdsThePort && x.Id == Yard ? x with { Holder = "ch-a0" } : x)]
        };
        var campaign = At(Give(Start(file), Fleet, new DispatchEscort(new("sh-a1"), Away)), 1);
        // The port that she sails from hears it at once, and so does whoever holds its post.
        Assert.Equal(holdsThePort ? 1 : 0, campaign.Overview(Leader)!.AtSea);
        Assert.Equal(holdsThePort ? 1 : 0, At(campaign, 1440).Overview(Leader)!.AtSea);
        Assert.Equal(1, At(campaign, 1441).Overview(Leader)!.AtSea);
        Assert.Equal(1, At(campaign, 2640).Overview(Leader)!.AtSea);
        Assert.Equal(0, At(campaign, 2641).Overview(Leader)!.AtSea);
    }

    [Fact]
    public void A_leader_who_comes_into_port_sees_who_is_there()
    {
        var file = CargoTests.Sample(1440, "st-a2");
        file = file with { Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = null, Escort = "sh-a2", Abilities = new(10, 10, 10) } : x)] };
        var campaign = At(Give(Start(file), Fleet, new DispatchEscort(new("sh-a1"), Away)), 100);
        Give(campaign, Fleet, new DispatchEscort(new("sh-a2"), Away));
        // The first is in at 1,201, which nobody can tell the leader at sea.
        Assert.Equal(2, At(campaign, 1300).Overview(Leader)!.AtSea);
        Assert.Equal(0, At(campaign, 1301).Overview(Leader)!.AtSea);
    }

    /// <summary>Two ships sail as a convoy. The leader is in the port that they leave, and hears late that they are in.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void Each_ship_of_a_convoy_counts(int delay)
    {
        var campaign = At(Give(Start(CargoTests.Sample(delay)), Fleet, new SailConvoy(new("cv-1"), [new("sh-a1"), new("sh-a2")])), 1);
        Assert.Equal(2, campaign.Overview(Leader)!.AtSea);
        Assert.Equal(2, At(campaign, 1200 + delay).Overview(Leader)!.AtSea);
        Assert.Equal(0, At(campaign, 1201 + delay).Overview(Leader)!.AtSea);
    }

    /// <summary>A record that is full can cut yesterday, but what is still news to the leader stays hidden.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void A_cut_record_tells_of_no_move_early(int delay)
    {
        var file = CargoTests.Sample(delay, "st-a2") with { HistoryDays = 1 };
        var (whole, late) = (0, 0);
        for (var seed = 0; seed < 20; seed++)
        {
            var random = new Random(seed);
            var (full, cut) = (Start(file with { HistoryDays = null }), Start(file));
            cut.MostRecords = 0;
            for (var round = 0; round < 40; round++)
            {
                var (minute, command) = (full.Now.Minutes + random.Next(1, 700), new DispatchEscort(new("sh-a" + random.Next(1, 6)), random.Next(2) == 0 ? Home : Away));
                foreach (var campaign in new[] { full, cut })
                {
                    At(campaign, minute);
                    campaign.Submit(new(Fleet, campaign.NextNumber(Fleet), command) { DecidedBy = Decider.Player });
                }
                Assert.Equal(full.Overview(Leader)!.AtSea, cut.Overview(Leader)!.AtSea);
                whole++;
                if (full.Overview(Leader)!.AtSea != full.State.Fleet.Escorts.Count(x => x.Key.Value.StartsWith("sh-a", StringComparison.Ordinal) && x.Value.Voyage is not null)) late++;
            }
        }
        Assert.True(late > whole / 20, $"{late} of {whole}");
    }

    // Against what they are made of

    /// <summary>Random plays. Each figure is worked out again from the pages that the leader has.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void It_says_what_the_pages_say(int delay)
    {
        var random = new Random(delay + 1);
        var kinds = new Dictionary<AlertKind, int>();
        var (atSea, unseen, sailings, older) = (0, 0, 0, 0);
        for (var trial = 0; trial < 24; trial++)
        {
            var file = NewShipTests.Sailing(CargoTests.Sample(delay, trial % 3 == 0 ? "st-a1" : "st-a2"));
            // In every third play the leader is aboard a ship, which can sail.
            if (trial % 3 == 2) file = file with { Characters = [.. file.Characters.Select(x => x.Id switch { "ch-a0" => x with { Station = null, Escort = "sh-a2", Abilities = new(10, 10, 10) }, _ => x })] };
            file = file with { Economy = file.Economy! with { Plan = file.Economy.Plan with { Hulls = [new("escort", "steel", new(2, 1), new(2, 1), 12, 50)] } } };
            var campaign = Start(With(file, Ship("supplies", random.Next(1, 20)), Ship("steel", 3)));
            for (var round = 0; round < 30; round++)
            {
                At(campaign, campaign.Now.Minutes + random.Next(1, 1500));
                Check(campaign, file);
                var (office, command) = random.Next(7) switch
                {
                    0 => (Yard, Reserve(campaign, random.GetItems(["supplies", "steel", "fuel"], 1)[0], random.Next(4))),
                    1 => (Yard, (Command)new LayDownHull(Home, "escort", new("fl-a"))),
                    2 => (Yard, Set(random.Next(3) * 6, random.Next(2) == 0 ? "supplies" : "steel")),
                    3 => (Yard, new SendCargo(Home, Away, CargoTests.Of(("supplies", random.Next(1, 20))))),
                    4 => (Fleet, random.Next(2) == 0 ? new MoveFleet(new("fl-a"), Home, Away) : new MoveFleet(new("fl-a"), Away, Home)),
                    _ => (Fleet, new DispatchEscort(new("sh-a" + random.Next(1, 6)), random.Next(2) == 0 ? Home : Away))
                };
                campaign.Submit(new(office, campaign.NextNumber(office), command) { DecidedBy = Decider.Player });
            }
        }
        Assert.Equal(5, kinds.Count);
        Assert.All(kinds.Values, x => Assert.True(x > 20, string.Join(", ", kinds)));
        Assert.True(atSea > 50 && sailings > 50, $"{atSea} {sailings}");
        if (delay > 0) Assert.True(unseen > 20 && older > 50, $"{unseen} {older}");

        // Nothing, a little above it, or much. A little leaves a part of a shipment behind.
        static SetReserve Reserve(Campaign campaign, string good, int choice) =>
            new(Home, good, choice switch { 0 => 0, 3 => 400, _ => Math.Max(0, campaign.State.Stores.Stations[Home].Stock[good] - choice) });

        void Check(Campaign campaign, ScenarioV2 file)
        {
            var before = campaign.Checksum();
            var (alerts, seen, now) = (campaign.Alerts(Leader, 15), campaign.Overview(Leader)!, campaign.Now.Minutes);
            Assert.Equal(before, campaign.Checksum());
            foreach (var alert in alerts) kinds[alert.Kind] = kinds.GetValueOrDefault(alert.Kind) + 1;
            List<StationReading> pages = [campaign.Read(Leader, Home)!, campaign.Read(Leader, Away)!];
            var today = now / Day;
            var expected = new List<string>();
            foreach (var page in pages)
            {
                var missing = page.Troubles.Where(x => x.Code == EconomyCodes.Short).ToList();
                expected.AddRange(missing.Select(x => $"ShortNow {page.Station} {x.Good} {x.Since}"));
                expected.AddRange(campaign.ShortDays(Leader, page.Station)!.Where(x => x.Day <= today + 15 && missing.All(y => y.Good != x.Good)).Select(x => $"ShortSoon {page.Station} {x.Good} {x.Day}"));
                expected.AddRange(page.Unsent.Select(x => $"{(x.Sent > 0 ? "SailedShort" : "NotSailed")} {page.Station} {x.Good} {x.Day} {x.To} {x.Code} {x.Sent} of {x.Amount}"));
            }
            var reports = campaign.Reports(Leader);
            expected.AddRange(reports.Where(x => x.Kind == EventKind.HullFinished && x.Told.Minutes > now - Day).Select(x => $"ShipFinished {x.Facts.Station} {x.Facts.Ship} {x.Facts.Subject} {x.Time.Minutes / Day}"));
            Assert.Equal(expected.Order(), alerts.Select(x => x.Kind switch
            {
                AlertKind.NotSailed or AlertKind.SailedShort => $"{x.Kind} {x.Station} {x.Good} {x.Day} {x.To} {x.Code} {x.Sent} of {x.Amount}",
                AlertKind.ShipFinished => $"ShipFinished {x.Station} {x.Ship} {x.Hull} {x.Day}",
                _ => $"{x.Kind} {x.Station} {x.Good} {x.Day}"
            }).Order());
            Assert.Equal(alerts.Select(x => x.Kind).Order(), alerts.Select(x => x.Kind));

            // What sailed at the midnight of each page, from the reports.
            var sailed = pages.Sum(page => (page.IsPresent
                // Where she is, or without a delay, the station's own reports are open to her.
                ? campaign.Reports(page.Station == Home ? Yard : Harbor) : reports)
                .Where(x => x.Kind == EventKind.CargoSailed && x.Reason == Reasons.Shipment && x.Facts.From == page.Station.Value && x.Time.Minutes == page.Day * Day).Sum(x => x.Facts.Goods!.Amounts.Count));
            sailings += sailed;
            Assert.Equal((sailed, sailed + pages.Sum(x => x.Unsent.Count(y => y.Sent == 0))), (seen.Sailed, seen.Shipments));
            Assert.Equal((2, pages.Count(x => x.Troubles.Any(y => y.Code == EconomyCodes.Short))), (seen.Stations, seen.InNeed));
            Assert.All(seen.Goods, x => Assert.Equal((pages.Sum(y => y.Goods.Single(z => z.Good == x.Good).Stock), pages.Min(y => y.Goods.Single(z => z.Good == x.Good).Day)), (x.Stock, x.OldestDay)));
            if (seen.Goods.Any(x => x.OldestDay < today)) older++;

            // The last move of each ship that the leader has read of, and what she sees in the port where she is.
            List<Report> told = [.. reports, .. campaign.Reports("ch-a0")];
            var ships = campaign.Ships(Leader);
            var (hers, places) = (file.Characters.Single(x => x.Id == "ch-a0"), campaign.View().Escorts.ToDictionary(x => x.Id, x => x.Station?.Value));
            var here = hers.Escort is { } aboard ? places[new(aboard)] : hers.Station;
            var gone = ships.Count(ship =>
            {
                var move = told.Where(x => x.Facts.Ship == ship.Id.Value && x.Kind is EventKind.Departed or EventKind.Arrived).MaxBy(x => (x.Time.Minutes, x.Kind == EventKind.Departed));
                var port = move is null ? ship.BuiltAt?.Value ?? file.Escorts.Single(x => x.Id == ship.Id.Value).Station : move.Kind == EventKind.Departed ? null : move.Facts.Station;
                return here is not null && (places[ship.Id] == here || port == here) ? places[ship.Id] != here : port is null;
            });
            Assert.Equal((ships.Count, gone), (seen.Ships, seen.AtSea));
            atSea += gone;
            if (gone != ships.Count(x => places[x.Id] is null)) unseen++;
        }
    }
}
