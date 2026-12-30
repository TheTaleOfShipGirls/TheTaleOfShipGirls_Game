using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>What a commander changes. The examples K1 to K12 are those of docs/plans/commander-effect.md.</summary>
public class CommanderTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", Fleet = "po-af", Free = "ch-a1", Chief = "ch-a2", Admiral = "ch-a4";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2"), Third = new("st-a3");
    private static readonly FleetId Ships = new("fl-a");
    private static readonly FitnessEffect Usual = new(100, 20, 20, 150);

    /// <summary>Whoever has the same figure in every ability has that fitness for every post.</summary>
    internal static ScenarioV2 Counting(ScenarioV2 file, FitnessEffect? effect, params (string Officer, int Points)[] fitness) => file with
    {
        Fitness = file.Fitness! with { Effect = effect },
        Characters = [.. file.Characters.Select(x => fitness.FirstOrDefault(y => y.Officer == x.Id) is { Points: > 0 and var points } ? x with { Abilities = new(points, points, points) } : x)]
    };

    /// <summary>The yard loads 60 a day, a ship takes 30 to the next port, and the commander of both has this fitness. With 0 there is none.</summary>
    private static ScenarioV2 World(int points, int delay = 0, FitnessEffect? effect = null, long perDay = 60, string leaderAt = "st-a1")
    {
        var file = CargoTests.Shipping(CargoTests.ThreePorts(), perDay);
        return Counting(file with
        {
            NewsDelay = delay,
            Fixture = null,
            // Enough of everything, so that only the loading stops cargo.
            Economy = file.Economy! with
            {
                Stations = [.. file.Economy.Stations.Select(x => x.Id.StartsWith("st-a", StringComparison.Ordinal)
                ? x with { Opening = new Dictionary<string, long> { ["supplies"] = 30_000, ["steel"] = 30_000, ["fuel"] = 30_000 } } : x)]
            },
            Escorts = [.. file.Escorts.Select(x => x with { BurnMilliPerNm = 125 })],
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = leaderAt } : x)],
            Posts = [.. file.Posts.Select(x => x.Id == "po-a3" ? x with { Holder = null } : points == 0 && (x.Id is Yard or Fleet) ? x with { Holder = null } : x)]
        }, effect ?? Usual, (Chief, points == 0 ? 10 : points), (Admiral, points == 0 ? 10 : points), (Free, 12));
    }

    private static Campaign Start(ScenarioV2 file) => Campaign.Start(Scenario.From(file), 7);

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    /// <summary>The leader orders. All but an appointment goes through the office of the post.</summary>
    private static Order By(Campaign campaign, Command command)
    {
        var office = command switch
        {
            SendCargo send => "po-a" + send.From.Value[^1],
            SetShipment set => "po-a" + set.From.Value[^1],
            MoveFleet or StayAt => Fleet,
            _ => Leader
        };
        return new(office, campaign.NextNumber(office), command) { InstructedBy = office == Leader ? null : Leader, DecidedBy = Decider.Player };
    }

    private static Campaign Give(Campaign campaign, Command command)
    {
        Assert.Null(campaign.Submit(By(campaign, command)).Rejection);
        return campaign;
    }

    private static SendCargo Send(long amount, StationId to) => new(Home, to, CargoTests.Of(("supplies", amount)));
    private static string? Refusal(Campaign campaign) => campaign.View().Log.OfType<OrderRefused>().LastOrDefault()?.Code;
    private static long Loading(Campaign campaign, string reader = Leader) => campaign.Read(reader, Home)!.ShippingPerDay;
    private static long[] Fuel(Campaign campaign) => [.. campaign.View().Log.OfType<EscortDeparted>().Select(x => x.Fuel)];

    // The worked examples

    [Theory]
    [InlineData(0, null, 60, 30, 132)]
    [InlineData(10, null, 60, 30, 132)]
    [InlineData(12, null, 62, 29, 127)]
    [InlineData(8, null, 57, 32, 138)]
    [InlineData(20, null, 69, 26, 113)]
    [InlineData(1, null, 51, 35, 152)]
    [InlineData(0, 60, 55, 33, 143)]
    public void K1_to_K5_and_K12_the_commander_moves_the_loading_and_the_fuel(int points, int? vacant, long loading, long fuel, long stayFuel)
    {
        var file = World(points, effect: Usual with { Vacant = vacant });
        var campaign = At(Start(file), 100);
        Assert.Equal(loading, Loading(campaign));

        // Cargo: the most that may leave, and not one more. The offer says it before.
        Assert.Equal(EconomyCodes.ShippingCapacity, campaign.Shipping(Leader, Home, CargoTests.Of(("supplies", loading + 1)))![0].Refusal);
        Assert.Null(campaign.Shipping(Leader, Home, CargoTests.Of(("supplies", loading)))![0].Refusal);
        At(Give(campaign, Send(loading + 1, Away)), 101);
        Assert.Equal(EconomyCodes.ShippingCapacity, Refusal(campaign));
        At(Give(campaign, Send(loading, Away)), 102);
        Assert.Single(campaign.State.Stores.Cargo);

        // Ships: the offer, the offer of a stay and what is taken.
        var offer = campaign.Moves(Leader, Ships, Home)!;
        Assert.Equal(offer.Ships.Count * fuel, offer.Offers.Single(x => x.To == Away).Way!.Fuel);
        var stay = campaign.Stay(Leader, Ships, Home, Away, 2)!.Plan!.Fuel;
        Assert.Equal(offer.Ships.Count * stayFuel, stay);
        var other = Campaign.Load(Scenario.From(file), campaign.Save());
        At(Give(campaign, new MoveFleet(Ships, Home, Away)), 103);
        Assert.Equal(Enumerable.Repeat(fuel, offer.Ships.Count), Fuel(campaign));
        At(Give(other, new StayAt(Ships, Home, Away, 2)), 103);
        Assert.Equal(stay, Fuel(other).Sum());
        Assert.Equal(offer.Ships.Count, Fuel(other).Length);
    }

    /// <summary>The list for a post says what each officer would bring, and that is what she brings.</summary>
    [Fact]
    public void The_list_of_officers_says_what_each_would_change()
    {
        var campaign = At(Start(World(8)), 100);
        var (chief, free) = (campaign.Candidates(Leader, Yard).Single(x => x.Officer == Chief), campaign.Candidates(Leader, Yard).Single(x => x.Officer == Free));
        Assert.Equal((-400, 57L, 400, 62L), (chief.Change, chief.Loading, free.Change, free.Loading));
        Assert.Equal((400, null), campaign.Candidates(Leader, Fleet).Single(x => x.Officer == Free) is var x ? (x.Change, x.Loading) : default);
        Assert.Equal(57, Loading(campaign));
        At(Give(campaign, new AppointOfficer(Free, Yard)), 102);
        Assert.Equal(62, Loading(campaign));
    }

    [Fact]
    public void K6_whoever_allows_more_lets_the_rest_leave_on_the_same_day()
    {
        var campaign = At(Start(World(10)), 100);
        At(Give(campaign, Send(60, Away)), 101);
        At(Give(campaign, new AppointOfficer(Free, Yard)), 720);
        At(Give(campaign, Send(3, Third)), 721);
        Assert.Equal(EconomyCodes.ShippingCapacity, Refusal(campaign));
        At(Give(campaign, Send(2, Third)), 722);
        Assert.Equal((2, 62L, 62L), (campaign.State.Stores.Cargo.Count, campaign.Read(Leader, Home)!.ShippingUsed, Loading(campaign)));
        Assert.Equal(campaign.Save(), Campaign.Load(Scenario.From(World(10)), campaign.Save()).Save());
    }

    /// <summary>She takes the fleet, so the yard has nobody. More has left than the yard may load now.</summary>
    [Fact]
    public void K7_whoever_allows_less_stops_the_rest_of_the_day()
    {
        var file = World(12);
        var campaign = At(Start(file), 100);
        At(Give(campaign, Send(62, Away)), 101);
        At(Give(campaign, new AppointOfficer(Chief, Fleet)), 720);
        Assert.Null(campaign.State.Posts.Holders.GetValueOrDefault(Yard));
        Assert.Equal((60L, 62L), (Loading(campaign), campaign.Read(Leader, Home)!.ShippingUsed));
        At(Give(campaign, Send(1, Third)), 721);
        Assert.Equal(EconomyCodes.ShippingCapacity, Refusal(campaign));
        // Such a day has more on record than the yard may load, and the save is a good one.
        campaign = Campaign.Load(Scenario.From(file), campaign.Save());
        At(Give(At(campaign, Day), Send(60, Third)), Day + 1);
        Assert.Contains(campaign.State.Stores.Cargo.Values, x => x.To == Third);
    }

    [Fact]
    public void K8_a_shipment_is_held_back_when_she_goes()
    {
        var campaign = At(Start(World(12)), 100);
        At(Give(campaign, new SetShipment(Home, Away, "supplies", 62)), Day);
        Assert.Empty(campaign.State.Daybook.Unsent);
        // The look-ahead counts with whoever commands now.
        var plan = new CargoPlan(Home, Third, CargoTests.Of(("supplies", 1)), true);
        Assert.Equal(EconomyCodes.ShippingCapacity, campaign.ForecastCargo(Leader, plan)![0].Fails!.Code);
        Assert.Null(campaign.ForecastCargo(Leader, new CargoPlan(Home, Away, CargoTests.Of(("supplies", 62)), true))![0].Fails);
        At(Give(campaign, new AppointOfficer(Chief, Fleet)), 2 * Day);
        Assert.Equal((62L, 60L, EconomyCodes.ShippingCapacity), campaign.State.Daybook.Unsent.Single() is var x ? (x.Amount!.Value, x.Sent!.Value, x.Code) : default);
        Assert.Contains(campaign.Alerts(Leader, 30), x => x.Kind == AlertKind.SailedShort);
    }

    /// <summary>The leader sits in the other port, and news take six hours.</summary>
    [Fact]
    public void K9_an_offer_counts_with_the_commander_she_has_heard_of()
    {
        Campaign Play(bool changes)
        {
            var campaign = Start(World(8, 360, leaderAt: "st-a2"));
            if (changes) Give(campaign, new AppointOfficer(Free, Yard));
            return At(campaign, 300);
        }
        string Told(Campaign campaign) => string.Join("\n", campaign.Shipping(Leader, Home, CargoTests.Of(("supplies", 60)))!.Select(x => x.Refusal)
            .Append($"{Loading(campaign)} {campaign.Preview(By(campaign, Send(60, Third)))}")
            .Append(string.Join(",", campaign.ForecastCargo(Leader, new CargoPlan(Home, Away, CargoTests.Of(("supplies", 60)), true))!.Select(x => $"{x.Code} {x.Lands} {x.Fails}")))
            .Append($"{campaign.HolderAsTold(Leader, Yard)} {string.Join(",", campaign.ShortDays(Leader, Home)!)}"));
        var (one, other) = (Play(false), Play(true));
        Assert.Equal(Free, other.State.Posts.Holders[Yard]);
        Assert.Equal(Told(one), Told(other));
        Assert.Contains(EconomyCodes.ShippingCapacity, Told(other), StringComparison.Ordinal);
        // Her own office knows, and so does the order.
        Assert.Equal((57L, 62L), (Loading(one, Yard), Loading(other, Yard)));
        Assert.Equal((EconomyCodes.ShippingCapacity, null), (Refusal(At(Give(one, Send(60, Third)), 301)), Refusal(At(Give(other, Send(60, Third)), 301))));
        Assert.Equal((57L, 62L), (Loading(At(one, 700)), Loading(At(other, 700))));
    }

    /// <summary>What sails there at midnight is expected with the commander she has heard of. Without a change she is exactly right.</summary>
    [Fact]
    public void Expected_shipments_count_with_the_commander_she_has_heard_of()
    {
        var file = World(8, 1440, leaderAt: "st-a2");
        Campaign Play(bool changes)
        {
            var campaign = At(Give(Start(file), new SetShipment(Home, Away, "supplies", 62)), 2 * Day - 200);
            return At(changes ? Give(campaign, new AppointOfficer(Free, Yard)) : campaign, 2 * Day + 600);
        }
        var (one, other) = (Play(false), Play(true));
        Assert.Equal((57L, 62L), (one.State.Stores.Sent.Values.Single().Amount, other.State.Stores.Sent.Values.Single().Amount));
        Assert.Equal((Stock(one), Stock(one)), (SupplyTests.Known(one, file, "ch-a0", "supplies"), SupplyTests.Known(other, file, "ch-a0", "supplies")));
        Assert.Equal(Stock(one) - 5, Stock(other));
    }

    /// <summary>The leader is a ship. She lands after midnight, sees the yard change hands and sails on. What sailed at midnight went with the one before.</summary>
    [Fact]
    public void A_midnight_counts_with_the_commander_of_that_midnight()
    {
        var file = World(8, 1440);
        file = file with
        {
            Fleets = [.. file.Fleets, new("fl-d", "gov-a")],
            Posts = [.. file.Posts, new("po-ad", Post.FleetKind, "fl-d", null)],
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a2" ? x with { Fleet = "fl-d", Station = Away.Value } : x)],
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = null, Escort = "sh-a2", Abilities = new(10, 10, 10) } : x)]
        };
        var campaign = At(Give(Start(file), new SetShipment(Home, Away, "supplies", 62)), 100);
        var way = campaign.Moves(Leader, new("fl-d"), Away)!.Offers.Single(x => x.To == Home).Way!.Minutes;
        Sail(At(campaign, 3 * Day + 60 - way), Away, Home);
        At(campaign, 3 * Day + 90);
        Assert.Equal(Home, campaign.State.Fleet.Escorts[new("sh-a2")].Station);
        At(Give(campaign, new AppointOfficer(Free, Yard)), 3 * Day + 95);
        Assert.Equal(Free, campaign.State.Posts.Holders[Yard]);
        Sail(campaign, Home, Third);
        At(campaign, 3 * Day + 200);
        Assert.Equal(57, campaign.State.Stores.Sent.Values.Single().Amount);
        Assert.Equal(Stock(campaign), SupplyTests.Known(campaign, file, "ch-a0", "supplies"));

        static void Sail(Campaign campaign, StationId from, StationId to) => Assert.Null(campaign.Submit(
            new("po-ad", campaign.NextNumber("po-ad"), new MoveFleet(new("fl-d"), from, to)) { InstructedBy = Leader, DecidedBy = Decider.Player }).Rejection);
    }

    /// <summary>
    /// The yard's commander lies in the other port, and so does the leader. At midnight she takes the fleet there, which leaves the
    /// yard vacant. The leader hears of it at once, and only a day later of what sailed from the yard in that minute, before the change.
    /// </summary>
    [Fact]
    public void A_post_left_at_midnight_still_counts_for_that_midnight()
    {
        var file = World(8, 1440, leaderAt: Away.Value);
        file = file with { Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a3" ? x with { Station = Away.Value } : x)] };
        var campaign = At(Give(Start(file), new SetShipment(Home, Away, "supplies", 62)), 3 * Day - 1);
        At(Give(campaign, new AppointOfficer(Chief, Fleet)), 3 * Day + 5);
        var taken = campaign.State.Events.All.Last(x => x.Kind == EventKind.TookPost);
        Assert.Equal((3 * Day, Chief, Fleet), (taken.Time.Minutes, taken.Facts.Person, taken.Facts.Subject));
        Assert.Null(campaign.HolderAsTold(Leader, Yard));
        Assert.Equal(57, campaign.State.Stores.Sent.Values.Single().Amount);
        Assert.Equal(Stock(campaign), SupplyTests.Known(campaign, file, "ch-a0", "supplies"));
    }

    /// <summary>The office of the next port is not told who took the yard. After the news delay it has heard all the same, as without a delay.</summary>
    [Fact]
    public void The_office_of_another_port_hears_of_a_new_commander_after_the_delay()
    {
        long? Fails(int delay, bool changes, long minute)
        {
            // The yard sends 80 a day, and with the new commander only half of its 60 may leave.
            var file = Counting(World(20, delay, new(100, 50, 0, 500)), new(100, 50, 0, 500), (Free, 1));
            file = file with
            {
                Economy = file.Economy! with
                {
                    Stations = [.. file.Economy.Stations.Select(x => x.Id == Away.Value ? x with { Opening = new Dictionary<string, long>(x.Opening!) { ["supplies"] = 3000 } } : x)]
                }
            };
            var campaign = At(Give(Start(file), new SetShipment(Home, Away, "supplies", 80)), 10);
            if (changes) Give(campaign, new AppointOfficer(Free, Yard));
            return At(campaign, minute).ForecastCargo("po-a2", new CargoPlan(Away, Third, CargoTests.Of(("supplies", 60)), true))!.Single().Fails?.Day;
        }
        Assert.Equal(Fails(360, false, 300), Fails(360, true, 300));
        Assert.NotEqual(Fails(360, false, Day + 60), Fails(360, true, Day + 60));
        foreach (var day in new[] { 2, 10, 30 }) Assert.Equal(Fails(0, true, day * Day + 700), Fails(360, true, day * Day + 700));
        Assert.NotNull(Fails(0, true, 30 * Day + 700));
    }

    private static long Stock(Campaign campaign) => campaign.State.Stores.Stations[Home].Stock["supplies"];

    /// <summary>The two figures are not mixed up.</summary>
    [Fact]
    public void A_port_and_a_fleet_have_a_figure_each()
    {
        var campaign = At(Start(World(12, effect: new(100, 50, 100, 500))), 100);
        var offer = campaign.Moves(Leader, Ships, Home)!;
        Assert.Equal((66L, 24L * offer.Ships.Count), (Loading(campaign), offer.Offers.Single(x => x.To == Away).Way!.Fuel));
    }

    [Fact]
    public void K10_what_has_sailed_keeps_its_fuel()
    {
        var campaign = At(Start(World(8)), 100);
        At(Give(campaign, new MoveFleet(Ships, Home, Away)), 101);
        var first = Fuel(campaign);
        Assert.All(first, x => Assert.Equal(32, x));
        Give(campaign, new AppointOfficer(Free, Fleet));
        At(campaign, 3 * Day);
        Assert.Equal(first, Fuel(campaign));
        Assert.Equal(Free, campaign.State.Posts.Holders[Fleet]);
        var offer = campaign.Moves(Leader, Ships, Away)!;
        Assert.Equal(offer.Ships.Count * 29, offer.Offers.Single(x => x.To == Home).Way!.Fuel);
    }

    // Without the block, and at the reference

    /// <summary>Without the block no rule reads the weights, so they can still be tuned under a saved campaign.</summary>
    [Fact]
    public void The_weights_belong_to_the_scenario_only_with_the_block()
    {
        string Print(FitnessEffect? effect, int logistics)
        {
            var file = World(10);
            return StateCodec.Fingerprint(Scenario.From(file with { Fitness = file.Fitness! with { Effect = effect, Station = file.Fitness.Station with { Logistics = logistics } } }));
        }
        Assert.Equal(Print(null, 5), Print(null, 6));
        Assert.NotEqual(Print(Usual, 5), Print(Usual, 6));
    }

    /// <summary>Random orders and appointments. Everyone at the reference is as good as no rule at all.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void K11_at_the_reference_nothing_moves(int seed)
    {
        var points = new[] { "ch-a1", "ch-a2", "ch-a3", "ch-a4", "ch-b1", "ch-b2", "ch-b3", "ch-b4", "ch-c1", "ch-c2", "ch-c3", "ch-c4" }.Select(x => (x, 10)).ToArray();
        var (with, without) = (Counting(World(10, 360), Usual, points), Counting(World(10, 360), null, points));
        Assert.NotEqual(StateCodec.Fingerprint(Scenario.From(with)), StateCodec.Fingerprint(Scenario.From(without)));
        Assert.Equal(Play(without), Play(with));

        string Play(ScenarioV2 file)
        {
            var (random, campaign) = (new Random(seed), Start(file));
            for (var step = 0; step < 60; step++)
            {
                Give(campaign, random.Next(4) switch
                {
                    0 => new AppointOfficer("ch-a" + random.Next(1, 5), new[] { Yard, "po-a2", "po-a3", Fleet }[random.Next(4)]),
                    1 => new MoveFleet(Ships, random.Next(2) == 0 ? Home : Away, random.Next(2) == 0 ? Third : Home),
                    2 => new SetShipment(Home, random.Next(2) == 0 ? Away : Third, "supplies", random.Next(0, 80)),
                    _ => Send(random.Next(1, 70), random.Next(2) == 0 ? Away : Third)
                });
                At(campaign, campaign.Now.Minutes + random.Next(1, 900));
            }
            var save = JsonNode.Parse(campaign.Save())!;
            Assert.Equal(save.ToJsonString(), JsonNode.Parse(Campaign.Load(Scenario.From(file), campaign.Save()).Save())!.ToJsonString());
            var state = save["state"]!.AsObject();
            Assert.True(state.Remove("scenario"));
            return state.ToJsonString();
        }
    }

    // Saves

    /// <summary>What is asked before an order is what the order finds, while commanders come and go and the campaign is saved and loaded.</summary>
    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    public void What_is_offered_is_what_the_order_finds(int seed)
    {
        var random = new Random(seed);
        var file = World(10);
        file = Counting(file, new(100, 40, 40, 300, 30), [.. file.Characters.Where(x => x.Abilities is not null).Select(x => (x.Id, random.Next(1, 21)))]);
        var (campaign, sent, refused, sailed) = (Start(file), 0, 0, 0);
        for (var step = 0; step < 150; step++)
        {
            campaign = Campaign.Load(Scenario.From(file), campaign.Save());
            At(campaign, campaign.Now.Minutes + random.Next(1, 500));
            if (random.Next(4) == 0) At(Give(campaign, new AppointOfficer("ch-a" + random.Next(1, 5), new[] { Yard, "po-a2", "po-a3", Fleet }[random.Next(4)])), campaign.Now.Minutes + 1);
            var before = campaign.View().Log.Count;
            if (random.Next(3) > 0)
            {
                var goods = CargoTests.Of((random.Next(2) == 0 ? "supplies" : "steel", Math.Max(1, Loading(campaign) - campaign.Read(Leader, Home)!.ShippingUsed + random.Next(-1, 2))));
                var to = random.Next(2) == 0 ? Away : Third;
                var said = campaign.Shipping(Leader, Home, goods)!.Single(x => x.To == to).Refusal;
                At(Give(campaign, new SendCargo(Home, to, goods)), campaign.Now.Minutes + 1);
                Assert.Equal(said, campaign.View().Log.Skip(before).OfType<OrderRefused>().SingleOrDefault()?.Code);
                if (said is null) sent++; else refused++;
                continue;
            }
            foreach (var from in new[] { Home, Away, Third })
            {
                if (campaign.Moves(Leader, Ships, from) is not { Ships.Count: > 0 } moves) continue;
                var next = from != Home ? Home : random.Next(2) == 0 ? Away : Third;
                var offer = moves.Offers.Single(x => x.To == next);
                At(Give(campaign, new MoveFleet(Ships, from, offer.To)), campaign.Now.Minutes + 1);
                var log = campaign.View().Log.Skip(before).ToList();
                Assert.Equal(offer.Refusal, log.OfType<OrderRefused>().SingleOrDefault()?.Code);
                if (offer.Refusal is not null) break;
                Assert.Equal(offer.Way!.Fuel, log.OfType<EscortDeparted>().Sum(x => x.Fuel));
                sailed++;
                break;
            }
        }
        var taken = campaign.State.Events.All.Count(x => x.Kind == EventKind.TookPost);
        Assert.True(sent > 5 && refused > 5 && sailed > 2 && taken > 5, $"{sent} {refused} {sailed} {taken}");
    }

    /// <summary>A sailing of 69 needs a band of 150. Its commander may have left since, so a save is held to the band and to no less.</summary>
    [Theory]
    [InlineData(150, true)]
    [InlineData(149, false)]
    public void A_day_above_the_band_is_refused(int most, bool loads)
    {
        var campaign = At(Start(World(20)), 100);
        At(Give(campaign, Send(69, Away)), 101);
        At(Give(campaign, new AppointOfficer(Chief, Fleet)), 102);
        var world = Scenario.From(World(20, effect: Usual with { Most = most }));
        var file = JsonNode.Parse(campaign.Save())!;
        file["state"]!["scenario"] = StateCodec.Fingerprint(world);
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        var save = Encoding.UTF8.GetBytes(file.ToJsonString());
        if (loads) Assert.Equal(60, Loading(Campaign.Load(world, save)));
        else Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(world, save)).Message);
    }

    // The limits

    [Theory]
    [InlineData(1, 1, 150, 1)]
    [InlineData(1, 20, 500, 1)]
    [InlineData(0, 20, 500, 0)]
    [InlineData(1_000_000, 20, 500, 1_500_000)]
    [InlineData(1_000_000, 1, 500, 500_000)]
    [InlineData(60, 20, 0, 60)]
    public void The_loading_at_the_limits(long perDay, int points, int most, long loading) =>
        Assert.Equal(loading, Loading(Start(World(points, perDay: perDay, effect: new(100, 1000, 1000, most)))));

    [Theory]
    [InlineData(20, 500, 15)]
    [InlineData(1, 500, 45)]
    [InlineData(20, 0, 30)]
    public void The_fuel_at_the_limits(int points, int most, long fuel)
    {
        var offer = Start(World(points, effect: new(100, 1000, 1000, most))).Moves(Leader, Ships, Home)!;
        Assert.Equal(offer.Ships.Count * fuel, offer.Offers.Single(x => x.To == Away).Way!.Fuel);
    }

    [Fact]
    public void The_block_is_read_from_a_file()
    {
        var file = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/supply.json")))!;
        file["fitness"]!["effect"] = JsonNode.Parse("""{ "reference": 100, "station": 20, "fleet": 30, "most": 150, "vacant": 60 }""");
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(file.ToJsonString()));
        Assert.Equal(new(100, 20, 30, 150, 60), new JsonScenarioSource(allowFixture: true).Load(stream).Details!.Fitness!.Effect);
    }

    [Theory]
    [InlineData(9, 0, 0, 0, null)]
    [InlineData(201, 0, 0, 0, null)]
    [InlineData(100, -1, 0, 0, null)]
    [InlineData(100, 0, -1, 0, null)]
    [InlineData(100, 1001, 0, 0, null)]
    [InlineData(100, 0, 1001, 0, null)]
    [InlineData(100, 0, 0, -1, null)]
    [InlineData(100, 0, 0, 501, null)]
    [InlineData(100, 0, 0, 0, 9)]
    [InlineData(100, 0, 0, 0, 201)]
    public void A_bad_block_is_refused(int reference, int station, int fleet, int most, int? vacant) =>
        Assert.Equal("FITNESS", Assert.Throws<InvalidDataException>(() => Start(World(10, effect: new(reference, station, fleet, most, vacant)))).Message);
}
