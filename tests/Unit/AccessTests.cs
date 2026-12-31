using System.Text;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>Warships at the stations of another government. The examples are M7 to M10 of docs/plans/fleet-moves.md, with 480 miles between the yards.</summary>
public class AccessTests
{
    private const string Leader = "leader:gov-a", Host = "leader:gov-b", FleetPost = "po-af", HostYard = "po-b1", HostFleet = "po-bf", Third = "leader:gov-c";
    private const long Day = SimTime.MinutesPerDay;
    private static readonly StationId A = new("st-a1"), B = new("st-a2"), X = new("st-b1"), Y = new("st-b2"), C = new("st-c1");
    private static readonly FleetId Own = new("fl-a");
    private static readonly EscortId Ship = new("sh-a1");

    internal static ScenarioV2 World(int delay = 360, params Agreement[] agreements) =>
        CargoTests.Sample(delay) with { Fixture = null, Agreements = agreements.Length == 0 ? null : agreements };

    private static readonly Agreement Ours = new("gov-b", "gov-a"), Theirs = new("gov-b", "gov-c");

    private static Campaign Start(ScenarioV2 file, ulong seed = 7) => Campaign.Start(Scenario.From(file), seed);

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

    private static DispatchEscort Send(StationId to, string ship = "sh-a1") => new(new(ship), to);
    private static string? Refusal(Campaign campaign) => campaign.State.Log.OfType<OrderRefused>().LastOrDefault()?.Code;
    private static string? Asked(Campaign campaign, Command command, string office = FleetPost) => campaign.Preview(new Order(office, campaign.NextNumber(office), command));
    private static long Fuel(Campaign campaign, StationId station) => campaign.State.Stores.Stations[station].Stock["fuel"];
    private static AccessReading Between(Campaign campaign, string office, string other) => campaign.Access(office).Single(x => x.Government == other);
    private static string? OfferTo(Campaign campaign, StationId to, StationId? from = null) => campaign.Moves(FleetPost, Own, from ?? A)!.Offers.Single(x => x.To == to).Refusal;

    // The worked examples

    [Fact]
    public void M7_without_an_agreement_she_may_not_go()
    {
        var campaign = Start(World());
        Assert.Equal((OrderCodes.ForeignDestination, OrderCodes.ForeignDestination), (Asked(campaign, Send(X)), OfferTo(campaign, X)));
        At(Give(campaign, FleetPost, Send(X)), 1);
        Assert.Equal(OrderCodes.ForeignDestination, Refusal(campaign));
        Assert.Equal([new("gov-b", false, false, 0, 0), new("gov-c", false, false, 0, 0)], campaign.Access(Leader));
        Assert.Empty(campaign.Access(FleetPost));
        Assert.Empty(campaign.Access("nobody"));
    }

    [Fact]
    public void M8_with_one_she_goes_there_and_comes_home_on_their_fuel()
    {
        var campaign = Start(World());
        At(Give(campaign, Host, new SetAccess("gov-a", true)), 400);
        Assert.Equal(new("gov-b", true, false, 0, 0), Between(campaign, Leader, "gov-b"));
        Assert.Equal(new("gov-a", false, true, 0, 0), Between(campaign, Host, "gov-a"));

        At(Give(campaign, FleetPost, Send(X)), 401);
        Assert.Equal(2801, campaign.State.Fleet.Escorts[Ship].Voyage!.Arrives.Minutes);
        At(campaign, 2801);
        Assert.Equal(X, campaign.State.Fleet.Escorts[Ship].Station);
        // Her own government gave the fuel for the way there.
        Assert.Equal(0, campaign.State.Agreements.Between("gov-b", "gov-a").Owed);

        var (before, home) = (Fuel(campaign, X), Fuel(campaign, A));
        At(Give(campaign, FleetPost, Send(A)), 2802);
        Assert.Equal((before - 24, home), (Fuel(campaign, X), Fuel(campaign, A)));
        Assert.Equal(24, campaign.State.Agreements.Between("gov-b", "gov-a").Owed);

        // The host's leader stands in that port and sees it. Ours counts it from the news.
        Assert.Equal((0, 24), (Between(campaign, Leader, "gov-b").WeOwe, Between(campaign, Host, "gov-a").TheyOwe));
        At(campaign, 2802 + 360);
        Assert.Equal((24, 0), (Between(campaign, Leader, "gov-b").WeOwe, Between(campaign, Leader, "gov-b").TheyOwe));
        Assert.Equal((0, 24), (Between(campaign, Host, "gov-a").WeOwe, Between(campaign, Host, "gov-a").TheyOwe));
        Assert.Equal(new("gov-b", false, false, 0, 0), Between(campaign, Third, "gov-b"));
        Assert.Equal(A, At(campaign, 5202).State.Fleet.Escorts[Ship].Station);
    }

    [Fact]
    public void M9_whoever_is_under_way_when_it_ends_lands_and_comes_home()
    {
        var campaign = Start(World(360, Ours));
        At(Give(campaign, FleetPost, Send(X)), 1000);
        At(Give(campaign, Host, new SetAccess("gov-a", false)), 2401);
        Assert.Equal(X, campaign.State.Fleet.Escorts[Ship].Station);

        // Not even to another station of theirs, and nobody else to this one.
        Assert.Equal((OrderCodes.ForeignDestination, OrderCodes.ForeignDestination, null), (Asked(campaign, Send(Y)), Asked(campaign, Send(X, "sh-a2")), Asked(campaign, Send(A))));
        At(Give(Give(campaign, FleetPost, Send(X, "sh-a2")), FleetPost, Send(A)), 2402);
        Assert.Equal(OrderCodes.ForeignDestination, Refusal(campaign));
        Assert.Equal((A, 24), (campaign.State.Fleet.Escorts[Ship].Voyage!.To, campaign.State.Agreements.Between("gov-b", "gov-a").Owed));
    }

    [Fact]
    public void M10_until_the_news_come_everyone_at_home_counts_on_it()
    {
        var campaign = Start(World(360, Ours));
        At(Give(At(campaign, 999), Host, new SetAccess("gov-a", false)), 1000);
        Assert.False(Between(campaign, Host, "gov-a").AdmitsTheirs);
        foreach (var minute in new long[] { 1000, 1100, 1359 })
        {
            At(campaign, minute);
            Assert.Equal((true, null, null), (Between(campaign, Leader, "gov-b").AdmitsOurs, Asked(campaign, Send(X)), OfferTo(campaign, X)));
        }
        // The order itself finds out before the news do.
        Give(campaign, FleetPost, Send(X), Leader);
        At(campaign, 1360);
        Assert.Equal(OrderCodes.ForeignDestination, Refusal(campaign));
        Assert.Equal((false, OrderCodes.ForeignDestination, OrderCodes.ForeignDestination), (Between(campaign, Leader, "gov-b").AdmitsOurs, Asked(campaign, Send(X)), OfferTo(campaign, X)));
        var told = Assert.Single(campaign.Reports(Leader), x => x.Kind == EventKind.AccessEnded);
        Assert.Equal((1000, 1360, "gov-a", Host), (told.Time.Minutes, told.Told.Minutes, told.Facts.Subject, told.Facts.Office));
        Assert.DoesNotContain(campaign.Reports(Third), x => x.Kind == EventKind.AccessEnded);
    }

    /// <summary>Two changes are on the way at once. Each has to be taken back in its turn.</summary>
    [Fact]
    public void Ended_and_granted_again_within_the_delay()
    {
        var campaign = Start(World(360, Ours));
        At(Give(At(campaign, 999), Host, new SetAccess("gov-a", false)), 1100);
        At(Give(campaign, Host, new SetAccess("gov-a", true)), 1200);
        Assert.True(Between(campaign, Leader, "gov-b").AdmitsOurs);
        Assert.False(Between(At(campaign, 1400), Leader, "gov-b").AdmitsOurs);
        Assert.True(Between(At(campaign, 1461), Leader, "gov-b").AdmitsOurs);
    }

    // The order

    public static TheoryData<string, SetAccess, string> Refusals => new()
    {
        { OrderCodes.UnknownGovernment, new("gov-x", true), Leader }, { OrderCodes.OwnGovernment, new("gov-a", true), Leader }, { OrderCodes.OwnGovernment, new("gov-a", false), Leader },
        { OrderCodes.NotAuthorized, new("gov-b", true), FleetPost }, { OrderCodes.NotAuthorized, new("gov-b", true), "po-a1" }, { OrderCodes.NotAuthorized, new("gov-b", true), "ch-a0" }
    };

    [Theory]
    [MemberData(nameof(Refusals))]
    public void Every_refusal_comes_in_the_check_and_in_the_order(string code, SetAccess access, string office)
    {
        var campaign = Start(World());
        Assert.Equal((code, code), (Asked(campaign, access, office), campaign.Preview(access, office)));
        At(Give(campaign, office, access), 1);
        Assert.Equal(code, Refusal(campaign));
        Assert.Empty(campaign.State.Agreements.All);
    }

    [Fact]
    public void An_order_that_changes_nothing_is_no_news()
    {
        var campaign = Start(World(360, Ours));
        Give(Give(campaign, Host, new SetAccess("gov-a", true)), Host, new SetAccess("gov-c", false));
        At(campaign, 1000);
        Assert.Equal(2, campaign.State.Log.OfType<OrderCarriedOut>().Count());
        Assert.DoesNotContain(campaign.State.Events.All, x => x.Kind is EventKind.AccessGranted or EventKind.AccessEnded);
    }

    /// <summary>Two orders about one government exclude each other, and two about different ones do not.</summary>
    [Fact]
    public void The_newer_order_about_a_government_counts()
    {
        var campaign = Start(World());
        Give(Give(Give(campaign, Host, new SetAccess("gov-a", true)), Host, new SetAccess("gov-c", true)), Host, new SetAccess("gov-a", false));
        At(campaign, 1);
        Assert.Equal(["gov-b gov-c"], campaign.State.Agreements.All.Keys);
        Assert.Single(campaign.State.Log.OfType<OrderReplaced>());
    }

    // What a port tells

    [Fact]
    public void Both_leaders_read_of_her_and_only_the_host_what_is_left()
    {
        var campaign = At(Give(Start(World(360, Ours)), FleetPost, Send(X)), 2500);
        At(Give(campaign, FleetPost, Send(A)), 6000);
        Report Sailed(string office) => campaign.Reports(office).Last(x => x.Kind == EventKind.Departed);
        var (guest, host, desk) = (Sailed(Leader), Sailed(Host), Sailed(HostYard));
        Assert.Equal(("st-b1", 24L, null), (guest.Facts.From, guest.Facts.Fuel, guest.Facts.FuelLeft));
        Assert.Equal(("st-b1", 24L, true), (host.Facts.From, host.Facts.Fuel, host.Facts.FuelLeft > 0));
        Assert.Equal((null, null), (desk.Facts.Fuel, desk.Facts.FuelLeft));
        Assert.Contains(campaign.Reports(Host), x => x.Kind == EventKind.Arrived && x.Facts.Station == "st-b1");
        // The port hears that she comes, and nothing of the port that she left. Its leader hears when she is there.
        Assert.Contains(campaign.Reports(HostYard), x => x.Kind == EventKind.Departed && x.Facts is { From: "st-a1", FuelLeft: null });
        Assert.DoesNotContain(campaign.Reports(Host), x => x.Kind == EventKind.Departed && x.Facts.From == "st-a1");
    }

    /// <summary>The order can still be refused. That is an answer the port gives.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    public void A_port_abroad_does_not_say_that_its_fuel_is_short(int delay)
    {
        var campaign = At(Give(Start(World(delay, Ours)), FleetPost, Send(X)), 2500);
        At(Give(campaign, HostYard, new SetReserve(X, "fuel", Fuel(campaign, X) - 23)), 2501);
        var offer = campaign.Moves(FleetPost, Own, X)!.Offers.Single(x => x.To == A);
        Assert.Equal((null, 24, null), (offer.Refusal, offer.Way!.Fuel, offer.Way.FuelLeft));
        Assert.Null(Asked(campaign, Send(A)));
        At(Give(campaign, FleetPost, Send(A)), 2502);
        Assert.Equal((OrderCodes.FuelReserve, 0), (Refusal(campaign), campaign.State.Agreements.Between("gov-b", "gov-a").Owed));

        // One tonne more, and she sails.
        At(Give(campaign, HostYard, new SetReserve(X, "fuel", Fuel(campaign, X) - 24)), 2503);
        At(Give(campaign, FleetPost, Send(A)), 2504);
        Assert.Equal(24, campaign.State.Agreements.Between("gov-b", "gov-a").Owed);
    }

    /// <summary>Two plays differ only in the fuel and the reserve of the host. Nothing that our offices may ask shows it, with and without a delay.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(360)]
    public void No_answer_tells_what_a_foreign_port_has(int delay)
    {
        var (rich, poor) = (Start(World(delay, Ours)), Start(World(delay, Ours)));
        foreach (var campaign in new[] { rich, poor }) At(Give(campaign, FleetPost, new MoveFleet(Own, A, X)), 1);
        Give(poor, HostYard, new SetReserve(X, "fuel", Fuel(poor, X)));
        for (var minute = 2L; minute < 6 * Day; minute += 611)
            Assert.Equal(All(At(rich, minute)), All(At(poor, minute)));

        static string All(Campaign campaign)
        {
            var text = new StringBuilder();
            foreach (var office in new[] { Leader, FleetPost })
            {
                foreach (var from in new[] { A, B, X, Y })
                    if (campaign.Moves(office, Own, from) is { } moves) text.AppendJoin(' ', moves.Ships).AppendJoin(' ', moves.Offers.Select(x => $"{x.To} {x.Refusal} {x.Way?.Fuel} {x.Way?.FuelLeft}"));
                foreach (var to in new[] { A, B, X, Y })
                {
                    var order = new Order(FleetPost, 99, Send(to)) { InstructedBy = office == Leader ? Leader : null };
                    text.Append(campaign.Preview(order)).AppendJoin(' ', campaign.Forecast(order));
                }
                text.AppendJoin(' ', campaign.Access(office)).AppendJoin(' ', campaign.Reports(office));
            }
            return text.ToString();
        }
    }

    // Who comes first

    /// <summary>The port has fuel for one ship only. Its own fleet takes it, whatever the names, and among guests a draw decides.</summary>
    [Fact]
    public void Those_at_home_take_scarce_fuel_first_and_guests_draw_for_it()
    {
        var winners = new HashSet<string>();
        for (ulong seed = 0; seed < 20; seed++)
        {
            var campaign = Start(Visited(), seed);
            At(Give(campaign, HostYard, new SetReserve(X, "fuel", Fuel(campaign, X) - 24)), 2501);
            Give(Give(campaign, FleetPost, Send(A)), "po-cf", Send(C, "sh-c1"));
            At(campaign, 2502);
            Assert.Equal(["po-af", "po-cf"], Assert.Single(campaign.State.Log.OfType<LotsDrawn>()).Offices.Order());
            winners.Add(campaign.State.Fleet.Escorts[Ship].Voyage is null ? "po-cf" : "po-af");
            Assert.Equal(24, campaign.State.Agreements.All.Values.Sum(x => x.Owed));
        }
        Assert.Equal(["po-af", "po-cf"], winners.Order());

        // The name of the guest's government comes before the host's, and she still has to wait.
        var full = Start(Visited());
        At(Give(full, HostYard, new SetReserve(X, "fuel", Fuel(full, X) - 24)), 2501);
        Give(Give(full, FleetPost, Send(A)), HostFleet, Send(Y, "sh-b1"));
        At(full, 2502);
        Assert.Equal((OrderCodes.FuelReserve, null), (Refusal(full), full.State.Fleet.Escorts[Ship].Voyage));
        Assert.NotNull(full.State.Fleet.Escorts[new("sh-b1")].Voyage);

        static ScenarioV2 Visited() => World(0, Ours, Theirs);
        static Campaign Start(ScenarioV2 file, ulong seed = 7)
        {
            var campaign = AccessTests.Start(file, seed);
            Give(Give(campaign, FleetPost, Send(X)), "po-cf", Send(X, "sh-c1"));
            return At(campaign, 2500);
        }
    }

    private static ScenarioV2 Keeping(long? ofClass, long? own = null) => Keeping(World(0, Ours, Theirs), ofClass, own);

    internal static ScenarioV2 Keeping(ScenarioV2 file, long? ofClass, long? own) => file with
    {
        Economy = file.Economy! with
        {
            Plan = file.Economy.Plan with { Classes = [.. file.Economy.Plan.Classes.Select(x => x with { FuelForOwnFleets = ofClass })] },
            Stations = [.. file.Economy.Stations.Select(x => x.Id == X.Value ? x with { FuelForOwnFleets = own } : x)]
        }
    };

    /// <summary>A ship of ours and one of a third government lie in the port abroad. Its reserve is 0.</summary>
    private static Campaign Visit(ScenarioV2 file, ulong seed = 7)
    {
        var campaign = Start(file, seed);
        Give(Give(campaign, FleetPost, Send(X)), "po-cf", Send(X, "sh-c1"));
        return At(Give(campaign, HostYard, new SetReserve(X, "fuel", 0)), 2500);
    }

    [Theory]
    [InlineData(23, false)]
    [InlineData(24, true)]
    public void M16_and_M17_a_guest_takes_only_what_lies_above_the_mark(long above, bool sails)
    {
        // Stocks do not depend on the mark, so a first play says what the port will have.
        var stock = Fuel(Visit(Keeping(null)), X);
        foreach (var file in new[] { Keeping(stock - above), Keeping(0, stock - above), Keeping(stock, stock - above) })
        {
            var campaign = Visit(file);
            Assert.Null(Asked(campaign, Send(A)));
            Give(campaign, FleetPost, Send(A));
            At(campaign, 2501);
            Assert.Equal((sails ? null : OrderCodes.FuelReserve, sails), (Refusal(campaign), campaign.State.Fleet.Escorts[Ship].Voyage is not null));

            // The next guest finds nothing above the mark, and the port's own fleet still sails.
            At(Give(Give(campaign, "po-cf", Send(C, "sh-c1")), HostFleet, Send(Y, "sh-b1")), 2502);
            Assert.Equal(OrderCodes.FuelReserve, Refusal(campaign));
            Assert.Null(campaign.State.Fleet.Escorts[new("sh-c1")].Voyage);
            Assert.NotNull(campaign.State.Fleet.Escorts[new("sh-b1")].Voyage);
        }
    }

    [Fact]
    public void The_higher_of_reserve_and_mark_holds_for_a_guest()
    {
        var stock = Fuel(Visit(Keeping(null)), X);
        foreach (var (mark, reserve, code) in new (long, long, string?)[]
            { (stock - 24, stock - 24, null), (stock - 24, stock - 23, OrderCodes.FuelReserve), (stock - 23, stock - 24, OrderCodes.FuelReserve), (stock + 500, 0, OrderCodes.FuelReserve) })
        {
            var campaign = At(Give(Visit(Keeping(mark)), HostYard, new SetReserve(X, "fuel", reserve)), 2501);
            At(Give(campaign, FleetPost, Send(A)), 2502);
            Assert.Equal(code, Refusal(campaign));
        }
    }

    /// <summary>There is plenty above the reserve, but only one of the two guests fits above the mark. Where both fit nobody draws.</summary>
    [Theory]
    [InlineData(24, true)]
    [InlineData(48, false)]
    public void Guests_draw_for_what_lies_above_the_mark(long above, bool draws)
    {
        var stock = Fuel(Visit(Keeping(null)), X);
        var winners = new HashSet<string>();
        for (ulong seed = 0; seed < 20; seed++)
        {
            var campaign = Visit(Keeping(stock - above), seed);
            At(Give(Give(campaign, FleetPost, Send(A)), "po-cf", Send(C, "sh-c1")), 2501);
            Assert.Equal(draws ? 1 : 0, campaign.State.Log.OfType<LotsDrawn>().Count());
            Assert.Equal(draws ? 24 : 48, campaign.State.Agreements.All.Values.Sum(x => x.Owed));
            if (draws) winners.Add(campaign.State.Fleet.Escorts[Ship].Voyage is null ? "po-cf" : "po-af");
        }
        Assert.Equal(draws ? ["po-af", "po-cf"] : [], winners.Order());
    }

    /// <summary>The port has plenty for its own two fleets, so they do not draw because of a guest whom the mark refuses.</summary>
    [Fact]
    public void A_guest_who_meets_the_mark_makes_nobody_else_draw()
    {
        var file = World(0, Ours, Theirs);
        file = file with
        {
            Fleets = [.. file.Fleets, new("fl-e", "gov-b")],
            Posts = [.. file.Posts, new("po-be", Post.FleetKind, "fl-e", null)],
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-b2" ? x with { Fleet = "fl-e" } : x)]
        };
        var campaign = Visit(Keeping(file, Fuel(Visit(file), X) - 30, null));
        Give(Give(campaign, HostFleet, Send(Y, "sh-b1")), "po-be", Send(Y, "sh-b2"), Host);
        At(Give(campaign, FleetPost, Send(A)), 2501);
        Assert.Equal(OrderCodes.FuelReserve, Refusal(campaign));
        Assert.All(new[] { "sh-b1", "sh-b2" }, x => Assert.NotNull(campaign.State.Fleet.Escorts[new(x)].Voyage));
        Assert.Empty(campaign.State.Log.OfType<LotsDrawn>());
    }

    [Theory]
    [InlineData("70", null)]
    [InlineData("null", null)]
    [InlineData("1.5", "INVALID_JSON")]
    [InlineData("\"70\"", "INVALID_JSON")]
    public void The_mark_is_read_from_a_file(string value, string? code)
    {
        var node = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/supply.json")))!["economy"]!;
        var root = node.Root;
        node["plan"]!["classes"]![0]!["fuelForOwnFleets"] = JsonNode.Parse(value);
        node["stations"]![0]!["fuelForOwnFleets"] = JsonNode.Parse(value);
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(root.ToJsonString()));
        if (code is not null)
        {
            Assert.Equal(code, Assert.Throws<InvalidDataException>(() => new JsonScenarioSource(allowFixture: true).Load(stream)).Message);
            return;
        }
        var economy = new JsonScenarioSource(allowFixture: true).Load(stream).Details!.Economy!;
        Assert.Equal((value == "null" ? null : 70L, value == "null" ? null : 70L), (economy.Plan.Classes[0].FuelForOwnFleets, economy.Stations[0].FuelForOwnFleets));
    }

    /// <summary>The mark binds no fleet at home, and a guest who is refused learns no more than without it: the offers and the check are the same.</summary>
    [Fact]
    public void The_mark_is_seen_by_nobody()
    {
        var stock = Fuel(Visit(Keeping(null)), X);
        var (free, kept) = (Visit(Keeping(null)), Visit(Keeping(stock)));
        Assert.Equal(Offers(free, FleetPost, Own, X), Offers(kept, FleetPost, Own, X));
        Assert.Equal(Offers(free, HostFleet, new("fl-b"), X), Offers(kept, HostFleet, new("fl-b"), X));
        Assert.Equal(free.Stay(FleetPost, Own, X, X, 2)!.Refusal, kept.Stay(FleetPost, Own, X, X, 2)!.Refusal);
        At(Give(kept, FleetPost, new StayAt(Own, X, X, 2)), 2501);
        Assert.Equal(OrderCodes.FuelReserve, Refusal(kept));

        static string[] Offers(Campaign campaign, string office, FleetId fleet, StationId from) =>
            [.. campaign.Moves(office, fleet, from)!.Offers.Select(x => $"{x.To} {x.Way?.Fuel} {x.Way?.FuelLeft} {x.Refusal} {x.IsReturnUnsure}")];
    }

    [Fact]
    public void M18_an_offer_says_where_the_way_home_is_unsure()
    {
        // Whether she would be admitted makes no difference, nor where she is now.
        foreach (var (campaign, from) in new[] { (Start(World()), A), (Visit(Keeping(null)), X) })
            Assert.All(campaign.Moves(FleetPost, Own, from)!.Offers, x => Assert.Equal(!x.To.Value.StartsWith("st-a"), x.IsReturnUnsure));
        Assert.All(Start(World()).Shipping("po-a1", A, null)!, x => Assert.False(x.IsReturnUnsure));
    }

    [Theory]
    [InlineData(-1L)]
    [InlineData(1_000_001L)]
    public void A_mark_out_of_range_is_refused(long mark)
    {
        foreach (var file in new[] { Keeping(mark), Keeping(null, mark) })
            Assert.StartsWith("ECONOMY_AMOUNT", Assert.ThrowsAny<Exception>(() => Start(file)).Message);
    }

    /// <summary>
    /// Two guests draw for the same fuel again and again. The same one wins each time when the play is repeated, saved and loaded every few
    /// hours, stepped otherwise, cut after a day, or when the two orders are given the other way round.
    /// </summary>
    [Fact]
    public void Guests_draw_the_same_however_it_is_played()
    {
        const int rounds = 10;
        var draws = Play();
        Assert.Equal(rounds, draws.Count);
        Assert.Equal(2, draws.Select(x => x.Split(' ')[0]).Distinct().Count());
        Assert.Equal(draws, Play());
        Assert.Equal(draws, Play(step: 377, reloads: true));
        Assert.Equal(draws, Play(days: 1));
        Assert.Equal(draws, Play(days: 1, step: 611, reloads: true));
        Assert.Equal(draws, Play(isReversed: true));
        Assert.NotEqual(draws, Play(seed: 8));

        static List<string> Play(int days = 100, int step = int.MaxValue, bool reloads = false, bool isReversed = false, ulong seed = 7)
        {
            var file = World(360, Ours, Theirs);
            // Enough fuel everywhere for all rounds.
            file = file with { HistoryDays = days, Economy = file.Economy! with { Stations = [.. file.Economy.Stations.Select(x => x with { Opening = new Dictionary<string, long> { ["fuel"] = 5000 } })] } };
            var scenario = Scenario.From(file);
            var campaign = Campaign.Start(scenario, seed);
            var results = new List<string>();
            (string Office, string Ship, StationId Home)[] guests = [(FleetPost, "sh-a1", A), ("po-cf", "sh-c1", C)];
            if (isReversed) Array.Reverse(guests);
            for (var round = 0; round < rounds; round++)
            {
                // They draw in the middle of a day, so that no close changes the stock between two orders.
                var start = round * 5 * Day;
                foreach (var (office, ship, _) in guests) Give(campaign, office, Send(X, ship));
                Go(start + 2 * Day + 600);
                Give(campaign, HostYard, new SetReserve(X, "fuel", Fuel(campaign, X) - 24));
                Go(campaign.Now.Minutes + 1);
                foreach (var (office, ship, home) in guests) Give(campaign, office, Send(home, ship));
                Go(campaign.Now.Minutes + 1);
                var winner = Assert.Single(guests, x => campaign.State.Fleet.Escorts[new(x.Ship)].Voyage is not null);
                results.Add($"{winner.Office} {string.Join(',', campaign.State.Log.OfType<LotsDrawn>().Last().Offices)} {campaign.State.Random.Positions["fuel-lots"]}");
                Give(campaign, HostYard, new SetReserve(X, "fuel", 0));
                Go(campaign.Now.Minutes + 1);
                foreach (var (office, ship, home) in guests.Where(x => x != winner)) Give(campaign, office, Send(home, ship));
                Go(start + 5 * Day);
                Assert.All(guests, x => Assert.Equal(x.Home, campaign.State.Fleet.Escorts[new(x.Ship)].Station));
            }
            Assert.Equal(days == 1, campaign.State.Events.First > 1);
            return results;

            void Go(long until)
            {
                while (campaign.Now.Minutes < until)
                {
                    At(campaign, Math.Min(until, campaign.Now.Minutes + step));
                    if (reloads) campaign = Campaign.Load(scenario, campaign.Save());
                }
            }
        }
    }

    /// <summary>Two orders for one ship keep their sequence abroad as at home: the leader's first, then the older.</summary>
    [Fact]
    public void Two_orders_for_one_ship_abroad_keep_their_sequence()
    {
        var (home, on) = (new MoveFleet(Own, X, A), new MoveFleet(Own, X, Y));
        Assert.Equal(A, Goes((home, null), (Send(Y), null)));
        Assert.Equal(Y, Goes((Send(Y), null), (home, null)));
        Assert.Equal(A, Goes((on, null), (Send(A), Leader)));
        Assert.Equal(A, Goes((Send(Y), null), (home, Leader)));

        static StationId Goes(params (Command Command, string? Instructed)[] orders)
        {
            var campaign = At(Give(Start(World(0, Ours)), FleetPost, Send(X)), 2500);
            foreach (var (command, instructed) in orders) Give(campaign, FleetPost, command, instructed);
            At(campaign, 2501);
            Assert.Equal(OrderCodes.Committed, Refusal(campaign));
            return campaign.State.Fleet.Escorts[Ship].Voyage!.To;
        }
    }

    /// <summary>A second order that is refused does not bring a guest before the port's own fleet, and neither does an order that leaves a port at home.</summary>
    [Fact]
    public void Another_order_does_not_bring_a_guest_forward()
    {
        foreach (var other in new Command[] { new MoveFleet(Own, X, Y), Send(B, "sh-a5") })
        {
            var campaign = At(Give(Start(World(0, Ours)), FleetPost, Send(X)), 2500);
            At(Give(campaign, HostYard, new SetReserve(X, "fuel", Fuel(campaign, X) - 24)), 2501);
            Give(Give(campaign, FleetPost, Send(A)), FleetPost, other);
            At(Give(Give(campaign, HostFleet, Send(Y, "sh-b1")), HostFleet, Send(Y, "sh-b2")), 2502);
            Assert.Equal((Y, Y, null), (campaign.State.Fleet.Escorts[new("sh-b1")].Voyage?.To, campaign.State.Fleet.Escorts[new("sh-b2")].Voyage?.To, campaign.State.Fleet.Escorts[Ship].Voyage));
        }
    }

    /// <summary>Each of two fleets has a ship at home, where there is enough, and one abroad, where there is not. They draw once, for the fuel abroad.</summary>
    [Fact]
    public void Fleets_draw_only_where_fuel_is_short()
    {
        var file = World(0, Ours);
        file = file with
        {
            Fleets = [.. file.Fleets, new("fl-e", "gov-a")],
            Posts = [.. file.Posts, new("po-ae", Post.FleetKind, "fl-e", null)],
            Escorts = [.. file.Escorts.Select(x => x.Id is "sh-a2" or "sh-a3" ? x with { Fleet = "fl-e" } : x)]
        };
        var campaign = Start(file);
        At(Give(Give(campaign, FleetPost, Send(X)), "po-ae", Send(X, "sh-a2"), Leader), 2500);
        At(Give(campaign, HostYard, new SetReserve(X, "fuel", Fuel(campaign, X) - 24)), 2501);
        Give(Give(campaign, FleetPost, Send(A)), FleetPost, Send(B, "sh-a5"));
        Give(Give(campaign, "po-ae", Send(A, "sh-a2"), Leader), "po-ae", Send(B, "sh-a3"), Leader);
        At(campaign, 2502);
        Assert.Single(campaign.State.Log.OfType<LotsDrawn>());
        Assert.All(new[] { "sh-a5", "sh-a3" }, x => Assert.NotNull(campaign.State.Fleet.Escorts[new(x)].Voyage));
    }

    /// <summary>In the minute before she lands she can already get an order. The port does not say that it has nothing for her, however much it keeps back.</summary>
    [Fact]
    public void Nor_does_it_say_so_before_she_lands()
    {
        var campaign = At(Give(Start(World(0, Ours)), FleetPost, Send(X)), 100);
        At(Give(campaign, HostYard, new SetReserve(X, "fuel", 5_000_000_000_000)), 2400);
        Assert.NotNull(campaign.State.Fleet.Escorts[Ship].Voyage);
        Assert.Equal((null, null), (Asked(campaign, Send(A)), campaign.Preview(Send(A), FleetPost)));
        At(Give(campaign, FleetPost, Send(A)), 2401);
        Assert.Equal((OrderCodes.FuelReserve, OrderCodes.FuelReserve), (Refusal(campaign), campaign.Preview(Send(A))));
    }

    // Many plays

    /// <summary>
    /// Every government grants, ends and sails. However a play is cut, saved and stepped, it ends the same. What is owed is what the
    /// record says, and without a delay every check says what the order then does, except of the fuel abroad.
    /// </summary>
    [Theory]
    [InlineData(0, null)]
    [InlineData(360, null)]
    [InlineData(1440, 1)]
    public void Random_campaigns_end_the_same_however_they_are_played(int delay, int? days)
    {
        var (visits, late) = (0, 0);
        var ended = new HashSet<(int, long)>();
        for (var seed = 0; seed < 12; seed++)
        {
            var random = new Random(seed);
            // Half of them with a mark that some guests meet.
            var scenario = Scenario.From(Keeping(World(delay, Ours), seed % 2 == 0 ? null : 100, null) with { HistoryDays = days });
            var (one, other) = (Campaign.Start(scenario, 7), Campaign.Start(scenario, 7));
            for (var minute = 0L; minute < 12 * Day;)
            {
                for (var count = random.Next(1, 4); count > 0; count--)
                {
                    var nation = random.Next(3);
                    var letter = "abc"[nation];
                    var ships = one.State.Fleet.Escorts.Keys.Where(x => x.Value.StartsWith($"sh-{letter}", StringComparison.Ordinal)).ToArray();
                    var ports = new[] { A, B, X, Y, C, new StationId("st-c2") };
                    var (office, command) = random.Next(5) switch
                    {
                        0 => ($"leader:gov-{letter}", (Command)new SetAccess($"gov-{"abc"[(nation + random.Next(1, 3)) % 3]}", random.Next(3) > 0)),
                        1 => ($"po-{letter}f", new MoveFleet(new($"fl-{letter}"), random.GetItems(ports, 1)[0], random.GetItems(ports, 1)[0])),
                        _ => ($"po-{letter}f", new DispatchEscort(random.GetItems(ships, 1)[0], random.GetItems(ports, 1)[0]))
                    };
                    var order = new Order(office, one.NextNumber(office), command);
                    var checkedCode = one.Preview(order);
                    foreach (var _ in one.Forecast(order)) { }
                    if (count == 1 && delay == 0 && one.State.Waiting.IsEmpty)
                    {
                        var truth = Campaign.Load(scenario, one.Save());
                        truth.Submit(order);
                        truth.AdvanceTo(truth.Now.Plus(1));
                        var said = truth.State.Log.OfType<OrderRefused>().LastOrDefault(x => x.Order == order)?.Code;
                        Assert.True(checkedCode == said || checkedCode is null && said == OrderCodes.FuelReserve, $"{command}: {checkedCode} but {said}");
                    }
                    one.Submit(order);
                    other.Submit(order);
                }
                var until = minute + random.Next(1, 900);
                At(one, until);
                while (minute < until) At(other, minute = Math.Min(until, minute + random.Next(1, 400)));
                other = Campaign.Load(scenario, other.Save());
                Assert.Equal(one.Checksum(), other.Checksum());
                foreach (var leader in new[] { Leader, Host, Third })
                    foreach (var reading in one.Access(leader)) Assert.True(reading is { WeOwe: >= 0, TheyOwe: >= 0 });
                ended.UnionWith(one.State.Events.Kept.Where(x => x.Kind == EventKind.AccessEnded).Select(x => (seed, x.Id)));
                late += one.State.Knowledge.OnTheWay.Keys.Count(x => one.State.Events[x].Kind == EventKind.AccessEnded);
            }
            visits += one.State.Agreements.All.Values.Count(x => x.Owed > 0);
            // A day later nothing is unheard, and both sides count the same.
            At(one, one.Now.Minutes + Day);
            foreach (var x in one.State.Agreements.All.Values)
                Assert.Equal((x.Owed, x.Owed), (Between(one, $"leader:{x.Guest}", x.Host).WeOwe, Between(one, $"leader:{x.Host}", x.Guest).TheyOwe));
        }
        Assert.True(visits >= 10 && ended.Count >= 10 && (delay == 0 || late > 0), $"{visits} {ended.Count} {late}");
    }

    // Saves and files

    /// <summary>One ship is on her way home on the fuel of a host, one lies in its port, it has ended the agreement, and an order for another one waits.</summary>
    internal static Campaign Busy()
    {
        var campaign = At(Give(Give(Start(World(360, Ours)), FleetPost, Send(X)), FleetPost, Send(X, "sh-a2")), 2500);
        At(Give(Give(campaign, FleetPost, Send(A)), Leader, new SetAccess("gov-c", true)), 2700);
        At(Give(campaign, Host, new SetAccess("gov-a", false)), 2800);
        return Give(campaign, Host, new SetAccess("gov-c", true));
    }

    public static TheoryData<string, string, string?> Damages => new()
    {
        { "agreements/0", "guest", "\"gov-x\"" }, { "agreements/0", "host", "\"gov-c\"" }, { "agreements/0", "isAllowed", "false" }, { "agreements/0", "owed", "-1" }, { "agreements/0", "owed", "1" },
        { "agreements/1", "isAllowed", "true" }, { "agreements/1", "owed", "23" }, { "agreements/1", "owed", "25" }, { "agreements/1", "owed", "0" }, { "agreements/1", "guest", "\"gov-b\"" },
        { "agreements", "0", "null" }, { "", "agreements", null }, { "escorts/1", "station", "\"st-b2\"" }, { "escorts/2", "station", "\"st-b1\"" }, { "waiting/0", "guest", null }, { "waiting/0", "access", null }
    };

    [Theory]
    [MemberData(nameof(Damages))]
    public void A_damaged_save_is_refused(string at, string field, string? value)
    {
        var scenario = Scenario.From(World(360, Ours));
        var file = JsonNode.Parse(Busy().Save())!;
        Campaign.Load(scenario, Sealed(file));
        var node = at.Split('/', StringSplitOptions.RemoveEmptyEntries).Aggregate(file["state"]!, (item, part) => int.TryParse(part, out var index) ? item[index]! : item[part]!);
        if (node is JsonArray list) list[int.Parse(field)] = JsonNode.Parse(value!);
        else if (value is null) Assert.True(node.AsObject().Remove(field));
        else
        {
            Assert.NotNull(node[field]);
            node[field] = JsonNode.Parse(value);
        }
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Sealed(file))).Message);
    }

    /// <summary>The first day was cut. What the days after it say still has to fit.</summary>
    [Theory]
    [InlineData(0, "owed", "23")]
    [InlineData(0, "isAllowed", "true")]
    [InlineData(1, "isAllowed", "false")]
    public void A_damaged_save_is_refused_after_a_cut_too(int at, string field, string value)
    {
        var scenario = Scenario.From(World(0, Ours) with { HistoryDays = 1 });
        var campaign = At(Give(Campaign.Start(scenario, 7), FleetPost, Send(X)), 2500);
        At(Give(campaign, FleetPost, Send(A)), 2600);
        Give(Give(campaign, Host, new SetAccess("gov-a", false)), Host, new SetAccess("gov-c", true));
        At(campaign, 3000);
        Assert.True(campaign.State.Events.First > 1);
        var file = JsonNode.Parse(campaign.Save())!;
        Campaign.Load(scenario, Sealed(file));
        var pair = file["state"]!["agreements"]![at]!;
        // Fuel is only left out of a save with everything else, so the second pair gets some to stay a pair.
        pair[field] = JsonNode.Parse(value);
        if (at == 1) pair["owed"] = 1;
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, Sealed(file))).Message);
    }

    internal static byte[] Sealed(JsonNode file)
    {
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        return Encoding.UTF8.GetBytes(file.ToJsonString());
    }

    [Fact]
    public void A_scenario_with_a_wrong_agreement_is_refused()
    {
        foreach (var agreements in new Agreement[][] { [new("gov-a", "gov-a")], [new("gov-x", "gov-a")], [new("gov-a", "gov-x")], [Ours, Ours] })
            Assert.Equal("AGREEMENT", Assert.Throws<InvalidDataException>(() => Start(World(360, agreements))).Message);
    }

    /// <summary>Stocks change by the rules of supply alone. The rest of the simulation asks them.</summary>
    [Fact]
    public void Only_the_rules_of_supply_write_stocks()
    {
        var writers = Directory.GetFiles(Repo.PathTo("src/Simulation"), "*.cs", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && Regex.IsMatch(File.ReadAllText(path), @"\.With(Stock|Station|Reserves)\("))
            .Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal);
        Assert.Equal(["SupplyRules.cs"], writers);
    }
}
