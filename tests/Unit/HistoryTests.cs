using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>The cut of old days. See docs/plans/bounded-history.md, whose examples C1 to C8 are the first tests.</summary>
public class HistoryTests
{
    private const string Fleet = "po-af", Other = "po-ad", Leader = "leader:gov-a", Chief = "ch-a0";
    private const long Day = SimTime.MinutesPerDay;

    /// <summary>Fuel for years.</summary>
    internal static ScenarioV2 World(int? days, int delay = 0, bool hasEconomy = false)
    {
        var file = VoyageTests.TwoFleets();
        return hasEconomy ? SupplyTests.World(delay, days, 1_000_000) : file with { HistoryDays = days, NewsDelay = delay, Stations = [.. file.Stations.Select(x => x with { Fuel = 1_000_000 })] };
    }

    private static Campaign Start(int? days, int delay = 0) => Kept(Campaign.Start(Scenario.From(World(days, delay)), 7));

    internal static Campaign Kept(Campaign campaign)
    {
        campaign.KeepsHistory = true;
        return campaign;
    }

    private static DispatchEscort Send(string ship, string to) => new(new(ship), new(to));
    private static SailConvoy Sail(string convoy, params string[] ships) => new(new(convoy), ships.Select(x => new EscortId(x)));

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    private static void Give(Campaign campaign, string office, Command command, string? instructed = null, string? asked = null, Decider by = Decider.Player) =>
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command) { InstructedBy = instructed, AskedLeader = asked, DecidedBy = by }).Rejection);

    /// <summary>One ship leaves or arrives on each of these days. A voyage takes 20 hours.</summary>
    internal static Campaign Traffic(int days, params long[] sailing)
    {
        var campaign = Start(days);
        foreach (var (day, index) in sailing.Select((day, index) => (day, index)))
            Give(At(campaign, (day - 1) * Day + 10), Fleet, Send("sh-a1", index % 2 == 0 ? "st-a2" : "st-a1"));
        return campaign;
    }

    private static long[] Days(Campaign campaign) => [.. campaign.View().Log.Select(x => x.Time.Minutes / Day + 1).Distinct()];
    private static long[] ClosedDays(Campaign campaign) => [.. campaign.Closed.Select(x => x.Day + 1)];

    // The worked examples

    [Fact]
    public void C1_the_period_cuts_whole_days_in_the_first_minute_of_the_next()
    {
        var campaign = At(Traffic(2, 1, 2, 3, 4), 4 * Day - 1);
        Assert.Equal([2, 3, 4], Days(campaign));
        Assert.Equal([1], ClosedDays(campaign));
        At(campaign, 4 * Day);
        Assert.Equal([3, 4], Days(campaign));
        Assert.Equal([1, 2], ClosedDays(campaign));
        Assert.Equal((3, 2, false), (campaign.View().History.FromDay, campaign.View().History.Period, campaign.View().History.IsShorter));
        Assert.Equal("Kept from Day 3: 2 of 2 days before today.", Describe.History(campaign.View()));
    }

    [Fact]
    public void C2_a_quiet_day_has_no_part() => Assert.Equal([1], ClosedDays(At(Traffic(2, 1, 3, 4), 4 * Day)));

    [Fact]
    public void Quiet_days_move_the_first_day_too()
    {
        var campaign = At(Traffic(2, 1), 30 * Day);
        Assert.Equal("Kept from Day 29: 2 of 2 days before today.", Describe.History(campaign.View()));
        // The meeting and the promise of the scenario end on the other two.
        Assert.Equal([1, 11, 12], ClosedDays(campaign));
    }

    [Fact]
    public void C3_the_number_of_records_cuts_what_the_period_would_keep()
    {
        var campaign = Traffic(2, 1, 2, 3, 4);
        // Each day leaves three entries and two events, so two days are ten records.
        campaign.MostRecords = 9;
        At(campaign, 4 * Day);
        Assert.Equal([4], Days(campaign));
        Assert.True(campaign.View().History.IsShorter);
        Assert.Equal("Kept from Day 4: 1 of 2 days before today, because of the number of records.", Describe.History(campaign.View()));

        var enough = Traffic(2, 1, 2, 3, 4);
        enough.MostRecords = 10;
        Assert.Equal([3, 4], Days(At(enough, 4 * Day)));
    }

    [Fact]
    public void C4_and_C5_a_day_that_is_too_much_goes_as_well_and_numbers_go_on()
    {
        var campaign = Traffic(2, 1, 2, 3, 4);
        campaign.MostRecords = 4;
        At(campaign, 4 * Day);
        Assert.Empty(campaign.View().Log);
        Assert.Empty(campaign.State.Events.Kept);
        var last = campaign.State.Events.Last;
        Assert.Equal(8, last);
        campaign = Campaign.Load(Scenario.From(World(2)), campaign.Save());
        Give(campaign, Fleet, Send("sh-a1", "st-a2"));
        At(campaign, 4 * Day + 1);
        Assert.Equal(last + 1, Assert.Single(campaign.State.Events.Kept).Id);
        Assert.Equal(9, campaign.Reports(Fleet)[^1].Number);
    }

    [Fact]
    public void C6_a_convoy_arrives_long_after_its_departure_was_cut()
    {
        var file = World(1);
        var far = Campaign.Start(Scenario.From(file with { Routes = [.. file.Routes.Select(x => x with { DistanceNm = x.DistanceNm * 6 })] }), 7);
        Give(far, Fleet, Sail("cv-1", "sh-a1", "sh-a2"), instructed: Leader);
        At(far, 5 * Day);
        Assert.Empty(far.View().Log);
        Assert.Equal(Leader, Assert.IsType<OrderCarriedOut>(Assert.Single(far.View().History.ConvoyOrders)).Order.InstructedBy);
        At(far, 5 * Day + 4);
        var arrived = far.Reports(Leader).Where(x => x.Kind == EventKind.Arrived).ToList();
        Assert.Equal(["sh-a1", "sh-a2"], arrived.Select(x => x.Facts.Ship).Order());
        Assert.All(arrived, x => Assert.Equal("cv-1", x.Facts.Convoy));
        Assert.Equal(4, far.ReportCount(Leader));
    }

    [Fact]
    public void C7_news_arrive_although_their_event_was_cut()
    {
        // A period of a day keeps yesterday, so only the number of records can cut an event whose news are on the way.
        var campaign = Start(1, delay: 1440);
        campaign.MostRecords = 0;
        Give(At(campaign, Day - 2), Fleet, Send("sh-a1", "st-a2"));
        At(campaign, Day);
        Assert.Empty(campaign.State.Events.Kept);
        Assert.DoesNotContain(campaign.Reports("po-a2"), x => x.Kind == EventKind.Departed);
        var before = campaign.State.Knowledge.OnTheWay;
        Assert.NotEmpty(before);
        campaign = Campaign.Load(Scenario.From(World(1, 1440)), campaign.Save());
        At(campaign, 2 * Day - 1);
        Assert.DoesNotContain(1, campaign.State.Knowledge.OnTheWay.Keys);
        Assert.All(before[1].Readers, reader => Assert.Contains(campaign.Reports(reader.Id), x => x.Kind == EventKind.Departed && x.Facts.Ship == "sh-a1"));
    }

    [Fact]
    public void C8_who_decided_is_in_the_first_name_of_a_part_and_not_in_the_second()
    {
        Campaign Play(Decider by, string to = "st-a2")
        {
            var campaign = Start(1);
            Give(campaign, Fleet, Send("sh-a1", to), by: by);
            Give(At(campaign, 10), Fleet, Send("sh-a2", "st-a2"), by: by);
            // Both ships go on, so nothing that is kept says who decided on day 1, except the last orders.
            return At(campaign, 3 * Day);
        }
        var (player, ai) = (Play(Decider.Player), Play(Decider.Ai));
        Assert.NotEqual(player.State.Events.Part, ai.State.Events.Part);
        Assert.Equal(player.State.Events.EffectsPart, ai.State.Events.EffectsPart);
        Assert.NotEqual(player.Checksum(), ai.Checksum());
        Assert.Equal(player.EffectsChecksum(), ai.EffectsChecksum());
    }

    [Fact]
    public void Another_order_that_was_cut_still_changes_the_effects_checksum()
    {
        Campaign Play(int reserve)
        {
            var campaign = Start(1);
            Give(campaign, "po-a1", new SetFuelReserve(new("st-a1"), reserve));
            Give(At(campaign, 1), "po-a1", new SetFuelReserve(new("st-a1"), 100));
            return At(campaign, 3 * Day);
        }
        var (one, two) = (Play(10), Play(11));
        Assert.Equal(one.View().Stations, two.View().Stations);
        Assert.Empty(one.View().Log);
        Assert.NotEqual(one.EffectsChecksum(), two.EffectsChecksum());
    }

    // Cutting changes nothing

    /// <summary>
    /// The main test. Random campaigns, played with a period or a number that cuts and with a period that never does. After every
    /// step the present, the reports that are kept, the forecasts and refusals, and what the desk reads are the same.
    /// </summary>
    [Theory]
    [InlineData(1, null, 0)]
    [InlineData(1, null, 360)]
    [InlineData(1, null, 1440)]
    [InlineData(3, null, 360)]
    [InlineData(30, 12, 0)]
    [InlineData(30, 0, 1440)]
    [InlineData(1, null, 0, true)]
    [InlineData(1, null, 360, true)]
    [InlineData(30, 0, 1440, true)]
    public void Random_campaigns_go_on_as_if_nothing_had_been_cut(int days, int? most, int delay, bool hasEconomy = false)
    {
        var random = new Random(days * 31 + delay + (most ?? 0));
        var kinds = new HashSet<EventKind>();
        var (reloads, afterCut) = (0, 0);
        for (var trial = 0; trial < (hasEconomy ? 24 : 12); trial++)
        {
            var (cut, whole) = (Scenario.From(Promising(days, delay, hasEconomy)), Scenario.From(Promising(3650, delay, hasEconomy)));
            Campaign[] both = [Campaign.Start(cut, 5), Campaign.Start(whole, 5)];
            if (most is { } number) both[0].MostRecords = number;
            var archive = new MemoryArchive();
            Kept(both[0]);
            for (var round = 0; round < 45; round++)
            {
                for (var count = random.Next(3); count > 0; count--)
                {
                    var (office, command, way, by) = Draw(random, hasEconomy);
                    Assert.Equal(both[1].Preview(command, office), both[0].Preview(command, office));
                    foreach (var campaign in both) Give(campaign, office, command, way == 1 ? Leader : null, way == 2 ? Leader : null, by);
                }
                if (random.Next(both[1].View().Convoys[0] is { Arrives: { } due } && due > both[1].Now ? 2 : 12) == 0) Assert.Equal(both[1].Disrupt("di-1"), both[0].Disrupt("di-1"));
                var plan = new Order(Fleet, 1, Sail("cv-1", "sh-a1", "sh-a2")) { InstructedBy = Leader };
                Assert.Equal(both[1].Forecast(plan), both[0].Forecast(plan));
                Assert.Equal(both[1].Preview(plan), both[0].Preview(plan));
                if (random.Next(3) == 0)
                {
                    reloads++;
                    if (both[0].State.Events.Since > 0) afterCut++;
                    both[0] = Kept(Campaign.Load(cut, both[0].Save(archive)));
                    if (most is { } again) both[0].MostRecords = again;
                }
                var minutes = random.Next(900);
                foreach (var campaign in both) At(campaign, campaign.Now.Minutes + minutes);
                Same(both[0], both[1], Demo(cut), Demo(whole));
            }
            // With the archive the journal of every reader is whole again, those included who lost their post.
            foreach (var reader in both[1].State.Knowledge.Readers.Keys) Assert.Equal(both[1].Reports(reader), archive.Whole(both[0], reader));
            kinds.UnionWith(both[1].State.Events.Kept.Select(x => x.Kind));
            Assert.True(both[0].State.Events.First > 1);
            Assert.True(both[0].View().Log.Count < both[1].View().Log.Count);
        }
        // Otherwise the test would say little.
        Assert.Equal([], Enum.GetValues<EventKind>().Except(kinds).Except(hasEconomy ? [] : YardTests.OnlyWithAnEconomy));
        Assert.InRange(afterCut, 50, reloads);

        static Demonstration Demo(Scenario scenario) => new(scenario, default, "gov-a", 14400, "di-1", 14999, 43200);
    }

    /// <param name="Way">1 if her leader told the office to give it, 2 if the leader was asked and silent.</param>
    private static (string Office, Command Command, int Way, Decider By) Draw(Random random, bool hasEconomy)
    {
        var ship = $"sh-a{random.Next(1, 6)}";
        var fleet = ship is "sh-a3" or "sh-a5" ? Other : Fleet;
        var (office, command) = random.Next(hasEconomy ? 25 : 12) switch
        {
            5 or 21 => ("leader:gov-b", new SetAccess("gov-a", random.Next(2) == 0)),
            6 => (fleet, Send(ship, "st-b1")),
            0 => (Fleet, Sail("cv-1", random.Next(2) == 0 ? ["sh-a1", "sh-a2"] : ["sh-a2"])),
            1 => (Other, Sail("cv-2", random.Next(2) == 0 ? ["sh-a3", "sh-a5"] : ["sh-a3"])),
            8 => ("leader:gov-b", Sail("cv-1", "sh-a1")),
            2 or 9 => (Leader, new AppointOfficer($"ch-a{random.Next(1, 5)}", random.GetItems(["po-a1", "po-a2", Fleet, Other], 1)[0])),
            3 => (Chief, new AnswerLetter($"letter:me-{random.Next(1, 3)}", (LetterAnswer)random.Next(1, 3))),
            4 => (Leader, new SetFleetDelegation(new("fl-d"), random.Next(2) == 0)),
            7 => (fleet, new StayAt(new(fleet == Other ? "fl-d" : "fl-a"), new(random.Next(2) == 0 ? "st-a1" : "st-a2"), new(random.Next(2) == 0 ? "st-a1" : "st-a2"), random.Next(1, 4))),
            20 => (fleet, new RecallFleet(new(fleet == Other ? "fl-d" : "fl-a"), new(random.Next(2) == 0 ? "st-a1" : "st-a2"))),
            10 or 11 when !hasEconomy => (fleet, new RecallFleet(new(fleet == Other ? "fl-d" : "fl-a"), new(random.Next(2) == 0 ? "st-a1" : "st-a2"))),
            22 or 23 => ("po-bf", new StayAt(new("fl-b"), new("st-b1"), new("st-b1"), random.Next(1, 4))),
            24 => (fleet, new StayAt(new(fleet == Other ? "fl-d" : "fl-a"), new("st-a1"), new("st-b1"), random.Next(1, 4))),
            10 => ("po-a1", new LayDownHull(new("st-a1"), "escort", new(random.Next(2) == 0 ? "fl-a" : "fl-d"))),
            19 => (random.Next(2) == 0 ? Fleet : Other, Send($"ship:st-a1:{random.Next(3, 12)}", random.Next(2) == 0 ? "st-a1" : "st-a2")),
            11 => ("po-a2", new SetReserve(new("st-a2"), random.Next(2) == 0 ? "supplies" : "fuel", random.Next(40))),
            12 => (Leader, new BeginProject(new(random.Next(2) == 0 ? "st-a1" : "st-a2"))),
            14 or 15 => ("po-a1", new SendCargo(new("st-a1"), new("st-a2"), CargoTests.Of(("ore", random.Next(1, 3)), ("fuel", random.Next(1, 7))))),
            17 or 18 => ("po-a1", new SetShipment(new("st-a1"), new("st-a2"), random.GetItems(["ore", "fuel", "supplies"], 1)[0], random.Next(4))),
            16 => ("po-a2", new SendCargo(new("st-a2"), new("st-a1"), CargoTests.Of(("supplies", random.Next(1, 4))))),
            _ => ((string, Command))(fleet, Send(ship, random.Next(2) == 0 ? "st-a1" : "st-a2"))
        };
        var way = office is Fleet or Other or "po-a1" or "po-a2" ? random.Next(3) : 0;
        return (office, command, way, random.Next(2) == 0 ? Decider.Player : Decider.Ai);
    }

    private static ScenarioV2 Promising(int days, int delay, bool hasEconomy)
    {
        var file = hasEconomy ? ZoneTests.With(WarTests.With(NewShipTests.Sailing(CargoTests.Shipping(YardTests.Building(World(days, delay, true)))), 8)) : World(days, delay);
        return file with
        {
            Fixture = file.Fixture! with
            {
                Meetings = [new("me-1", "st-a1", 2500, Chief, "ch-a1"), new("me-2", "st-a1", 9000, Chief, "ch-a2")],
                Promises = [file.Fixture.Promises[0] with { Deadline = 6000 }]
            }
        };
    }

    /// <summary>The same random campaigns, each played with another step of the clock and one with reloads. After every order all are the same, to the byte.</summary>
    [Theory]
    [InlineData(1, null, 0)]
    [InlineData(1, null, 1440)]
    [InlineData(30, 12, 360)]
    [InlineData(1, null, 360, true)]
    public void The_steps_of_the_clock_change_nothing_in_random_campaigns(int days, int? most, int delay, bool hasEconomy = false)
    {
        long[] steps = [100_000, 1, 7, 311, 1440];
        const int reloaded = 3;
        var random = new Random(days * 17 + delay);
        var cuts = 0;
        for (var trial = 0; trial < 8; trial++)
        {
            var scenario = Scenario.From(Promising(days, delay, hasEconomy));
            Campaign Limited(Campaign campaign)
            {
                if (most is { } number) campaign.MostRecords = number;
                return Kept(campaign);
            }
            var all = steps.Select(_ => Limited(Campaign.Start(scenario, 5))).ToArray();
            var parts = steps.Select(_ => new List<string>()).ToArray();
            for (var round = 0; round < 30; round++)
            {
                for (var count = random.Next(3); count > 0; count--)
                {
                    var (office, command, way, by) = Draw(random, hasEconomy);
                    foreach (var campaign in all) Give(campaign, office, command, way == 1 ? Leader : null, way == 2 ? Leader : null, by);
                }
                if (random.Next(6) == 0) Assert.Single(all.Select(x => x.Disrupt("di-1")).Distinct().ToList());
                // Often to the first minute of a day, where the cut is.
                var end = random.Next(4) == 0 ? (all[0].Now.Minutes / Day + 1) * Day : all[0].Now.Minutes + random.Next(1500);
                for (var i = 0; i < all.Length; i++)
                {
                    while (all[i].Now.Minutes < end) At(all[i], Math.Min(end, all[i].Now.Minutes + steps[i]));
                    if (i != reloaded) continue;
                    parts[i].AddRange(all[i].Closed.Select(x => x.Name));
                    all[i] = Limited(Campaign.Load(scenario, all[i].Save()));
                }
                Assert.Single(all.Select(x => (x.Checksum(), x.EffectsChecksum())).Distinct());
            }
            for (var i = 0; i < all.Length; i++) parts[i].AddRange(all[i].Closed.Select(x => x.Name));
            Assert.All(parts, x => Assert.Equal(parts[0], x));
            cuts += parts[0].Count;
        }
        Assert.InRange(cuts, 80, int.MaxValue);
    }

    private static void Same(Campaign cut, Campaign whole, Demonstration cutDemo, Demonstration wholeDemo)
    {
        var (a, b) = (cut.View(), whole.View());
        Assert.Equal(b.Now, a.Now);
        Assert.Equal(b.Escorts, a.Escorts);
        Assert.Equal(b.Pending, a.Pending);
        Assert.Equal(b.Stations, a.Stations);
        Assert.Equal(whole.State.Daybook.Troubles, cut.State.Daybook.Troubles);
        foreach (var station in b.Stations)
            foreach (var office in new[] { Leader, "po-a1", "po-a2" })
            {
                var (one, two) = (cut.Read(office, station.Id), whole.Read(office, station.Id));
                Assert.Equal((two?.Day, two?.IsPresent), (one?.Day, one?.IsPresent));
                Assert.Equal(two?.Goods, one?.Goods);
                Assert.Equal(two?.Troubles, one?.Troubles);
                Assert.Equal(two?.Hull, one?.Hull);
                Assert.Equal(two?.Incoming, one?.Incoming);
                Assert.Equal(two?.Unsent, one?.Unsent);
                Assert.Equal(whole.ShortDays(office, station.Id), cut.ShortDays(office, station.Id));
            }
        Assert.Equal(whole.Project(Leader), cut.Project(Leader));
        Assert.Equal(b.DelegatedFleets, a.DelegatedFleets);
        Assert.Equal(b.Convoys.Select(x => (x.Id, x.Departed, x.Planned, x.Arrives)), a.Convoys.Select(x => (x.Id, x.Departed, x.Planned, x.Arrives)));
        Assert.Equal(b.People.Posts, a.People.Posts);
        Assert.Equal(b.People.Commitments, a.People.Commitments);
        Assert.Equal(b.People.Letters, a.People.Letters);
        Assert.Equal(b.People.Promises, a.People.Promises);
        Assert.Equal(whole.State.Society.Trusts, cut.State.Society.Trusts);
        Assert.Equal(b.Log.TakeLast(a.Log.Count), a.Log);
        var from = ((a.History.FromDay ?? 1) - 1) * Day;
        Assert.Equal(b.Log.Count(x => x.Time.Minutes >= from), a.Log.Count);
        Assert.Equal(whole.State.Events.Last, cut.State.Events.Last);
        foreach (var reader in whole.State.Knowledge.Readers.Keys)
        {
            var (all, kept) = (whole.Reports(reader).ToDictionary(x => x.Number), cut.Reports(reader));
            Assert.Equal(whole.ReportCount(reader), cut.ReportCount(reader));
            Assert.All(kept, x => Assert.Equal(all[x.Number], x));
            Assert.Equal(all.Values.Where(x => x.Told.Minutes >= from).Select(x => x.Number), kept.Where(x => x.Told.Minutes >= from).Select(x => x.Number));
        }

        // The desk
        var (left, right) = (new LeaderFacts(cut, cutDemo), new LeaderFacts(whole, wholeDemo));
        foreach (var ship in left.ShipsOfHers)
        {
            Assert.Equal(LeaderFacts.LastMove(ship, right.Reports), LeaderFacts.LastMove(ship, left.Reports));
            Assert.Equal(right.PortOf(ship), left.PortOf(ship));
        }
        Assert.Equal(right.Stock("st-a1"), left.Stock("st-a1"));
        Assert.Equal(right.Stock("st-a2"), left.Stock("st-a2"));
        Assert.Equal(right.Commitments, left.Commitments);
        Assert.Equal(right.Letters, left.Letters);
        Assert.Equal(right.Promise, left.Promise);
        Assert.Equal(right.Refused, left.Refused);
        Assert.Equal(right.IsUndecided, left.IsUndecided);
        Assert.Equal(right.IsPlanStanding, left.IsPlanStanding);
        foreach (var reader in new[] { Chief, "po-a1", "po-a2" })
            Assert.Equal(whole.Reports(reader).Where(IsOfConvoy), cut.Reports(reader).Where(IsOfConvoy));
        Assert.Equal(right.Sailings.Where(x => x.Entry is not OrderReplaced).Select(x => x.Entry).OfType<OrderCarriedOut>(), left.Sailings.Select(x => x.Entry).OfType<OrderCarriedOut>());
        // A refusal matters only while none of her orders has sailed the convoy.
        if (!right.Sailings.Any(x => x.Entry is OrderCarriedOut)) Assert.Equal(right.Sailings.Any(x => x.Entry is OrderRefused), left.Sailings.Any(x => x.Entry is OrderRefused));
        // Every report of a kept day says where each ship was.
        foreach (var told in left.Reports.Select(x => x.Told).Where(x => x.Minutes >= from).Distinct().TakeLast(12))
        {
            var (then, really) = (new Story(left, told), new Story(right, told));
            Assert.All(left.ShipsOfHers, ship => Assert.Equal(really.Whereabouts(ship), then.Whereabouts(ship)));
        }

        static bool IsOfConvoy(Report x) => x.Facts.Convoy is not null && x.Kind is EventKind.Departed or EventKind.Arrived or EventKind.Delayed or EventKind.Assigned && x.Facts.Convoy is not null;
    }

    [Fact]
    public void A_v1_campaign_with_a_refused_order_can_be_loaded_after_a_cut()
    {
        var scenario = CampaignTests.Harbor();
        var campaign = Campaign.Start(scenario, 7);
        Give(campaign, "player", new DispatchEscort(new("Kestrel"), new("Lantern Bay")));
        Give(At(campaign, 2), "player", new DispatchEscort(new("Kestrel"), new("Lantern Bay")));
        At(campaign, 40 * Day);
        Assert.Equal(1, campaign.View().History.Refused["player"]);
        Assert.Equal(campaign.Checksum(), Campaign.Load(scenario, campaign.Save()).Checksum());
    }

    [Fact]
    public void No_office_takes_the_place_of_another_and_no_convoy_that_of_another()
    {
        var campaign = Start(1);
        // Hers is refused, because the ship is away. Then another government tries the same convoy.
        Give(campaign, Fleet, Send("sh-a1", "st-a2"));
        Give(campaign, Other, Sail("cv-2", "sh-a3"), instructed: Leader);
        Give(At(campaign, 1), Fleet, Sail("cv-1", "sh-a1", "sh-a2"), instructed: Leader);
        Give(At(campaign, 2), "leader:gov-b", Sail("cv-1", "sh-a1"));
        Give(At(campaign, 3), Fleet, Sail("cv-9", "sh-a1"));
        At(campaign, 3 * Day);
        var orders = campaign.View().History.ConvoyOrders;
        Assert.Equal(["cv-2 " + Leader, "cv-1 " + Leader, "cv-1 leader:gov-b"], orders.Select(HistoryRules.KeyOf));
        Assert.IsType<OrderCarriedOut>(orders[0]);
        var facts = new LeaderFacts(campaign, new(Scenario.From(World(1)), default, "gov-a", 14400, "di-1", 14999, 43200));
        Assert.IsType<OrderRefused>(Assert.Single(facts.Sailings).Entry);
        Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(World(1)), campaign.Save()).Checksum());
    }

    [Fact]
    public void A_report_of_a_kept_day_says_where_a_ship_was_and_an_older_one_says_that_it_does_not_know()
    {
        // She arrives on day 1, and sails back on day 5.
        var campaign = Traffic(2, 1, 5);
        var ship = World(2).Escorts.Single(x => x.Id == "sh-a1");
        string Then(long minute) => new Story(new(campaign, new(Scenario.From(World(2)), default, "gov-a", 14400, "di-1", 14999, 43200)), new(minute)).Whereabouts(ship);
        At(campaign, 6 * Day);
        Assert.Equal(5, campaign.View().History.FromDay);
        Assert.StartsWith("Saltmere, since Day 1", Then(4 * Day + 5));
        Assert.StartsWith("at sea between Saltmere and Amber Quay, since Day 5", Then(4 * Day + 20));
        Assert.Equal("at a place that is no longer on record", Then(4 * Day - 1));
    }

    [Fact]
    public void Closed_days_do_not_pile_up_while_nothing_writes_them()
    {
        var campaign = Traffic(1, 1, 2, 3);
        campaign.KeepsHistory = false;
        var before = campaign.Closed.Count;
        At(campaign, 6 * Day);
        Assert.Equal(before, campaign.Closed.Count);
        Assert.True(campaign.State.Events.Since > 3);
    }

    [Fact]
    public void Any_division_of_time_and_any_reload_gives_the_same_parts()
    {
        var parts = new List<string>();
        Campaign Play(long step, bool isReloaded)
        {
            var scenario = Scenario.From(World(2, 360));
            var campaign = Kept(Campaign.Start(scenario, 7));
            var names = new List<string>();
            for (var day = 0; day < 8; day++)
            {
                Give(campaign, Fleet, Send("sh-a1", day % 2 == 0 ? "st-a2" : "st-a1"));
                Give(campaign, Other, Send("sh-a3", day % 2 == 0 ? "st-a2" : "st-a1"));
                for (var end = campaign.Now.Minutes + 1500; campaign.Now.Minutes < end;)
                {
                    At(campaign, Math.Min(end, campaign.Now.Minutes + step));
                    if (!isReloaded) continue;
                    names.AddRange(campaign.Closed.Select(x => x.Name));
                    campaign = Kept(Campaign.Load(scenario, campaign.Save()));
                }
            }
            names.AddRange(campaign.Closed.Select(x => x.Name));
            parts.Add(string.Join(' ', names));
            return campaign;
        }
        var ends = new[] { Play(100_000, false), Play(7, false), Play(1440, false), Play(311, true) }.Select(x => x.Checksum()).ToList();
        Assert.Single(ends.Distinct());
        Assert.Single(parts.Distinct());
        Assert.Equal(6, parts[0].Split(' ').Length);
    }

    [Fact]
    public void Parts_form_a_chain_to_the_newest()
    {
        var campaign = At(Traffic(1, 1, 2, 3, 4), 6 * Day);
        string? before = null;
        foreach (var part in campaign.Closed)
        {
            var content = JsonNode.Parse(part.Content)!;
            Assert.Equal((part.Day, before), ((long)content["day"]!, (string?)content["previous"]));
            Assert.Equal(StateCodec.Checksum(part.Content), before = part.Name);
        }
        Assert.Equal(4, campaign.Closed.Count);
        Assert.Equal(before, campaign.State.Events.Part);
    }

    [Fact]
    public void A_look_ahead_closes_no_day_of_the_campaign()
    {
        var campaign = At(Traffic(1, 1, 2), 3 * Day - 1);
        var (closed, save) = (campaign.Closed, campaign.Save());
        campaign.Forecast(new(Fleet, 1, Sail("cv-1", "sh-a1", "sh-a2")) { InstructedBy = Leader });
        campaign.Preview(new Order(Fleet, 1, Send("sh-a2", "st-a2")));
        Assert.Same(closed, campaign.Closed);
        Assert.Equal(save, campaign.Save());
    }

    [Fact]
    public void A_silence_is_forgotten_with_the_order_that_nothing_carries_any_more()
    {
        var campaign = Start(1);
        for (var trip = 0; trip < 10; trip++)
        {
            Give(campaign, Fleet, Send("sh-a1", trip % 2 == 0 ? "st-a2" : "st-a1"), asked: Leader);
            At(campaign, campaign.Now.Minutes + Day);
        }
        var orders = HistoryRules.Orders(campaign.State);
        Assert.All(campaign.State.Knowledge.Readers.Values, x => Assert.True(x.Silences.Count <= 3 && x.Silences.IsSubsetOf(orders)));
        Assert.Contains(campaign.State.Knowledge.Readers.Values, x => x.Silences.Count > 0);
    }

    // The bounds

    /// <summary>Two years of short voyages. It counts records and bytes, so it cannot fail at random.</summary>
    [Fact]
    public void Two_years_of_dense_traffic_stay_within_both_bounds()
    {
        const int ships = 60;
        var file = World(null);
        var flotilla = file.Escorts.Single(x => x.Id == "sh-a2");
        var scenario = Scenario.From(file with
        {
            Routes = [.. file.Routes.Select(x => x with { DistanceNm = 60 })],
            Escorts = [.. file.Escorts, .. Enumerable.Range(0, ships).Select(i => flotilla with { Id = $"sh-x{i:D2}" })],
            Names = file.Names.Concat(Enumerable.Range(0, ships).Select(i => KeyValuePair.Create($"sh-x{i:D2}", $"Ship {i}"))).ToDictionary()
        });
        var campaign = Campaign.Start(scenario, 7);
        // Dense in two spells and quiet between, so both limits cut.
        long largest = 0, most = 0;
        for (var day = 0; day < 730; day++)
        {
            if (day % 365 < 60)
                for (var trip = 0; trip < 4; trip++)
                {
                    for (var i = 0; i < ships; i++) Give(campaign, Fleet, Send($"sh-x{i:D2}", trip % 2 == 0 ? "st-a2" : "st-a1"));
                    At(campaign, day * Day + (trip + 1) * 330);
                }
            At(campaign, (day + 1) * Day);
            most = Math.Max(most, campaign.State.Events.Kept.Count + campaign.State.Log.Count);
            if (day % 365 is 59 or 200) largest = Math.Max(largest, campaign.Save().Length);
        }
        // The limit is a rule: another one gives other checksums, so it needs a new number of the rules.
        Assert.Equal(30_000, HistoryRules.MostRecords);
        Assert.InRange(most, 25_000, 30_000);
        Assert.InRange(largest, 5_000_000, 10_000_000);
        Assert.Equal(campaign.Checksum(), Campaign.Load(scenario, campaign.Save()).Checksum());
    }

    // What is refused

    public static TheoryData<string, string> Damages => new()
    {
        { "a kept event is missing", "event" }, { "a held event is missing", "held" }, { "an older day is still there", "since" }, { "the name of the last part is missing", "part" },
        { "the second name is missing", "effectsPart" }, { "the first number is wrong", "firstEvent" }, { "a count of refusals is 0", "refused" }, { "a reader had fewer reports than she has", "count" },
        { "days older than the period would be kept", "period" }, { "the order that sailed the convoy is missing", "order" }, { "that order says that the leader was silent", "asked" },
        { "the convoy says that the leader was silent", "silent" }, { "the refused order is one of nobody", "nobody" }
    };

    [Theory]
    [MemberData(nameof(Damages))]
    public void A_save_after_a_cut_is_checked_as_strictly(string why, string what)
    {
        var scenario = Scenario.From(World(1));
        var campaign = Campaign.Start(scenario, 7);
        Give(campaign, Fleet, Sail("cv-1", "sh-a1", "sh-a2"), instructed: Leader);
        Give(At(campaign, 1), Fleet, Send("sh-a1", "st-a2"));
        Give(At(campaign, 3 * Day), Fleet, Send("sh-a1", "st-a1"));
        Give(At(campaign, 3 * Day + 1), Other, Send("sh-a3", "st-a2"));
        At(campaign, 3 * Day + 5);
        Assert.Null(Refusal(campaign.Save()));
        Assert.Equal((why, SaveCodes.Invalid), (why, Refusal(Changed(campaign.Save(), state =>
        {
            switch (what)
            {
                case "event": state["events"]!.AsArray().RemoveAt(0); break;
                case "held": state["held"]!.AsArray().RemoveAt(0); break;
                case "since": state["since"] = 4; break;
                case "part": state.AsObject().Remove("part"); break;
                case "effectsPart": state.AsObject().Remove("effectsPart"); break;
                case "firstEvent": state["firstEvent"] = (long)state["firstEvent"]! + 1; break;
                case "refused": state["refused"]![0]!["count"] = 0; break;
                case "period": state["since"] = 1; break;
                case "order": state.AsObject().Remove("convoyOrders"); break;
                case "asked": state["convoyOrders"]![0]!["order"]!["askedLeader"] = Leader; break;
                case "silent": Flip(state["convoyPassages"]![0]!, "wasLeaderSilent"); break;
                case "nobody": state["refused"]![0]!["office"] = "po-zz"; break;
                case "count": state["readers"]!.AsArray().First(x => x!["count"] is not null)!["count"] = 1; break;
            }
        }))));

        static void Flip(JsonNode node, string name) => node[name] = !((bool?)node[name] ?? false);

        string? Refusal(byte[] save)
        {
            try { Campaign.Load(scenario, save); return null; }
            catch (InvalidDataException error) { return error.Message; }
        }
    }

    [Fact]
    public void A_save_without_the_sailing_that_broke_an_open_meeting_is_refused()
    {
        // The meeting is on day 5. She leaves on day 1 and turns back too late, so her first sailing is the cause and no longer her last one.
        var file = World(1);
        var scenario = Scenario.From(file with { Fixture = file.Fixture! with { Meetings = [new("me-1", "st-a1", (int)(4 * Day) + 600, Chief, "ch-a1")] } });
        var campaign = Campaign.Start(scenario, 7);
        Give(campaign, Fleet, Send("sh-a1", "st-a2"));
        Give(At(campaign, 3 * Day + 1200), Fleet, Send("sh-a1", "st-a1"));
        At(campaign, 4 * Day + 5);
        var cause = campaign.State.Society.Commitments["me-1"].Cause!.Departure;
        Assert.Equal(1, cause);
        Assert.True(campaign.State.Events.First > cause);
        Campaign.Load(scenario, campaign.Save());
        var damaged = Changed(campaign.Save(), state =>
        {
            Assert.True(state["held"]!.AsArray().RemoveAll(x => (long)x!["id"]! == cause) == 1);
            foreach (var reader in state["readers"]!.AsArray())
            {
                // Nobody remembers it either, so only the meeting still refers to it.
                var at = reader!["events"]!.AsArray().Select(x => (long)x!).ToList().IndexOf(cause);
                if (at < 0) continue;
                foreach (var list in new[] { "events", "reasons", "as", "numbers" }) (reader[list] as JsonArray)?.RemoveAt(at);
            }
        });
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(scenario, damaged)).Message);
    }

    /// <summary>With a new checksum, so that only the check of the state can refuse it.</summary>
    private static byte[] Changed(byte[] save, Action<JsonNode> change)
    {
        var file = JsonNode.Parse(save)!;
        change(file["state"]!);
        file["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(file["state"]!.ToJsonString()));
        return Encoding.UTF8.GetBytes(file.ToJsonString());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3651)]
    public void A_period_has_a_range(int days) => Assert.Equal("HISTORY", Assert.Throws<InvalidDataException>(() => Start(days)).Message);
}
