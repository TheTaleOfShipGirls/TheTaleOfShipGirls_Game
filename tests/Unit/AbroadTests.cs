using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>Cargo between two governments. The examples are C6 and C12 to C15 of docs/plans/cargo.md.</summary>
public class AbroadTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", Harbor = "po-a2", Theirs = "leader:gov-b", TheirPort = "po-b1";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2"), Abroad = new("st-b1");

    /// <summary>The station abroad is a port that makes nothing, as the second one of the sender is.</summary>
    private static ScenarioV2 World(int delay = 360, params Shipment[] shipments)
    {
        var file = CargoTests.Sample(delay, "st-a2");
        return file with { Economy = file.Economy! with { Shipments = shipments, Stations = [.. file.Economy.Stations.Select(x => x.Id == Abroad.Value ? new(x.Id, "port") : x)] } };
    }

    private static Shipment To(StationId to, long amount, StationId? from = null, string good = "supplies") => new((from ?? Home).Value, to.Value, good, amount);
    private static SendCargo Send(StationId to, long amount, StationId? from = null) => new(from ?? Home, to, CargoTests.Of(("supplies", amount)));
    private static Campaign Start(ScenarioV2 file, ulong seed = 7) => Campaign.Start(Scenario.From(file), seed);
    private static long Stock(Campaign campaign, StationId station, string good) => campaign.State.Stores.Stations[station].Stock[good];
    private static long? Short(Campaign campaign, string office, StationId station) => campaign.ShortDays(office, station)!.SingleOrDefault(x => x.Good == "supplies")?.Day;
    private static Report? Read(Campaign campaign, string office, EventKind kind) => campaign.Reports(office).SingleOrDefault(x => x.Kind == kind);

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

    /// <summary>All that an office can ask of one of its stations, and all that it was told.</summary>
    private static string Asked(Campaign campaign, string office, StationId station)
    {
        var reading = campaign.Read(office, station)!;
        return string.Join('|', reading.Goods) + reading.ShippingUsed + string.Join('|', reading.Troubles) + string.Join('|', reading.Incoming) + string.Join('|', reading.Shipments) + string.Join('|', reading.Unsent)
            + string.Join('|', campaign.ShortDays(office, station)!) + string.Join('|', campaign.Reports(office).Select(x => $"{x.Kind} {x.Number} {x.Told.Minutes} {x.Reason} {x.Facts}"));
    }

    // The worked examples

    [Fact]
    public void C6_and_C12_both_sides_read_of_what_they_are_part_of()
    {
        var campaign = Start(World());
        var (fuel, stock) = (Stock(campaign, Home, "fuel"), Stock(campaign, Abroad, "supplies"));
        At(Give(campaign, Yard, Send(Abroad, 5)), 1);
        Assert.Equal((fuel - 20, 3601), (Stock(campaign, Home, "fuel"), Assert.Single(campaign.State.Stores.Cargo.Values).Voyage!.Arrives.Minutes));

        Assert.All(new[] { Theirs, TheirPort }, x => Assert.Null(Read(At(campaign, 360), x, EventKind.CargoSailed)));
        Assert.All(new[] { Theirs, TheirPort }, x => Assert.Equal((361, 3601), (Read(At(campaign, 361), x, EventKind.CargoSailed)!.Told.Minutes, Read(campaign, x, EventKind.CargoSailed)!.Facts.Planned!.Value.Minutes)));
        Assert.Equal(new CargoReading(Home, CargoTests.Of(("supplies", 5)), new(3601)), Assert.Single(campaign.Read(Theirs, Abroad)!.Incoming));
        Assert.Null(Read(campaign, Harbor, EventKind.CargoSailed));

        At(campaign, 3601);
        Assert.Equal(stock - 2 * 7 + 5, Stock(campaign, Abroad, "supplies"));
        Assert.Equal((3601, null), (Read(campaign, TheirPort, EventKind.CargoArrived)?.Told.Minutes, Read(campaign, Leader, EventKind.CargoArrived)?.Told.Minutes));
        Assert.Equal(3961, Read(At(campaign, 3961), Leader, EventKind.CargoArrived)!.Told.Minutes);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    public void C13_no_report_tells_the_stocks_of_the_other_government(int delay)
    {
        var campaign = At(Give(Start(World(delay)), Yard, Send(Abroad, 5)), 5000);
        var (sailed, landed) = (Read(campaign, Leader, EventKind.CargoSailed)!, Read(campaign, Theirs, EventKind.CargoArrived)!);
        Assert.NotNull(sailed.Facts.Left);
        Assert.NotNull(landed.Facts.Left);
        Assert.All(new[] { Read(campaign, Theirs, EventKind.CargoSailed)!, Read(campaign, Leader, EventKind.CargoArrived)! }, x => Assert.Equal((null, null), (x.Facts.Left, x.Facts.Fuel)));
        Assert.Null(campaign.Read(Theirs, Home));
        Assert.Null(campaign.Read(Leader, Abroad));
        Assert.Null(campaign.ShortDays(Leader, Abroad));
        Assert.DoesNotContain(Home, campaign.ShortDays(Theirs).Keys);
    }

    [Fact]
    public void C14_they_count_on_a_shipment_until_they_hear_that_it_has_ended()
    {
        // The yard has nothing to spare, and they cannot know that.
        var with = Start(World(360, To(Abroad, 7)));
        At(Give(with, Yard, new SetReserve(Home, "supplies", 100_000)), 100);
        var without = At(Start(World()), 100);
        Assert.NotEqual(Short(without, Theirs, Abroad), Short(with, Theirs, Abroad));
        Give(with, Yard, new SetShipment(Home, Abroad, "supplies", 0));
        foreach (var office in new[] { Theirs, TheirPort })
        {
            Assert.Equal([To(Abroad, 7)], campaign(460).Read(office, Abroad)!.Shipments);
            Assert.NotEqual(Short(without, office, Abroad), Short(with, office, Abroad));
        }
        foreach (var office in new[] { Theirs, TheirPort })
        {
            Assert.Empty(campaign(461).Read(office, Abroad)!.Shipments);
            Assert.Equal(Short(without, office, Abroad), Short(with, office, Abroad));
        }

        Campaign campaign(long minute) => At(with, minute);
    }

    /// <summary>Pairs of plays that differ in what the yard has and does besides. The other government cannot tell them apart at any time.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void C15_nothing_tells_what_the_sender_does_besides(int delay)
    {
        var random = new Random(delay);
        for (var trial = 0; trial < 25; trial++)
        {
            var amount = random.Next(1, 6);
            var (one, two) = (Start(World(delay, To(Abroad, amount))), Start(World(delay, To(Abroad, amount), To(Away, random.Next(1, 8)))));
            var minute = 0L;
            for (var round = 0; round < 12; round++)
            {
                minute += random.Next(1, 1400);
                foreach (var campaign in new[] { one, two }) At(campaign, minute);
                Give(two, Yard, random.Next(4) switch
                {
                    0 => Send(Away, random.Next(1, 9)),
                    1 => new SetShipment(Home, Away, "supplies", random.Next(8)),
                    2 => new SetReserve(Home, "steel", random.Next(40)),
                    _ => new SetShipment(Home, Away, "steel", random.Next(3))
                });
                foreach (var office in new[] { Theirs, TheirPort }) Assert.Equal(Asked(one, office, Abroad), Asked(two, office, Abroad));
            }
        }
    }

    /// <summary>720 miles over the port of st-b1, which hears nothing of it.</summary>
    [Fact]
    public void It_sails_abroad_over_several_routes()
    {
        var beyond = new StationId("st-b2");
        var campaign = Start(World(360, To(beyond, 5)));
        At(Give(campaign, Yard, Send(beyond, 3)), 361);
        Assert.Equal(5401, Read(campaign, Theirs, EventKind.CargoSailed)!.Facts.Planned!.Value.Minutes);
        Assert.Empty(campaign.Reports(TheirPort));
        Assert.Equal([To(beyond, 5)], campaign.Read(Theirs, beyond)!.Shipments);
        Assert.Equal(5401, Read(At(campaign, 5401), "po-b2", EventKind.CargoArrived)!.Told.Minutes);

        var file = World(360, To(beyond, 5));
        file = file with { Routes = [.. file.Routes.Where(x => x.To != beyond.Value)] };
        Assert.Equal("SHIPMENT", Assert.Throws<InvalidDataException>(() => Start(file)).Message);
    }

    // Before the news

    /// <summary>Pairs of plays that differ in one sailing or shipment abroad. Until the news arrive, neither the receivers nor the sender's leader can tell.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void What_is_unheard_shows_on_neither_side(int delay)
    {
        var random = new Random(delay);
        for (var trial = 0; trial < 40; trial++)
        {
            Shipment[] open = trial % 2 == 0 ? [] : [To(Abroad, 3), To(Home, 1, Abroad)];
            var (one, two) = (Start(World(delay, open)), Start(World(delay, open)));
            var minute = random.Next(1, 6) * Day - random.Next(1, delay);
            // Not to a port that a standing shipment has served today.
            Give(At(two, minute), Yard, open.Length == 0 && random.Next(2) == 0 ? Send(Abroad, random.Next(1, 9)) : new SetShipment(Home, Abroad, "supplies", random.Next(4, 9)));
            At(one, minute);
            for (var ask = minute + 1; ask <= minute + delay; ask += random.Next(1, delay / 4))
                foreach (var (office, station) in new[] { (Theirs, Abroad), (TheirPort, Abroad), (Leader, Home) })
                    Assert.Equal(Asked(At(one, ask), office, station), Asked(At(two, ask), office, station));
            Assert.NotEqual(Asked(At(one, minute + delay + 1), Theirs, Abroad), Asked(At(two, minute + delay + 1), Theirs, Abroad));
        }
    }

    /// <summary>With a sender who has enough, what the receivers count on comes true, whenever they are asked.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void What_the_receivers_expect_comes_true(int delay)
    {
        for (var amount = 1; amount < 7; amount++)
        {
            var file = World(delay, To(Abroad, amount));
            file = file with { Economy = file.Economy! with { Plan = file.Economy.Plan with { Shipping = new(8, 1), Classes = [.. file.Economy.Plan.Classes.Select(x => x.Id == "yard" ? x with { Makes = new Dictionary<string, long> { ["supplies"] = 30, ["fuel"] = 10 } } : x)] } } };
            var campaign = Start(file);
            var told = Short(campaign, Theirs, Abroad)!.Value;
            for (var ask = 0L; ask < (told - 1) * Day; ask += 577)
                foreach (var office in new[] { Theirs, TheirPort }) Assert.Equal((ask, told), (ask, Short(At(campaign, ask), office, Abroad)));
            Assert.DoesNotContain(At(campaign, told * Day - 1).State.Events.All, x => x.Kind == EventKind.ShortageBegan && x.Facts.Station == Abroad.Value && x.Facts.Good == "supplies");
            Assert.Contains(At(campaign, told * Day).State.Events.All, x => x.Kind == EventKind.ShortageBegan && x.Facts.Station == Abroad.Value && x.Facts.Good == "supplies");
        }
    }

    /// <summary>The yard has nothing to spare, so nothing sails at midnight. Until they could have heard, both count on the whole amount.</summary>
    [Fact]
    public void A_leader_expects_the_whole_amount_from_abroad_at_an_unheard_midnight()
    {
        var file = World(1440, To(Abroad, 5));
        file = file with { Characters = [.. file.Characters.Select(x => x.Id == "ch-b0" ? x with { Station = "st-b2", Escort = null, Abilities = null } : x)] };
        var campaign = Start(file);
        At(Give(campaign, Yard, new SetReserve(Home, "supplies", 100_000)), Day + 10);
        Assert.Empty(campaign.State.Stores.Cargo);
        Assert.False(campaign.Read(Theirs, Abroad)!.IsPresent);
        Assert.NotNull(Short(campaign, Theirs, Abroad));
        Assert.Equal(Short(campaign, TheirPort, Abroad), Short(campaign, Theirs, Abroad));
    }

    /// <summary>The yard can load only 8 a day, and another port has the first turn. They must not see that little is left for them.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    public void The_turns_of_others_do_not_show_abroad(int delay)
    {
        var (one, two) = (Start(Small(To(Abroad, 5))), Start(Small(To(Away, 6), To(Abroad, 5))));
        foreach (var office in new[] { Theirs, TheirPort }) Assert.Equal(Asked(one, office, Abroad), Asked(two, office, Abroad));

        ScenarioV2 Small(params Shipment[] shipments) => World(delay, shipments) is var file ? file with
        {
            Economy = file.Economy! with { Plan = file.Economy.Plan with { Classes = [.. file.Economy.Plan.Classes.Select(x => x with { ShippingPerDay = 8 })] } }
        } : throw new InvalidOperationException();
    }

    /// <summary>A sender abroad that cannot load all it has promised shows that only by what arrives. Capacity alone differs between the two worlds.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void The_capacity_of_a_sender_abroad_does_not_show(int delay)
    {
        var (one, two) = (Start(Able(1)), Start(Able(100)));
        foreach (var office in new[] { Theirs, TheirPort }) Assert.Equal(Asked(two, office, Abroad), Asked(one, office, Abroad));

        ScenarioV2 Able(long capacity) => Loading(World(delay, To(Abroad, 5), To(Abroad, 5, good: "fuel")), capacity);
    }

    /// <summary>The same for the check of an order. The way is short, so cargo lands before anyone abroad has read of a sailing.</summary>
    [Fact]
    public void The_check_does_not_tell_the_capacity_of_a_sender_abroad()
    {
        var asked = new HashSet<string>();
        var (one, two) = (Able(3), Able(60));
        for (var ask = 1450L; ask < 1441 + 1440; ask += 95)
            for (var amount = 1; amount < 60; amount += 3)
            {
                var order = new Order(TheirPort, 99, Send(new("st-b2"), amount, Abroad)) { InstructedBy = Theirs };
                var told = At(two, ask).Preview(order);
                Assert.Equal((ask, amount, told), (ask, amount, At(one, ask).Preview(order)));
                asked.Add(told ?? "none");
            }
        Assert.Contains("none", asked);
        Assert.Contains(EconomyCodes.CargoReserve, asked);

        Campaign Able(long capacity)
        {
            var file = Loading(World(1440, To(Abroad, 30)), capacity);
            var campaign = Start(file with
            {
                Characters = [.. file.Characters.Select(x => x.Id == "ch-b0" ? x with { Station = "st-b2", Escort = null, Abilities = null } : x)],
                Routes = [.. file.Routes.Select(x => x with { DistanceNm = 8 })]
            });
            return At(Give(campaign, TheirPort, new SetReserve(Abroad, "supplies", 60), Theirs), 1);
        }
    }

    private static ScenarioV2 Loading(ScenarioV2 file, long capacity) => file with
    {
        Economy = file.Economy! with { Plan = file.Economy.Plan with { Classes = [.. file.Economy.Plan.Classes.Select(x => x.Id == "yard" ? x with { ShippingPerDay = capacity } : x)] } }
    };

    /// <summary>On a short way the cargo lands before anyone has read of its sailing. The leader of the port, who is elsewhere, knows the shipment and counts on it.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void On_a_short_way_the_check_counts_what_has_landed_unheard(int delay)
    {
        var random = new Random(delay);
        var refused = 0;
        for (var trial = 0; trial < 20; trial++)
        {
            var file = World(delay, To(Abroad, 9));
            var miles = random.Next(5, 60);
            var scenario = Scenario.From(file with
            {
                Characters = [.. file.Characters.Select(x => x.Id == "ch-b0" ? x with { Station = "st-b2", Escort = null, Abilities = null } : x)],
                Routes = [.. file.Routes.Select(x => (x.From, x.To) == (Home.Value, Abroad.Value) ? x with { DistanceNm = miles } : x)]
            });
            var campaign = Campaign.Start(scenario, 7);
            At(Give(campaign, TheirPort, new SetReserve(Abroad, "supplies", random.Next(40, 80)), Theirs), 1);
            for (var ask = 1L + random.Next(500); ask < 5 * Day; ask += random.Next(1, 400))
            {
                if (ask % Day == Day - 1) continue;
                var order = new Order(TheirPort, 99, Send(new("st-b2"), random.Next(1, 40), Abroad)) { InstructedBy = Theirs };
                var told = At(campaign, ask).Preview(order);
                var truth = Campaign.Load(scenario, campaign.Save());
                Give(truth, TheirPort, order.Command, Theirs);
                Assert.Equal((trial, ask, At(truth, ask + 1).State.Log.OfType<OrderRefused>().LastOrDefault(x => x.Time.Minutes == ask + 1)?.Code), (trial, ask, told));
                if (told is not null) refused++;
            }
        }
        Assert.True(refused > 20, $"{refused}");
    }

    /// <summary>The look-ahead of the sender's leader plays on until the cargo that she only expects has landed abroad.</summary>
    [Fact]
    public void A_forecast_passes_an_unheard_landing_abroad()
    {
        var file = World(1440, To(Abroad, 3));
        file = file with { Fixture = CargoTests.Sample().Fixture! with { Promises = [], Meetings = [new("me-1", Away.Value, 9 * 1440, "ch-a0", "ch-a1")] } };
        var campaign = At(Start(file), Day + 10);
        Assert.Single(campaign.State.Stores.Cargo);
        Assert.Null(Read(campaign, Leader, EventKind.CargoSailed));
        Assert.Single(campaign.Forecast(new Order(Yard, 99, Send(Away, 1)) { InstructedBy = Leader }));
    }

    // Many sailings both ways

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void Reloads_and_steps_change_nothing(int delay)
    {
        var scenario = Scenario.From(World(delay, To(Abroad, 4), To(Home, 2, Abroad), To(Away, 3)));
        var random = new Random(delay);
        var (whole, steps) = (Campaign.Start(scenario, 7), Campaign.Start(scenario, 7));
        foreach (var campaign in new[] { whole, steps }) campaign.MostRecords = 40;
        for (var round = 0; round < 50; round++)
        {
            var (office, command) = random.Next(4) switch
            {
                0 => (Yard, (Command)Send(Abroad, random.Next(1, 9))),
                1 => (TheirPort, Send(Home, random.Next(1, 9), Abroad)),
                2 => (Yard, new SetShipment(Home, Abroad, "supplies", random.Next(6))),
                _ => (TheirPort, new SetShipment(Abroad, Home, "supplies", random.Next(4)))
            };
            var minute = whole.Now.Minutes + random.Next(1, 900);
            foreach (var campaign in new[] { whole, steps }) Give(campaign, office, command, round % 2 == 0 ? office == Yard ? Leader : Theirs : null);
            while (steps.Now.Minutes < minute)
            {
                steps = Campaign.Load(scenario, At(steps, Math.Min(minute, steps.Now.Minutes + random.Next(1, 300))).Save());
                steps.MostRecords = 40;
            }
            Assert.Equal(At(whole, minute).Checksum(), steps.Checksum());
            foreach (var (reader, station) in new[] { (Leader, Home), (Theirs, Abroad), (TheirPort, Abroad) }) Assert.Equal(Asked(whole, reader, station), Asked(steps, reader, station));
        }
        Assert.True(whole.State.Events.First > 1);
    }

    /// <summary>What the check says to the leader of each side is what the order then meets, if she knows of everything.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void The_check_is_right_for_both_leaders(int delay)
    {
        var random = new Random(delay);
        var asked = new Dictionary<string, int>();
        for (var trial = 0; trial < 20; trial++)
        {
            var scenario = Scenario.From(World(delay, To(Abroad, random.Next(1, 9)), To(Home, random.Next(1, 5), Abroad)));
            var campaign = Campaign.Start(scenario, 7);
            Give(campaign, Yard, new SetReserve(Home, "supplies", random.Next(80, 125)), Leader);
            At(Give(campaign, TheirPort, new SetReserve(Abroad, "supplies", random.Next(20, 70)), Theirs), 1);
            for (var ask = 1L + random.Next(500); ask < 7 * Day; ask += random.Next(1, 700))
            {
                if (ask % Day == Day - 1) continue;
                var (office, leader, from, to) = random.Next(2) == 0 ? (Yard, Leader, Home, random.Next(2) == 0 ? Abroad : Away) : (TheirPort, Theirs, Abroad, random.Next(2) == 0 ? Home : new("st-b2"));
                var order = new Order(office, 99, Send(to, random.Next(1, 30), from)) { InstructedBy = leader };
                var told = At(campaign, ask).Preview(order);
                var truth = Campaign.Load(scenario, campaign.Save());
                Give(truth, office, order.Command, leader);
                Assert.Equal((ask, At(truth, ask + 1).State.Log.OfType<OrderRefused>().LastOrDefault(x => x.Time.Minutes == ask + 1)?.Code), (ask, told));
                asked[told ?? "none"] = asked.GetValueOrDefault(told ?? "none") + 1;
            }
        }
        Assert.True(asked.Count >= 3, string.Join(' ', asked));
    }
}
