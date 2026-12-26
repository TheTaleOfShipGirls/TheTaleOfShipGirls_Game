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
    private static ScenarioV2 World(int? days, int delay = 0)
    {
        var file = VoyageTests.TwoFleets();
        return file with { HistoryDays = days, NewsDelay = delay, Stations = [.. file.Stations.Select(x => x with { Fuel = 1_000_000 })] };
    }

    private static Campaign Start(int? days, int delay = 0) => Campaign.Start(Scenario.From(World(days, delay)), 7);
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
    private static Campaign Traffic(int days, params long[] sailing)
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
    public void Random_campaigns_go_on_as_if_nothing_had_been_cut(int days, int? most, int delay)
    {
        var random = new Random(days * 31 + delay + (most ?? 0));
        var kinds = new HashSet<EventKind>();
        var (reloads, afterCut) = (0, 0);
        for (var trial = 0; trial < 12; trial++)
        {
            var script = World(null, delay);
            script = script with
            {
                Fixture = script.Fixture! with
                {
                    Meetings = [new("me-1", "st-a1", 2500, Chief, "ch-a1"), new("me-2", "st-a1", 9000, Chief, "ch-a2")],
                    Promises = [script.Fixture.Promises[0] with { Deadline = 6000 }]
                }
            };
            var (cut, whole) = (Scenario.From(script with { HistoryDays = days }), Scenario.From(script with { HistoryDays = 3650 }));
            Campaign[] both = [Campaign.Start(cut, 5), Campaign.Start(whole, 5)];
            if (most is { } number) both[0].MostRecords = number;
            for (var round = 0; round < 45; round++)
            {
                for (var count = random.Next(3); count > 0; count--)
                {
                    var ship = $"sh-a{random.Next(1, 6)}";
                    var fleet = ship is "sh-a3" or "sh-a5" ? Other : Fleet;
                    var (office, command) = random.Next(8) switch
                    {
                        0 => (Fleet, Sail("cv-1", random.Next(2) == 0 ? ["sh-a1", "sh-a2"] : ["sh-a2"])),
                        1 => (Other, Sail("cv-2", random.Next(2) == 0 ? ["sh-a3", "sh-a5"] : ["sh-a3"])),
                        2 => (Leader, new AppointOfficer($"ch-a{random.Next(1, 5)}", random.GetItems(["po-a1", "po-a2", Fleet, Other], 1)[0])),
                        3 => (Chief, new AnswerLetter($"letter:me-{random.Next(1, 3)}", (LetterAnswer)random.Next(1, 3))),
                        4 => (Leader, new SetFleetDelegation(new("fl-d"), random.Next(2) == 0)),
                        _ => ((string, Command))(fleet, Send(ship, random.Next(2) == 0 ? "st-a1" : "st-a2"))
                    };
                    var way = office is Fleet or Other ? random.Next(3) : 0;
                    var by = random.Next(2) == 0 ? Decider.Player : Decider.Ai;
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
                    both[0] = Campaign.Load(cut, both[0].Save());
                    if (most is { } again) both[0].MostRecords = again;
                }
                var minutes = random.Next(900);
                foreach (var campaign in both) At(campaign, campaign.Now.Minutes + minutes);
                Same(both[0], both[1], Demo(cut), Demo(whole));
            }
            kinds.UnionWith(both[1].State.Events.Kept.Select(x => x.Kind));
            Assert.True(both[0].State.Events.First > 1);
            Assert.True(both[0].View().Log.Count < both[1].View().Log.Count);
        }
        // Otherwise the test would say little.
        Assert.Equal([], Enum.GetValues<EventKind>().Except(kinds));
        Assert.InRange(afterCut, 50, reloads);

        static Demonstration Demo(Scenario scenario) => new(scenario, default, "gov-a", 14400, "di-1", 14999, 43200);
    }

    private static void Same(Campaign cut, Campaign whole, Demonstration cutDemo, Demonstration wholeDemo)
    {
        var (a, b) = (cut.View(), whole.View());
        Assert.Equal(b.Now, a.Now);
        Assert.Equal(b.Escorts, a.Escorts);
        Assert.Equal(b.Pending, a.Pending);
        Assert.Equal(b.Stations, a.Stations);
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
        Assert.Equal(right.Reports.Where(x => x.Facts.Convoy is not null && x.Kind is EventKind.Departed or EventKind.Arrived or EventKind.Delayed && x.Facts.Convoy is not null),
            left.Reports.Where(x => x.Facts.Convoy is not null && x.Kind is EventKind.Departed or EventKind.Arrived or EventKind.Delayed && x.Facts.Convoy is not null));
    }

    [Fact]
    public void Any_division_of_time_and_any_reload_gives_the_same_parts()
    {
        var parts = new List<string>();
        Campaign Play(long step, bool isReloaded)
        {
            var scenario = Scenario.From(World(2, 360));
            var campaign = Campaign.Start(scenario, 7);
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
                    campaign = Campaign.Load(scenario, campaign.Save());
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
        Assert.InRange(most, 25_000, HistoryRules.MostRecords);
        Assert.InRange(largest, 5_000_000, 10_000_000);
        Assert.Equal(campaign.Checksum(), Campaign.Load(scenario, campaign.Save()).Checksum());
    }

    // What is refused

    public static TheoryData<string, string> Damages => new()
    {
        { "a kept event is missing", "event" }, { "a held event is missing", "held" }, { "an older day is still there", "since" }, { "the name of the last part is missing", "part" },
        { "the second name is missing", "effectsPart" }, { "the first number is wrong", "firstEvent" }, { "a count of refusals is 0", "refused" }, { "a reader had fewer reports than she has", "count" }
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
                case "count": state["readers"]!.AsArray().First(x => x!["count"] is not null)!["count"] = 1; break;
            }
        }))));

        string? Refusal(byte[] save)
        {
            try { Campaign.Load(scenario, save); return null; }
            catch (InvalidDataException error) { return error.Message; }
        }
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
