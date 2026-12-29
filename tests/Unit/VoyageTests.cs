using System.Collections.Immutable;
using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>Offices, convoys, fuel and delays in a v2 world. Two ships leave st-a1 (200 t, reserve 60) with 12 t each.</summary>
public class VoyageTests
{
    private const string Leader = "leader:gov-a", FleetPost = "po-af", StationPost = "po-a1", OtherFleetPost = "po-ad";
    private static readonly ConvoyId First = new("cv-1"), Second = new("cv-2");
    private static readonly StationId Home = new("st-a1"), Away = new("st-a2");
    private static readonly SailConvoy Both = Sail("sh-a1", "sh-a2");

    private static ScenarioV2 Sample()
    {
        using var file = File.OpenRead(Repo.PathTo("samples/convoy.json"));
        return new JsonScenarioSource(allowFixture: true).Load(file).Details!;
    }

    /// <summary>A second fleet of the same government with sh-a3 and sh-a5, and its own convoy.</summary>
    internal static ScenarioV2 TwoFleets()
    {
        var file = Sample();
        return file with
        {
            Fleets = [.. file.Fleets, new("fl-d", "gov-a")],
            Posts = [.. file.Posts, new(OtherFleetPost, Post.FleetKind, "fl-d", "ch-a1")],
            Escorts = [.. file.Escorts.Select(ship => ship.Id is "sh-a3" or "sh-a5" ? ship with { Fleet = "fl-d" } : ship)],
            Fixture = file.Fixture! with { Convoys = [.. file.Fixture.Convoys, new("cv-2", "fl-d", "st-a1", "st-a2", ["sh-a3", "sh-a5"])] }
        };
    }

    private static ScenarioV2 WithHome(ScenarioV2 file, int fuel, int reserve) => file with
    {
        Stations = [.. file.Stations.Select(x => x.Id == Home.Value ? x with { Fuel = fuel, FuelReserve = reserve } : x)]
    };

    private static ScenarioV2 WithShip(ScenarioV2 file, string id, Func<Ship, Ship> change) =>
        file with { Escorts = [.. file.Escorts.Select(ship => ship.Id == id ? change(ship) : ship)] };

    private static SailConvoy Sail(params string[] ships) => new(First, ships.Select(ship => new EscortId(ship)));
    private static DispatchEscort Send(string ship, string to = "st-a2") => new(new(ship), new(to));
    private static Campaign Start(ScenarioV2? file = null, ulong seed = 7) => Campaign.Start(Scenario.From(file ?? Sample()), seed);

    private static Campaign Give(Campaign campaign, string office, Command command, bool instruction = false, Decider by = default, bool asked = false)
    {
        var given = campaign.Submit(new(office, campaign.NextNumber(office), command) { InstructedBy = instruction ? Leader : null, AskedLeader = asked ? Leader : null, DecidedBy = by });
        Assert.True(given.IsQueued, given.Rejection);
        return campaign;
    }

    private static Campaign Step(Campaign campaign, long minutes = 1)
    {
        campaign.AdvanceTo(campaign.Now.Plus(minutes));
        return campaign;
    }

    private static long Fuel(Campaign campaign) => campaign.View().Stations.Single(station => station.Id == Home).Fuel;
    private static ConvoyView Convoy(Campaign campaign) => campaign.View().Convoys.Single(convoy => convoy.Id == First);
    private static string[] AtStation(Campaign campaign, StationId station) => [.. campaign.View().Escorts
        .Where(ship => ship.Station == station && ship.Id.Value.StartsWith("sh-a")).Select(ship => ship.Id.Value)];
    private static string? Refused(Campaign campaign) => (campaign.View().Log[^1] as OrderRefused)?.Code;

    /// <summary>The convoy left at minute 1 and is due at 1201.</summary>
    internal static Campaign AtSea() => Step(Give(Start(), FleetPost, Both));

    // The three scripted runs. tests/check.py pins their logs and checksums.

    private static Campaign Run(string name, Action<Campaign>? eachMinute = null)
    {
        using var file = File.OpenRead(Repo.PathTo($"samples/convoy-{name}.json"));
        var script = JsonReplaySource.Load(file);
        var replay = new Replay(Start(seed: script.Seed), script);
        replay.StepTo(14398);
        for (long minute = 14399; minute <= 16400; minute++)
        {
            replay.StepTo(minute);
            eachMinute?.Invoke(replay.Campaign);
        }
        replay.StepTo(script.UntilMinute);
        return replay.Campaign;
    }

    [Theory]
    [InlineData("on-time", 176, 2, 3, 15600)]
    [InlineData("at-home", 188, 3, 2, 15600)]
    [InlineData("interrupted", 176, 2, 3, 16320)]
    public void A_scripted_run_moves_and_charges_exactly_what_was_ordered(string name, int fuel, int home, int away, long arrives)
    {
        var campaign = Run(name, now =>
        {
            var ships = now.View().Escorts.Where(ship => ship.Id.Value.StartsWith("sh-a")).ToList();
            Assert.Equal(5, ships.Count(ship => ship.Station is null != (ship.Voyage is null)));
        });
        Assert.Equal((fuel, home, away), (Fuel(campaign), AtStation(campaign, Home).Length, AtStation(campaign, Away).Length));
        Assert.Equal((new SimTime(14400), new SimTime(15600), new SimTime(arrives)),
            (Convoy(campaign).Departed, Convoy(campaign).Planned, Convoy(campaign).Arrives));
        Assert.Equal(away - 1, campaign.View().Log.OfType<EscortDeparted>().Count());
        Assert.Equal(away - 1, campaign.View().Log.OfType<EscortArrived>().Count(entry => entry.Time == new SimTime(arrives)));
    }

    /// <summary>With a dot in every identifier the whole campaign is the same one, letters and orders of the leader included, and its save loads.</summary>
    [Theory]
    [InlineData("on-time")]
    [InlineData("interrupted")]
    public void A_dot_in_identifiers_changes_nothing_but_the_names(string name)
    {
        static string Dotted(string text) => Regex.Replace(text, @"\b(gov|fa|st|fl|sh|ch|po|cv|me|pr|di)-([a-z0-9]+)", "$1.$2");
        var (plain, dotted) = (Play(x => x), Play(Dotted));
        Assert.Contains("st.a1", dotted);
        Assert.Contains("letter:me.1", dotted);
        Assert.Equal(Dotted(plain), dotted);

        string Play(Func<string, string> rename)
        {
            Stream Read(string file) => new MemoryStream(Encoding.UTF8.GetBytes(rename(File.ReadAllText(Repo.PathTo($"samples/{file}.json")))));
            var scenario = new JsonScenarioSource(allowFixture: true).Load(Read("convoy"));
            var script = JsonReplaySource.Load(Read($"convoy-{name}"));
            var replay = new Replay(Campaign.Start(scenario, script.Seed), script);
            replay.StepTo(script.UntilMinute);
            var save = replay.Campaign.Save();
            Assert.Equal(save, Campaign.Load(scenario, save).Save());
            var state = JsonNode.Parse(save)!["state"]!.AsObject();
            // The checksum of the scenario file, which has other names in it.
            state.Remove("scenario");
            return state.ToJsonString();
        }
    }

    [Theory]
    [InlineData("on-time")]
    [InlineData("interrupted")]
    public void A_reload_at_any_minute_changes_nothing(string name)
    {
        var scenario = Scenario.From(Sample());
        var saves = new List<byte[]>();
        var plain = Run(name, now => { if (now.Now.Minutes is < 14410 or (> 14990 and < 15010) or (> 15590 and < 15610) or > 16310) saves.Add(now.Save()); });
        Assert.True(saves.Count > 100);
        using var file = File.OpenRead(Repo.PathTo($"samples/convoy-{name}.json"));
        var script = JsonReplaySource.Load(file);
        foreach (var save in saves)
        {
            var reloaded = Campaign.Load(scenario, save);
            Assert.Equal(save, reloaded.Save());
            // Orders given at the saved minute are already in the save.
            var rest = script with { Orders = [.. script.Orders.Where(order => order.AtMinute > reloaded.Now.Minutes)] };
            new Replay(reloaded, rest).StepTo(script.UntilMinute);
            Assert.Equal(plain.Checksum(), reloaded.Checksum());
        }
    }

    // Government

    public static TheoryData<string, Command> OfficePerCommand => new()
    {
        { FleetPost, Both },
        { FleetPost, Send("sh-a1") },
        { StationPost, new SetFuelReserve(Home, 5) },
        { "po-a2", new SetFuelReserve(Away, 5) },
        { Leader, new SetFleetPriority(new("fl-a"), 3) }
    };

    [Theory]
    [MemberData(nameof(OfficePerCommand), DisableDiscoveryEnumeration = true)]
    public void Only_one_office_can_order_a_subject(string office, Command command)
    {
        var file = TwoFleets();
        var all = file.Posts.Select(post => post.Id).Concat(file.Governments.Select(x => $"leader:{x.Id}")).ToList();
        Assert.Equal([office], all.Where(id => Start(file).Preview(command, id) != OrderCodes.NotAuthorized));
        foreach (var id in all)
        {
            var campaign = Step(Give(Start(file), id, command));
            Assert.Equal(id == office ? null : OrderCodes.NotAuthorized, Refused(campaign));
            Assert.Equal(id == office, campaign.View().Log.OfType<OrderCarriedOut>().Any());
        }
    }

    [Fact]
    public void An_order_needs_an_office_and_only_a_post_can_be_instructed()
    {
        var campaign = Start();
        Assert.Equal(OrderCodes.Issuer, campaign.Submit(new("player", 1, Both)).Rejection);
        // A person is no office. Another government's leader, a post or a person cannot instruct.
        Assert.Equal(OrderCodes.NotAuthorized, Refused(Step(Give(Start(), "ch-a4", Both))));
        foreach (var source in new[] { "leader:gov-b", "po-a1", FleetPost, "ch-a0", "" })
            Assert.Equal(OrderCodes.Instruction, campaign.Submit(new(FleetPost, 1, Both) { InstructedBy = source }).Rejection);
        Assert.Equal(OrderCodes.Instruction, campaign.Submit(
            new(Leader, 1, new SetFleetPriority(new("fl-a"), 1)) { InstructedBy = Leader }).Rejection);
        Assert.Equal(OrderCodes.Text, campaign.Submit(new(FleetPost, 1, Sail("sh-a1", null!))).Rejection);
        Assert.Equal(OrderCodes.Text, campaign.Preview(new SetFuelReserve(default, 1)));
        Assert.Equal(Start().Checksum(), campaign.Checksum());
    }

    [Fact]
    public void A_v1_world_knows_no_v2_commands_or_instructions()
    {
        var campaign = Campaign.Start(CampaignTests.Harbor(), 7);
        foreach (var command in new Command[] { Both, new SetFuelReserve(new("Driftbank"), 0), new SetFleetPriority(new("fl-a"), 1) })
        {
            Assert.Equal(OrderCodes.Command, campaign.Submit(new("player", 1, command)).Rejection);
            Assert.Equal(OrderCodes.Command, campaign.Preview(command));
        }
        Assert.Equal(OrderCodes.Instruction, campaign.Submit(
            new("player", 1, new DispatchEscort(new("Kestrel"), new("Lantern Bay"))) { InstructedBy = Leader }).Rejection);
        Assert.Equal(OrderCodes.UnknownDisruption, campaign.Disrupt("di-1").Rejection);
        Assert.Empty(campaign.View().Stations);
    }

    public static TheoryData<Command, string, string> Impossible => new()
    {
        { new SailConvoy(new("cv-9"), []), FleetPost, OrderCodes.UnknownConvoy },
        { Sail(), FleetPost, OrderCodes.ConvoyEscorts },
        { Sail("sh-a1", "sh-a1"), FleetPost, OrderCodes.ConvoyEscorts },
        { Sail("sh-a1", "sh-b1"), FleetPost, OrderCodes.ConvoyEscorts },
        { Sail("sh-a1", "sh-x"), FleetPost, OrderCodes.ConvoyEscorts },
        { Sail("sh-a1", "sh-a4"), FleetPost, OrderCodes.Elsewhere },
        { Send("sh-x"), FleetPost, OrderCodes.UnknownEscort },
        { Send("sh-a1", "st-x"), FleetPost, OrderCodes.UnknownStation },
        { Send("sh-a1", "st-a1"), FleetPost, OrderCodes.AlreadyThere },
        { Send("sh-a1", "st-c1"), FleetPost, OrderCodes.ForeignDestination },
        { Send("sh-a1", "st-b1"), FleetPost, OrderCodes.ForeignDestination },
        { new SetFuelReserve(new("st-x"), 1), StationPost, OrderCodes.UnknownStation },
        { new SetFuelReserve(Home, -1), StationPost, OrderCodes.Amount },
        { new SetFleetPriority(new("fl-x"), 1), Leader, OrderCodes.UnknownFleet }
    };

    [Theory]
    [MemberData(nameof(Impossible), DisableDiscoveryEnumeration = true)]
    public void An_impossible_order_is_refused_with_a_reason_and_changes_nothing(Command command, string office, string code)
    {
        var campaign = Start();
        Assert.Equal(code, campaign.Preview(command, office));
        var before = campaign.View();
        Step(Give(campaign, office, command));
        Assert.Equal(code, Refused(campaign));
        Assert.Equal(before.Escorts, campaign.View().Escorts);
        Assert.Equal(before.Stations, campaign.View().Stations);
        Assert.Null(Convoy(campaign).Departed);
        Assert.Empty(campaign.View().Pending);
    }

    // Several orders in one minute

    [Fact]
    public void The_newest_order_on_a_subject_acts_and_the_others_are_logged()
    {
        var campaign = Start();
        Give(campaign, FleetPost, Both);
        Give(campaign, FleetPost, Send("sh-a3"));
        Give(campaign, FleetPost, Sail("sh-a2"));
        Step(campaign);
        Assert.Equal(1, Assert.Single(campaign.View().Log.OfType<OrderReplaced>()).Order.Number);
        Assert.Equal(3, campaign.View().Log.OfType<OrderReplaced>().Single().By);
        Assert.Equal(["sh-a1", "sh-a5"], AtStation(campaign, Home));
    }

    [Fact]
    public void An_instruction_beats_a_newer_order_and_a_newer_instruction_beats_both()
    {
        var campaign = Start();
        Give(campaign, FleetPost, Sail("sh-a1"), instruction: true);
        Give(campaign, FleetPost, Sail("sh-a2"), instruction: true);
        Give(campaign, FleetPost, Sail("sh-a3"));
        Step(campaign);
        Assert.Equal([new("sh-a2")], Convoy(campaign).Escorts);
        Assert.Equal([new("sh-a1"), new("sh-a2")], Convoy(campaign).Plan);
        Assert.Equal([1L, 3L], campaign.View().Log.OfType<OrderReplaced>().Select(entry => entry.Order.Number).Order());
    }

    [Fact]
    public void A_replaced_order_stays_replaced_when_the_newer_one_is_refused()
    {
        var campaign = Step(Give(Give(Start(), FleetPost, Both), FleetPost, Sail("sh-a4")));
        Assert.Equal([typeof(OrderReplaced), typeof(OrderRefused)], campaign.View().Log.Select(entry => entry.GetType()));
        Assert.Null(Convoy(campaign).Departed);
        Assert.Equal(200, Fuel(Step(campaign, 100)));
    }

    [Fact]
    public void A_ship_named_twice_goes_with_the_instruction_then_with_the_first_order()
    {
        var campaign = Step(Give(Give(Start(), FleetPost, Send("sh-a1")), FleetPost, Both, instruction: true));
        Assert.Equal([new("sh-a1"), new("sh-a2")], Convoy(campaign).Escorts);
        Assert.Equal(OrderCodes.Committed, Refused(campaign));

        campaign = Step(Give(Give(Start(), FleetPost, Send("sh-a1")), FleetPost, Both));
        Assert.Null(Convoy(campaign).Departed);
        Assert.Equal(OrderCodes.Committed, Refused(campaign));
        // The other ship of the refused convoy stays, and a later order gets the ordinary reason.
        Assert.Equal(["sh-a2", "sh-a3", "sh-a5"], AtStation(campaign, Home));
        Assert.Equal(OrderCodes.UnderWay, Refused(Step(Give(campaign, FleetPost, Both))));
    }

    [Fact]
    public void Stations_act_before_fleets_whichever_order_came_first()
    {
        var campaign = Step(Give(Give(Start(), FleetPost, Both), StationPost, new SetFuelReserve(Home, 177)));
        Assert.Equal(OrderCodes.FuelReserve, Refused(campaign));
        campaign = Step(Give(Give(Start(WithHome(Sample(), 60, 60)), FleetPost, Both), StationPost, new SetFuelReserve(Home, 36)));
        Assert.Equal(36, Fuel(campaign));
    }

    // Fuel

    [Theory]
    [InlineData(176, true)]
    [InlineData(177, false)]
    public void The_reserve_is_never_touched_and_a_refused_convoy_takes_nothing(int reserve, bool sails)
    {
        var campaign = Start(WithHome(Sample(), 200, reserve));
        Assert.Equal(sails ? null : OrderCodes.FuelReserve, campaign.Preview(Both, FleetPost));
        Step(Give(campaign, FleetPost, Both));
        Assert.Equal((sails ? 176 : 200, sails ? 2 : 4), (Fuel(campaign), AtStation(campaign, Home).Length));
        Assert.Equal(sails, Convoy(campaign).Departed is not null);
        // One ship alone still fits.
        if (!sails) Assert.Equal(188, Fuel(Step(Give(campaign, FleetPost, Sail("sh-a1")))));
    }

    [Fact]
    public void Each_ship_burns_at_her_own_rate_rounded_up_and_all_keep_the_slowest_pace()
    {
        var file = WithShip(Sample(), "sh-a1", ship => ship with { SpeedKnots = 7, BurnMilliPerNm = 51 });
        var campaign = Step(Give(Start(file), FleetPost, Both));
        Assert.Equal([13L, 12L], campaign.View().Log.OfType<EscortDeparted>().Select(entry => entry.Fuel));
        Assert.Equal(175, Fuel(campaign));
        Assert.Equal(new SimTime(1 + 2058), Convoy(campaign).Arrives);
        // A save checks the same pace.
        Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(file), campaign.Save()).Checksum());
    }

    [Fact]
    public void A_single_ship_pays_too_and_can_always_come_back()
    {
        var campaign = Step(Give(Start(), FleetPost, Send("sh-a1")));
        Assert.Equal(188, Fuel(campaign));
        Step(campaign, 1200);
        Assert.Null(campaign.Preview(Send("sh-a1", "st-a1"), FleetPost));
    }

    [Fact]
    public void The_largest_numbers_do_not_overflow()
    {
        var file = WithShip(Sample(), "sh-a1", ship => ship with { BurnMilliPerNm = int.MaxValue });
        file = file with { Routes = [.. file.Routes.Select(route => route with { DistanceNm = int.MaxValue })] };
        Assert.Equal(OrderCodes.FuelReserve, Start(WithHome(file, int.MaxValue, 0)).Preview(Both, FleetPost));
        // One tonne more than any stock, however many ships are added up.
        Assert.Equal(int.MaxValue + 1L, Maritime.Simulation.Operations.Fleet.From(Scenario.From(file)).FuelFor(new("sh-a1"), int.MaxValue));
    }

    // Two fleets and one stock

    private static Campaign Compete(ulong seed, int fuel, params (string Fleet, int Priority)[] priorities)
    {
        var campaign = Start(WithHome(TwoFleets(), fuel, 0), seed);
        Give(campaign, FleetPost, Both);
        Give(campaign, OtherFleetPost, new SailConvoy(Second, [new("sh-a3"), new("sh-a5")]));
        foreach (var (fleet, priority) in priorities) Give(campaign, Leader, new SetFleetPriority(new(fleet), priority));
        return Step(campaign);
    }

    private static string Winner(Campaign campaign) =>
        campaign.View().Log.OfType<OrderCarriedOut>().Single(entry => entry.Order.Command is SailConvoy).Order.Issuer;

    [Theory]
    [InlineData("fl-a", 1, FleetPost)]
    [InlineData("fl-d", 1, OtherFleetPost)]
    [InlineData("fl-a", -1, OtherFleetPost)]
    public void The_fleet_with_priority_gets_scarce_fuel(string fleet, int priority, string winner)
    {
        for (ulong seed = 0; seed < 10; seed++)
        {
            var campaign = Compete(seed, 24, (fleet, priority));
            Assert.Equal(winner, Winner(campaign));
            Assert.Equal(0, Fuel(campaign));
            Assert.Empty(campaign.View().Log.OfType<LotsDrawn>());
        }
    }

    [Fact]
    public void Equal_priority_is_decided_by_a_recorded_draw_and_not_by_names()
    {
        var winners = Enumerable.Range(0, 200).Select(seed => Compete((ulong)seed, 24)).Select(campaign =>
        {
            Assert.Equal(Winner(campaign), Assert.Single(campaign.View().Log.OfType<LotsDrawn>()).Offices[0]);
            return Winner(campaign);
        }).ToList();
        Assert.InRange(winners.Count(winner => winner == FleetPost), 70, 130);
        Assert.Equal(Compete(3, 24).Checksum(), Compete(3, 24).Checksum());
        // A priority back at its default leaves no trace.
        var reset = Step(Give(Compete(3, 24, ("fl-a", 5)), Leader, new SetFleetPriority(new("fl-a"), 0)));
        Assert.Empty(reset.State.Priorities);
    }

    [Fact]
    public void Nothing_is_drawn_when_there_is_enough_for_both()
    {
        var campaign = Compete(3, 48);
        Assert.Equal(0, Fuel(campaign));
        Assert.Empty(campaign.View().Log.OfType<LotsDrawn>());
        Assert.Empty(campaign.State.Random.Positions);
    }

    [Fact]
    public void One_fleet_draws_no_lots_against_itself()
    {
        var campaign = Start(WithHome(TwoFleets(), 12, 0));
        foreach (var ship in new[] { "sh-a1", "sh-a2" }) Give(campaign, FleetPost, Send(ship));
        Step(campaign);
        Assert.Equal((0, OrderCodes.FuelReserve), (Fuel(campaign), Refused(campaign)));
        Assert.Empty(campaign.View().Log.OfType<LotsDrawn>());
    }

    [Fact]
    public void A_convoy_and_a_ship_are_different_subjects_even_under_one_identifier()
    {
        var campaign = Step(Give(Give(Start(), FleetPost, Both), FleetPost, Send("cv-1")));
        Assert.Equal(new SimTime(1), Convoy(campaign).Departed);
        Assert.Equal(OrderCodes.UnknownEscort, Refused(campaign));
    }

    // Interruptions

    [Fact]
    public void An_interruption_moves_the_arrival_once_and_charges_nothing()
    {
        var campaign = AtSea();
        campaign.AdvanceTo(new(600));
        Assert.True(campaign.Disrupt("di-1").IsQueued);
        Assert.Equal(OrderCodes.DisruptionUsed, campaign.Disrupt("di-1").Rejection);
        Step(campaign);
        Assert.Equal(OrderCodes.DisruptionUsed, campaign.Disrupt("di-1").Rejection);
        Assert.Equal(new ConvoyDelayed(new(601), First, "di-1", new(1921)), campaign.View().Log[^1]);
        Assert.Equal((new SimTime(1), new SimTime(1201), new SimTime(1921)),
            (Convoy(campaign).Departed, Convoy(campaign).Planned, Convoy(campaign).Arrives));
        campaign.AdvanceTo(new(1920));
        Assert.Equal(2, AtStation(campaign, Home).Length);
        Assert.Single(AtStation(campaign, Away));
        Step(campaign);
        Assert.Equal((3, 176), (AtStation(campaign, Away).Length, Fuel(campaign)));
        Assert.Equal(2, campaign.View().Log.OfType<EscortDeparted>().Count());
        Assert.Equal(OrderCodes.ConvoySailed, campaign.Preview(Both, FleetPost));
    }

    [Theory]
    [InlineData(0, false)]      // Strikes in the minute of the departure, before it.
    [InlineData(1, true)]
    [InlineData(1199, true)]
    [InlineData(1200, false)]   // Strikes in the minute of the arrival, after it.
    public void Only_a_convoy_already_at_sea_is_delayed(long given, bool delayed)
    {
        var campaign = Give(Start(), FleetPost, Both);
        campaign.AdvanceTo(new(given));
        campaign.Disrupt("di-1");
        campaign.AdvanceTo(new(2000));
        Assert.Equal(delayed, campaign.View().Log.OfType<ConvoyDelayed>().Any());
        Assert.Equal(!delayed, campaign.View().Log.Contains(new DisruptionIgnored(new(given + 1), "di-1")));
        Assert.Equal(new SimTime(delayed ? 1921 : 1201), Convoy(campaign).Arrives);
    }

    [Fact]
    public void Two_interruptions_of_one_minute_add_up()
    {
        var file = Sample();
        file = file with { Fixture = file.Fixture! with { Disruptions = [.. file.Fixture.Disruptions, new("di-2", "cv-1", 30)] } };
        var campaign = Step(Give(Start(file), FleetPost, Both));
        campaign.Disrupt("di-2");
        campaign.Disrupt("di-1");
        Step(campaign);
        Assert.Equal(new SimTime(1951), Convoy(campaign).Arrives);
        Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(file), campaign.Save()).Checksum());
    }

    // What must not matter

    [Fact]
    public void Renaming_changes_no_checksum_and_no_acceptance_of_a_save()
    {
        var renamed = Sample() with { Names = ImmutableDictionary<string, string>.Empty.Add("sh-a1", "Someone else") };
        Assert.Equal(Start().Checksum(), Start(renamed).Checksum());
        Assert.Equal(AtSea().Checksum(), Campaign.Load(Scenario.From(renamed), AtSea().Save()).Checksum());
    }

    [Fact]
    public void The_order_of_entries_does_not_matter_but_every_other_fact_does()
    {
        var file = Sample();
        var script = file.Fixture!;
        var shuffled = file with
        {
            Governments = [.. file.Governments.Reverse()],
            Factions = [.. file.Factions.Reverse()],
            Stations = [.. file.Stations.Reverse()],
            Routes = [.. file.Routes.Reverse()],
            Fleets = [.. file.Fleets.Reverse()],
            Escorts = [.. file.Escorts.Reverse()],
            Characters = [.. file.Characters.Reverse().Select(x => x with { Factions = [.. x.Factions.Reverse()] })],
            Posts = [.. file.Posts.Reverse()],
            Fixture = script with { Convoys = [.. script.Convoys.Select(x => x with { Escorts = [.. x.Escorts.Reverse()] })] }
        };
        Assert.Equal(Start().Checksum(), Start(shuffled).Checksum());

        ScenarioV2[] others =
        [
            file, file with { Fixture = null },
            file with { Fixture = script with { Disruptions = [script.Disruptions[0] with { Delay = 721 }] } },
            file with { Fixture = script with { Promises = [script.Promises[0] with { Deadline = 15841 }] } },
            file with { Fixture = script with { Meetings = [] } },
            file with { Posts = [file.Posts[0] with { Holder = null }, .. file.Posts[1..]] },
            WithHome(file, 201, 60), WithHome(file, 200, 61), WithShip(file, "sh-c5", ship => ship with { BurnMilliPerNm = 51 })
        ];
        Assert.Equal(others.Length, others.Select(other => Start(other).Checksum()).Distinct().Count());
        foreach (var other in others[1..])
            Assert.Equal(SaveCodes.Scenario, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(other), AtSea().Save())).Message);
    }

    [Fact]
    public void Who_decided_is_recorded_and_changes_no_outcome()
    {
        Campaign player = Step(Give(Start(), FleetPost, Both, by: Decider.Player)), ai = Step(Give(Start(), FleetPost, Both, by: Decider.Ai));
        Assert.NotEqual(player.Checksum(), ai.Checksum());
        Assert.Equal(Decider.Ai, Campaign.Load(Scenario.From(Sample()), ai.Save()).View().Log.OfType<OrderCarriedOut>().Single().Order.DecidedBy);
        Assert.Equal(player.View().Escorts, ai.View().Escorts);
        Assert.Equal(player.View().Stations, ai.View().Stations);
        Assert.Equal(player.View().Log.Skip(1), ai.View().Log.Skip(1));
    }

    [Fact]
    public void Orders_of_different_offices_can_arrive_in_any_sequence()
    {
        (string, Command)[] orders = [(FleetPost, Both), (OtherFleetPost, Send("sh-a3")), (StationPost, new SetFuelReserve(Home, 150)),
            (Leader, new SetFleetPriority(new("fl-d"), 2)), ("po-bf", Send("sh-b1", "st-b2"))];
        var random = new Random(11);
        var results = Enumerable.Range(0, 40).Select(_ =>
        {
            var campaign = Start(TwoFleets());
            foreach (var (office, command) in orders.OrderBy(_ => random.Next())) Give(campaign, office, command);
            return Step(campaign).Checksum();
        });
        Assert.Single(results.Distinct());
    }

    [Fact]
    public void Random_orders_survive_reloads_and_keep_every_ship_and_tonne()
    {
        var file = WithHome(TwoFleets(), 60, 10);
        var scenario = Scenario.From(file);
        var random = new Random(5);
        var seen = new HashSet<Type>();
        for (var trial = 0; trial < 60; trial++)
        {
            Campaign plain = Campaign.Start(scenario, (ulong)trial), reloaded = Campaign.Start(scenario, (ulong)trial);
            for (var round = 0; round < 25; round++)
            {
                // Two convoys at once want more than there is.
                if (round == 0 && trial % 3 == 0)
                    foreach (var campaign in new[] { plain, reloaded })
                    {
                        Give(campaign, StationPost, new SetFuelReserve(Home, 20));
                        Give(campaign, FleetPost, Both);
                        Give(campaign, OtherFleetPost, new SailConvoy(Second, [new("sh-a3"), new("sh-a5")]));
                    }
                for (var count = random.Next(4); count > 0; count--)
                {
                    string[] ships = ["sh-a1", "sh-a2", "sh-a3", "sh-a4", "sh-a5"], places = ["st-a1", "st-a2", "st-b1"];
                    Command command = random.Next(7) switch
                    {
                        0 => new SailConvoy(First, random.GetItems(ships, random.Next(1, 3)).Select(ship => new EscortId(ship))),
                        1 => new SailConvoy(Second, [new("sh-a3"), new("sh-a5")]),
                        2 => new SetFuelReserve(Home, random.Next(40)),
                        3 => new SetFleetPriority(new("fl-d"), random.Next(-1, 2)),
                        4 => new SetFleetDelegation(new("fl-d"), random.Next(2) == 0),
                        _ => Send(ships[random.Next(5)], places[random.Next(3)])
                    };
                    var office = new[] { FleetPost, OtherFleetPost, StationPost, Leader }[random.Next(4)];
                    var instruction = office != Leader && random.Next(3) == 0;
                    // A silence counts differently once the fleet is delegated.
                    var asked = !instruction && (office is FleetPost or OtherFleetPost) && random.Next(2) == 0;
                    Give(plain, office, command, instruction, asked: asked);
                    Give(reloaded, office, command, instruction, asked: asked);
                }
                if (random.Next(12) == 0) Assert.Equal(plain.Disrupt("di-1"), reloaded.Disrupt("di-1"));
                reloaded = Campaign.Load(scenario, reloaded.Save());
                var minutes = random.Next(4) == 0 ? random.Next(2000) : random.Next(3);
                Step(plain, minutes);
                Step(reloaded, minutes);
                Assert.Equal(plain.Checksum(), reloaded.Checksum());
            }
            var log = plain.View().Log;
            seen.UnionWith(log.Select(entry => entry.GetType()));
            foreach (var station in file.Stations)
                Assert.Equal(station.Fuel - log.OfType<EscortDeparted>().Where(entry => entry.From.Value == station.Id).Sum(entry => entry.Fuel),
                    plain.View().Stations.Single(view => view.Id.Value == station.Id).Fuel);
            foreach (var ship in plain.View().Escorts)
                Assert.Equal(ship.Voyage is null ? 0 : 1, log.OfType<EscortDeparted>().Count(entry => entry.Escort == ship.Id)
                    - log.OfType<EscortArrived>().Count(entry => entry.Escort == ship.Id));
        }
        // The orders above reached every kind of entry, or this test proves little.
        Assert.Equal([], typeof(CampaignEntry).Assembly.GetTypes()
            .Where(type => type.IsSubclassOf(typeof(CampaignEntry)) && !seen.Contains(type)).Select(type => type.Name));
    }

    // Saves

    /// <summary>At sea and delayed, with a priority, a new reserve and one order waiting.</summary>
    private static Campaign Busy()
    {
        var campaign = AtSea();
        Give(campaign, Leader, new SetFleetPriority(new("fl-a"), 2));
        Give(campaign, StationPost, new SetFuelReserve(Home, 70));
        campaign.Disrupt("di-1");
        Step(campaign);
        return Give(campaign, FleetPost, Send("sh-a3"), instruction: true, by: Decider.Player);
    }

    private static JsonNode Voyage(JsonNode state) => state["convoys"]![0]!;
    private static JsonNode Pending(JsonNode state, string kind) => state["pending"]!.AsArray().Single(x => x![kind] is not null)!;

    public static TheoryData<string, Action<JsonNode>> Contradictions => new()
    {
        { "convoy missing", s => s.AsObject().Remove("convoys") },
        { "null convoy", s => s["convoys"]![0] = null },
        { "unknown convoy", s => Voyage(s)["id"] = "cv-9" },
        { "convoy without ships", s => Voyage(s)["escorts"] = new JsonArray() },
        { "convoy with one ship less", s => Voyage(s)["escorts"]!.AsArray().RemoveAt(0) },
        { "convoy with a docked ship", s => Voyage(s)["escorts"]!.AsArray().Add("sh-a3") },
        { "convoy with a foreign ship", s => Voyage(s)["escorts"]![1] = "sh-b1" },
        { "convoy that left another time", s => Voyage(s)["departed"] = 2 },
        { "convoy that arrives earlier", s => Voyage(s)["arrives"] = 1201 },
        { "delay without effect", s => Voyage(s)["delay"] = 0 },
        { "delay without a cause", s => s.AsObject().Remove("disruptions") },
        { "negative delay", s =>
            {
                Voyage(s)["delay"] = -1;
                Voyage(s)["arrives"] = 1200;
                foreach (var ship in s["escorts"]!.AsArray().Where(x => x!["voyage"] is not null)) ship!["voyage"]!["arrives"] = 1200;
                Pending(s, "convoy")["time"] = 1200;
            }
        },
        { "convoy that left before the first order", s =>
            {
                Voyage(s)["departed"] = 0;
                Voyage(s)["arrives"] = 1920;
                foreach (var ship in s["escorts"]!.AsArray().Where(x => x!["voyage"] is not null))
                    (ship!["voyage"]!["departed"], ship["voyage"]!["arrives"]) = (0, 1920);
                Pending(s, "convoy")["time"] = 1920;
            }
        },
        { "arrival under another name", s => Pending(s, "convoy")["source"] = "cv-9" },
        { "arrival in another phase", s => Pending(s, "convoy")["phase"] = 20 },
        { "orders in another phase", s => s["pending"]![0]!["phase"] = 20 },
        { "waiting order number zero", s => s["waiting"]![0]!["number"] = 0 },
        { "waiting orders out of sequence", s =>
            {
                var older = s["waiting"]![0]!.DeepClone();
                older["number"] = 1;
                s["waiting"]!.AsArray().Add(older);
            }
        },
        { "order from no office", s =>
            {
                s["waiting"]![0]!["issuer"] = "po-zz";
                s["lastOrders"]!.AsArray().Add(s["waiting"]![0]!.DeepClone());
            }
        },
        { "instruction to a leader", s => s["lastOrders"]![0]!["instructedBy"] = Leader },
        { "handled order waiting again", s => s["waiting"]![0] = s["log"]!.AsArray().First(x => x!["order"] is not null)!["order"]!.DeepClone() },
        { "unknown decider in the log", s => s["log"]![0]!["order"]!["decidedBy"] = 3 },
        { "unknown disruption", s => s["disruptions"]![0] = "di-9" },
        { "ship on another course", s => s["escorts"]![0]!["voyage"]!["to"] = "st-b1" },
        { "ship that left its convoy", s => s["escorts"]![0]!["voyage"]!.AsObject().Remove("convoy") },
        { "ship in another convoy", s => s["escorts"]![0]!["voyage"]!["convoy"] = "cv-9" },
        { "arrival of the convoy missing", s => s["pending"]!.AsArray().RemoveAt(1) },
        { "arrival of a ship in place of her convoy", s =>
            {
                s["pending"]![1]!.AsObject().Remove("convoy");
                s["pending"]![1]!["escort"] = "cv-1";
            }
        },
        { "fuel missing", s => s.AsObject().Remove("stocks") },
        { "one stock missing", s => s["stocks"]!.AsArray().RemoveAt(0) },
        { "negative fuel", s => s["stocks"]![0]!["stock"]![0] = -1 },
        { "more fuel than at the start", s => s["stocks"]![0]!["stock"]![0] = 201 },
        { "negative reserve", s => s["stocks"]![0]!["reserve"]![0] = -1 },
        { "priority of no fleet", s => s["priorities"]![0]!["fleet"] = "fl-x" },
        { "priority zero", s => s["priorities"]![0]!["priority"] = 0 },
        { "waiting order of two kinds", s => s["waiting"]![0]!["station"] = "st-a1" },
        { "unknown decider", s => s["waiting"]![0]!["decidedBy"] = 3 },
        { "instruction from a foreign leader", s => s["waiting"]![0]!["instructedBy"] = "leader:gov-b" }
    };

    [Theory]
    [MemberData(nameof(Contradictions), DisableDiscoveryEnumeration = true)]
    public void A_save_that_contradicts_itself_is_refused(string label, Action<JsonNode> edit)
    {
        var scenario = Scenario.From(Sample());
        Assert.Equal(Busy().Checksum(), Campaign.Load(scenario, SaveTests.Edited(Busy().Save(), _ => { })).Checksum());
        var error = Record.Exception(() => Campaign.Load(scenario, SaveTests.Edited(Busy().Save(), edit)));
        Assert.True(error is InvalidDataException { Message: SaveCodes.Invalid }, $"{label}: {error}");
    }

    [Fact]
    public void A_pending_interruption_must_be_recorded_as_used()
    {
        var campaign = AtSea();
        campaign.Disrupt("di-1");
        foreach (var edit in new Action<JsonNode>[] { s => s.AsObject().Remove("disruptions"), s => s["pending"]![0]!["time"] = 3, s => s["pending"]![0]!["phase"] = 40,
            s => s["pending"]![0]!["source"] = "di-2",
            s =>
            {
                // Twice, each with a sequence number of its own.
                var again = s["pending"]![0]!.DeepClone();
                again["sequence"] = 9;
                s["lastSequence"] = 9;
                s["pending"]!.AsArray().Insert(1, again);
            },
            s =>
            {
                // Counted already and still to come.
                Voyage(s)["delay"] = 720;
                Voyage(s)["arrives"] = 1921;
                foreach (var ship in s["escorts"]!.AsArray().Where(x => x!["voyage"] is not null)) ship!["voyage"]!["arrives"] = 1921;
                Pending(s, "convoy")["time"] = 1921;
            } })
            Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(
                () => Campaign.Load(Scenario.From(Sample()), SaveTests.Edited(campaign.Save(), edit))).Message);
    }

    [Fact]
    public void Two_convoys_cannot_swap_their_arrivals()
    {
        var save = Compete(3, 48).Save();
        Assert.Null(Record.Exception(() => Campaign.Load(Scenario.From(WithHome(TwoFleets(), 48, 0)), save)));
        var swapped = SaveTests.Edited(save, s => (s["pending"]![0]!["convoy"], s["pending"]![1]!["convoy"]) = ("cv-2", "cv-1"));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(
            () => Campaign.Load(Scenario.From(WithHome(TwoFleets(), 48, 0)), swapped)).Message);
    }

    // Scripts

    [Fact]
    public void A_script_line_holds_exactly_one_command()
    {
        ReplayOrder[] broken =
        [
            new(1), new(1, FleetPost), new(1, null, "sh-a1", "st-a2"), new(1, FleetPost, "sh-a1"), new(1, FleetPost, Destination: "st-a2"),
            new(1, FleetPost, Convoy: "cv-1"), new(1, FleetPost, Escorts: ["sh-a1"]), new(1, StationPost, Station: "st-a1"),
            new(1, StationPost, FuelReserve: 1), new(1, Leader, Fleet: "fl-a"), new(1, Leader, Priority: 1),
            new(1, FleetPost, "sh-a1", "st-a2", Convoy: "cv-1", Escorts: ["sh-a1"]), new(1, FleetPost, "sh-a1", "st-a2", Priority: 1),
            new(1, FleetPost, "sh-a1", "st-a2", DecidedBy: "dice"), new(1, FleetPost, Disruption: "di-1"), new(1, Disruption: "di-1", InstructedBy: Leader),
            new(1, Leader, Delegation: "delegated"), new(1, Leader, Fleet: "fl-a", Delegation: "full"), new(1, Leader, Fleet: "fl-a", Priority: 1, Delegation: "limited"),
            new(1, Leader, Officer: "ch-a1"), new(1, Leader, Post: "po-a1"), new(1, "ch-a0", Letter: "letter:me-1"),
            new(1, "ch-a0", Letter: "letter:me-1", Answer: "noReply"), new(1, "ch-a0", Letter: "letter:me-1", Answer: "explain", Officer: "ch-a1")
        ];
        foreach (var order in broken)
            Assert.Equal("INVALID_REPLAY", Assert.Throws<InvalidDataException>(() => new Replay(Start(), new(7, [order], 10))).Message);
        var fails = new Replay(Start(), new(7, [new(1, Disruption: "di-9")], 10));
        Assert.Equal(OrderCodes.UnknownDisruption, Assert.Throws<InvalidDataException>(() => fails.StepTo(10)).Message);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_order_that_names_a_missing_leader_does_not_take_part_in_a_draw(bool isInstruction)
    {
        var file = WithHome(TwoFleets(), 72, 60);
        var campaign = Start(file with
        {
            Names = ImmutableDictionary<string, string>.Empty,
            Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { Leader = null } : x)],
            Characters = [.. file.Characters.Where(x => x.Id != "ch-a0")],
            Fixture = file.Fixture! with { Meetings = [] }
        });
        var before = campaign.State.Random;
        Assert.True(campaign.Submit(new(OtherFleetPost, 1, Send("sh-a3"))
        {
            InstructedBy = isInstruction ? Leader : null,
            AskedLeader = isInstruction ? null : Leader
        }).IsQueued);
        Step(Give(campaign, FleetPost, Send("sh-a1")));
        Assert.Equal(OrderCodes.Vacant, Assert.Single(campaign.View().Log.OfType<OrderRefused>()).Code);
        Assert.Equal("sh-a1", Assert.Single(campaign.View().Log.OfType<EscortDeparted>()).Escort.Value);
        Assert.Empty(campaign.View().Log.OfType<LotsDrawn>());
        Assert.Equal(before.Positions, campaign.State.Random.Positions);
    }

    /// <summary>A delegated fleet asks nobody. A leader cannot leave yet, so only a save can hold this.</summary>
    [Fact]
    public void A_delegated_fleet_draws_lots_and_sails_even_without_a_leader()
    {
        var file = WithHome(TwoFleets(), 72, 60);
        var world = Scenario.From(file with
        {
            Names = ImmutableDictionary<string, string>.Empty,
            Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { Leader = null } : x)],
            Characters = [.. file.Characters.Where(x => x.Id != "ch-a0")],
            Fixture = file.Fixture! with { Meetings = [] }
        });
        var campaign = Campaign.Start(world, 7);
        // Another government's delegation, moved to this fleet.
        Assert.True(campaign.Submit(new("leader:gov-b", 1, new SetFleetDelegation(new("fl-b"), true))).IsQueued);
        campaign = Campaign.Load(world, SaveTests.Edited(Step(campaign).Save(), state => state["delegated"]![0] = "fl-d"));
        Assert.True(campaign.Submit(new(OtherFleetPost, 1, Send("sh-a3")) { AskedLeader = Leader }).IsQueued);
        Step(Give(campaign, FleetPost, Send("sh-a1")));
        Assert.Equal(new[] { FleetPost, OtherFleetPost }.Order(), Assert.Single(campaign.View().Log.OfType<LotsDrawn>()).Offices.Order());
        Assert.Equal(OrderCodes.FuelReserve, Assert.Single(campaign.View().Log.OfType<OrderRefused>()).Code);
    }

    [Fact]
    public void Only_fleets_whose_orders_can_be_carried_out_draw_lots()
    {
        var file = WithHome(TwoFleets(), 72, 60);
        var campaign = Start(file with
        {
            Names = ImmutableDictionary<string, string>.Empty,
            Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { Leader = null } : x)],
            Characters = [.. file.Characters.Where(x => x.Id != "ch-a0"), file.Characters.Single(x => x.Id == "ch-a1") with { Id = "ch-a5", Escort = "sh-a2" }],
            Fleets = [.. file.Fleets, new("fl-e", "gov-a")],
            Posts = [.. file.Posts, new("po-ax", Post.FleetKind, "fl-e", "ch-a5")],
            Escorts = [.. file.Escorts.Select(ship => ship.Id == "sh-a5" ? ship with { Fleet = "fl-e" } : ship)],
            Fixture = file.Fixture! with { Meetings = [], Convoys = [file.Fixture.Convoys[0]] }
        });
        Give(campaign, FleetPost, Send("sh-a1"));
        Give(campaign, OtherFleetPost, Send("sh-a3"));
        Step(Give(campaign, "po-ax", Send("sh-a5"), instruction: true));
        Assert.Equal(new[] { FleetPost, OtherFleetPost }.Order(), Assert.Single(campaign.View().Log.OfType<LotsDrawn>()).Offices.Order());
        Assert.Contains(campaign.View().Log.OfType<OrderRefused>(), refused => (refused.Order.Issuer, refused.Code) == ("po-ax", OrderCodes.Vacant));
        Assert.Single(campaign.View().Log.OfType<EscortDeparted>());
    }

    [Theory]
    [InlineData(FleetPost, "sh-a1", OtherFleetPost, "sh-a3")]
    [InlineData(OtherFleetPost, "sh-a3", FleetPost, "sh-a1")]
    public void A_missing_leader_is_the_reason_whichever_fleet_acts_first(string own, string ship, string instructed, string other)
    {
        // Enough for one voyage. Only one fleet can sail, so there is no draw.
        var file = WithHome(TwoFleets(), 75, 60);
        var campaign = Start(file with
        {
            Names = ImmutableDictionary<string, string>.Empty,
            Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { Leader = null } : x)],
            Characters = [.. file.Characters.Where(x => x.Id != "ch-a0")],
            Fixture = file.Fixture! with { Meetings = [] }
        });
        Give(campaign, own, Send(ship));
        Step(Give(campaign, instructed, Send(other), instruction: true));
        Assert.Equal(ship, Assert.Single(campaign.View().Log.OfType<EscortDeparted>()).Escort.Value);
        Assert.Equal(OrderCodes.Vacant, Assert.Single(campaign.View().Log.OfType<OrderRefused>()).Code);
    }
}
