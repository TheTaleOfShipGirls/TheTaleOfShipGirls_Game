using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.People;
using Xunit;

namespace Maritime.Tests;

/// <summary>
/// The convoy sample, but news take 360 minutes. ch-a0 leads from st-a1 and is to meet ch-a1 there at 15120. The convoy
/// cv-1 sails from st-a1 at 14400 with sh-a1 (ch-a1) and sh-a2, should reach st-a2 at 15600, and is promised for 15840.
/// ch-a3 holds the post there, and ch-a4 commands the fleet from her ship in st-a1.
/// </summary>
public class NewsTests
{
    private const string Leader = "leader:gov-a", FleetPost = "po-af", Harbor = "po-a1", Receiver = "po-a2";
    private const string Chief = "ch-a0", Officer = "ch-a1", Commander = "ch-a3", FleetCommander = "ch-a4", Letter = "letter:me-1";
    private static readonly SailConvoy Both = new(new("cv-1"), [new("sh-a1"), new("sh-a2")]), WithoutHer = new(new("cv-1"), [new("sh-a5")]);

    private static ScenarioV2 Sample(int delay = 360) => ComparisonTests.Sample().Details! with { NewsDelay = delay };
    private static Campaign Start(ScenarioV2? file = null) => Campaign.Start(Scenario.From(file ?? Sample()), 7);

    private static void Give(Campaign campaign, long at, string office, Command command, string? asked = null, string? instructed = null)
    {
        campaign.AdvanceTo(new(at - 1));
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command) { AskedLeader = asked, InstructedBy = instructed }).Rejection);
    }

    private static Campaign Sailed(bool isInterrupted, ScenarioV2? file = null, SailConvoy? sail = null, string? instructed = null)
    {
        var campaign = Start(file);
        Give(campaign, 14400, FleetPost, sail ?? Both, instructed: instructed);
        campaign.AdvanceTo(new(14999));
        if (isInterrupted) Assert.Null(campaign.Disrupt("di-1").Rejection);
        return campaign;
    }

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    /// <summary>When each of them heard of the first event of this kind, or null.</summary>
    private static long? Heard(Campaign campaign, string observer, EventKind kind) => campaign.Reports(observer).FirstOrDefault(x => x.Kind == kind)?.Told.Minutes;

    private static string[] Forecast(Campaign campaign, string office = Leader) =>
        [.. campaign.Forecast(new(office, campaign.NextNumber(office), office == Leader ? new SetFleetPriority(new("fl-a"), 1) : new DispatchEscort(new("sh-a3"), new("st-a2"))))
            .Select(x => $"{x.Id} {x.Outcome}")];

    /// <summary>The leader is at the other end, so there is no meeting.</summary>
    private static ScenarioV2 LeaderAt(string station, int delay = 360) => With(Sample(delay), Chief, x => x with { Station = station }) is var file && station == "st-a1"
        ? file : file with { Fixture = file.Fixture! with { Meetings = [] } };

    private static ScenarioV2 With(ScenarioV2 file, string person, Func<Character, Character> change) =>
        file with { Characters = [.. file.Characters.Select(x => x.Id == person ? change(x) : x)] };

    // Who hears when

    [Fact]
    public void A_delay_is_known_aboard_at_once_and_to_the_leader_six_hours_later()
    {
        var campaign = Sailed(isInterrupted: true);
        At(campaign, 15359);
        Assert.Equal((15000, null, null, null), (Heard(campaign, Officer, EventKind.Delayed), Heard(campaign, Leader, EventKind.Delayed),
            Heard(campaign, Chief, EventKind.Delayed), Heard(campaign, FleetPost, EventKind.Delayed)));
        At(campaign, 15360);
        foreach (var reader in new[] { Leader, Chief, FleetPost, FleetCommander })
            Assert.All(campaign.Reports(reader).Where(x => x.Kind == EventKind.Delayed), x => Assert.Equal((15000, 15360), (x.Time.Minutes, x.Told.Minutes)));
        Assert.Equal(2, campaign.Reports(Leader).Count(x => x.Kind == EventKind.Delayed));
        // Still nobody tells the port.
        Assert.Null(Heard(At(campaign, 30000), Receiver, EventKind.Delayed));
    }

    [Fact]
    public void Everyone_in_the_port_sees_a_departure_and_an_arrival_and_the_others_hear_of_them()
    {
        var campaign = At(Sailed(isInterrupted: false), 20000);
        foreach (var here in new[] { FleetPost, FleetCommander, Harbor, Leader, Chief, Officer }) Assert.Equal(14400, Heard(campaign, here, EventKind.Departed));
        foreach (var far in new[] { Receiver, Commander }) Assert.Equal(14760, Heard(campaign, far, EventKind.Departed));
        foreach (var here in new[] { Receiver, Commander, Officer }) Assert.Equal(15600, Heard(campaign, here, EventKind.Arrived));
        foreach (var far in new[] { FleetPost, FleetCommander, Leader, Chief }) Assert.Equal(15960, Heard(campaign, far, EventKind.Arrived));
        // The promise is judged where the convoy should arrive.
        Assert.Equal((15840, 15840, 16200, 16200), (Heard(campaign, Receiver, EventKind.PromiseJudged), Heard(campaign, Commander, EventKind.PromiseJudged),
            Heard(campaign, Leader, EventKind.PromiseJudged), Heard(campaign, FleetPost, EventKind.PromiseJudged)));
        // Reports are in the order of hearing.
        Assert.All(new[] { Leader, FleetPost, Receiver, Officer }, x => Assert.Equal(campaign.Reports(x).Select(y => y.Told).Order(), campaign.Reports(x).Select(y => y.Told)));
    }

    /// <summary>Her ship is in the other port, so only her office can know of its order at once.</summary>
    [Theory]
    [InlineData(null, 14760)]
    [InlineData(Leader, 14400)]
    public void The_offices_that_give_and_decide_an_order_hear_of_it_at_once_wherever_their_holders_are(string? instructed, long leader)
    {
        var file = LeaderAt("st-a2");
        var campaign = At(Sailed(false, file with { Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a5" ? x with { Station = "st-a2" } : x)] }, instructed: instructed), 20000);
        Assert.Equal((14400, leader), (Heard(campaign, FleetPost, EventKind.Departed), Heard(campaign, Leader, EventKind.Departed)));
        // The arrival comes from no office. They see it because they are there.
        Assert.Equal((15600, 15600), (Heard(campaign, FleetPost, EventKind.Arrived), Heard(campaign, Leader, EventKind.Arrived)));
    }

    [Fact]
    public void An_office_hears_of_its_own_port_at_once_even_while_nobody_holds_it()
    {
        var file = Sample();
        var campaign = At(Sailed(false, file with { Posts = [.. file.Posts.Select(x => x.Id is Harbor or Receiver ? x with { Holder = null } : x)] }), 20000);
        Assert.Equal((14400, 15600, 15840), (Heard(campaign, Harbor, EventKind.Departed), Heard(campaign, Receiver, EventKind.Arrived), Heard(campaign, Receiver, EventKind.PromiseJudged)));
    }

    [Fact]
    public void Who_takes_a_post_is_seen_in_the_port_and_heard_of_elsewhere()
    {
        var campaign = Start();
        Give(campaign, 100, Leader, new AppointOfficer("ch-a2", Receiver));
        Give(campaign, 101, FleetPost, new DispatchEscort(new("sh-a3"), new("st-a2")));
        At(campaign, 5000);
        Assert.Equal((1301, 1301, 1661, 1661), (Heard(campaign, "ch-a2", EventKind.TookPost), Heard(campaign, Commander, EventKind.TookPost),
            Heard(campaign, Leader, EventKind.TookPost), Heard(campaign, Harbor, EventKind.TookPost)));
    }

    [Fact]
    public void A_letter_travels_and_cannot_be_answered_before_it_arrives()
    {
        var campaign = At(Sailed(isInterrupted: false, instructed: Leader), 15600);
        Assert.Equal((15600, null), (Heard(campaign, Officer, EventKind.LetterSent), Heard(campaign, Chief, EventKind.LetterSent)));
        Assert.Equal(OrderCodes.UnknownLetter, campaign.Preview(new AnswerLetter(Letter, LetterAnswer.Promise), Chief));
        // An order acts before the news of its own minute.
        Give(campaign, 15960, Chief, new AnswerLetter(Letter, LetterAnswer.Promise));
        At(campaign, 15960);
        Assert.Equal(OrderCodes.UnknownLetter, campaign.Reports(Chief).Single(x => x.Kind == EventKind.Refused).Reason);
        Assert.Equal(15960, Heard(campaign, Chief, EventKind.LetterSent));
        Give(campaign, 16000, Chief, new AnswerLetter(Letter, LetterAnswer.Promise));
        At(campaign, 20000);
        Assert.Equal((16000, 16360), (Heard(campaign, Chief, EventKind.LetterClosed), Heard(campaign, Officer, EventKind.LetterClosed)));
    }

    [Fact]
    public void Both_sides_see_the_time_for_an_answer_pass()
    {
        var campaign = At(Sailed(isInterrupted: false, instructed: Leader), 15600 + Society.ReplyMinutes);
        Assert.Equal(campaign.Now.Minutes, Heard(campaign, Chief, EventKind.LetterClosed));
        Assert.Equal(campaign.Now.Minutes, Heard(campaign, Officer, EventKind.LetterClosed));
    }

    [Fact]
    public void A_missed_meeting_is_plain_to_both_at_its_hour()
    {
        var campaign = At(Sailed(isInterrupted: false), 15120);
        Assert.Equal((15120, 15120), (Heard(campaign, Chief, EventKind.CommitmentJudged), Heard(campaign, Officer, EventKind.CommitmentJudged)));
    }

    /// <summary>
    /// The leader is aboard sh-a2. The first convoy sails without her, she writes, and she is promised a place in the next one.
    /// </summary>
    [Theory]
    [InlineData("stays", 17000)]
    [InlineData("sails with her", 17000)]
    [InlineData("is away", 17360)]
    public void That_she_sailed_as_promised_is_seen_only_where_she_sails(string leader, long heard)
    {
        var file = With(Sample(), Chief, x => x with { Station = null, Escort = "sh-a2", Abilities = new(9, 9, 9) });
        var campaign = Sailed(false, file with
        {
            Stations = [.. file.Stations.Select(x => x with { Fuel = 500 })],
            Fixture = file.Fixture! with { Convoys = [.. file.Fixture.Convoys, new("cv-2", "fl-a", "st-a1", "st-a2", ["sh-a1", "sh-a3"])] }
        }, WithoutHer, Leader);
        Give(campaign, 15200, Chief, new AnswerLetter(Letter, LetterAnswer.Promise));
        if (leader == "is away") Give(campaign, 15300, FleetPost, new DispatchEscort(new("sh-a2"), new("st-a2")));
        Give(campaign, 17000, FleetPost, new SailConvoy(new("cv-2"), leader == "sails with her" ? [new("sh-a1"), new("sh-a2")] : [new("sh-a1")]));
        At(campaign, 20000);
        Assert.Equal(heard, Assert.Single(campaign.Reports(Chief), x => x.Reason == Reasons.SailedInConvoy).Told.Minutes);
        Assert.Equal(17000, Assert.Single(campaign.Reports(Officer), x => x.Reason == Reasons.SailedInConvoy).Told.Minutes);
    }

    [Fact]
    public void Who_takes_a_post_while_news_are_on_the_way_reads_them_when_they_arrive()
    {
        var campaign = Sailed(isInterrupted: true);
        Give(campaign, 15100, Leader, new AppointOfficer("ch-a2", FleetPost));
        At(campaign, 15400);
        Assert.Equal((15360, 15360, null), (Heard(campaign, FleetPost, EventKind.Delayed), Heard(campaign, "ch-a2", EventKind.Delayed), Heard(campaign, FleetCommander, EventKind.Delayed)));
    }

    /// <summary>At the port the commander sees that nobody came. Why, only the leader's news say.</summary>
    [Fact]
    public void Who_waits_in_the_port_is_not_told_why_before_the_news_could_reach_it()
    {
        var campaign = At(Sailed(true, LeaderAt("st-a2", 1000)), 15840);
        var judged = campaign.Reports(Leader).Single(x => x.Kind == EventKind.PromiseJudged);
        Assert.Equal((15840, Reasons.NotArrived), (judged.Told.Minutes, judged.Reason));
        Assert.Null(Heard(campaign, Leader, EventKind.Delayed));
        // The commander of the fleet reads both later, and by then the reason too.
        At(campaign, 16840);
        Assert.Equal((16000, 16840), (Heard(campaign, FleetPost, EventKind.Delayed), Heard(campaign, FleetPost, EventKind.PromiseJudged)));
        Assert.Equal(Reasons.RouteInterrupted, campaign.Reports(FleetPost).Single(x => x.Kind == EventKind.PromiseJudged).Reason);
    }

    // What a forecast gives away

    [Fact]
    public void A_forecast_shows_no_delay_before_its_news()
    {
        var (calm, late) = (Sailed(isInterrupted: false), Sailed(isInterrupted: true));
        foreach (var minute in new[] { 15000, 15200, 15359 })
        {
            Assert.Equal(Forecast(At(calm, minute)), Forecast(At(late, minute)));
            Assert.Contains("pr-1 Kept", Forecast(late));
            Assert.Equal(Forecast(calm, FleetPost), Forecast(late, FleetPost));
        }
        // From then on it is left out, because nobody knows the new arrival.
        Assert.DoesNotContain(Forecast(At(late, 15360)), x => x.StartsWith("pr-1", StringComparison.Ordinal));
        Assert.Contains("pr-1 Kept", Forecast(At(calm, 15360)));
    }

    /// <summary>The convoy is due at 15600, and the news of its delay come at 16440.</summary>
    [Theory]
    [InlineData("st-a1", true)]
    [InlineData("st-a2", false)]
    public void A_convoy_that_should_be_there_is_expected_any_minute_except_by_those_who_look_at_the_empty_port(string leaderAt, bool isExpected)
    {
        var campaign = At(Sailed(true, LeaderAt(leaderAt, 1440)), 15700);
        Assert.Equal(isExpected, Forecast(campaign).Contains("pr-1 Kept"));
    }

    /// <summary>The convoy is there at 16320, before the deadline. Where the leader is, that is news at 16680.</summary>
    [Theory]
    [InlineData("st-a1", 16680)]
    [InlineData("st-a2", 16320)]
    public void Who_knows_of_a_delay_does_not_see_the_arrival_in_a_forecast_before_its_news(string leaderAt, long seen)
    {
        var file = LeaderAt(leaderAt);
        var campaign = Sailed(true, file with
        {
            Fixture = file.Fixture! with { Promises = [file.Fixture.Promises[0] with { Deadline = 20000 }] }
        });
        foreach (var (minute, isShown) in new[] { (15359, true), (15360, false), (16319, false), (16320, seen <= 16320), (16679, seen <= 16679), (16680, true) })
            Assert.Equal((minute, isShown), (minute, Forecast(At(campaign, minute)).Contains("pr-1 Kept")));
    }

    /// <summary>The leader said nothing and is elsewhere, so the plan stood unseen. A ship short or a promise kept is not shown before the news.</summary>
    [Fact]
    public void A_forecast_does_not_give_a_sailing_away()
    {
        var file = LeaderAt("st-a2");
        var campaign = Start(file);
        Give(campaign, 14400, FleetPost, WithoutHer);
        Assert.Contains("pr-1 Missed", Forecast(campaign));
        Assert.DoesNotContain(Forecast(At(campaign, 14400)), x => x.StartsWith("pr-1", StringComparison.Ordinal));
        // The office that gave the order knew at once.
        Assert.Contains("pr-1 PartlyKept", Forecast(campaign, FleetPost));
        Assert.DoesNotContain(Forecast(At(campaign, 14759)), x => x.StartsWith("pr-1", StringComparison.Ordinal));
        Assert.Contains("pr-1 PartlyKept", Forecast(At(campaign, 14760)));
        // The office that gave the order knew at once.
    }

    /// <summary>Someone in another port sees neither who sent her away nor that she went.</summary>
    [Fact]
    public void A_missed_meeting_gives_no_sailing_away()
    {
        var seen = At(Sailed(false, Sample(1440)), 15120);
        // Both read it at the hour. The leader saw the convoy leave, and the officer was aboard.
        Assert.All(new[] { Chief, Officer }, x => Assert.Equal(Reasons.ByOffice, Judgement(seen, x)));

        // The leader comes back in time, but was at sea when the officer left.
        var file = With(Sample(1440), Chief, x => x with { Station = null, Escort = "sh-a2", Abilities = new(9, 9, 9) });
        var campaign = Start(file);
        Give(campaign, 10000, FleetPost, new DispatchEscort(new("sh-a2"), new("st-a2")));
        Give(campaign, 13500, FleetPost, new DispatchEscort(new("sh-a2"), new("st-a1")));
        Give(campaign, 14000, FleetPost, new DispatchEscort(new("sh-a1"), new("st-a2")));
        Assert.Contains("me-1 Kept", Forecast(campaign));
        // Nor does a forecast.
        Assert.DoesNotContain(Forecast(At(campaign, 14000)), x => x.StartsWith("me-1", StringComparison.Ordinal));
        At(campaign, 15120);
        Assert.Equal("st-a1", campaign.View().Escorts.Single(x => x.Id.Value == "sh-a2").Station?.Value);
        Assert.Equal((Reasons.NotArrived, Reasons.ByOffice), (Judgement(campaign, Chief), Judgement(campaign, Officer)));

        static string Judgement(Campaign from, string reader) => from.Reports(reader).Single(x => x.Kind == EventKind.CommitmentJudged).Reason;
    }

    /// <summary>
    /// The convoy left one escort short and was delayed too. The leader waits in the port at the deadline, 1440 minutes
    /// after the sailing, and can say who decided only if the news of it have come.
    /// </summary>
    [Theory]
    [InlineData(1440, Reasons.NotArrived)]
    [InlineData(1439, Reasons.ByOffice)]
    public void A_missing_convoy_gives_no_sailing_away(int delay, string reason)
    {
        var campaign = At(Sailed(true, LeaderAt("st-a2", delay), WithoutHer), 15840);
        Assert.Equal((15840, reason), campaign.Reports(Leader).Where(x => x.Kind == EventKind.PromiseJudged).Select(x => (x.Told.Minutes, x.Reason)).Single());
    }

    // What only a delay can show

    [Fact]
    public void A_change_of_the_plan_is_seen_in_the_port_and_heard_of_elsewhere()
    {
        var campaign = Start();
        Give(campaign, 13000, FleetPost, new DispatchEscort(new("sh-a1"), new("st-a2")));
        Give(campaign, 14400, FleetPost, new SailConvoy(new("cv-1"), [new("sh-a2"), new("sh-a5")]));
        At(campaign, 20000);
        // The officer who is not to sail is in the other port. The commander of the fleet sails herself.
        Assert.Equal((14400, 14400, 14760, 14760), (Heard(campaign, Harbor, EventKind.Assigned), Heard(campaign, FleetCommander, EventKind.Assigned),
            Heard(campaign, Receiver, EventKind.Assigned), Heard(campaign, Officer, EventKind.Assigned)));
    }

    /// <summary>The officer learns from the ship beside hers. The leader is not in the port, and she is aboard.</summary>
    [Fact]
    public void Everyone_aboard_hears_of_every_ship_that_leaves()
    {
        var file = LeaderAt("st-a2");
        var campaign = Start(With(file, Chief, x => x with { Station = null, Escort = "sh-a2", Abilities = new(9, 9, 9) }));
        Give(campaign, 14400, FleetPost, new SailConvoy(new("cv-1"), [new("sh-a2"), new("sh-a5")]));
        At(campaign, 14400);
        Assert.Equal(["sh-a2", "sh-a5"], campaign.Reports(Leader).Where(x => x.Kind == EventKind.Departed).Select(x => x.Facts.Ship));
        Assert.Equal(["sh-a1", "sh-a5"], campaign.Reports(Leader).Where(x => x.Kind == EventKind.Assigned).Select(x => x.Facts.Ship));
    }

    [Fact]
    public void An_answer_is_heard_at_once_in_the_same_port()
    {
        var campaign = Sailed(isInterrupted: false, instructed: Leader);
        Give(campaign, 15700, FleetPost, new DispatchEscort(new("sh-a1"), new("st-a1")));
        Give(campaign, 17500, Chief, new AnswerLetter(Letter, LetterAnswer.Promise));
        At(campaign, 17500);
        Assert.Equal((17500, 17500), (Heard(campaign, Chief, EventKind.LetterClosed), Heard(campaign, Officer, EventKind.LetterClosed)));
    }

    /// <summary>The officer sailed herself. She holds the post of the other port when the news of it come there.</summary>
    [Fact]
    public void Nobody_is_told_twice()
    {
        var campaign = Sailed(false, Sample(1440));
        Give(campaign, 15100, Leader, new AppointOfficer(Officer, Receiver));
        At(campaign, 15840);
        Assert.Equal(Officer, campaign.State.Posts.Holders[Receiver]);
        Assert.Equal(15840, Heard(campaign, Receiver, EventKind.Departed));
        Assert.Single(campaign.Reports(Officer), x => x.Kind == EventKind.Departed && x.Facts.Ship == "sh-a1");
    }

    /// <summary>Two delays, at 14999 and 15300. From the first news on the convoy is awaited, not only from the last.</summary>
    [Fact]
    public void The_first_of_two_delays_is_enough_to_know()
    {
        var file = Sample();
        var campaign = Sailed(true, file with { Fixture = file.Fixture! with { Disruptions = [.. file.Fixture.Disruptions, file.Fixture.Disruptions[0] with { Id = "di-2" }] } });
        campaign.AdvanceTo(new(15300));
        Assert.Null(campaign.Disrupt("di-2").Rejection);
        Assert.Contains("pr-1 Kept", Forecast(At(campaign, 15358)));
        Assert.DoesNotContain("pr-1 Kept", Forecast(At(campaign, 15400)));
    }

    /// <summary>The leader is aboard. She was told of the delay, and she knows that she has arrived.</summary>
    [Fact]
    public void Who_is_aboard_a_late_convoy_knows_that_it_is_there()
    {
        var file = LeaderAt("st-a2");
        file = With(file, Chief, x => x with { Station = null, Escort = "sh-a2", Abilities = new(9, 9, 9) });
        var campaign = Sailed(true, file with { Fixture = file.Fixture! with { Promises = [file.Fixture.Promises[0] with { Deadline = 20000 }] } });
        Assert.DoesNotContain("pr-1 Kept", Forecast(At(campaign, 16319)));
        Assert.Contains("pr-1 Kept", Forecast(At(campaign, 16320)));
    }

    /// <summary>The new holder of the fleet's post was not told of the delay in person. It is in the papers of the office.</summary>
    [Fact]
    public void Whoever_takes_a_post_knows_what_the_office_knows()
    {
        var file = Sample();
        file = file with { Fixture = file.Fixture! with { Promises = [file.Fixture.Promises[0] with { Deadline = 20000 }] } };
        foreach (var isInterrupted in new[] { false, true })
        {
            var campaign = Sailed(isInterrupted, file);
            Give(campaign, 15400, Leader, new AppointOfficer("ch-a2", FleetPost));
            At(campaign, 15401);
            Assert.Equal("ch-a2", campaign.State.Posts.Holders[FleetPost]);
            Assert.Equal(!isInterrupted, Forecast(campaign, FleetPost).Contains("pr-1 Kept"));
        }
    }

    /// <summary>She sees the convoy come in. That it had left is news for another four hours, but no secret.</summary>
    [Fact]
    public void Who_sees_the_convoy_arrive_knows_that_it_sailed()
    {
        var file = LeaderAt("st-a2", 1440);
        var campaign = At(Sailed(false, file with { Fixture = file.Fixture! with { Promises = [file.Fixture.Promises[0] with { Deadline = 20000 }] } }), 15599);
        Assert.DoesNotContain("pr-1 Kept", Forecast(campaign));
        Assert.Contains("pr-1 Kept", Forecast(At(campaign, 15600)));
        Assert.Null(Heard(campaign, Leader, EventKind.Departed));
    }

    /// <summary>The office gave the order and knew of the sailing at once, and its new holder reads its papers.</summary>
    [Fact]
    public void A_new_holder_knows_of_the_sailing_that_her_office_ordered()
    {
        var campaign = Sailed(false, Sample(1440));
        Give(campaign, 15100, Leader, new AppointOfficer("ch-a2", FleetPost));
        Assert.Contains("pr-1 Kept", Forecast(At(campaign, 15101), FleetPost));
    }

    /// <summary>She hears of the sailing in the post of that port. What fuel is left, only the leader's office reads.</summary>
    [Fact]
    public void A_leader_who_holds_a_post_reads_the_fuel_when_the_news_reach_the_leaders_office()
    {
        var file = With(LeaderAt("st-a2"), Chief, x => x with { Station = null, Escort = "sh-a4", Abilities = new(9, 9, 9) });
        file = With(file, Commander, x => x with { Escort = "sh-a2" });
        file = file with { Posts = [.. file.Posts.Select(x => x.Id == Harbor ? x with { Holder = Chief } : x.Id == Receiver ? x with { Holder = null } : x)] };
        var campaign = Start(file);
        Give(campaign, 1000, FleetPost, new DispatchEscort(new("sh-a3"), new("st-a2")));
        Assert.Null(At(campaign, 1359).Reports(Chief).Single(x => x.Kind == EventKind.Departed).Facts.FuelLeft);
        Assert.NotNull(At(campaign, 1360).Reports(Chief).Single(x => x.Kind == EventKind.Departed).Facts.FuelLeft);
        Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(file), campaign.Save()).Checksum());
    }

    /// <summary>However far the clock is moved at once, the same is told. The leader sails away from the meeting herself.</summary>
    [Theory]
    [InlineData(0, 14000)]
    [InlineData(0, 15120)]
    [InlineData(360, 14000)]
    [InlineData(1440, 14000)]
    public void A_reason_does_not_depend_on_the_step_of_the_clock(int delay, long sails)
    {
        Campaign Play(long step)
        {
            var campaign = Start(With(Sample(delay), Chief, x => x with { Station = null, Escort = "sh-a2", Abilities = new(9, 9, 9) }));
            Give(campaign, sails, FleetPost, new DispatchEscort(new("sh-a2"), new("st-a2")), instructed: Leader);
            while (campaign.Now.Minutes < 20000) campaign.AdvanceTo(new(Math.Min(20000, campaign.Now.Minutes + step)));
            return campaign;
        }
        var campaigns = new long[] { 20000, 500, 7, 1 }.Select(Play).ToList();
        Assert.All(campaigns, x => Assert.Equal(campaigns[0].Checksum(), x.Checksum()));
        var reason = campaigns[0].Reports(Officer).Single(x => x.Kind == EventKind.CommitmentJudged).Reason;
        Assert.Equal(delay == 1440 ? Reasons.NotArrived : Reasons.ByLeader, reason);
    }

    // Nothing else changes

    [Fact]
    public void What_happens_does_not_depend_on_when_it_is_heard()
    {
        foreach (var isInterrupted in new[] { false, true })
        {
            var campaigns = new[] { 0, 1, 360, 1440 }.Select(delay => At(Sailed(isInterrupted, Sample(delay)), 40000)).ToList();
            foreach (var campaign in campaigns.Skip(1))
            {
                Assert.Equal(campaigns[0].View().Log, campaign.View().Log);
                Assert.Equal(campaigns[0].State.Events.Kept, campaign.State.Events.Kept);
                Assert.Equal(campaigns[0].State.Society.Trusts, campaign.State.Society.Trusts);
                Assert.Empty(campaign.State.Knowledge.OnTheWay);
                // In the end each of them has heard the same.
                foreach (var reader in new[] { Leader, FleetPost, Harbor, Receiver, Chief, Officer, Commander, FleetCommander })
                    Assert.Equal(campaigns[0].Reports(reader).Select(x => (x.Time, x.Kind, x.Facts.Ship)).Order(), campaign.Reports(reader).Select(x => (x.Time, x.Kind, x.Facts.Ship)).Order());
            }
        }
    }

    [Fact]
    public void A_reload_while_news_are_on_the_way_changes_nothing()
    {
        var end = At(Sailed(isInterrupted: true), 20000).Checksum();
        foreach (var minute in new[] { 15000, 15001, 15359, 15360, 15840, 16199, 16200, 16320, 16679, 16680 })
        {
            var campaign = At(Sailed(isInterrupted: true), minute);
            Assert.Equal(end, At(Campaign.Load(Scenario.From(Sample()), campaign.Save()), 20000).Checksum());
        }
    }

    [Fact]
    public void News_that_could_not_be_on_the_way_are_refused()
    {
        var campaign = At(Sailed(isInterrupted: true), 15359);
        foreach (var (name, edit) in new (string, Action<JsonNode>)[]
        {
            ("no arrival", s => s["pending"]!.AsArray().Remove(Pending(s))),
            ("another arrival", s => Pending(s)["time"] = 15361),
            ("another phase", s => Pending(s)["phase"] = 60),
            ("an unknown event", s => Pending(s)["news"] = 999),
            ("nothing on the way", s => s["news"]!.AsArray().RemoveAt(0)),
            ("nobody hears", s => (s["news"]![0]!["readers"], s["news"]![0]!["reasons"]) = (new JsonArray(), new JsonArray())),
            ("a stranger hears", s => s["news"]![0]!["readers"]![0] = "nobody"),
            ("twice the same", s => s["news"]![0]!["readers"]![1] = (string)s["news"]![0]!["readers"]![0]!),
            ("a reason too few", s => s["news"]![0]!["reasons"]!.AsArray().RemoveAt(0)),
            ("another order", s => s["news"]![0]!["order"] = "po-af/1"),
            ("heard too early", s => HeardLate(s, (int)Pending(s)["news"]!)),
        })
        {
            var error = Record.Exception(() => Campaign.Load(Scenario.From(Sample()), SaveTests.Edited(campaign.Save(), edit)));
            Assert.True(error is InvalidDataException { Message: SaveCodes.Invalid }, $"{name}: {error}");
        }

        static JsonNode Pending(JsonNode state) => state["pending"]!.AsArray().First(x => x!["news"] is not null)!;
        static void HeardLate(JsonNode state, int number)
        {
            var reader = state["readers"]!.AsArray().Single(x => (string)x!["id"]! == Leader)!;
            reader["events"]!.AsArray().Add(number);
            reader["reasons"]!.AsArray().Add(Reasons.RouteInterrupted);
            reader["as"]!.AsArray().Add(2 + 4);
        }
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(1441)]
    [InlineData(null)]
    public void A_scenario_says_how_long_news_take_and_at_most_a_day(int? delay) =>
        Assert.Equal("NEWS", Assert.Throws<InvalidDataException>(() => Start(Sample() with { NewsDelay = delay })).Message);

    [Fact]
    public void A_line_of_the_command_names_both_times_only_if_they_differ()
    {
        var campaign = At(Sailed(isInterrupted: true), 15360);
        Assert.EndsWith(" | told Day 11 16:00", string.Join('|', Describe.Report(campaign.Reports(Leader).First(x => x.Kind == EventKind.Delayed)).Split('|').Take(2)).TrimEnd(), StringComparison.Ordinal);
        Assert.DoesNotContain("told", Describe.Report(campaign.Reports(Officer).First(x => x.Kind == EventKind.Delayed)), StringComparison.Ordinal);
    }

    /// <summary>It gave no order, so the convoy did not sail. That is not the same as one that did not come.</summary>
    [Fact]
    public void The_office_of_a_fleet_knows_that_it_never_sent_the_convoy() =>
        Assert.Equal(Reasons.NotSailed, At(Start(), 16200).Reports(FleetPost).Single(x => x.Kind == EventKind.PromiseJudged).Reason);

    // What the leader's screens say

    private static Desk.LeaderFacts Seen(Campaign campaign, ScenarioV2 file) => new(campaign, Desk.Demonstration.Convoy(Scenario.From(file), campaign.Save()));

    [Theory]
    [InlineData("st-a1", 360, 14399, "st-a1", false)]
    [InlineData("st-a1", 360, 14999, null, true)]
    [InlineData("st-a1", 360, 15959, null, true)]
    [InlineData("st-a1", 360, 15960, "st-a2", true)]
    // From the other end she hears of the departure late, and sees the ships come in.
    [InlineData("st-a2", 1000, 15399, "st-a1", false)]
    [InlineData("st-a2", 1000, 15400, null, true)]
    [InlineData("st-a2", 1000, 15600, "st-a2", true)]
    public void The_desk_shows_a_ship_and_the_fuel_as_the_leader_last_heard(string leaderAt, int delay, long minute, string? port, bool hasPaid)
    {
        var file = LeaderAt(leaderAt, delay);
        var campaign = minute < 14400 ? At(Start(file), minute) : At(Sailed(false, file), minute);
        var facts = Seen(campaign, file);
        var before = file.Stations.Single(x => x.Id == "st-a1").Fuel;
        var after = Sailed(false, file).View().Stations.Single(x => x.Id.Value == "st-a1").Fuel;
        Assert.True(after < before);
        Assert.Equal((port, hasPaid ? after : before!.Value), (facts.PortOf(file.Escorts.Single(x => x.Id == "sh-a1")), facts.Stock("st-a1")!.Fuel));
    }

    [Fact]
    public void A_ship_that_arrives_and_leaves_in_one_minute_is_at_sea()
    {
        var file = LeaderAt("st-a2");
        var campaign = Sailed(false, file);
        Give(campaign, 15600, FleetPost, new DispatchEscort(new("sh-a1"), new("st-a1")));
        At(campaign, 15600);
        Assert.Equal([15600, 15600], campaign.Reports(Leader).Where(x => x.Facts.Ship == "sh-a1" && x.Time.Minutes == 15600).Select(x => x.Told.Minutes));
        Assert.Null(Seen(campaign, file).PortOf(file.Escorts.Single(x => x.Id == "sh-a1")));
    }

    /// <summary>Two ships leave in one minute, and the leader hears of the second one first.</summary>
    [Fact]
    public void The_desk_shows_the_fuel_after_the_last_of_two_departures()
    {
        var file = LeaderAt("st-a2");
        var campaign = Start(file);
        Give(campaign, 1000, FleetPost, new DispatchEscort(new("sh-a3"), new("st-a2")));
        Assert.Null(campaign.Submit(new(FleetPost, campaign.NextNumber(FleetPost), new DispatchEscort(new("sh-a5"), new("st-a2"))) { AskedLeader = Leader }).Rejection);
        At(campaign, 1360);
        Assert.Equal([1000, 1360], campaign.Reports(Leader).Where(x => x.Kind == EventKind.Departed).Select(x => x.Told.Minutes));
        Assert.Equal(campaign.View().Stations.Single(x => x.Id.Value == "st-a1").Fuel, Seen(campaign, file).Stock("st-a1")!.Fuel);
    }

    [Fact]
    public void A_late_word_of_the_departure_does_not_send_a_ship_back_to_sea()
    {
        // The way is shorter than the news.
        var file = LeaderAt("st-a2", 1440);
        var facts = Seen(At(Sailed(false, file), 15840), file);
        var told = facts.Reports.Where(x => x.Facts.Ship == "sh-a1").ToList();
        Assert.Equal([EventKind.Arrived, EventKind.Departed], told.Select(x => x.Kind));
        Assert.Equal("st-a2", facts.PortOf(file.Escorts.Single(x => x.Id == "sh-a1")));
    }
}
