using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Xunit;

namespace Maritime.Tests;

/// <summary>Hulls that become ships. The examples N1 to N7 are those of docs/plans/new-ships.md.</summary>
public class NewShipTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", Harbor = "po-a2", Fleet = "po-af";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2");
    private static readonly EscortId First = new("ship:st-a1:9");
    private static readonly LayDownHull Escort = new(Home, "escort", new("fl-a"));

    /// <summary>The same world, in which a finished hull sails.</summary>
    internal static ScenarioV2 Sailing(ScenarioV2 file, int? speed = 12, int? burn = 50) => file with
    {
        Economy = file.Economy! with { Plan = file.Economy.Plan with { Hulls = [.. file.Economy.Plan.Hulls.Select(x => x with { SpeedKnots = speed, BurnMilliPerNm = burn })] } }
    };

    /// <summary>The sample. The leader is where the yard is not.</summary>
    private static ScenarioV2 Sample(int delay = 360, string leaderAt = "st-a2") => Sailing(CargoTests.Sample(delay, leaderAt));

    /// <summary>The sample with hulls of three days and enough steel for twenty.</summary>
    private static ScenarioV2 Quick(ScenarioV2 file) => file with
    {
        Economy = file.Economy! with
        {
            Plan = file.Economy.Plan with
            {
                Classes = [.. file.Economy.Plan.Classes.Select(x => x.HasYard ? x with { Opening = new Dictionary<string, long>(x.Opening) { ["steel"] = 60, ["fuel"] = 900 } } : x)],
                Hulls = [new("escort", "steel", new(3, 1), new(2, 1))]
            }
        }
    };

    private static Campaign Start(ScenarioV2? file = null) => Campaign.Start(Scenario.From(file ?? Sample()), 7);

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

    private static DispatchEscort Send(EscortId ship, StationId? to = null) => new(ship, to ?? Away);
    private static string? Refusal(Campaign campaign) => campaign.State.Log.OfType<OrderRefused>().LastOrDefault()?.Code;
    private static ShipReading? Known(Campaign campaign, string office, EscortId? ship = null) => campaign.Ships(office).SingleOrDefault(x => x.Id == (ship ?? First));
    private static Report? Finished(Campaign campaign, string office) => campaign.Reports(office).SingleOrDefault(x => x.Kind == EventKind.HullFinished);
    private static string? Asked(Campaign campaign, Command command, string office = Fleet) => campaign.Preview(new Order(office, 99, command) { InstructedBy = Leader });

    // The worked examples

    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void N1_she_joins_and_can_sail_in_that_minute(int delay)
    {
        var campaign = At(Give(Start(Sample(delay)), Yard, Escort), 9 * Day - 2);
        Assert.Equal(OrderCodes.UnknownEscort, campaign.Preview(Send(First), Fleet));
        Assert.DoesNotContain(First, campaign.State.Fleet.Escorts.Keys);
        // An order of the last minute of day 9 acts after its close.
        At(campaign, 9 * Day - 1);
        Assert.Null(campaign.Preview(Send(First), Fleet));
        Assert.Contains(First, campaign.Moves(Fleet, new("fl-a"), Home)!.Ships);
        Assert.Null(Known(campaign, Yard));
        At(Give(campaign, Fleet, Send(First)), 9 * Day);
        Assert.Equal((null, 9 * Day), (Refusal(campaign), campaign.State.Fleet.Escorts[First].Voyage!.Departed.Minutes));
        // Without the order she lies there.
        campaign = At(Give(Start(Sample(delay)), Yard, Escort), 9 * Day);
        Assert.Equal(Home, campaign.View().Escorts.Single(x => x.Id == First).Station);
        Assert.Equal(new ShipReading(First, new("fl-a"), 12, 50, "escort", Home, 9), Known(campaign, Yard));
    }

    [Fact]
    public void N2_who_knows_of_her()
    {
        var campaign = At(Give(Start(), Yard, Escort), 9 * Day);
        Assert.Equal((First.Value, "escort", "fl-a"), Finished(campaign, Yard) is { Facts: var facts } ? (facts.Ship, facts.Subject, facts.Fleet) : default);
        Assert.NotNull(Known(campaign, Yard));
        foreach (var office in new[] { Leader, Harbor, "ch-a0" }) Assert.Null(Known(campaign, office));
        Assert.Equal(5, campaign.Ships(Leader).Count);
        Assert.Equal(OrderCodes.UnknownEscort, Asked(campaign, Send(First)));
        Assert.DoesNotContain(First, campaign.Moves(Leader, new("fl-a"), Home)!.Ships);
        Assert.Null(Known(At(campaign, 13_319), Leader));
        Assert.Null(Finished(campaign, Leader));
        Assert.NotNull(Known(At(campaign, 13_320), Leader));
        Assert.Equal(13_320, Finished(campaign, Leader)!.Told.Minutes);
        Assert.Null(Asked(campaign, Send(First)));
        Assert.Contains(First, campaign.Moves(Leader, new("fl-a"), Home)!.Ships);
        // Her fleet's office hears of her too. Another port never reads of it, and knows her once the news have had their time.
        Assert.NotNull(Finished(campaign, Fleet));
        Assert.Null(Finished(campaign, Harbor));
        Assert.NotNull(Known(campaign, Harbor));
        // No other government has her on a list, and nobody else has one.
        foreach (var office in new[] { "leader:gov-b", "po-b1", "nobody" }) Assert.Null(Known(campaign, office));
        Assert.Empty(campaign.Ships("nobody"));
    }

    [Fact]
    public void N3_she_sails_and_no_person_is_named()
    {
        var campaign = At(Give(At(Give(Start(), Yard, Escort), 9 * Day), Fleet, Send(First)), 9 * Day + 1);
        var sailed = campaign.State.Log.OfType<EscortDeparted>().Single();
        Assert.Equal((First, 12, 9 * Day + 1201), (sailed.Escort, sailed.Fuel, sailed.Planned.Minutes));
        At(campaign, 9 * Day + 1201);
        Assert.Equal(Away, campaign.State.Fleet.Escorts[First].Station);
        var moves = campaign.State.Events.All.Where(x => x.Facts.Ship == First.Value).ToList();
        Assert.Equal([EventKind.HullFinished, EventKind.Departed, EventKind.Arrived], moves.Select(x => x.Kind));
        Assert.All(moves, x => Assert.Null(x.Facts.Person));
        Assert.NotNull(campaign.Reports(Harbor).Single(x => x.Kind == EventKind.Arrived && x.Facts.Ship == First.Value));
    }

    [Fact]
    public void N4_she_cannot_take_a_post()
    {
        var campaign = At(Give(Start(), Yard, Escort), 9 * Day);
        Assert.Equal(OrderCodes.UnknownOfficer, campaign.Preview(new AppointOfficer(First.Value, Harbor), Leader));
        At(Give(campaign, Leader, new AppointOfficer(First.Value, Harbor)), 9 * Day + 1);
        Assert.Equal(OrderCodes.UnknownOfficer, Refusal(campaign));
        Assert.All(new[] { Yard, Harbor, Fleet }, x => Assert.Empty(campaign.Candidates(x, x)));
        Assert.All(campaign.Candidates(Leader, Harbor), x => Assert.NotEqual(First.Value, x.Officer));
    }

    /// <summary>The promise asks for two escorts. She is one of them, and an officer's own ship stays at home for her meeting.</summary>
    [Fact]
    public void N5_she_counts_in_a_convoy()
    {
        var campaign = At(Give(Start(Sample(leaderAt: "st-a1")), Yard, Escort), 14_399);
        At(Give(campaign, Fleet, new SailConvoy(new("cv-1"), [First, new("sh-a2")])), 14_400);
        Assert.Null(Refusal(campaign));
        Assert.Equal(("ADDED", null), campaign.State.Events.All.Single(x => x.Kind == EventKind.Assigned && x.Facts.Ship == First.Value) is { Facts: var added } ? (added.Outcome, added.Person) : default);
        At(campaign, 16_000);
        var promise = campaign.View().People.Promises.Single();
        Assert.Equal((Outcome.Kept, 2), (promise.Outcome, promise.Supplied));
        Assert.Equal(Outcome.Kept, campaign.View().People.Commitments.Single().Outcome);
        // Of another fleet she is refused like any ship.
        campaign = At(Give(Start(Sailing(YardTests.Building(SupplyTests.World()))), Yard, Escort with { Fleet = new("fl-d") }), 5 * Day);
        Assert.Equal(OrderCodes.ConvoyEscorts, campaign.Preview(new SailConvoy(new("cv-1"), [new("sh-a2"), new("ship:st-a1:3")]), Fleet));
        Assert.Null(campaign.Preview(new SailConvoy(new("cv-2"), [new("sh-a3"), new("ship:st-a1:3")]), "po-ad"));
    }

    [Fact]
    public void N6_a_class_without_a_speed_gives_no_ship()
    {
        var campaign = At(Give(Start(Sailing(Sample(), null, null)), Yard, Escort), 9 * Day);
        Assert.Null(Finished(campaign, Yard)!.Facts.Ship);
        Assert.Equal((5, true), (campaign.Ships(Yard).Count, campaign.State.Fleet.Built.IsEmpty));
        // Her fleet has nothing to sail, so its office is not told either.
        Assert.Null(Finished(At(campaign, 10 * Day), Fleet));
        Assert.NotNull(Finished(campaign, Leader));
    }

    [Theory]
    [InlineData(5 * Day)]
    [InlineData(9 * Day)]
    [InlineData(12 * Day)]
    public void N7_a_reload_changes_nothing(long saved)
    {
        var scenario = Scenario.From(Sample());
        var (whole, reloaded) = (At(Give(Start(), Yard, Escort), saved), At(Give(Start(), Yard, Escort), saved));
        reloaded = Campaign.Load(scenario, reloaded.Save());
        foreach (var campaign in new[] { whole, reloaded }) At(Give(At(campaign, 13 * Day), Fleet, Send(First)), 20 * Day);
        Assert.Equal(whole.Checksum(), reloaded.Checksum());
        Assert.Equal(Away, reloaded.State.Fleet.Escorts[First].Station);
    }

    // Authority and knowledge

    [Fact]
    public void Only_her_own_fleet_orders_her()
    {
        var campaign = At(Give(Start(Sailing(YardTests.Building(SupplyTests.World()))), Yard, Escort with { Fleet = new("fl-d") }), 5 * Day);
        var ship = new EscortId("ship:st-a1:3");
        Assert.Equal(["po-ad"], new[] { "po-ad", Fleet, Yard, Leader, "po-bf" }.Where(x => campaign.Preview(Send(ship), x) != OrderCodes.NotAuthorized));
        Assert.Null(Asked(campaign, Send(ship), "po-ad"));
        At(Give(campaign, Fleet, Send(ship)), 5 * Day + 1);
        Assert.Equal(OrderCodes.NotAuthorized, Refusal(campaign));
        At(Give(campaign, "po-ad", new MoveFleet(new("fl-d"), Home, Away)), 5 * Day + 2);
        Assert.NotNull(campaign.State.Fleet.Escorts[ship].Voyage);
    }

    /// <summary>In the yard's port the leader reads of her at once. Where a ship arrives that nobody spoke of, she sees her.</summary>
    [Fact]
    public void A_leader_knows_the_ship_that_she_sees()
    {
        var campaign = At(Give(Start(Sample(leaderAt: "st-a1")), Yard, Escort), 9 * Day);
        Assert.NotNull(Known(campaign, Leader));
        Assert.Null(Asked(campaign, Send(First)));

        campaign = At(Give(At(Give(Start(Sample(1440)), Yard, Escort), 9 * Day - 1), Fleet, Send(First)), 9 * Day + 1199);
        Assert.Null(Known(campaign, Leader));
        Assert.Equal(OrderCodes.UnknownEscort, Asked(campaign, Send(First, Home)));
        At(campaign, 9 * Day + 1200);
        Assert.Null(Finished(campaign, Leader));
        Assert.NotNull(Known(campaign, Leader));
        Assert.Null(Asked(campaign, Send(First, Home)));
    }

    /// <summary>An officer who sails into the yard's port sees her there, although nobody has told of her. One who stays at sea does not.</summary>
    [Fact]
    public void An_officer_who_comes_into_port_sees_her()
    {
        var campaign = At(Give(Start(Sample(1440)), Yard, Escort), 9 * Day - 1101);
        At(Give(campaign, Fleet, Send(new("sh-a4"), Home)), 9 * Day + 99);
        Assert.Null(Known(campaign, Harbor));
        At(campaign, 9 * Day + 100);
        Assert.Equal(Home, campaign.State.Fleet.Escorts[new("sh-a4")].Station);
        Assert.Null(Finished(campaign, Harbor));
        Assert.NotNull(Known(campaign, Harbor));
        Assert.Null(Known(campaign, Leader));
    }

    /// <summary>What an officer reads and sees herself counts for the office she holds. She sails beside the new ship, and the third port hears of neither.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_officer_who_sails_with_her_knows_her(bool convoy)
    {
        var campaign = At(Give(Start(Sailing(CargoTests.ThreePorts() with { NewsDelay = 1440 })), Yard, Escort), 9 * Day - 1);
        At(Give(campaign, Fleet, convoy ? new SailConvoy(new("cv-1"), [First, new("sh-a1")]) : new MoveFleet(new("fl-a"), Home, Away)), 9 * Day + 1);
        Assert.NotNull(campaign.State.Fleet.Escorts[First].Voyage);
        Assert.DoesNotContain(campaign.Reports("po-a3"), x => x.Facts.Ship == First.Value);
        // Every ship that a convoy has in the eyes of a reader is one that she knows, so her questions have an answer.
        foreach (var command in new Command[] { Send(First), new SailConvoy(new("cv-1"), [First]), new MoveFleet(new("fl-a"), Home, Away), Escort })
            foreach (var office in new[] { "po-a3", "ch-a1", Leader, Harbor }) _ = campaign.Preview(new Order(office, 99, command));
        foreach (var office in new[] { "po-a3", "ch-a1" }) Assert.NotNull(Known(campaign, office));
        Assert.NotNull(Known(At(campaign, 9 * Day + 1300), "po-a3"));
        if (!convoy) return;
        // She leaves the new ship behind. What she read of the convoy still tells of her.
        At(Give(campaign, Fleet, Send(new("sh-a1"), Home)), 9 * Day + 1400);
        Assert.NotNull(campaign.State.Fleet.Escorts[new("sh-a1")].Voyage);
        Assert.NotNull(Known(campaign, "po-a3"));
    }

    /// <summary>Everyone who is told of the sailing is there and reads of it at once, so no news of it is on the way. A third port still has not heard of her, and its questions need an answer.</summary>
    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void A_third_port_can_ask_while_an_unheard_ship_lands(bool convoy, bool another)
    {
        var file = CargoTests.ThreePorts();
        string Holder(Post post) => post.Id switch { Harbor => "ch-a1", "po-a3" => "ch-a3", _ => post.Holder! };
        var campaign = Give(Start(Sailing(file with
        {
            NewsDelay = 1440,
            // Judged in the trial of the second question.
            Fixture = file.Fixture! with { Promises = [.. file.Fixture.Promises.Select(x => x with { Deadline = 9 * (int)Day + 601 })] },
            Posts = [.. file.Posts.Select(x => x with { Holder = Holder(x) })],
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a4" ? x with { Station = "st-a3" } : x)]
        })), Yard, Escort);
        At(campaign, 9 * Day - 1);
        At(Give(campaign, Fleet, convoy ? new SailConvoy(new("cv-1"), another ? [First, new("sh-a2")] : [First]) : Send(First)), 9 * Day);
        Assert.Null(Refusal(campaign));
        foreach (var minute in new[] { 1L, 600, 1199, 1200, 1300 })
        {
            At(campaign, 9 * Day + minute);
            Assert.Null(Known(campaign, "po-a3"));
            Assert.Null(campaign.Preview(new SetReserve(new("st-a3"), "supplies", 1), "po-a3"));
            Assert.Equal(OrderCodes.UnknownEscort, campaign.Preview(new Order("po-a3", 9, Send(First))));
            _ = campaign.Forecast(new Order("po-a3", 9, new SetReserve(new("st-a3"), "supplies", 1)));
        }
    }

    /// <summary>
    /// An officer was promised a place in the next convoy. The next convoy sails with nobody but a new ship,
    /// and is at sea when the promise falls due. For a third port there is neither the ship nor the convoy, and its question still judges the promise.
    /// </summary>
    [Fact]
    public void A_third_port_can_ask_when_a_promise_hangs_on_an_unheard_ship()
    {
        var file = Quick(CargoTests.ThreePorts());
        var campaign = Start(Sailing(file with
        {
            NewsDelay = 1440,
            Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = "st-a1" } : x)],
            Fixture = file.Fixture! with
            {
                Convoys = [.. file.Fixture.Convoys, new("cv-2", "fl-a", "st-a1", "st-a2", ["sh-a1"])],
                Meetings = [.. file.Fixture.Meetings.Select(x => x with { Start = 100 })]
            },
            Posts = [.. file.Posts.Select(x => x.Id switch { "po-a3" => x with { Holder = "ch-a3" }, Harbor => x with { Holder = "ch-a1" }, _ => x })],
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a4" ? x with { Station = "st-a3" } : x)]
        }));
        At(Give(campaign, Fleet, new SailConvoy(new("cv-1"), [new("sh-a2")]), Leader), 200);
        var letter = campaign.View().People.Letters.Single(x => x.From == "ch-a1").Id;
        At(Give(campaign, "ch-a0", new AnswerLetter(letter, LetterAnswer.Promise)), 300);
        var due = campaign.View().People.Commitments.Single(x => x is { Outcome: Outcome.Open, Kind: CommitmentKind.Voyage }).Due;
        Assert.Equal(30 * Day, due.Minutes);
        At(Give(campaign, Fleet, Send(new("sh-a1"))), 26 * Day - 1);
        Give(campaign, Yard, Escort);
        At(campaign, 29 * Day + 720);
        var ship = campaign.State.Fleet.Built.Keys.Single();
        At(Give(campaign, Fleet, new SailConvoy(new("cv-2"), [ship]), Leader), 30 * Day - 1);
        Assert.NotNull(campaign.State.Fleet.Escorts[ship].Voyage);
        Assert.Null(Known(campaign, "po-a3", ship));
        Assert.Null(campaign.Preview(new Order("po-a3", 9, new SetReserve(new("st-a3"), "supplies", 1))));
    }

    /// <summary>A post without a holder has heard nothing, and its check names no ship that its list does not have.</summary>
    [Fact]
    public void The_check_for_a_vacant_post_tells_of_no_unheard_ship()
    {
        var file = CargoTests.ThreePorts();
        var campaign = Start(Sailing(file with { NewsDelay = 1440, Posts = [.. file.Posts.Select(x => x.Id == "po-a3" ? x with { Holder = null } : x)] }));
        At(Give(campaign, Yard, Escort), 9 * Day);
        Assert.Null(Known(campaign, "po-a3"));
        Assert.Equal(OrderCodes.UnknownEscort, campaign.Preview(new Order("po-a3", 1, Send(First))));
        Assert.NotNull(Known(At(campaign, 10 * Day), "po-a3"));
        Assert.Equal(OrderCodes.NotAuthorized, campaign.Preview(new Order("po-a3", 1, Send(First))));
    }

    /// <summary>A post that nobody holds has only what its office was told.</summary>
    [Fact]
    public void An_office_without_a_holder_has_its_list_too()
    {
        var file = Sample();
        var campaign = At(Give(Start(file with { Posts = [.. file.Posts.Select(x => x.Id is Yard or Harbor ? x with { Holder = null } : x)] }), Yard, Escort, Leader), 9 * Day);
        Assert.Equal((true, false), (Known(campaign, Yard) is not null, Known(campaign, Harbor) is not null));
    }

    /// <summary>Two plays. In one the yard's last steel has left as cargo in the hours before the close, so there is no ship. Until the first news of either, nothing that others can ask tells which it is.</summary>
    [Fact]
    public void An_unheard_ship_shows_nowhere()
    {
        var (asked, differed) = (0, 0);
        for (var seed = 0; seed < 60; seed++)
        {
            var random = new Random(seed);
            var delay = seed % 2 == 0 ? 360 : 1440;
            var file = CargoTests.Shipping(Sample(delay), 1000);
            var (one, two) = (Start(file), Start(file));
            foreach (var campaign in new[] { one, two }) Give(campaign, Yard, Escort);
            var gone = 9 * Day - random.Next(2, delay);
            foreach (var campaign in new[] { one, two }) At(campaign, gone - 1);
            var steel = one.State.Stores.Stations[Home].Stock["steel"];
            At(Give(one, Yard, new SendCargo(Home, Away, CargoTests.Of(("steel", steel)))), gone);
            Assert.Null(Refusal(one));
            At(two, 9 * Day - 1);
            // She even sails. The leader would see her land.
            if (seed % 3 > 0) Give(two, Fleet, Send(First));
            for (var ask = gone; ask < Math.Min(gone + delay, 9 * Day + 1200); ask += random.Next(1, delay / 4))
            {
                if (ask < two.Now.Minutes) continue;
                Assert.Equal(All(At(one, ask)), All(At(two, ask)));
                asked++;
                if (one.State.Fleet.Built.Count != two.State.Fleet.Built.Count) differed++;
            }
            Assert.NotEqual(All(At(one, 9 * Day + delay)), All(At(two, 9 * Day + delay)));
        }
        Assert.True(asked > 150 && differed > 100, $"{asked} {differed}");

        static string All(Campaign campaign)
        {
            var text = new StringBuilder();
            foreach (var office in new[] { Leader, "ch-a0", Harbor })
                text.AppendJoin('|', campaign.Ships(office)).AppendJoin('|', campaign.Reports(office).Select(x => $"{x.Kind} {x.Told.Minutes} {x.Facts}"));
            foreach (var from in new[] { Home, Away })
                text.AppendJoin(' ', campaign.Moves(Leader, new("fl-a"), from)!.Ships).AppendJoin('|', campaign.Moves(Leader, new("fl-a"), from)!.Offers.Select(x => $"{x.Way?.Fuel} {x.Way?.FuelLeft} {x.Refusal}"));
            foreach (var command in new Command[] { Send(First), Send(First, Home), Escort, new MoveFleet(new("fl-a"), Home, Away) }) text.Append(Asked(campaign, command, command is LayDownHull ? Yard : Fleet)).Append('|');
            return text.Append(campaign.Read(Leader, Home)!.Hull).ToString();
        }
    }

    // Many ships

    /// <summary>Hulls, single ships, whole fleets and a convoy. Reloads, other steps of the clock and days that are cut change nothing, and every question has an answer.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    [InlineData(1440)]
    public void Random_campaigns_with_new_ships_reload_the_same(int delay)
    {
        var file = Sailing(CargoTests.Shipping(YardTests.Building(SupplyTests.World(delay, 2, 3000))));
        var scenario = Scenario.From(file with { Stations = file.Stations });
        var random = new Random(delay);
        var (built, sailed, inConvoy) = (0, 0, 0);
        for (var trial = 0; trial < 6; trial++)
        {
            var (whole, reloaded) = (Campaign.Start(scenario, 7), Campaign.Start(scenario, 7));
            for (var round = 0; round < 60; round++)
            {
                var ships = whole.State.Fleet.Escorts.Keys.Where(x => !x.Value.StartsWith("sh-b", StringComparison.Ordinal) && !x.Value.StartsWith("sh-c", StringComparison.Ordinal)).ToArray();
                var ship = random.GetItems(ships, 1)[0];
                var (from, to) = random.Next(2) == 0 ? (Home, Away) : (Away, Home);
                var fleet = whole.State.Fleet.FleetOf(ship);
                var post = fleet.Value == "fl-a" ? Fleet : "po-ad";
                var (office, command) = random.Next(6) switch
                {
                    0 or 1 => (Yard, Escort with { Fleet = random.Next(2) == 0 ? new("fl-a") : new("fl-d") }),
                    2 => (post, new MoveFleet(fleet, from, to)),
                    3 => (post, new SailConvoy(new(fleet.Value == "fl-a" ? "cv-1" : "cv-2"), [.. ships.Where(x => whole.State.Fleet.FleetOf(x) == fleet && whole.State.Fleet.Escorts[x].Station == Home).Take(3)])),
                    _ => ((string, Command))(post, Send(ship, to))
                };
                var instructed = random.Next(2) == 0 ? Leader : null;
                foreach (var campaign in new[] { whole, reloaded }) Give(campaign, office, command, instructed);
                foreach (var asking in new[] { Leader, Yard, post })
                {
                    Assert.Equal(whole.Ships(asking), reloaded.Ships(asking));
                    _ = whole.Preview(new Order(office, 99, command));
                    _ = whole.Forecast(new Order(office, 99, command));
                    if (whole.Moves(asking, fleet, from) is { } moves) Assert.All(moves.Ships, x => Assert.Contains(whole.Ships(asking), y => y.Id == x));
                }
                var next = whole.Now.Minutes + (random.Next(3) == 0 ? Day - whole.Now.Minutes % Day : random.Next(1, 1500));
                At(whole, next);
                while (reloaded.Now.Minutes < next)
                {
                    At(reloaded, Math.Min(next, reloaded.Now.Minutes + random.Next(1, 900)));
                    reloaded = Campaign.Load(scenario, reloaded.Save());
                }
                Assert.Equal(whole.Checksum(), reloaded.Checksum());
                Assert.Equal(whole.State.Fleet.Escorts.Count, whole.View().Escorts.Count);
            }
            built += whole.State.Fleet.Built.Count;
            sailed += whole.State.Passages.Ships.Keys.Count(x => x.StartsWith("ship:", StringComparison.Ordinal));
            inConvoy += whole.State.Convoys.Voyages.Values.Sum(x => x.Escorts.Count(ship => ship.Value.StartsWith("ship:", StringComparison.Ordinal)));
            Assert.NotNull(whole.View().History.FromDay);
        }
        Assert.True(built > 20 && sailed > 15 && inConvoy > 1, $"{built} {sailed} {inConvoy}");
    }

    /// <summary>
    /// Three ports, officers in any posts, some of them vacant. Every office and person asks about everything in each round. All have an
    /// answer, and the check of an order knows exactly the ships that are on the list of the office.
    /// </summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void Every_office_can_ask_everything_at_any_time(int delay)
    {
        var (unheard, atSea) = (0, 0);
        for (var seed = 0; seed < 25; seed++)
        {
            var random = new Random(seed);
            var file = Sailing(Quick(CargoTests.ThreePorts()));
            var officers = new[] { "ch-a1", "ch-a2", "ch-a3", "ch-a4", null };
            random.Shuffle(officers);
            var posts = file.Posts.Where(x => x.Id.StartsWith("po-a", StringComparison.Ordinal)).Select(x => x.Id).ToList();
            var ports = new[] { Home, Away, new("st-a3") };
            file = file with
            {
                NewsDelay = delay,
                HistoryDays = 1 + seed % 3,
                Posts = [.. file.Posts.Select(x => posts.IndexOf(x.Id) is >= 0 and var index ? x with { Holder = officers[index] } : x)],
                Escorts = [.. file.Escorts.Select(x => x.Id is "sh-a3" or "sh-a4" ? x with { Station = random.GetItems(ports, 1)[0].Value } : x)]
            };
            var campaign = Start(file);
            string[] asking = [.. posts, Leader, "ch-a0", .. officers.OfType<string>()];
            for (var round = 0; round < 40; round++)
            {
                var ships = campaign.State.Fleet.Escorts.Where(x => x.Value.Station is not null && campaign.State.Fleet.FleetOf(x.Key).Value == "fl-a").Select(x => x.Key).ToArray();
                if (ships.Length > 0)
                {
                    Command move = random.Next(5) == 0 ? new SailConvoy(new("cv-1"), [.. ships.Where(x => campaign.State.Fleet.Escorts[x].Station == Home).TakeLast(1 + round % 2)])
                        : random.Next(3) == 0 ? new MoveFleet(new("fl-a"), Home, ports[random.Next(1, 3)]) : Send(ships[^random.Next(1, Math.Min(3, ships.Length + 1))], ports[random.Next(3)]);
                    Give(campaign, Fleet, move, Leader);
                }
                if (campaign.Preview(Escort, Yard) is null) Give(campaign, Yard, Escort, Leader);
                At(campaign, campaign.Now.Minutes + (random.Next(3) == 0 ? Day - campaign.Now.Minutes % Day : random.Next(1, 900)));
                foreach (var office in asking)
                {
                    var known = campaign.Ships(office).Select(x => x.Id).ToHashSet();
                    foreach (var from in ports) if (campaign.Moves(office, new("fl-a"), from) is { } moves) Assert.All(moves.Ships, x => Assert.Contains(x, known));
                    foreach (var command in new Command[] { new SetReserve(new("st-a3"), "supplies", 1), new MoveFleet(new("fl-a"), Home, Away), new SailConvoy(new("cv-1"), [new("sh-a2")]) })
                        _ = (campaign.Preview(new Order(office, 99, command)), campaign.Forecast(new Order(office, 99, command)));
                    foreach (var (ship, _) in campaign.State.Fleet.Built)
                    {
                        Assert.Equal(!known.Contains(ship), campaign.Preview(new Order(office, 99, Send(ship))) == OrderCodes.UnknownEscort);
                        if (known.Contains(ship)) continue;
                        unheard++;
                        if (campaign.State.Fleet.Escorts[ship].Voyage is not null) atSea++;
                    }
                }
            }
        }
        Assert.True(unheard > 100 && atSea > 20, $"{unheard} {atSea}");
    }

    /// <summary>Two classes. Each ship sails as her own class says, and two that sail together at the pace of the slower one know each other.</summary>
    [Fact]
    public void Each_class_sails_in_its_own_way()
    {
        var file = Quick(CargoTests.ThreePorts());
        var plan = file.Economy!.Plan;
        var scenario = file with { NewsDelay = 1440, Economy = file.Economy with { Plan = plan with { Hulls = [plan.Hulls[0] with { Id = "slow", SpeedKnots = 6, BurnMilliPerNm = 90 }, plan.Hulls[0] with { SpeedKnots = 20, BurnMilliPerNm = 30 }] } } };
        var campaign = Give(Start(scenario), Yard, Escort);
        var days = plan.Hulls[0].Terms.Days;
        Give(At(campaign, days * Day), Yard, Escort with { Hull = "slow" });
        At(campaign, 2 * days * Day);
        EscortId fast = new($"ship:st-a1:{days}"), slow = new($"ship:st-a1:{2 * days}");
        Assert.Equal([(fast, 20, 30), (slow, 6, 90)], campaign.Ships(Yard).Where(x => x.Hull is not null).Select(x => (x.Id, x.SpeedKnots, x.BurnMilliPerNm)));
        var reloaded = Campaign.Load(Scenario.From(scenario), campaign.Save());
        Assert.Equal(campaign.Ships(Yard), reloaded.Ships(Yard));
        // The officer's ship makes 12 knots, the new one 6, and she sees her beside her.
        At(Give(campaign, Fleet, new MoveFleet(new("fl-a"), Home, Away)), 2 * days * Day + 1);
        Assert.Equal((null, 6), (campaign.State.Fleet.Escorts[slow].Voyage!.Pace, campaign.State.Fleet.Escorts[new("sh-a1")].Voyage!.Pace));
        Assert.NotNull(Known(campaign, "po-a3", slow));
    }

    // The screens

    /// <summary>The leader's own facts come from the same list, so a page has the ship from the minute of the news.</summary>
    [Fact]
    public void The_desk_lists_her_once_the_leader_has_heard()
    {
        var file = CargoTests.Sample();
        var scenario = Scenario.From(Sailing(file));
        var campaign = At(Give(Campaign.Start(scenario, 7), Yard, Escort), 9 * Day - 1);
        var facts = new LeaderFacts(campaign, new Demonstration(scenario, default, "gov-a", 14400, "di-1", 14999, 43200));
        Assert.Equal(5, facts.ShipsOfHers.Count);
        Assert.Null(facts.ReadingOf(First.Value));
        At(campaign, 9 * Day);
        Assert.Equal(new ShipReading(First, new("fl-a"), 12, 50, "escort", Home, 9), facts.ReadingOf(First.Value));
        Assert.Equal((null, true), (facts.ReadingOf("sh-a1")!.Hull, facts.ReadingOf("sh-b1") is null));
        var hers = facts.ShipsOfHers.Single(x => x.Id == First.Value);
        Assert.Equal((new Ship(First.Value, "fl-a", Home.Value, 12, 50), Home.Value), (hers, facts.PortOf(hers)));
        At(Give(campaign, Fleet, Send(First)), 9 * Day + 1);
        Assert.Null(facts.PortOf(hers));
        Assert.Equal(Away.Value, facts.PortOf(At(campaign, 11 * Day) is not null ? hers : null!));
    }

    /// <summary>Every page is asked for each day: with a new ship in port, sent alone by the leader, back again, and one that sails in the convoy.</summary>
    [Fact]
    public void Every_page_of_the_desk_has_an_answer_with_a_new_ship()
    {
        var scenario = Scenario.From(Sailing(CargoTests.Sample()));
        var campaign = At(Give(Campaign.Start(scenario, 7), Yard, Escort), 9 * Day);
        var desk = Desk.Desk.Open(new Demonstration(scenario, campaign.Save(), "gov-a", 14400, "di-1", 14999, 43200), new DeskStore(), RunKind.Calm);
        Ask();
        // 240 miles at 50 thousandths of a tonne, as in N3.
        Assert.Contains(desk.Ship(First.Value, Away.Value)!.Effects, x => x.Text == "12 t.");
        Assert.True(desk.InstructShip(First.Value, Away.Value).IsQueued);
        for (var day = 0; day < 2; day++) { desk.Advance(700); Ask(); }
        Assert.Equal(Away, desk.Campaign.State.Fleet.Escorts[First].Station);
        Assert.True(desk.InstructConvoy(["sh-a1", "sh-a2"]).IsQueued);
        for (var day = 0; day < 8; day++) { desk.Advance(Day); Ask(); }

        void Ask()
        {
            _ = (desk.Top, desk.Map, desk.Inbox, desk.Decision, desk.Orders, desk.Promises, desk.Journal, desk.Column, desk.Ending, desk.Question?.Text);
            foreach (var kind in Enum.GetValues<ListKind>()) _ = desk.List(kind);
            foreach (var ship in desk.Ships) foreach (var (station, _) in ship.Destinations) Assert.NotNull(desk.Ship(ship.Ship, station));
            foreach (var station in desk.Map.Stations) _ = desk.Panel(Place.Station, station.Id);
            _ = (desk.Panel(Place.Convoy, "cv-1"), desk.Panel(Place.Fleet, "fl-a"), desk.Panel(Place.Person, "ch-a4"));
            foreach (var item in desk.Inbox.SelectMany(x => x.Items).Where(x => x.Target.Place == Place.Reading)) Assert.NotNull(desk.Read(item.Key));
        }
    }

    // Saves

    /// <summary>A first ship is at sea since the minute in which she was finished, a second one lies in the yard's port, and a third is being built.</summary>
    internal static Campaign Busy(int delay = 360)
    {
        var campaign = Give(Start(World(delay)), Yard, Escort);
        Give(At(campaign, 3 * Day - 1), Yard, Escort with { Fleet = new("fl-d") });
        Give(campaign, Fleet, Send(new("ship:st-a1:3")));
        Give(At(campaign, 6 * Day - 1), Yard, Escort);
        At(campaign, 7 * Day);
        return Give(At(Give(campaign, Fleet, Send(new("ship:st-a1:3"), Home)), 7 * Day + 100), "po-ad", Send(new("ship:st-a1:6")));
    }

    /// <summary>Hulls of three days.</summary>
    internal static ScenarioV2 World(int delay = 360) => Sailing(YardTests.Building(SupplyTests.World(delay)));

    public static TheoryData<string, string, string?> Damages => new()
    {
        { "builtShips/0", "station", "\"st-a2\"" }, { "builtShips/0", "station", "\"st-x\"" }, { "builtShips/0", "station", null }, { "builtShips/0", "day", "2" }, { "builtShips/0", "day", "8" }, { "builtShips/0", "day", "0" },
        { "builtShips/0", "hull", "\"raft\"" }, { "builtShips/0", "hull", null }, { "builtShips/0", "fleet", "\"fl-b\"" }, { "builtShips/0", "fleet", "\"fl-x\"" }, { "builtShips/0", "fleet", "\"fl-d\"" }, { "builtShips/0", "fleet", null },
        { "builtShips", "0", "null" }, { "", "builtShips", null }, { "builtShips/1", "day", "5" }, { "stocks/0/job/order", "since", "8000" }
    };

    [Theory]
    [MemberData(nameof(Damages))]
    public void A_damaged_save_is_refused(string path, string field, string? value) => Refused(state =>
    {
        var part = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Aggregate(state, (node, name) => int.TryParse(name, out var index) ? node[index]! : node[name]!);
        if (part is JsonArray list) list[int.Parse(field, System.Globalization.CultureInfo.InvariantCulture)] = JsonNode.Parse(value!);
        else if (value is null) Assert.True(part.AsObject().Remove(field));
        else part[field] = JsonNode.Parse(value);
    });

    /// <summary>A ship and her place belong together, her report names her, and she did not sail before she was there.</summary>
    [Fact]
    public void A_save_whose_parts_do_not_agree_is_refused()
    {
        Refused(state => state["escorts"]!.AsArray().RemoveAt(state["escorts"]!.AsArray().ToList().FindIndex(x => (string?)x!["id"] == "ship:st-a1:6")));
        Refused(state => state["events"]!.AsArray().First(x => (int)x!["kind"]! == (int)EventKind.HullFinished)!["facts"]!.AsObject().Remove("ship"));
        Refused(state => state["events"]!.AsArray().First(x => (int)x!["kind"]! == (int)EventKind.HullFinished)!["facts"]!["ship"] = "ship:st-a1:6");
        Refused(state => state["events"]!.AsArray().First(x => (int)x!["kind"]! == (int)EventKind.HullFinished)!["facts"]!["subject"] = "raft");
    }

    /// <summary>Without the record of those days only the days of the yard can tell. After a project a hull takes two. The last two are in days whose record is kept, and that has no such ship.</summary>
    [Theory]
    [InlineData(3, 1)]
    [InlineData(6, 4)]
    [InlineData(6, 20)]
    [InlineData(6, 40)]
    public void A_yard_needs_its_days_for_each_ship(int day, int changed)
    {
        var scenario = Scenario.From(World() with { HistoryDays = 1 });
        var campaign = Give(Campaign.Start(scenario, 7), Yard, Escort);
        Give(At(campaign, 3 * Day), Yard, Escort);
        Refused(scenario, At(campaign, 20 * Day), $"\"day\":{day}", $"\"day\":{changed}", $"ship:st-a1:{day}", $"ship:st-a1:{changed}");
    }

    /// <summary>The record of those days is cut, so nothing but the check of the ships themselves can notice these.</summary>
    [Theory]
    [InlineData("\"station\":\"st-a1\",\"day\":3", "\"station\":\"st-a2\",\"day\":3", "ship:st-a1:3", "ship:st-a2:3")] // No yard there.
    [InlineData("\"day\":3,\"hull\":\"escort\",\"fleet\":\"fl-a\"", "\"day\":3,\"hull\":\"escort\",\"fleet\":\"fl-b\"", "", "")] // Of another government.
    [InlineData("\"station\":\"st-a1\",\"day\":3", "\"station\":\"st-b1\",\"day\":3", "ship:st-a1:3", "ship:st-b1:3")] // Built by one, sailing for another.
    [InlineData("\"day\":6", "\"day\":12", "ship:st-a1:6", "ship:st-a1:12")] // Finished while the yard was at the next hull.
    public void A_ship_that_cannot_be_is_refused_after_the_record_is_cut(string field, string changed, string name, string renamed)
    {
        var file = World();
        var plan = file.Economy!.Plan;
        var scenario = Scenario.From(file with { HistoryDays = 1, Economy = file.Economy with { Plan = plan with { Hulls = [.. plan.Hulls, plan.Hulls[0] with { Id = "barge", Terms = new(9, 1), AfterProject = new(9, 1) }] } } });
        var campaign = Give(Campaign.Start(scenario, 7), Yard, Escort);
        Give(At(campaign, 3 * Day), Yard, Escort);
        At(Give(At(campaign, 10 * Day + 1), Yard, Escort with { Hull = "barge" }), 18 * Day);
        Assert.NotNull(campaign.Read(Yard, Home)!.Hull);
        Refused(scenario, campaign, field, changed, name, renamed);
    }

    /// <summary>A long voyage outlives the record of the day on which she was finished.</summary>
    [Fact]
    public void A_ship_that_sailed_before_she_was_finished_is_refused()
    {
        var file = World();
        var scenario = Scenario.From(file with { HistoryDays = 1, Routes = [.. file.Routes.Select(x => x with { DistanceNm = 2400 })] });
        var campaign = Give(Campaign.Start(scenario, 7), Yard, Escort);
        At(Give(At(campaign, 3 * Day), Fleet, Send(new("ship:st-a1:3"))), 8 * Day);
        Assert.NotNull(campaign.State.Fleet.Escorts[new("ship:st-a1:3")].Voyage);
        Refused(scenario, campaign, "\"day\":3", "\"day\":4", "ship:st-a1:3", "ship:st-a1:4");
    }

    /// <summary>Change one field of the list of ships, and her name everywhere.</summary>
    private static void Refused(Scenario scenario, Campaign campaign, string field, string changed, string name, string renamed)
    {
        var file = JsonNode.Parse(campaign.Save())!;
        Campaign.Load(scenario, Sealed(file));
        var ships = file["state"]!["builtShips"]!.ToJsonString();
        Assert.Contains(field, ships, StringComparison.Ordinal);
        file["state"]!["builtShips"] = JsonNode.Parse(ships.Replace(field, changed, StringComparison.Ordinal));
        if (name != "") file = JsonNode.Parse(file.ToJsonString().Replace($"\"{name}\"", $"\"{renamed}\"", StringComparison.Ordinal))!;
        // A save is written in the order of the names, and one in another order is refused for that alone.
        Sort("escorts", x => (string)x["id"]!);
        Sort("builtShips", x => $"ship:{x["station"]}:{x["day"]}");
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Sealed(file))).Message);

        void Sort(string list, Func<JsonNode, string> name) =>
            file["state"]![list] = new JsonArray([.. file["state"]![list]!.AsArray().Select(x => x!.DeepClone()).OrderBy(name, StringComparer.Ordinal)]);
    }

    private static void Refused(Action<JsonNode> damage)
    {
        var scenario = Scenario.From(World());
        var file = JsonNode.Parse(Busy().Save())!;
        Campaign.Load(scenario, Sealed(file));
        damage(file["state"]!);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Sealed(file))).Message);
    }

    private static byte[] Sealed(JsonNode file)
    {
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        return Encoding.UTF8.GetBytes(file.ToJsonString());
    }
}
