using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>What an order for cargo does to the stores of both ports. The examples are F3 to F14 of docs/plans/cargo-forecast.md.</summary>
public sealed class ForecastTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", Harbor = "po-a2";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2"), Third = new("st-a3"), Abroad = new("st-b1");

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

    /// <summary>With a way back from the third port, and room for every good everywhere.</summary>
    private static ScenarioV2 Ports()
    {
        var file = CargoTests.ThreePorts();
        return file with
        {
            Routes = [.. file.Routes, new(Third.Value, Home.Value, 240)],
            Economy = file.Economy! with
            {
                Plan = file.Economy.Plan with { Classes = [.. file.Economy.Plan.Classes.Select(x => x with { Full = file.Economy.Plan.Goods.ToDictionary(y => y, _ => 900L) })] }
            }
        };
    }

    /// <summary>Every port has fuel enough. The yard has these supplies above its reserve of 30 and gains some a day.</summary>
    private static ScenarioV2 World(long supplies = 0, long gains = 0, (string Good, long Amount)[]? opening = null, (string Good, long Amount)[]? makes = null, int delay = 0, long perDay = 500, long atPorts = 80, params Shipment[] shipments)
    {
        var file = Ports();
        return file with
        {
            NewsDelay = delay,
            Economy = file.Economy! with
            {
                Shipments = shipments,
                Stations = [.. file.Economy.Stations.Select(x => x with
                {
                    ShippingPerDay = perDay,
                    Makes = new Dictionary<string, long>(x.Id != Home.Value ? [] : (makes ?? []).Select(y => KeyValuePair.Create(y.Good, y.Amount)).Append(new("supplies", 11 + gains))) { ["fuel"] = 60 },
                    Opening = x.Id == Home.Value ? new Dictionary<string, long>((opening ?? []).Select(y => KeyValuePair.Create(y.Good, y.Amount))) { ["supplies"] = 30 + supplies } : new Dictionary<string, long> { ["supplies"] = atPorts }
                })]
            }
        };
    }

    private static Shipment Ship(StationId from, StationId to, long amount, string good = "supplies") => new(from.Value, to.Value, good, amount);
    private static CargoPlan Once(StationId to, long amount, string good = "supplies") => new(Home, to, CargoTests.Of((good, amount)), false);
    private static CargoPlan Daily(StationId to, long amount, string good = "supplies") => new(Home, to, CargoTests.Of((good, amount)), true);
    private static CargoForecast Ask(Campaign campaign, CargoPlan plan, string office = Leader)
    {
        var before = campaign.Checksum();
        var answer = Assert.Single(campaign.ForecastCargo(office, plan)!);
        Assert.Equal(before, campaign.Checksum());
        return answer;
    }

    [Fact]
    public void F3_one_cargo()
    {
        var answer = Ask(At(Start(World(supplies: 200)), Day + 60), Once(Away, 70));
        Assert.Equal((null, 3L, null), (answer.Code, answer.Lands, answer.Fails));
        Assert.Equal([new("supplies", 12, 22, 3)], answer.Receiver);
        Assert.Empty(answer.NotPlayed);
    }

    /// <summary>It is short before the cargo can be there.</summary>
    [Fact]
    public void A_port_that_is_short_already_lasts_from_the_landing_on()
    {
        var campaign = At(Start(World(supplies: 500, gains: 9)), 14 * Day + 60);
        Assert.Equal([new("supplies", 12, 26, 16)], Ask(campaign, Once(Away, 70)).Receiver);
        // 3 a day never are enough.
        Assert.Equal([new("supplies", 12, 17, 17)], Ask(campaign, Daily(Away, 3)).Receiver);
        Assert.Equal([new("supplies", 12, null, 17)], Ask(campaign, Daily(Away, 9)).Receiver);
    }

    [Theory]
    // The port has 206 after day 22, and from then on 3 less each day.
    [InlineData(4, 21, 91)]
    [InlineData(14, null, null)]
    public void F4_and_F5_a_shipment_that_the_sender_can_keep_up_or_not(int gains, int? fails, int? shortFrom)
    {
        var answer = Ask(Start(World(200, gains)), Daily(Third, 14));
        Assert.Equal(fails is { } day ? new(day, "supplies", EconomyCodes.CargoReserve) : null, answer.Fails);
        Assert.Equal((3L, (long?)shortFrom), (answer.Lands, Assert.Single(answer.Receiver).With));
    }

    /// <summary>
    /// 12 steel a day go to a port that should send 10 on, for as long as the yard has steel. Its works make 24 more of the iron it opens
    /// with: 1,224 last 102 days of 12, and then 122 of 10.
    /// </summary>
    [Theory]
    [InlineData(0, 50, 3, null)]
    [InlineData(240, 0, null, null)]
    // 290 last 29 days of 10, and 300 last the 30 that count.
    [InlineData(266, 0, null, null)]
    [InlineData(276, 0, 3, 33)]
    // 3,700 last until day 372. That is played, but it is more than a year away.
    [InlineData(3676, 0, 3, null)]
    [InlineData(1200, 0, 3, 125)]
    public void F6_to_F8_the_receiver_sends_again(int has, int makes, int? since, int? again)
    {
        var world = World(opening: [("steel", has)], makes: [("steel", makes)], atPorts: 5000, shipments: Ship(Away, Third, 10, "steel"));
        var answer = Ask(Start(world), Daily(Away, 12, "steel"));
        Assert.Equal([new(Third, "steel", 10, new(null, null), new(since, again))], answer.ReceiverShipments);
    }

    /// <summary>What it can read is its own side, and that it does not know the other.</summary>
    [Fact]
    public void F9_the_office_of_the_sender_is_told_nothing_of_the_receiver()
    {
        var campaign = Start(World(200, 4, [("steel", 240)], shipments: [Ship(Away, Third, 10, "steel"), Ship(Home, Third, 10)]));
        var (own, leaders) = (Ask(campaign, Daily(Away, 14), Yard), Ask(campaign, Daily(Away, 14)));
        Assert.NotEmpty(leaders.ReceiverShipments);
        Assert.Equal(Text(leaders with { Receiver = [], ReceiverShipments = [], NotPlayed = [Away] }), Text(own));
        Assert.Equal([OrderCodes.NotAuthorized, OrderCodes.NotAuthorized, null], new[] { Harbor, Leader, Harbor }.Zip([Daily(Away, 1), new(Abroad, Home, CargoTests.Of(("supplies", 1)), true), new(Away, Home, CargoTests.Of(("supplies", 1)), true)], (office, plan) => Ask(campaign, plan, office).Code));
    }

    [Fact]
    public void F10_a_port_of_another_government_is_named_and_nothing_is_said_of_it()
    {
        var answer = Ask(Start(World(200)), Once(Abroad, 70));
        Assert.Equal((null, "st-b1", false), (answer.Code, string.Join(" ", answer.NotPlayed), answer.HasMoreUnknown));
        Assert.Empty(answer.Receiver);
        Assert.Empty(answer.ReceiverShipments);
    }

    [Theory]
    [InlineData("st-a1", "st-b1", false)]
    [InlineData("st-a2", "st-b1", false)]
    [InlineData("st-a3", "", true)]
    public void Unknown_senders_are_named_if_they_are_next_to_the_two(string receives, string named, bool hasMore)
    {
        // The third port sends to the yard, so what comes to it is further up.
        var world = World(200, shipments: [Ship(Abroad, new(receives), 2), Ship(Third, Home, 1)]);
        var answer = Ask(At(Start(world), Day + 1), Once(Away, 70));
        Assert.Equal((named, hasMore), (string.Join(" ", answer.NotPlayed), answer.HasMoreUnknown));
    }

    [Fact]
    public void F11_a_higher_amount_takes_the_place_of_the_old_one()
    {
        var answer = Ask(Start(World(200, 4, shipments: Ship(Home, Away, 10))), Daily(Away, 14));
        Assert.Equal(new(21, "supplies", EconomyCodes.CargoReserve), answer.Fails);
        Assert.Empty(answer.SenderShipments);
    }

    [Fact]
    public void F12_and_F14_another_port_pays_for_it()
    {
        var campaign = Start(World(200, 4, shipments: Ship(Home, Away, 10)));
        var answer = Ask(campaign, Daily(Third, 14));
        Assert.Equal([new(Away, "supplies", 10, 34, 11)], answer.SenderShipments);
        Assert.Equal(11, answer.Fails!.Day);
        // To end it again undoes that. The shipment that ended is not listed, but its port is answered for: 80 last 11 days of 7.
        answer = Ask(At(Give(campaign, Yard, new SetShipment(Home, Third, "supplies", 14)), 1), Daily(Third, 0));
        Assert.Equal([new(Away, "supplies", 10, 11, 34)], answer.SenderShipments);
        Assert.Equal((null, null, null), (answer.Code, answer.Lands, answer.Fails));
        var port = Assert.Single(answer.Receiver);
        Assert.Equal(("supplies", 12L), (port.Good, port.With));
        Assert.True(port.Without > 12, $"{port}");
    }

    [Fact]
    public void F13_each_shipment_of_the_receiver_is_answered_by_itself()
    {
        var world = World(opening: [("steel", 5000)], atPorts: 5000, shipments: [Ship(Away, Third, 10, "steel"), Ship(Away, Third, 10, "iron")]);
        Assert.Equal([new(Third, "steel", 10, new(null, null), new(3, null)), new(Third, "iron", 10, new(null, null), new(null, null))], Ask(Start(world), Daily(Away, 12, "steel")).ReceiverShipments);
    }

    [Fact]
    public void An_order_that_would_be_refused_has_only_its_code()
    {
        var campaign = Start(World(20, perDay: 60));
        (CargoPlan, string)[] refused =
        [
            (Once(Away, 21), EconomyCodes.CargoReserve), (Once(Away, 61), EconomyCodes.ShippingCapacity), (Once(Home, 1), OrderCodes.AlreadyThere), (Once(new("st-x"), 1), OrderCodes.UnknownStation),
            (Daily(Home, 1), OrderCodes.AlreadyThere), (Daily(Away, -1), OrderCodes.Amount), (new(Home, Away, new([]), true), OrderCodes.Amount), (new(Home, Away, new([]), false), OrderCodes.Amount), (new(Home, Away, null!, true), OrderCodes.Amount), (null!, OrderCodes.Amount), (Daily(Away, 1, "tea"), EconomyCodes.UnknownGood)
        ];
        Assert.All(refused, x => Assert.Equal(Text(ForecastRules.Refused(x.Item2)), Text(Ask(campaign, x.Item1))));
        // One bad order says nothing about the others, and too little for one day refuses no daily one.
        Assert.Equal([EconomyCodes.CargoReserve, null, null], campaign.ForecastCargo(Leader, Once(Away, 21), Once(Away, 20), Daily(Away, 21))!.Select(x => x.Code));
        Assert.All(new[] { "ch-a0", "po-af", "nobody" }, x => Assert.Null(campaign.ForecastCargo(x, Once(Away, 1))));
    }

    /// <summary>Nobody is there to ask. The leader still may.</summary>
    [Fact]
    public void A_vacant_office_gets_no_answer()
    {
        var file = World(200);
        var campaign = Start(file with { Posts = [.. file.Posts.Select(x => x.Id == Yard ? x with { Holder = null } : x)] });
        Assert.Null(campaign.ForecastCargo(Yard, Once(Away, 1)));
        Assert.Null(Ask(campaign, Once(Away, 1)).Code);
    }

    /// <summary>
    /// Random worlds without a delay. What a forecast says is compared with a campaign that is given the order and one that is not, both
    /// played for a year and a month.
    /// </summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5, true)]
    [InlineData(6, true)]
    public void What_it_says_is_what_happens(int seed, bool commandersCount = false)
    {
        var random = new Random(seed);
        StationId[] ports = [Home, Away, Third];
        string[] goods = ["supplies", "steel", "fuel"];
        var (asked, shorts, stops, mended, again, midnight) = (0, 0, 0, 0, 0, 0);
        for (var trial = 0; trial < 14; trial++)
        {
            var file = Ports();
            var shipments = new List<Shipment>();
            for (var i = random.Next(1, 6); i > 0; i--)
                if (ports[random.Next(3)] is var from && ports[random.Next(3)] is var to && from != to && goods[random.Next(3)] is var good && !shipments.Exists(x => (x.From, x.To, x.Good) == (from.Value, to.Value, good)))
                    shipments.Add(Ship(from, to, random.Next(1, 16), good));
            file = file with
            {
                NewsDelay = 0,
                Economy = file.Economy! with
                {
                    Shipments = [.. shipments],
                    Stations = [.. file.Economy.Stations.Select(x => x.Id.StartsWith("st-a", StringComparison.Ordinal) ? x with
                    {
                        Makes = goods.ToDictionary(y => y, y => (long)random.Next(0, y == "fuel" ? 50 : 30)),
                        Opening = goods.ToDictionary(y => y, _ => (long)random.Next(0, 900))
                    } : x)]
                }
            };
            if (commandersCount) file = CommanderTests.Counting(CargoTests.Shipping(file, 20), new(100, 30, 30, 400, 40), [.. file.Characters.Where(x => x.Abilities is not null).Select(x => (x.Id, random.Next(1, 21)))]);
            var world = Scenario.From(file);
            var campaign = Campaign.Start(world, 7);
            // Often in the last minute of a day: the order then acts after a close and before the shipments.
            var minute = random.Next(0, 20) * Day + (random.Next(2) == 0 ? Day - 1 : random.Next(1, 1440));
            // An order that still waits is ignored, so the hull is ordered a minute before.
            At(campaign, minute - 1);
            if (random.Next(2) == 0) Give(campaign, Yard, new LayDownHull(Home, "escort", new("fl-a")));
            At(campaign, minute);
            var save = campaign.Save();
            for (var question = 0; question < 4; question++)
            {
                var (from, to) = (ports[random.Next(3)], ports[random.Next(3)]);
                if (from == to) continue;
                var isDaily = random.Next(3) > 0;
                var plan = new CargoPlan(from, to, new(goods.Where(_ => random.Next(2) == 0).DefaultIfEmpty("supplies").Select(x => KeyValuePair.Create(x, (long)random.Next(isDaily ? 0 : 1, 20)))), isDaily);
                var answer = Ask(campaign, plan);
                if (answer.Code is not null) continue;
                asked++;
                if ((campaign.Now.Minutes + 1) % Day == 0) midnight++;
                var expected = Expected(plan, Real(Campaign.Load(world, save), null), Real(Campaign.Load(world, save), plan), Campaign.Load(world, save));
                Assert.Equal(expected, Text(answer));
                shorts += answer.Receiver.Count(x => x.With is not null);
                stops += answer.SenderShipments.Count(x => x.With is not null) + (answer.Fails is null ? 0 : 1);
                mended += answer.ReceiverShipments.Count(x => x.With.From is not null);
                again += answer.ReceiverShipments.Count(x => x.With.FailsAgain is not null);
            }
        }
        Assert.True(asked > 15 && shorts > 0 && stops > 5 && mended > 0 && again > 0 && midnight > 3, $"{asked} {shorts} {stops} {mended} {again} {midnight}");
    }

    /// <summary>Every day on which something is short, and every shipment that left something behind.</summary>
    private static (ILookup<(string, string), long> Short, ILookup<(string, string, string), (long Day, string Code)> Left, long First, Dictionary<string, long> Lands) Real(Campaign campaign, CargoPlan? plan)
    {
        var first = campaign.Now.Minutes / Day + 1;
        if (plan is not null)
            foreach (var command in plan.IsDaily ? plan.Goods.Amounts.Select(x => (Command)new SetShipment(plan.From, plan.To, x.Key, x.Value)) : [new SendCargo(plan.From, plan.To, plan.Goods)])
                Give(campaign, "po-a" + plan.From.Value[^1], command);
        var (asked, lands) = (campaign.Now, new Dictionary<string, long>());
        var (shorts, left) = (new List<(string, string, long)>(), new List<(string, string, string, long, string)>());
        for (var day = first; day < first + 395; day++)
        {
            At(campaign, day * Day);
            shorts.AddRange(campaign.State.Daybook.Troubles.Where(x => x.Code == EconomyCodes.Short).Select(x => (x.Station, x.Good, day)));
            // The order acts before any shipment, so its own cargo is the first.
            if (plan is not null)
                foreach (var sailed in campaign.State.Events.All.Where(x => x.Kind == EventKind.CargoSailed && x.Time > asked && (x.Facts.From, x.Facts.To) == (plan.From.Value, plan.To.Value)))
                    foreach (var good in sailed.Facts.Goods!.Amounts.Keys) lands.TryAdd(good, (long)Math.Ceiling(sailed.Facts.Planned!.Value.Minutes / (decimal)Day));
            left.AddRange(campaign.State.Daybook.Unsent.Where(x => x.Day == day).Select(x => (x.From, x.To, x.Good, day, x.Code)));
        }
        return (shorts.ToLookup(x => (x.Item1, x.Item2), x => x.Item3), left.ToLookup(x => (x.Item1, x.Item2, x.Item3), x => (x.Item4, x.Item5)), first, lands);
    }

    /// <summary>The answer worked out again, from what happened.</summary>
    private static string Expected(CargoPlan plan, (ILookup<(string, string), long> Short, ILookup<(string, string, string), (long Day, string Code)> Left, long First, Dictionary<string, long>) without,
        (ILookup<(string, string), long> Short, ILookup<(string, string, string), (long Day, string Code)> Left, long First, Dictionary<string, long> Lands) with, Campaign start)
    {
        var (from, to, first, last) = (plan.From.Value, plan.To.Value, without.First, without.First + 364);
        var lands = plan.Goods.Amounts.Where(x => x.Value > 0 && with.Lands.TryGetValue(x.Key, out var day) && day <= last).ToDictionary(x => x.Key, x => with.Lands[x.Key]);
        var troubles = start.State.Daybook.Troubles.Where(x => x.Code == EconomyCodes.Short).ToDictionary(x => (x.Station, x.Good), x => x.Since);
        var standing = start.State.Stores.Shipments.Values.SelectMany(x => x).ToList();
        return Text(new(null, lands.Count == 0 ? null : lands.Values.Min(),
            [.. plan.Goods.Amounts.Keys.Select(x => new GoodForecast(x, FirstShort(without.Short, to, x), lands.TryGetValue(x, out var there) ? Year(with.Short[(to, x)].Where(day => day >= there || !without.Short[(to, x)].Contains(day))) : FirstShort(with.Short, to, x), lands.TryGetValue(x, out var landed) ? landed : null))],
            !plan.IsDaily ? null : plan.Goods.Amounts.Where(x => x.Value > 0).SelectMany(x => with.Left[(from, to, x.Key)].Select(y => new ShipmentStop(y.Day, x.Key, y.Code))).Where(x => x.Day <= last).OrderBy(x => x.Day).ThenBy(x => x.Good, StringComparer.Ordinal).FirstOrDefault(),
            [.. new[] { "essence", "fuel", "iron", "steel", "supplies" }.Select(x => new GoodForecast(x, FirstShort(without.Short, from, x), FirstShort(with.Short, from, x))).Where(x => x.Without is not null || x.With is not null)],
            [.. standing.Where(x => x.From == from && !(plan.IsDaily && x.To == to && plan.Goods.Amounts.ContainsKey(x.Good)))
                .Select(x => new ShipmentForecast(new(x.To), x.Good, x.Amount, Stop(without.Left, x), Stop(with.Left, x))).Where(x => x.Without is not null || x.With is not null)],
            [.. standing.Where(x => x.From == to && (Stop(without.Left, x) is not null || Stop(with.Left, x) is not null)).Select(x => new ShipmentRecovery(new(x.To), x.Good, x.Amount, Full(without.Left, x), Full(with.Left, x)))],
            [], false));

        long? Year(IEnumerable<long> days) => days.Where(x => x <= last).Cast<long?>().FirstOrDefault();
        long? FirstShort(ILookup<(string, string), long> all, string station, string good) => troubles.TryGetValue((station, good), out var since) ? since : Year(all[(station, good)]);
        long? Stop(ILookup<(string, string, string), (long Day, string)> left, Shipment x) => Year(left[(x.From, x.To, x.Good)].Select(y => y.Day));
        InFull Full(ILookup<(string, string, string), (long Day, string)> left, Shipment x)
        {
            var failed = left[(x.From, x.To, x.Good)].Select(y => y.Day).ToHashSet();
            for (var day = first; day <= last; day++)
                if (Enumerable.Range(0, 30).All(ahead => !failed.Contains(day + ahead))) return new(day, Year(failed.Where(y => y > day).Order()));
            return new(null, null);
        }
    }

    private static string Text(CargoForecast x) => $"""
        {x.Code} lands {x.Lands}, fails {x.Fails}
        receiver {string.Join(", ", x.Receiver)}
        sender {string.Join(", ", x.Sender)}
        sender's {string.Join(", ", x.SenderShipments)}
        receiver's {string.Join(", ", x.ReceiverShipments)}
        unknown {string.Join(", ", x.NotPlayed)} {x.HasMoreUnknown}
        """;

    /// <summary>News are under way here, and both must count them alike.</summary>
    [Fact]
    public void The_days_without_an_order_are_those_that_the_page_of_a_station_shows()
    {
        var world = World(60, 2, delay: 700, shipments: [Ship(Home, Away, 5), Ship(Away, Third, 2), Ship(Home, Third, 3)]);
        var campaign = At(Start(world), 3 * Day + 100);
        Give(campaign, Harbor, new SetReserve(Away, "supplies", 30));
        var compared = 0;
        foreach (var minute in new[] { 3 * Day + 200, 4 * Day - 1, 4 * Day, 4 * Day + 800, 20 * Day + 5 })
        {
            At(campaign, minute);
            foreach (var (from, to) in new[] { (Home, Away), (Away, Third), (Third, Home) })
            {
                var answer = Ask(campaign, new(from, to, CargoTests.Of(("supplies", 1), ("fuel", 1)), true));
                Assert.Null(answer.Code);
                var known = campaign.ShortDays(Leader);
                Assert.Equal(known[from].OrderBy(x => x.Good), answer.Sender.Where(x => x.Without is not null).Select(x => new ShortDay(x.Good, x.Without!.Value)).OrderBy(x => x.Good));
                Assert.All(answer.Receiver, x => Assert.Equal(known[to].SingleOrDefault(y => y.Good == x.Good)?.Day, x.Without));
                compared += answer.Receiver.Count(x => x.Without is not null) + answer.Sender.Count(x => x.Without is not null);
            }
        }
        Assert.True(compared > 10, $"{compared}");
    }

    /// <summary>In the last minute of a day an order acts after the close and takes its share of the loading before the shipments sail.</summary>
    [Theory]
    [InlineData(50, null)]
    [InlineData(51, 2)]
    public void An_order_just_before_midnight_leaves_the_shipments_the_rest_of_the_loading(long amount, int? fails)
    {
        var campaign = At(Start(World(500, 50, perDay: 60, shipments: Ship(Home, Away, 10))), 2 * Day - 1);
        Assert.Equal(fails, Ask(campaign, Once(Third, amount)).SenderShipments.SingleOrDefault()?.With);
    }

    /// <summary>The port kept its supplies back an hour ago, and the leader hears it later.</summary>
    [Fact]
    public void A_refusal_for_a_reason_she_has_not_heard_is_not_told()
    {
        var campaign = At(Start(World(300, delay: 700)), 100);
        Give(campaign, Harbor, new SetReserve(Away, "supplies", 80));
        var plan = new CargoPlan(Away, Third, CargoTests.Of(("supplies", 5)), false);
        At(campaign, 160);
        Assert.Null(Ask(campaign, plan).Code);
        Assert.Equal(EconomyCodes.CargoReserve, Ask(campaign, plan, Harbor).Code);
        Assert.Equal(EconomyCodes.CargoReserve, Ask(At(campaign, 900), plan).Code);
    }

    /// <summary>The yard gains 5 a day and has to have 80 before it may send. It opens with 30. The first 5 are not enough for a day of 7.</summary>
    [Theory]
    [InlineData(80, 13, 13)]
    [InlineData(1_000_000, null, 12)]
    public void A_daily_shipment_lands_only_after_it_could_sail(long reserve, int? lands, int shortFrom)
    {
        var campaign = At(Give(Start(World(0, 5)), Yard, new SetReserve(Home, "supplies", reserve)), 1);
        var answer = Ask(campaign, Daily(Away, 5));
        Assert.Equal((lands, new(1, "supplies", EconomyCodes.CargoReserve)), (answer.Lands, answer.Fails));
        Assert.Equal([new("supplies", 12, shortFrom, lands)], answer.Receiver);
    }

    /// <summary>
    /// The port lives on 10 supplies a day. An order for 60 steel takes all the loading for 27 days, so none come and it is short from day
    /// 12 on. The first of them land again on day 28, and the shortage may not be hidden behind that.
    /// </summary>
    [Fact]
    public void A_shortage_that_the_order_itself_brings_is_named()
    {
        var campaign = Start(World(5000, 20, opening: [("steel", 1500)], perDay: 60, shipments: [Ship(Home, Away, 1, "steel"), Ship(Home, Away, 10)]));
        var answer = Ask(campaign, new(Home, Away, CargoTests.Of(("steel", 60), ("supplies", 10)), true));
        Assert.Equal(new("supplies", null, 12, 28), answer.Receiver.Single(x => x.Good == "supplies"));
        Assert.Equal((3L, new(1, "supplies", EconomyCodes.ShippingCapacity)), (answer.Lands, answer.Fails));
    }

    /// <summary>The first sailing would be after day 370, and the steel lasts for 371 days of 12. Both are played, and both are more than a year away.</summary>
    [Fact]
    public void Nothing_beyond_the_year_is_named()
    {
        var waits = Ask(At(Give(Start(World(0, 1)), Yard, new SetReserve(Home, "supplies", 400)), 1), Daily(Away, 5));
        Assert.Equal((null, 1L), (waits.Lands, waits.Fails!.Day));
        Assert.Null(Ask(Start(World(opening: [("steel", 4430)])), Daily(Away, 12, "steel")).Fails);
        // 2,562 last the 366 days of 7, and 2,554 are short by one on day 365.
        Assert.Null(Ask(Start(World(200, atPorts: 2562)), Once(Third, 1)).Receiver.Single().Without);
        Assert.Equal(365, Ask(Start(World(200, atPorts: 2554)), Once(Third, 1)).Receiver.Single().Without);
        Assert.Equal(new(364, "steel", EconomyCodes.CargoReserve), Ask(Start(World(opening: [("steel", 4340)])), Daily(Away, 12, "steel")).Fails);
    }

    /// <summary>60 are there and 60 may leave. The loading is named, as in the record of a midnight.</summary>
    [Fact]
    public void If_both_hold_a_shipment_back_alike_the_loading_is_named() =>
        Assert.Equal(new(1, "supplies", EconomyCodes.ShippingCapacity), Ask(Start(World(60, perDay: 60)), Daily(Away, 70)).Fails);

    /// <summary>The leader is not at the yard. She has heard that a hull was laid down, and not yet of a day of work on it. It takes the steel that a shipment needs.</summary>
    [Fact]
    public void A_hull_of_which_work_has_not_begun_takes_its_steel()
    {
        long? Fails(int delay, bool builds)
        {
            var world = World(200, 4, delay: delay, shipments: Ship(Home, Third, 1, "steel"));
            var campaign = At(Start(world with { Fixture = null, Characters = [.. world.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = Third.Value } : x)] }), 3 * Day + 100);
            if (builds) Give(campaign, Yard, new LayDownHull(Home, "escort", new("fl-a")));
            return Ask(At(campaign, 3 * Day + 900), Once(Away, 1)).SenderShipments.SingleOrDefault()?.Without;
        }
        Assert.Equal(Fails(0, true), Fails(700, true));
        Assert.True(Fails(700, true) < Fails(700, false), $"{Fails(700, true)} {Fails(700, false)}");
    }

    /// <summary>50 land in the minute in which the order acts, and it sends them on.</summary>
    [Fact]
    public void What_lands_in_the_minute_of_the_order_can_be_sent_on()
    {
        var campaign = Start(World(100, shipments: Ship(Away, Third, 2)));
        Give(campaign, Yard, Send(Home, Away, 50));
        var lands = campaign.Now.Minutes + 1 + 1800;
        At(campaign, lands - 1);
        var world = Scenario.From(World(100, shipments: Ship(Away, Third, 2)));
        var plan = Once(Home, 100) with { From = Away };
        var before = Ask(campaign, plan);
        Assert.Null(before.Code);
        Assert.Equal(Expected(plan, Real(Campaign.Load(world, campaign.Save()), null), Real(Campaign.Load(world, campaign.Save()), plan), campaign), Text(before));
    }

    private static SendCargo Send(StationId from, StationId to, long supplies) => new(from, to, CargoTests.Of(("supplies", supplies)));

    /// <summary>The port gives all its supplies away and is short with the next close. The leader hears of both a day later.</summary>
    [Fact]
    public void A_shortage_that_was_not_heard_shows_nowhere()
    {
        Campaign Play(bool changes)
        {
            var campaign = At(Start(World(300, 4, delay: 1440)), Day - 100);
            if (changes)
            {
                At(Give(campaign, Harbor, new SetReserve(Away, "supplies", 0)), Day - 99);
                Give(campaign, Harbor, Send(Away, Third, 80));
            }
            return At(campaign, Day + 100);
        }
        string Told(Campaign campaign) => string.Join("\n", campaign.ForecastCargo(Leader, Daily(Away, 5), new(Away, Third, CargoTests.Of(("fuel", 5)), true))!.Select(Text).Append(string.Join(", ", campaign.ShortDays(Leader, Away)!)));
        var (one, other) = (Play(false), Play(true));
        Assert.Contains(other.State.Daybook.Troubles, x => x.Station == Away.Value && x.Code == EconomyCodes.Short);
        Assert.Equal(Told(one), Told(other));
        Assert.NotEqual(Told(At(one, 3 * Day)), Told(At(other, 3 * Day)));
    }

    /// <summary>What the leader has not heard changes no answer, and what she has heard does.</summary>
    [Fact]
    public void Nothing_unheard_shows()
    {
        Campaign Play(bool changes)
        {
            var campaign = At(Start(World(300, 4, delay: 700, shipments: [Ship(Home, Away, 10), Ship(Away, Third, 2)])), 3 * Day + 100);
            if (changes)
            {
                Give(campaign, "po-a2", new SetReserve(Away, "supplies", 70));
                Give(campaign, "po-a2", new SetShipment(Away, Third, "supplies", 9));
                Give(campaign, "po-a2", new SendCargo(Away, Third, CargoTests.Of(("supplies", 3))));
            }
            return At(campaign, 3 * Day + 700);
        }
        string Told(Campaign campaign) => string.Join("\n", campaign.ForecastCargo(Leader, Daily(Away, 5), Daily(Third, 14), Once(Away, 40))!.Select(Text));
        var (one, other) = (Play(false), Play(true));
        Assert.Equal(Told(one), Told(other));
        Assert.NotEqual(Told(At(one, 3 * Day + 900)), Told(At(other, 3 * Day + 900)));
    }
}
