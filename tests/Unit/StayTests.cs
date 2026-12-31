using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;
using Stay = Maritime.Simulation.Operations.Stay;
using Voyage = Maritime.Simulation.Operations.Voyage;

namespace Maritime.Tests;

/// <summary>The order to stay in some waters, and the recall. The examples are M11 to M15 of docs/plans/fleet-moves.md.</summary>
public class StayTests
{
    private const string Leader = "leader:gov-a", Yard = "po-a1", FleetPost = "po-af", OtherPost = "po-ae", Host = "leader:gov-b";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId A = new("st-a1"), B = new("st-a2"), C = new("st-a3"), Island = new("st-a4"), X = new("st-b1");
    private static readonly FleetId Own = new("fl-a"), Other = new("fl-e");
    private static readonly EscortId Ship = new("sh-a1");

    /// <summary>Only the ship of 12 knots belongs to the fleet. All others are in a second one, whose post nobody holds.</summary>
    private static ScenarioV2 Alone(int delay = 360) => Split(World(delay), x => x != Ship.Value);

    /// <summary>With fuel for long stays in every port.</summary>
    private static ScenarioV2 World(int delay = 360)
    {
        var file = MoveTests.World(delay);
        var plan = file.Economy!.Plan;
        return file with
        {
            Economy = file.Economy with
            {
                Plan = plan with
                {
                    Classes = [.. plan.Classes.Select(x => x with
                    {
                        Opening = new Dictionary<string, long>(x.Opening) { ["fuel"] = 3000 },
                        Full = new Dictionary<string, long>(x.Full) { ["fuel"] = 6000 }
                    })]
                }
            }
        };
    }

    private static ScenarioV2 Split(ScenarioV2 file, Func<string, bool> isOther) => file with
    {
        Fleets = [.. file.Fleets, new(Other.Value, "gov-a")],
        Posts = [.. file.Posts, new(OtherPost, Post.FleetKind, Other.Value, null)],
        Escorts = [.. file.Escorts.Select(x => x.Id.StartsWith("sh-a", StringComparison.Ordinal) && isOther(x.Id) ? x with { Fleet = Other.Value } : x)]
    };

    private static Campaign Start(ScenarioV2 file) => Campaign.Start(Scenario.From(file), 7);
    private static StayAt In(StationId waters, int days = 3, StationId? from = null) => new(Own, from ?? A, waters, days);
    private static RecallFleet Back(StationId waters) => new(Own, waters);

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

    private static string? Refusal(Campaign campaign) => campaign.State.Log.OfType<OrderRefused>().LastOrDefault()?.Code;
    private static long Fuel(Campaign campaign, StationId station) => campaign.State.Stores.Stations[station].Stock["fuel"];
    private static Voyage? Sailing(Campaign campaign, string ship = "sh-a1") => campaign.State.Fleet.Escorts[new(ship)].Voyage;
    private static (long There, long Leaves, long Home) Times(Campaign campaign, string ship = "sh-a1") =>
        Sailing(campaign, ship) is { Stay: { } stay } voyage ? (stay.There.Minutes, stay.Leaves.Minutes, voyage.Arrives.Minutes) : default;
    private static string Told(Campaign campaign, string office) => string.Join(' ', campaign.Reports(office)
        .Where(x => x.Kind is EventKind.Departed or EventKind.StayBegan or EventKind.StayEnded or EventKind.Recalled or EventKind.Arrived)
        .OrderBy(x => x.Told).ThenBy(x => x.Time).Select(x => $"{x.Kind}:{x.Facts.Ship}@{x.Time.Minutes}/{x.Told.Minutes}:{x.Reason}"));

    // The worked examples

    [Theory]
    [InlineData(null)]
    [InlineData(Leader)]
    public void M11_she_sails_there_stays_for_her_days_and_comes_home(string? instructed)
    {
        var campaign = At(Start(Alone()), 1000);
        var (before, abroad) = (Fuel(campaign, A), Fuel(campaign, B));
        var offer = campaign.Stay(FleetPost, Own, A, B, 3)!;
        At(Give(campaign, FleetPost, In(B), instructed), 1001);
        Assert.Equal((2201, 7200, 8400), Times(campaign));
        Assert.Equal((before - 63, abroad), (Fuel(campaign, A), Fuel(campaign, B)));
        Assert.Equal((new StayPlan(new(2201), new(7200), new(8400), 63, before - 63), null), (offer.Plan, offer.Refusal));
        var view = campaign.View().Escorts.Single(x => x.Id == Ship);
        Assert.Equal((null, new StayView(B, new(2201), new(7200))), (view.Station, view.Voyage!.Stay));

        Assert.Null(At(campaign, 8399).State.Fleet.Escorts[Ship].Station);
        Assert.Equal(A, At(campaign, 8400).State.Fleet.Escorts[Ship].Station);
        // The port whose waters they are is told nothing of it.
        Assert.Empty(Told(campaign, "po-a2"));
        var why = instructed is null ? Reasons.ByOffice : Reasons.ByLeader;
        Assert.Equal($"Departed:sh-a1@1001/1001:{why} Arrived:sh-a1@8400/8400:{Reasons.InTime}", Told(campaign, Yard));
        // The office of the fleet gave the order, and reads the rest when the news come.
        Assert.Equal($"Departed:sh-a1@1001/1001:{why} StayBegan:sh-a1@2201/2561:{Reasons.InTime} StayEnded:sh-a1@7200/7560:{Reasons.DaysOver}", Told(campaign, FleetPost).Split(" Arrived")[0]);
    }

    [Fact]
    public void M12_the_day_of_her_arrival_does_not_count_even_from_its_first_minute() =>
        Assert.Equal((2 * Day, 6 * Day, 6 * Day + 1200), Times(At(Give(At(Start(Alone()), 1679), FleetPost, In(B)), 1680)));

    [Fact]
    public void M13_called_back_she_leaves_at_once_and_no_fuel_is_given_back()
    {
        var campaign = At(Give(At(Start(Alone()), 1000), FleetPost, In(B)), 4000);
        var before = Fuel(campaign, A);
        At(Give(campaign, FleetPost, Back(B)), 4001);
        Assert.Equal((2201, 4001, 5201, before), (Times(campaign).There, Times(campaign).Leaves, Times(campaign).Home, Fuel(campaign, A)));
        Assert.EndsWith($"Recalled:sh-a1@4001/4001:{Reasons.ByOffice}", Told(campaign, FleetPost));
        // The leader is no less told, because it changes when the ship is home.
        Assert.EndsWith($"Recalled:sh-a1@4001/4001:{Reasons.ByOffice}", Told(campaign, Leader));
        Assert.Equal(A, At(campaign, 5201).State.Fleet.Escorts[Ship].Station);
        // Nobody says a second time that the stay is over.
        Assert.DoesNotContain("StayEnded", Told(At(campaign, 9000), FleetPost));
    }

    [Fact]
    public void M14_called_back_on_the_way_out_she_turns_round_when_she_is_there()
    {
        var campaign = At(Give(At(Start(Alone()), 1000), FleetPost, In(B)), 1499);
        At(Give(campaign, FleetPost, Back(B)), 1500);
        Assert.Equal((2201, 2201, 3401), Times(campaign));
        At(campaign, 3401);
        Assert.Equal(A, campaign.State.Fleet.Escorts[Ship].Station);
        Assert.Contains($"StayBegan:sh-a1@2201/2561:{Reasons.InTime} StayEnded:sh-a1@2201/2561:{Reasons.NewerOrder}", Told(campaign, FleetPost));
    }

    /// <summary>Every report after the recall has the days as the recall left them, also when she was called back on the way out.</summary>
    [Theory]
    [InlineData(null, 7200, 8400)]
    [InlineData(1500, 2201, 3401)]
    [InlineData(4001, 4001, 5201)]
    public void Reports_after_a_recall_have_the_new_dates(int? recalled, long leaves, long home)
    {
        var campaign = At(Give(At(Start(Alone()), 1000), FleetPost, In(B)), (recalled ?? 1500) - 1);
        if (recalled is not null) Give(campaign, FleetPost, Back(B));
        At(campaign, 9000);
        var later = campaign.Reports(FleetPost).Where(x => x.Facts.Ship == Ship.Value && x.Time.Minutes >= (recalled ?? 1002)).ToList();
        Assert.Contains(later, x => x.Kind == EventKind.Arrived);
        // What was reported before the recall stays as it was.
        Assert.All(later, x => Assert.Equal((leaves, home), (x.Facts.Until!.Value.Minutes, x.Facts.Planned!.Value.Minutes)));
        var sailed = campaign.Reports(FleetPost).Single(x => x.Kind == EventKind.Departed && x.Facts.Ship == Ship.Value);
        Assert.Equal(8400, sailed.Facts.Planned!.Value.Minutes);
        // They are still about the order to stay, and not about the recall.
        Assert.All(later.Where(x => x.Kind != EventKind.Recalled), x => Assert.Equal((sailed.Facts.Office, sailed.Facts.Given), (x.Facts.Office, x.Facts.Given)));
        Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(Alone()), campaign.Save()).Checksum());
    }

    [Fact]
    public void M15_in_the_waters_of_her_own_port_she_is_there_at_once()
    {
        var campaign = At(Start(Alone()), 1000);
        var before = Fuel(campaign, A);
        At(Give(campaign, FleetPost, In(A)), 1001);
        Assert.Equal((1001, 5760, 5760, before - 39), (Times(campaign).There, Times(campaign).Leaves, Times(campaign).Home, Fuel(campaign, A)));
        Assert.Null(At(campaign, 5759).State.Fleet.Escorts[Ship].Station);
        Assert.Equal(A, At(campaign, 5760).State.Fleet.Escorts[Ship].Station);
        Assert.Equal($"Departed:sh-a1@1001/1001:{Reasons.ByOffice} Arrived:sh-a1@5760/5760:{Reasons.InTime}", Told(campaign, Yard));
    }

    [Fact]
    public void Called_back_into_her_own_port_she_docks_in_that_minute()
    {
        var campaign = At(Give(At(Start(Alone()), 1000), FleetPost, In(A)), 3000);
        At(Give(campaign, FleetPost, Back(A)), 3001);
        Assert.Equal(A, campaign.State.Fleet.Escorts[Ship].Station);
        Assert.Equal(new EscortArrived(new(3001), Ship, A), campaign.State.Log[^1]);
        Assert.DoesNotContain(campaign.State.Schedule.Pending.Values, x => x is EscortDue { Escort: var due } && due == Ship);
        Campaign.Load(Scenario.From(Alone()), campaign.Save());
        // She can sail again in the next minute.
        Assert.Equal(1200 + 3002, Sailing(At(Give(campaign, FleetPost, new DispatchEscort(Ship, B)), 3002))!.Arrives.Minutes);
    }

    // The rules

    public static TheoryData<string, Command, string> Refusals => new()
    {
        { OrderCodes.UnknownFleet, new StayAt(new("fl-x"), A, B, 3), FleetPost }, { OrderCodes.UnknownStation, new StayAt(Own, new("st-x"), B, 3), FleetPost },
        { OrderCodes.UnknownStation, new StayAt(Own, A, new("st-x"), 3), FleetPost }, { OrderCodes.NotAuthorized, In(B), Yard }, { OrderCodes.NotAuthorized, new StayAt(new("fl-b"), A, B, 3), FleetPost },
        { OrderCodes.Amount, In(B, 0), FleetPost }, { OrderCodes.Amount, In(B, -1), FleetPost }, { OrderCodes.Amount, In(B, 366), FleetPost }, { OrderCodes.Amount, In(B, int.MaxValue), FleetPost },
        { OrderCodes.NoShips, In(B, 3, C), FleetPost }, { OrderCodes.NoRoute, In(Island), FleetPost }, { OrderCodes.FuelReserve, In(B, 365), FleetPost },
        { OrderCodes.UnknownFleet, new RecallFleet(new("fl-x"), B), FleetPost }, { OrderCodes.UnknownStation, Back(new("st-x")), FleetPost },
        { OrderCodes.NotAuthorized, Back(B), Yard }, { OrderCodes.NotAuthorized, Back(B), Host }, { OrderCodes.NotStaying, Back(B), FleetPost }
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Every_refusal_comes_in_the_check_and_in_the_order(string code, Command command, string office)
    {
        foreach (var instructed in office == Host ? [null] : new[] { null, Leader })
        {
            var campaign = Start(World());
            Assert.Equal(code, campaign.Preview(new Order(office, 1, command) { InstructedBy = instructed }));
            if (command is StayAt stay && office == FleetPost && code is not (OrderCodes.UnknownFleet or OrderCodes.UnknownStation or OrderCodes.NotAuthorized))
                Assert.Equal((code, code == OrderCodes.FuelReserve), (campaign.Stay(FleetPost, Own, stay.From, stay.Waters, stay.Days)!.Refusal, campaign.Stay(FleetPost, Own, stay.From, stay.Waters, stay.Days)!.Plan is not null));
            At(Give(campaign, office, command, instructed), 1);
            Assert.Equal((code, 0), (Refusal(campaign), campaign.State.Log.OfType<EscortDeparted>().Count()));
        }
    }

    [Fact]
    public void Nobody_else_is_offered_a_stay()
    {
        var campaign = Start(Alone());
        foreach (var (office, fleet, from, waters) in new[] { (Yard, Own, A, B), (Host, Own, A, B), ("nobody", Own, A, B), (OtherPost, Other, A, B), (Leader, new FleetId("fl-x"), A, B), (Leader, Own, new StationId("st-x"), B), (Leader, Own, A, new StationId("st-x")) })
            Assert.Null(campaign.Stay(office, fleet, from, waters, 3));
        // The leader may act for the post that nobody holds.
        Assert.Null(campaign.Stay(Leader, Other, A, B, 3)!.Refusal);
        Assert.Null(Refusal(At(Give(campaign, OtherPost, new StayAt(Other, A, B, 3), Leader), 1)));
        Assert.Equal((OrderCodes.Vacant, null), (campaign.Preview(new Order(OtherPost, 9, new RecallFleet(Other, B))), campaign.Preview(new Order(OtherPost, 9, new RecallFleet(Other, B)) { InstructedBy = Leader })));
    }

    /// <summary>The day counts have an end: the most that can be ordered is still kept by a save.</summary>
    [Fact]
    public void A_year_is_the_longest()
    {
        var file = Alone(0);
        file = file with { StayKnots = 1 };
        var campaign = At(Give(Start(file), FleetPost, In(B, 365)), 1);
        Assert.Equal(366 * Day, Times(campaign).Leaves);
        // 366 days at 1 knot are 8,784 miles, and 439.2 t.
        Assert.Equal(12 + 440 + 12, campaign.State.Log.OfType<EscortDeparted>().Single().Fuel);
        Campaign.Load(Scenario.From(file), campaign.Save());
    }

    [Theory]
    [InlineData(1, 5)]
    [InlineData(8, 39)]
    [InlineData(100, 480)]
    public void The_scenario_says_what_lying_there_costs(int knots, long fuel)
    {
        var campaign = At(Give(Start(Alone() with { StayKnots = knots }), FleetPost, In(A)), 1);
        Assert.Equal(fuel, campaign.State.Log.OfType<EscortDeparted>().Single().Fuel);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-8)]
    [InlineData(101)]
    public void A_scenario_with_a_wrong_cost_is_refused(int knots) =>
        Assert.Equal("STAY", Assert.Throws<InvalidDataException>(() => Start(Alone() with { StayKnots = knots })).Message);

    [Fact]
    public void With_too_little_fuel_for_all_none_sails()
    {
        // Three ships, each 12 out, 12 home and 39 for the days.
        foreach (var (spare, code) in new[] { (188, OrderCodes.FuelReserve), (189, null) })
        {
            var campaign = Start(World(0));
            At(Give(campaign, Yard, new SetReserve(A, "fuel", Fuel(campaign, A) - spare)), 1);
            Assert.Equal((189, code), (campaign.Stay(FleetPost, Own, A, B, 3)!.Plan!.Fuel, campaign.Preview(new Order(FleetPost, 1, In(B)))));
            Assert.Equal((code, code is null ? 3 : 0), (Refusal(At(Give(campaign, FleetPost, In(B)), 2)), campaign.State.Log.OfType<EscortDeparted>().Count()));
        }
    }

    /// <summary>Those on their way there and those who lie there come home by the times of each group. Ships in other waters stay.</summary>
    [Fact]
    public void A_recall_calls_every_group_in_those_waters_and_no_other()
    {
        var file = World();
        file = file with { Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a3" ? x with { Station = C.Value } : x)] };
        // Two of A for the waters of B, the one of C for the same, and those of B for their own.
        var campaign = At(Give(Start(file), FleetPost, In(B, 20)), 2000);
        At(Give(Give(campaign, FleetPost, In(B, 9, C)), FleetPost, In(A, 9, B)), 2001);
        Assert.Null(Refusal(campaign));
        var others = Times(campaign, "sh-a4");
        Assert.Equal((2901, 17280), (Times(campaign, "sh-a3").There, Times(campaign, "sh-a3").Leaves));
        Campaign.Load(Scenario.From(file), At(Give(campaign, FleetPost, Back(B)), 2100).Save());
        Assert.Equal((2901, 2901, 3801), Times(campaign, "sh-a3"));
        Assert.Equal(((1201, 2002, 3202), (1201, 2002, 3202)), (Times(campaign), Times(campaign, "sh-a2")));
        Assert.Equal(others, Times(campaign, "sh-a4"));
        // Called back once, they are not staying any more.
        At(Give(campaign, FleetPost, Back(B)), 2101);
        Assert.Equal(OrderCodes.NotStaying, Refusal(campaign));
    }

    [Fact]
    public void Orders_of_one_minute()
    {
        // The newer order for a port replaces the older, whether the fleet should move or stay.
        var campaign = At(Give(Give(Start(World()), FleetPost, new MoveFleet(Own, A, C)), FleetPost, In(B)), 1);
        Assert.Single(campaign.State.Log.OfType<OrderReplaced>());
        Assert.Equal(B, Sailing(campaign)!.Stay!.Waters);

        // Ships that sailed in this minute by another order explain why none is there.
        campaign = At(Give(Give(Start(Alone()), FleetPost, new DispatchEscort(Ship, B)), FleetPost, In(C)), 1);
        Assert.Equal(OrderCodes.Committed, Refusal(campaign));

        // A recall is for those that sailed before, so it does not touch a stay of its own minute.
        campaign = At(Give(Give(Start(Alone()), FleetPost, In(A)), FleetPost, Back(A)), 1);
        Assert.Equal((OrderCodes.NotStaying, 5760), (Refusal(campaign), Times(campaign).Leaves));
    }

    /// <summary>In either sequence, and in the waters of anyone, those who lie there come home and the new ones go for all their days.</summary>
    [Theory]
    [InlineData("st-b1", true)]
    [InlineData("st-b1", false)]
    [InlineData("st-a3", true)]
    [InlineData("st-a3", false)]
    public void A_recall_and_a_new_stay_in_the_same_waters(string waters, bool isRecallFirst)
    {
        var sea = new StationId(waters);
        var campaign = At(Give(Start(World(0)), FleetPost, In(sea, 20)), 5000);
        Command[] orders = [Back(sea), In(sea, 5, B)];
        var plan = campaign.Stay(FleetPost, Own, B, sea, 5)!.Plan!;
        foreach (var order in isRecallFirst ? orders : orders.Reverse()) Give(campaign, FleetPost, order);
        At(campaign, 5001);
        Assert.Equal((null, 5001), (Refusal(campaign), Times(campaign).Leaves));
        Assert.Equal((plan.There.Minutes, plan.Leaves.Minutes, plan.Home.Minutes), Times(campaign, "sh-a4"));
    }

    /// <summary>A record that is full can lose even what happened yesterday. Who was told of a recall still knows of it.</summary>
    [Fact]
    public void A_full_record_does_not_forget_a_recall()
    {
        var (cut, whole) = (Start(World(1440)), Start(World(1440)));
        cut.MostRecords = 0;
        foreach (var campaign in new[] { cut, whole })
        {
            At(Give(At(campaign, 2400), FleetPost, In(C, 3, B)), 2401);
            At(Give(campaign, FleetPost, Back(C)), 2932);
            Assert.Empty(campaign.Stay(Leader, Own, B, C, 3)!.Ships);
        }
        Assert.True(cut.State.Events.First > 1);
    }

    /// <summary>A stay asks for fuel for every part of it, so two fleets that both fit by the way alone draw lots.</summary>
    [Fact]
    public void Two_fleets_that_want_more_than_is_there_draw_lots()
    {
        var winners = new HashSet<string>();
        for (ulong seed = 0; seed < 20; seed++)
        {
            var campaign = Campaign.Start(Scenario.From(Split(World(0), x => x != "sh-a1")), seed);
            // 63 for the one ship and 126 for the two others.
            At(Give(campaign, Yard, new SetReserve(A, "fuel", Fuel(campaign, A) - 188)), 1);
            At(Give(Give(campaign, FleetPost, In(B)), OtherPost, new StayAt(Other, A, B, 3), Leader), 2);
            winners.Add(Assert.Single(campaign.State.Log.OfType<LotsDrawn>()).Offices[0]);
            Assert.Equal(OrderCodes.FuelReserve, Refusal(campaign));
        }
        Assert.Equal([OtherPost, FleetPost], winners.Order(StringComparer.Ordinal));
    }

    /// <summary>One who was called back into port may sail in the same minute, and her fuel counts among what is wanted.</summary>
    [Fact]
    public void A_fleet_called_back_into_port_can_sail_on_in_that_minute()
    {
        var campaign = At(Give(Start(Alone(0)), FleetPost, In(A)), 2000);
        At(Give(campaign, Yard, new SetReserve(A, "fuel", Fuel(campaign, A) - 30)), 2001);
        Give(Give(campaign, FleetPost, Back(A)), FleetPost, new MoveFleet(Own, A, B));
        At(Give(campaign, OtherPost, new MoveFleet(Other, A, B), Leader), 2002);
        Assert.Single(campaign.State.Log.OfType<LotsDrawn>());
    }

    /// <summary>The recall acts in the minute after it was given, however far the clock is then taken at once.</summary>
    [Theory]
    [InlineData(7198, null)]
    [InlineData(7199, OrderCodes.NotStaying)]
    public void In_the_minute_she_leaves_it_is_too_late(long given, string? code)
    {
        foreach (var step in new[] { 1, 2000 })
        {
            var campaign = At(Give(At(Start(Alone(0)), 1000), FleetPost, In(B)), given);
            Assert.Equal(code, campaign.Preview(new Order(FleetPost, 9, Back(B))));
            Assert.Equal(code, Refusal(At(Give(campaign, FleetPost, Back(B)), given + step)));
        }
    }

    /// <summary>A ship that stays took the fuel already, so the second order for her wants none.</summary>
    [Fact]
    public void An_order_for_a_ship_that_stays_does_not_make_fuel_scarce()
    {
        var campaign = Start(Alone(0));
        // 63 for the stay, and 24 for the two ships of the other fleet.
        At(Give(campaign, Yard, new SetReserve(A, "fuel", Fuel(campaign, A) - 87)), 1);
        Give(Give(campaign, FleetPost, In(B)), FleetPost, new DispatchEscort(Ship, C));
        At(Give(campaign, OtherPost, new MoveFleet(Other, A, B), Leader), 2);
        Assert.Empty(campaign.State.Log.OfType<LotsDrawn>());
        Assert.Equal((OrderCodes.Committed, 3), (Refusal(campaign), campaign.State.Log.OfType<EscortDeparted>().Count()));
    }

    // Abroad

    /// <summary>A guest who wants to stay asks after the host's own fleets.</summary>
    [Fact]
    public void A_guest_who_stays_waits_for_the_fleets_of_the_host()
    {
        var file = AccessTests.World(0, new Agreement("gov-b", "gov-a"));
        var campaign = At(Give(Start(file), FleetPost, new DispatchEscort(Ship, X)), 2500);
        var fleet = campaign.Stay("po-bf", new("fl-b"), X, X, 1)!;
        At(Give(campaign, "po-b1", new SetReserve(X, "fuel", Fuel(campaign, X) - fleet.Plan!.Fuel)), 2501);
        At(Give(Give(campaign, FleetPost, In(X, 1, X)), "po-bf", new StayAt(new("fl-b"), X, X, 1)), 2502);
        Assert.Equal((OrderCodes.FuelReserve, X), (Refusal(campaign), campaign.State.Fleet.Escorts[Ship].Station));
        Assert.All(fleet.Ships, x => Assert.NotNull(campaign.State.Fleet.Escorts[x].Voyage));

        // Nor does she get before them by being at sea until this minute, whichever order sends her on.
        foreach (var on in new Command[] { new DispatchEscort(Ship, A), new MoveFleet(Own, X, A) })
        {
            campaign = At(Give(Start(file), FleetPost, new DispatchEscort(Ship, X)), 2500);
            At(Give(campaign, FleetPost, In(X, 5, X)), 2600);
            At(Give(campaign, "po-b1", new SetReserve(X, "fuel", Fuel(campaign, X) - fleet.Plan.Fuel)), 2601);
            At(Give(Give(Give(campaign, FleetPost, Back(X)), FleetPost, on), "po-bf", new StayAt(new("fl-b"), X, X, 1)), 2602);
            Assert.Equal((OrderCodes.FuelReserve, X), (Refusal(campaign), campaign.State.Fleet.Escorts[Ship].Station));
            Assert.All(fleet.Ships, x => Assert.NotNull(campaign.State.Fleet.Escorts[x].Voyage));
        }
    }

    [Fact]
    public void The_waters_of_another_government_need_no_agreement()
    {
        var campaign = At(Give(Start(Alone()), FleetPost, In(X)), 1);
        Assert.Equal((X, A), (Sailing(campaign)!.Stay!.Waters, Sailing(campaign)!.To));
        At(campaign, 3000);
        Assert.Equal((0L, true), (campaign.State.Agreements.Between("gov-b", "gov-a").Owed, campaign.Reports(Host).All(x => x.Facts.Ship != Ship.Value)));
    }

    /// <summary>From a port of theirs she comes back to it, so they have to admit her still, and the fuel is owed.</summary>
    [Fact]
    public void From_a_port_abroad()
    {
        var campaign = At(Give(Start(AccessTests.World(0, new Agreement("gov-b", "gov-a"))), FleetPost, new DispatchEscort(Ship, X)), 2500);
        var offer = campaign.Stay(FleetPost, Own, X, X, 3)!;
        Assert.Equal((39, null, null), (offer.Plan!.Fuel, offer.Plan.FuelLeft, offer.Refusal));
        var closed = Campaign.Load(Scenario.From(AccessTests.World(0, new Agreement("gov-b", "gov-a"))), campaign.Save());
        At(Give(closed, Host, new SetAccess("gov-a", false)), 2501);
        Assert.Equal(OrderCodes.ForeignDestination, closed.Stay(FleetPost, Own, X, X, 3)!.Refusal);
        Assert.Equal(OrderCodes.ForeignDestination, Refusal(At(Give(closed, FleetPost, In(X, 3, X)), 2502)));
        At(Give(campaign, FleetPost, In(X, 3, X)), 2501);
        Assert.Equal((39, X), (campaign.State.Agreements.Between("gov-b", "gov-a").Owed, Sailing(campaign)!.To));
        // It ended while she lay there. She may still dock.
        At(Give(campaign, Host, new SetAccess("gov-a", false)), 9000);
        Assert.Equal(X, campaign.State.Fleet.Escorts[Ship].Station);
    }

    // What an office has heard

    /// <summary>Whoever is aboard one ship of the group sees what happens to all of them.</summary>
    [Fact]
    public void Ships_that_stay_together_see_each_other()
    {
        var file = World(1440);
        file = file with { Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { Leader = "ch-a1" } : x)], Characters = [.. file.Characters.Where(x => x.Id != "ch-a0")], Names = file.Names.Where(x => x.Key != "ch-a0").ToDictionary(x => x.Key, x => x.Value) };
        var campaign = At(Give(Start(file), FleetPost, In(B)), 1201);
        foreach (var kind in new[] { EventKind.Departed, EventKind.StayBegan }) Assert.Equal(["sh-a1", "sh-a2", "sh-a3"], campaign.Reports(Leader).Where(x => x.Kind == kind).Select(x => x.Facts.Ship));
    }

    /// <summary>Two plays differ in one order of which the leader has not heard. Until the news come, she is told the same.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void An_unheard_stay_shows_in_no_answer(int delay)
    {
        var random = new Random(delay);
        for (var trial = 0; trial < 20; trial++)
        {
            var (one, two) = (Start(World(delay)), Start(World(delay)));
            var minute = random.Next(1, 3000);
            // The leader is in A and would see them sail there.
            foreach (var campaign in new[] { one, two }) At(campaign, minute);
            Give(two, FleetPost, new StayAt(Own, B, random.GetItems([A, B, C, X], 1)[0], random.Next(1, 5)));
            At(two, minute + 1);
            Assert.NotEqual(one.State.Fleet, At(two, minute + 1).State.Fleet);
            for (var ask = minute + 1; ask <= minute + delay; ask += random.Next(1, delay / 4)) Assert.Equal(Asked(At(one, ask)), Asked(At(two, ask)));
            Assert.NotEqual(Asked(At(one, minute + delay + 1)), Asked(At(two, minute + delay + 1)));
        }

        static string Asked(Campaign campaign) => string.Join('|', new[] { A, B, C }.Select(from => $"{campaign.Stay(Leader, Own, from, B, 2)} {string.Join(' ', campaign.Stay(Leader, Own, from, B, 2)!.Ships)} "
            + string.Join(' ', campaign.Moves(Leader, Own, from)!.Ships))) + string.Join(' ', new[] { A, B, C, X }.Select(x => campaign.Preview(new Order(FleetPost, 99, Back(x)) { InstructedBy = Leader })))
            + string.Join(' ', campaign.Reports(Leader).Select(x => $"{x.Kind} {x.Facts.Ship} {x.Told}"));
    }

    /// <summary>A recall is told at once, also to a leader who has not yet heard that they sailed. Then she knows that they are at sea.</summary>
    [Fact]
    public void A_recall_before_the_news_of_the_sailing()
    {
        var campaign = At(Give(At(Start(World()), 100), FleetPost, In(C, 3, B)), 150);
        Assert.Equal(2, campaign.Stay(Leader, Own, B, C, 3)!.Ships.Count);
        At(Give(campaign, FleetPost, Back(C)), 151);
        Assert.Empty(campaign.Stay(Leader, Own, B, C, 3)!.Ships);
        Assert.Equal(2, campaign.Overview(Leader)!.AtSea);
        // The recall says when they are home, so she counts on them from then on.
        var home = Times(campaign, "sh-a4").Home;
        Assert.Empty(At(campaign, home - 2).Stay(Leader, Own, B, C, 3)!.Ships);
        Assert.Equal(2, At(campaign, home).Stay(Leader, Own, B, C, 3)!.Ships.Count);
    }

    // Meetings

    /// <summary>The stay would have kept her from a meeting in A. Called back in time she is there.</summary>
    [Fact]
    public void A_recall_can_save_a_meeting()
    {
        var file = Alone(0) with { Fixture = new([], [], [new("me-1", A.Value, 6000, "ch-a0", "ch-a1")], []) };
        Assert.Equal(Ship.Value, file.Characters.Single(x => x.Id == "ch-a1").Escort);
        var (kept, missed) = (Start(file), Start(file));
        foreach (var campaign in new[] { kept, missed }) At(Give(campaign, FleetPost, In(B, 5)), 3000);
        Assert.NotNull(kept.State.Society.Commitments["me-1"].Cause);
        At(Give(kept, FleetPost, Back(B)), 3001);
        Assert.Null(kept.State.Society.Commitments["me-1"].Cause);
        Campaign.Load(Scenario.From(file), kept.Save());
        Assert.Equal((Outcome.Kept, Outcome.Missed), (At(kept, 6001).State.Society.Commitments["me-1"].Outcome, At(missed, 6001).State.Society.Commitments["me-1"].Outcome));

        // Called back too late, it stays broken, and by the sailing.
        var late = At(Give(Start(file), FleetPost, In(B, 5)), 5000);
        At(Give(late, FleetPost, Back(B)), 5001);
        Assert.NotNull(late.State.Society.Commitments["me-1"].Cause);
    }

    // Many plays

    /// <summary>With no news on the way an offer keeps its word. Reloads, other steps of the clock and days that are cut change nothing.</summary>
    [Theory]
    [InlineData(0, 2)]
    [InlineData(0, 3650)]
    [InlineData(360, 1)]
    [InlineData(1440, 2)]
    public void Random_stays_do_what_was_offered_and_reload_the_same(int delay, int days)
    {
        var random = new Random(delay + days);
        var file = Split(World(delay), x => x is "sh-a3" or "sh-a5");
        var scenario = Scenario.From(file with { HistoryDays = days });
        var (whole, reloaded) = (Campaign.Start(scenario, 7), Campaign.Start(scenario, 7));
        var (sailed, refused, recalled) = (0, 0, 0);
        for (var round = 0; round < 200; round++)
        {
            StationId[] places = [A, B, C, A, B, C, X, Island];
            var (from, waters, length) = (random.GetItems(places, 1)[0], random.GetItems(places, 1)[0], random.Next(0, 5));
            // Mostly from where ships are, and back from where some stay.
            var mine = whole.State.Fleet.Escorts.Where(x => whole.State.Fleet.FleetOf(x.Key) == Own).Select(x => x.Value).ToList();
            if (random.Next(4) > 0 && mine.Select(x => x.Station).OfType<StationId>().ToArray() is [_, ..] ports) from = random.GetItems(ports, 1)[0];
            if (random.Next(3) == 0 && mine.Select(x => x.Voyage?.Stay?.Waters).OfType<StationId>().ToArray() is [_, ..] seas) waters = random.GetItems(seas, 1)[0];
            var command = random.Next(6) switch { 0 => (Command)new MoveFleet(Own, from, waters), < 3 => Back(waters), _ => new StayAt(Own, from, waters, length) };
            var offer = whole.Stay(FleetPost, Own, from, waters, length);
            var check = whole.Preview(new Order(FleetPost, whole.NextNumber(FleetPost), command));
            var staying = whole.State.Fleet.Escorts.Count(x => x.Value.Voyage?.Stay is { } stay && stay.Waters == waters && stay.Leaves > whole.Now.Plus(1) && stay.Leaves > stay.There && whole.State.Fleet.FleetOf(x.Key) == Own);
            foreach (var campaign in new[] { whole, reloaded })
            {
                Give(campaign, FleetPost, command, round % 2 == 0 ? Leader : null);
                if (round % 3 == 0) Give(campaign, OtherPost, new StayAt(Other, waters, from, 1 + length), Leader);
                if (round % 5 == 0) Give(campaign, OtherPost, new RecallFleet(Other, from), Leader);
            }
            var minute = whole.Now.Minutes;
            At(whole, minute + 1);
            if (delay == 0 && round % 3 != 0)
            {
                var told = whole.State.Log.OfType<OrderRefused>().LastOrDefault(x => x.Time.Minutes == minute + 1 && x.Order.Command == command)?.Code;
                Assert.Equal(check, told);
                var gone = whole.State.Log.OfType<EscortDeparted>().Where(x => x.Time.Minutes == minute + 1 && whole.State.Fleet.FleetOf(x.Escort) == Own).ToList();
                if (command is StayAt)
                {
                    Assert.Equal(offer!.Refusal, told);
                    if (told is null)
                        Assert.Equal((string.Join(' ', offer.Ships), offer.Plan!.Fuel, offer.Plan.Home, offer.Plan.FuelLeft), (string.Join(' ', gone.Select(x => x.Escort)), gone.Sum(x => x.Fuel), gone[0].Planned, Fuel(whole, from)));
                    if (told is null) sailed++;
                    else refused++;
                }
                if (command is RecallFleet)
                {
                    Assert.Equal(staying > 0, told is null);
                    if (told is null) recalled++;
                }
            }
            var next = minute + random.Next(1, 2500);
            At(whole, next);
            while (reloaded.Now.Minutes < next)
            {
                At(reloaded, Math.Min(next, reloaded.Now.Minutes + random.Next(1, 900)));
                reloaded = Campaign.Load(scenario, reloaded.Save());
            }
            Assert.Equal(whole.Checksum(), reloaded.Checksum());
            // Nobody comes home later than fuel was paid for, and no ship is lost at sea.
            Assert.All(whole.State.Fleet.Escorts.Values.Where(x => x.Voyage is not null), x => Assert.True(x.Voyage!.Arrives > whole.Now));
        }
        Assert.True(delay > 0 || sailed > 10 && refused > 15 && recalled > 3, $"{sailed} {refused} {recalled}");
    }

    // Saves

    /// <summary>One group was called back, another lies in the waters of its own port, a third sails out, and a recall and a stay wait. One of another government turned round as soon as it was there.</summary>
    internal static Campaign Busy(ScenarioV2? world = null)
    {
        var campaign = At(Give(Start(world ?? Saved()), FleetPost, In(B, 6)), 100);
        At(Give(campaign, "po-bf", new StayAt(new("fl-b"), X, new("st-b2"), 1)), 200);
        At(Give(campaign, "po-bf", new RecallFleet(new("fl-b"), new("st-b2"))), 2000);
        At(Give(Give(campaign, FleetPost, new StayAt(Own, B, B, 5)), OtherPost, new StayAt(Other, C, X, 2), Leader), 2500);
        At(Give(campaign, FleetPost, Back(B)), 2501);
        At(Give(campaign, FleetPost, new StayAt(Own, B, C, 4)), 3100);
        return Give(Give(campaign, FleetPost, Back(C)), FleetPost, new StayAt(Own, A, X, 2), Leader);
    }

    /// <summary>History is kept for a day, so that the records of ships at sea are held beyond it.</summary>
    internal static ScenarioV2 Saved()
    {
        var file = Split(World(), x => x == "sh-a3");
        return file with { HistoryDays = 1, Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a3" ? x with { Station = C.Value } : x)] };
    }

    [Theory]
    [InlineData("sh-a1", "waters", "\"st-a4\"")]
    [InlineData("sh-a1", "waters", "\"st-x\"")]
    [InlineData("sh-a1", "waters", "\"st-a3\"")]
    [InlineData("sh-a1", "waters", null)]
    [InlineData("sh-a1", "there", "1200")]
    [InlineData("sh-a1", "there", null)]
    // A stay that leaves before it arrives.
    [InlineData("sh-a1", "leaves", "1200")]
    [InlineData("sh-a1", "leaves", "2502")]
    [InlineData("sh-a1", "leaves", null)]
    [InlineData("sh-a1", "arrives", "3702")]
    [InlineData("sh-a1", "to", "\"st-a2\"")]
    [InlineData("sh-a1", "convoy", "\"cv-1\"")]
    [InlineData("sh-a4", "leaves", "8641")]
    [InlineData("sh-a4", "leaves", "7200")]
    [InlineData("sh-a4", "leaves", "999999999")]
    public void A_damaged_stay_is_refused(string ship, string field, string? value)
    {
        var file = JsonNode.Parse(Busy().Save())!;
        var voyage = file["state"]!["escorts"]!.AsArray().Single(x => (string)x!["id"]! == ship)!["voyage"]!.AsObject();
        if (value is null) Assert.True(voyage.Remove(field));
        else voyage[field] = JsonNode.Parse(value);
        Assert.Equal(SaveCodes.Invalid, Refused(file));
    }

    /// <summary>The ship and the clock agree on another end of the stay. The records of the sailing or of the recall do not.</summary>
    [Theory]
    [InlineData("sh-a1", 2000, 3200)]
    [InlineData("sh-a4", 8640, 10140)]
    public void An_end_other_than_the_recorded_one_is_refused(string ship, long leaves, long home)
    {
        var campaign = Busy();
        var file = JsonNode.Parse(campaign.Save())!;
        var voyage = file["state"]!["escorts"]!.AsArray().Single(x => (string)x!["id"]! == ship)!["voyage"]!.AsObject();
        var pending = file["state"]!["pending"]!.AsArray();
        var due = pending.Single(x => (string?)x!["escort"] == ship)!;
        var isOut = (long)due["time"]! == (long)voyage["there"]!;
        (voyage["leaves"], voyage["arrives"]) = (leaves, home);
        if (!isOut)
        {
            pending.Remove(due);
            due["time"] = home;
            var at = pending.TakeWhile(x => (long)x!["time"]! < home).Count();
            pending.Insert(at, due);
        }
        Assert.Equal(SaveCodes.Invalid, Refused(file));
    }

    /// <summary>Here the records and the clock agree with a stay that no order could have given: only the rules of a stay can tell.</summary>
    [Theory]
    [InlineData(10081, 11581, "st-a2")]
    [InlineData(10080, 11579, "st-a2")]
    [InlineData(531360, 532860, "st-a2")]
    [InlineData(2880, 4380, "st-a2")]
    [InlineData(10080, 11580, "st-a1")]
    public void A_stay_that_no_order_gives_is_refused(long leaves, long home, string to)
    {
        var file = JsonNode.Parse(Busy().Save())!;
        var state = file["state"]!;
        Assert.Equal(SaveCodes.Invalid, Refused(Changed()));

        JsonNode Changed()
        {
            foreach (var ship in state["escorts"]!.AsArray().Where(x => (string)x!["id"]! is "sh-a4" or "sh-a5"))
                (ship!["voyage"]!["leaves"], ship["voyage"]!["arrives"], ship["voyage"]!["to"]) = (leaves, home, to);
            var records = new[] { "events", "passages" }.SelectMany(x => state[x]!.AsArray()).Where(x => x!["facts"]!["given"] is { } given && (long)given == 2501 && (string?)x["facts"]!["waters"] == "st-a3").ToList();
            Assert.Equal(4, records.Count);
            foreach (var record in records) (record!["facts"]!["until"], record["facts"]!["planned"], record["facts"]!["to"]) = (leaves, home, to);
            if (leaves > 4002) return file;
            var pending = state["pending"]!.AsArray();
            foreach (var due in pending.Where(x => (string?)x!["escort"] is "sh-a4" or "sh-a5").ToList())
            {
                pending.Remove(due);
                due!["time"] = home;
                pending.Insert(pending.TakeWhile(x => ((long)x!["time"]!, (long)x["phase"]!).CompareTo((home, 10)) <= 0).Count(), due);
            }
            return file;
        }
    }

    /// <summary>The same distance and other waters. Only the record of the sailing tells.</summary>
    [Fact]
    public void Other_waters_than_the_recorded_ones_are_refused()
    {
        var scenario = Scenario.From(MoveTests.World(360, new Route(A.Value, Island.Value, 240)) with { StayKnots = 1 });
        var campaign = Campaign.Start(scenario, 7);
        var file = JsonNode.Parse(At(Give(campaign, FleetPost, In(B)), 1).Save())!;
        Campaign.Load(scenario, Sealed(file));
        foreach (var ship in file["state"]!["escorts"]!.AsArray().Where(x => x!["voyage"] is not null)) ship!["voyage"]!["waters"] = Island.Value;
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Sealed(file))).Message);
    }

    private static byte[] Sealed(JsonNode file)
    {
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        return Encoding.UTF8.GetBytes(file.ToJsonString());
    }

    private static string? Refused(JsonNode file) => Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(Saved()), Sealed(file))).Message;

    /// <summary>The end is always the midnight after the last whole day, whatever the minute she came.</summary>
    [Theory]
    [InlineData(0, 1, 2880)]
    [InlineData(1439, 1, 2880)]
    [InlineData(1440, 1, 4320)]
    [InlineData(2201, 3, 7200)]
    public void The_last_day_ends_at_midnight(long there, int days, long end)
    {
        Assert.Equal(end, Stay.EndOf(new(there), days).Minutes);
        Assert.Equal(days, new Stay(B, new(there), new(end)).Days);
    }
}
