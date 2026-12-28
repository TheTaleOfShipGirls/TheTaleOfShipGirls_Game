using Maritime.Simulation;
using Maritime.Simulation.Operations;
using Maritime.Simulation.World;
using Xunit;

namespace Maritime.Tests;

public class CampaignTests
{
    private static readonly StationId Driftbank = new("Driftbank"), Lantern = new("Lantern Bay");
    private static readonly EscortId Kestrel = new("Kestrel");
    private static readonly DispatchEscort Sail = new(Kestrel, Lantern);

    internal static Scenario Harbor() => new(1, ["Driftbank", "Lantern Bay", "Spindle"],
        [new("Driftbank", "Lantern Bay", 120), new("Lantern Bay", "Driftbank", 120)],
        [new("Kestrel", "Driftbank", 20), new("Heron", "Driftbank", 17)]);

    private static Campaign New() => Campaign.Start(Harbor(), 7);
    private static EscortView Escort(Campaign campaign) => campaign.View().Escorts.Single(e => e.Id == Kestrel);

    [Fact]
    public void A_120_mile_trip_at_20_knots_takes_exactly_360_minutes()
    {
        var campaign = New();
        Assert.True(campaign.Submit(new("player", 1, Sail)).IsQueued);
        Assert.Equal(Driftbank, Escort(campaign).Station);
        campaign.AdvanceTo(new(1));
        Assert.Equal(new VoyageView(Driftbank, Lantern, new(1), new(361)), Escort(campaign).Voyage);
        campaign.AdvanceTo(new(360));
        Assert.Null(Escort(campaign).Station);
        campaign.AdvanceTo(new(361));
        Assert.Equal(new EscortView(Kestrel, Lantern, null), Escort(campaign));
        Assert.Equal([new OrderCarriedOut(new(1), new("player", 1, Sail)), new EscortArrived(new(361), Kestrel, Lantern)],
            campaign.View().Log);
    }

    [Theory]
    [InlineData(120, 20, 360)]
    [InlineData(1, 60, 1)]
    [InlineData(1, 61, 1)]
    [InlineData(100, 17, 353)]
    [InlineData(int.MaxValue, 1, int.MaxValue * 60L)]
    [InlineData(1, int.MaxValue, 1)]
    public void Travel_time_rounds_up_to_a_whole_minute(int miles, int knots, long minutes) =>
        Assert.Equal(minutes, Fleet.TravelMinutes(miles, knots));

    [Fact]
    public void A_repeated_order_sails_once()
    {
        var campaign = New();
        var order = new Order("player", 1, Sail);
        campaign.Submit(order);
        Assert.Equal(OrderCodes.Duplicate, campaign.Submit(order).Rejection);
        campaign.AdvanceTo(new(500));
        Assert.Equal(OrderCodes.Duplicate, campaign.Submit(order).Rejection);
        campaign.AdvanceTo(new(1000));
        Assert.Single(campaign.View().Log.OfType<OrderCarriedOut>());
    }

    [Fact]
    public void Order_numbers_must_follow_on()
    {
        var campaign = New();
        Assert.Equal(OrderCodes.Gap, campaign.Submit(new("player", 2, Sail)).Rejection);
        campaign.Submit(new("player", 1, Sail));
        Assert.Equal(OrderCodes.Conflict, campaign.Submit(new("player", 1, new DispatchEscort(Kestrel, Driftbank))).Rejection);
        campaign.Submit(new("player", 2, Sail));
        Assert.Equal(OrderCodes.Stale, campaign.Submit(new("player", 1, Sail)).Rejection);
        Assert.Equal(OrderCodes.Issuer, campaign.Submit(new(" ", 1, Sail)).Rejection);
        Assert.True(campaign.Submit(new("rival", 1, Sail)).IsQueued);
        Assert.Equal(3, campaign.View().Pending.Count);
    }

    [Theory]
    [InlineData("Ghost", "Lantern Bay", OrderCodes.UnknownEscort)]
    [InlineData("Kestrel", "Nowhere", OrderCodes.UnknownStation)]
    [InlineData("Kestrel", "Driftbank", OrderCodes.AlreadyThere)]
    [InlineData("Kestrel", "Spindle", OrderCodes.NoRoute)]
    public void An_impossible_order_is_refused_with_a_reason_and_moves_nothing(string escort, string station, string code)
    {
        var campaign = New();
        var command = new DispatchEscort(new(escort), new(station));
        Assert.Equal(code, campaign.Preview(command));
        var before = campaign.View().Escorts;
        campaign.Submit(new("player", 1, command));
        campaign.AdvanceTo(new(1));
        Assert.Equal(before, campaign.View().Escorts);
        Assert.Equal(new OrderRefused(new(1), new("player", 1, command), code), Assert.Single(campaign.View().Log));
    }

    [Fact]
    public void The_order_given_first_gets_the_escort_whatever_the_issuers_are_called()
    {
        var campaign = New();
        campaign.Submit(new("rival", 1, Sail));
        campaign.Submit(new("player", 1, Sail));
        campaign.AdvanceTo(new(1));
        Assert.Collection(campaign.View().Log,
            first => Assert.Equal("rival", Assert.IsType<OrderCarriedOut>(first).Order.Issuer),
            second => Assert.Equal((OrderCodes.UnderWay, "player"),
                (Assert.IsType<OrderRefused>(second).Code, ((OrderRefused)second).Order.Issuer)));
    }

    [Fact]
    public void An_arrival_happens_before_an_order_in_the_same_minute()
    {
        var campaign = New();
        campaign.Submit(new("player", 1, Sail));
        campaign.AdvanceTo(new(360));
        campaign.Submit(new("player", 2, new DispatchEscort(Kestrel, Driftbank)));
        campaign.AdvanceTo(new(361));
        Assert.Equal(Driftbank, Escort(campaign).Voyage?.To);
    }

    [Fact]
    public void Any_division_of_time_gives_the_same_campaign()
    {
        var random = new Random(3);
        for (var trial = 0; trial < 200; trial++)
        {
            Campaign whole = New(), pieces = New();
            long minute = 0;
            for (var number = 1; number <= 12; number++)
            {
                var command = new DispatchEscort(new(random.Next(2) == 0 ? "Kestrel" : "Heron"),
                    random.Next(2) == 0 ? Lantern : Driftbank);
                whole.Submit(new("player", number, command));
                pieces.Submit(new("player", number, command));
                var target = minute + random.Next(0, 500);
                whole.AdvanceTo(new(target));
                while (minute < target) pieces.AdvanceTo(new(minute = Math.Min(target, minute + random.Next(1, 90))));
                Assert.Equal(whole.Checksum(), pieces.Checksum());
            }
            Assert.Contains(whole.View().Log, entry => entry is EscortArrived);
        }
    }

    [Fact]
    public void The_order_of_entries_in_a_scenario_does_not_matter()
    {
        var plain = Harbor();
        var shuffled = plain with
        {
            Stations = [.. plain.Stations.Reverse()],
            Routes = [.. plain.Routes.Reverse()],
            Escorts = [.. plain.Escorts.Reverse()]
        };
        Assert.Equal(Campaign.Start(plain, 7).Checksum(), Campaign.Start(shuffled, 7).Checksum());
    }

    [Fact]
    public void The_checksum_notices_any_difference()
    {
        var plain = New().Checksum();
        Assert.NotEqual(plain, Campaign.Start(Harbor(), 8).Checksum());
        Assert.NotEqual(plain, Campaign.Start(Harbor() with { Routes = [new("Driftbank", "Lantern Bay", 121)] }, 7).Checksum());
        var ordered = New();
        ordered.Submit(new("player", 1, Sail));
        Assert.NotEqual(plain, ordered.Checksum());
        var later = New();
        later.AdvanceTo(new(1));
        Assert.NotEqual(plain, later.Checksum());
    }

    [Fact]
    public void The_checksum_covers_every_part_of_the_state()
    {
        var campaign = New();
        campaign.Submit(new("player", 1, Sail));
        campaign.AdvanceTo(new(10));
        var state = campaign.State;
        var map = new WorldMap(Harbor());
        var convoy = VoyageTests.AtSea().State;
        var parts = new Dictionary<string, CampaignState>
        {
            ["unchanged"] = state,
            ["stream position"] = state with { Random = state.Random.Draw("dice", 6).Next },
            ["pending event"] = state with { Schedule = state.Schedule.Take(SimTime.Limit)!.Value.Remaining },
            ["voyage time"] = state with { Fleet = Fleet.From(Harbor()).Depart(map, [Kestrel], Lantern, new(2)).Next },
            ["location"] = state with { Fleet = Fleet.From(Harbor()) },
            ["last orders"] = state with { LastOrders = state.LastOrders.Clear() },
            ["log"] = state with { Log = state.Log.Clear() },
            ["waiting orders"] = state with { Waiting = [new("player", 1, Sail)] },
            ["fuel"] = state with { Stores = convoy.Stores },
            ["convoys"] = state with { Convoys = convoy.Convoys },
            ["priorities"] = state with { Priorities = state.Priorities.Add("fl-a", 1) },
            ["disruptions"] = state with { Disruptions = state.Disruptions.Add("di-1") }
        };
        var checksums = parts.Values.Select(part => StateCodec.Checksum(StateCodec.Encode("", part)));
        Assert.Equal(parts.Count, checksums.Distinct().Count());
    }

    [Fact]
    public void A_preview_agrees_with_what_the_order_will_do()
    {
        // Arrival is at minute 361 and comes before that minute's orders.
        var home = new DispatchEscort(Kestrel, Driftbank);
        var campaign = New();
        campaign.Submit(new("player", 1, Sail));
        for (var minute = 357; minute <= 362; minute++)
        {
            campaign.AdvanceTo(new(minute));
            var before = campaign.Checksum();
            var preview = campaign.Preview(home);
            Assert.Equal(before, campaign.Checksum());
            var trial = Campaign.Load(Harbor(), campaign.Save());
            trial.Submit(new("player", 2, home));
            trial.AdvanceTo(new(minute + 1));
            Assert.Equal(preview, (trial.View().Log[^1] as OrderRefused)?.Code);
            Assert.Equal(minute >= 360, preview is null);
        }
    }

    private sealed record Unsupported : Command;

    [Fact]
    public void A_missing_or_unknown_command_is_refused_and_changes_nothing()
    {
        var campaign = New();
        var before = campaign.Checksum();
        foreach (var command in new Command?[] { null, new Unsupported() })
        {
            Assert.Equal(OrderCodes.Command, campaign.Submit(new("player", 1, command!)).Rejection);
            Assert.Equal(OrderCodes.Command, campaign.Preview(command!));
        }
        Assert.Equal(before, campaign.Checksum());
        Assert.True(campaign.Submit(new("player", 1, Sail)).IsQueued);
    }

    [Fact]
    public void Issuer_names_that_cannot_be_saved_are_refused() =>
        Assert.Equal(OrderCodes.Issuer, New().Submit(new("\ud800", 1, Sail)).Rejection);

    [Fact]
    public void Time_cannot_run_backwards_or_past_the_limit()
    {
        var campaign = New();
        campaign.AdvanceTo(new(10));
        Assert.Throws<ArgumentOutOfRangeException>(() => campaign.AdvanceTo(new(9)));
        Assert.Throws<ArgumentOutOfRangeException>(() => campaign.AdvanceTo(SimTime.Limit.Plus(1)));
        Assert.Equal(new(10), campaign.Now);
    }

    [Fact]
    public void An_invalid_scenario_cannot_start() =>
        Assert.Equal("DISTANCE", Assert.Throws<InvalidDataException>(
            () => Campaign.Start(Harbor() with { Routes = [new("Driftbank", "Lantern Bay", 0)] }, 7)).Message);

    [Fact]
    public void A_view_is_a_snapshot()
    {
        var campaign = New();
        var view = campaign.View();
        campaign.Submit(new("player", 1, Sail));
        campaign.AdvanceTo(new(400));
        Assert.Equal((new SimTime(0), 0, 0), (view.Now, view.Log.Count, view.Pending.Count));
    }

    [Fact]
    public void Minutes_read_as_a_day_and_time() => Assert.Equal("Day 2 01:05", new SimTime(1505).ToString());
}
