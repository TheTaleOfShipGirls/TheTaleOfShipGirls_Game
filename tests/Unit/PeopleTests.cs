using System.Collections.Immutable;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.People;
using Xunit;

namespace Maritime.Tests;

/// <summary>
/// ch-a0 leads from st-a1 and is to meet ch-a1 (ship sh-a1) there at 15120. The convoy cv-1 is planned with sh-a1
/// and sh-a2. Two escorts are promised to po-a2 (ch-a3) by 15840. ch-a4 commands the fleet.
/// </summary>
public class PeopleTests
{
    private const string Leader = "leader:gov-a", FleetPost = "po-af", Harbor = "po-a1", Receiver = "po-a2";
    private const string Chief = "ch-a0", Officer = "ch-a1", Commander = "ch-a3", FleetCommander = "ch-a4";
    private const string Letter = "letter:me-1", Offer = "offer:me-1";
    private static readonly SailConvoy Both = Sail("cv-1", "sh-a1", "sh-a2"), WithoutHer = Sail("cv-1", "sh-a2");
    private static readonly string[] Observers =
        ["leader:gov-a", "leader:gov-b", "po-a1", "po-a2", "po-af", "po-b1", "ch-a0", "ch-a1", "ch-a2", "ch-a3", "ch-a4", "ch-b2"];

    private static ScenarioV2 Sample()
    {
        using var file = File.OpenRead(Repo.PathTo("samples/convoy.json"));
        return new JsonScenarioSource(allowFixture: true).Load(file).Details!;
    }

    /// <summary>More fuel, and a second convoy that she could join.</summary>
    private static ScenarioV2 Longer()
    {
        var file = Sample();
        return file with
        {
            Stations = [.. file.Stations.Select(x => x with { Fuel = 500 })],
            Fixture = file.Fixture! with { Convoys = [.. file.Fixture.Convoys, new("cv-2", "fl-a", "st-a1", "st-a2", ["sh-a1", "sh-a3"])] }
        };
    }

    private static ScenarioV2 Held(ScenarioV2 file, string post, string? holder) =>
        file with { Posts = [.. file.Posts.Select(x => x.Id == post ? x with { Holder = holder } : x)] };

    private static SailConvoy Sail(string convoy, params string[] ships) => new(new(convoy), ships.Select(ship => new EscortId(ship)));
    private static DispatchEscort Send(string ship, string to) => new(new(ship), new(to));
    private static Campaign Start(ScenarioV2? file = null) => Campaign.Start(Scenario.From(file ?? Sample()), 7);

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    /// <summary>The order acts at this minute.</summary>
    private static Campaign Do(Campaign campaign, long minute, string office, Command command, bool instructed = false)
    {
        Submit(At(campaign, minute - 1), office, command, instructed);
        return At(campaign, minute);
    }

    private static void Submit(Campaign campaign, string office, Command command, bool instructed = false, Decider by = default)
    {
        var given = campaign.Submit(new(office, campaign.NextNumber(office), command) { InstructedBy = instructed ? Leader : null, DecidedBy = by });
        Assert.True(given.IsQueued, given.Rejection);
    }

    private static int Trust(Campaign campaign, string from, string to = Chief) => campaign.State.Society.TrustOf(from, to).Value;
    private static CommitmentView Commitment(Campaign campaign, string id = "me-1") => campaign.View().People.Commitments.Single(x => x.Id == id);
    private static LetterView? Mail(Campaign campaign) => campaign.View().People.Letters.SingleOrDefault();
    private static PromiseView Promised(Campaign campaign) => campaign.View().People.Promises.Single();
    private static PostView Held(Campaign campaign, string id) => campaign.View().People.Posts.Single(post => post.Id == id);
    private static string? Refused(Campaign campaign) => (campaign.View().Log[^1] as OrderRefused)?.Code;

    private static Campaign Branch(string name, ScenarioV2? file = null)
    {
        var campaign = Do(Start(file), 14400, FleetPost, name == "at-home" ? WithoutHer : Both, instructed: true);
        if (name == "interrupted") At(campaign, 14999).Disrupt("di-1");
        return campaign;
    }

    // The three runs

    [Theory]
    [InlineData("on-time", "sent", 15600, "kept", 2, 50)]
    [InlineData("at-home", "stays", 15120, "short", 1, 47)]
    [InlineData("interrupted", "sent", 16320, "missed", 0, 50)]
    public void Each_run_ends_with_the_planned_people_and_promises(string name, string she, long sent, string promise, int supplied, int commander)
    {
        var meets = she == "stays";
        var campaign = At(Branch(name), 15119);
        Assert.Equal(Outcome.Open, Commitment(campaign).Outcome);
        Assert.Equal((meets ? Outcome.Kept : Outcome.Missed, !meets), (Commitment(At(campaign, 15120)).Outcome, Commitment(campaign).IsMakersFault));
        if (sent > 15120) Assert.Null(Mail(At(campaign, sent - 1)));
        Assert.Equal((new SimTime(sent), new SimTime(sent + 4320), null, meets ? CommitmentKind.Voyage : CommitmentKind.Meeting),
            (Mail(At(campaign, sent))!.Sent, Mail(campaign)!.ReplyBy, Mail(campaign)!.Answer, Mail(campaign)!.Offer));
        if (sent < 15840) Assert.Equal(Outcome.Open, Promised(At(campaign, 15839)).Outcome);
        At(campaign, Math.Max(15840, sent));
        Assert.Equal((promise switch { "kept" => Outcome.Kept, "short" => Outcome.PartlyKept, _ => Outcome.Missed }, supplied),
            (Promised(campaign).Outcome, Promised(campaign).Supplied));
        Assert.Equal((meets ? 54 : 44, commander), (Trust(campaign, Officer), Trust(campaign, Commander)));

        // Nothing is judged or sent again.
        At(campaign, 60000);
        Assert.Equal((meets ? 54 : 44, commander), (Trust(campaign, Officer), Trust(campaign, Commander)));
        Assert.Equal(LetterAnswer.NoReply, Mail(campaign)!.Answer);
        Assert.Equal(new StandingView(Officer, Chief, meets ? Standing.Warmer : Standing.Cooler), campaign.View().People.Standings[0]);
        Assert.Equal(commander == 50 ? 1 : 2, campaign.View().People.Standings.Count);
    }

    [Theory]
    [InlineData("on-time", LetterAnswer.Explain, 47)]
    [InlineData("at-home", LetterAnswer.Explain, 57)]
    [InlineData("interrupted", LetterAnswer.Explain, 47)]
    [InlineData("on-time", LetterAnswer.Promise, 45)]
    [InlineData("at-home", LetterAnswer.Promise, 55)]
    [InlineData("interrupted", LetterAnswer.Promise, 45)]
    public void An_answer_changes_trust_once_and_settles_or_offers(string name, LetterAnswer answer, int trust)
    {
        var campaign = Do(Branch(name), 17000, Chief, new AnswerLetter(Letter, answer));
        Assert.Equal((trust, answer), (Trust(campaign, Officer), Mail(campaign)!.Answer));
        Assert.Equal(answer == LetterAnswer.Explain && name != "at-home", Commitment(campaign).IsSettled);
        Assert.Equal(answer == LetterAnswer.Promise ? 2 : 1, campaign.View().People.Commitments.Count);
        if (answer == LetterAnswer.Promise)
            Assert.Equal((new SimTime(57600), Outcome.Open, name == "at-home" ? null : "st-a1", Chief, Officer),
                (Commitment(campaign, Offer).Due, Commitment(campaign, Offer).Outcome, Commitment(campaign, Offer).Station,
                    Commitment(campaign, Offer).By, Commitment(campaign, Offer).To));
        Assert.Equal(trust, Trust(At(campaign, 57599), Officer));
    }

    [Theory]
    [InlineData("on-time", LetterAnswer.Explain)]
    [InlineData("at-home", LetterAnswer.Promise)]
    [InlineData("interrupted", LetterAnswer.Promise)]
    public void A_reload_at_any_important_minute_changes_nothing(string name, LetterAnswer answer)
    {
        long[] around = [14400, 15000, 15120, 15600, 15840, 16320, 17000, 19440, 19920, 20640, 57600];
        Campaign plain = Start(), reloaded = Start();
        foreach (var minute in around.SelectMany(x => new[] { x - 1, x, x + 1 }))
        {
            foreach (var campaign in new[] { plain, reloaded })
            {
                At(campaign, minute);
                if (minute == 14399) Submit(campaign, FleetPost, name == "at-home" ? WithoutHer : Both, true);
                if (minute == 14999 && name == "interrupted") campaign.Disrupt("di-1");
                if (minute == 16999) Submit(campaign, Chief, new AnswerLetter(Letter, answer));
            }
            var save = reloaded.Save();
            reloaded = Campaign.Load(Scenario.From(Sample()), save);
            Assert.Equal(save, reloaded.Save());
            Assert.Equal(plain.Checksum(), reloaded.Checksum());
        }
        Assert.Equal(Observers.SelectMany(plain.Reports), Observers.SelectMany(reloaded.Reports));
    }

    // Who is at fault

    [Fact]
    public void An_order_that_the_leader_did_not_give_costs_the_leader_nothing()
    {
        var campaign = At(Do(Start(), 14400, FleetPost, Both), 30000);
        Assert.Equal((Outcome.Missed, false), (Commitment(campaign).Outcome, Commitment(campaign).IsMakersFault));
        Assert.Equal(new Cause("po-af/1", FleetCommander, false, 1), campaign.State.Society.Commitments["me-1"].Cause);
        Assert.Equal(Reasons.ByOffice, campaign.Reports(Officer).Single(x => x.Kind == EventKind.CommitmentJudged).Reason);
        Assert.Null(Mail(campaign));

        // The same for a convoy that sails one short by the fleet's own order.
        campaign = At(Do(Start(), 14400, FleetPost, WithoutHer), 30000);
        Assert.Equal(Outcome.PartlyKept, Promised(campaign).Outcome);
        Assert.Equal(Reasons.ByOffice, campaign.Reports(Receiver).Single(x => x.Kind == EventKind.PromiseJudged).Reason);
        Assert.Equal((54, 50), (Trust(campaign, Officer), Trust(campaign, Commander)));
        Assert.Null(Mail(campaign));
    }

    [Theory]
    [InlineData(12719, true)]   // Out and back takes 2400 minutes. She is back at 15119.
    [InlineData(12720, true)]   // She arrives in the minute of the meeting.
    [InlineData(12721, false)]
    public void Planned_times_decide_whether_an_order_broke_the_meeting(long leaves, bool keeps)
    {
        var campaign = Do(Start(), leaves, FleetPost, Send("sh-a1", "st-a2"), true);
        Do(campaign, leaves + 1200, FleetPost, Send("sh-a1", "st-a1"));
        At(campaign, 15120);
        Assert.Equal((keeps ? Outcome.Kept : Outcome.Missed, keeps ? 54 : 44), (Commitment(campaign).Outcome, Trust(campaign, Officer)));
        Assert.Equal(!keeps, Commitment(campaign).IsMakersFault);
        Assert.Equal(keeps, campaign.State.Society.Commitments["me-1"].Cause is null);
    }

    [Fact]
    public void A_departure_in_the_minute_of_the_meeting_misses_it()
    {
        var campaign = Do(Start(), 15120, FleetPost, Both, true);
        Assert.Equal((Outcome.Missed, 44), (Commitment(campaign).Outcome, Trust(campaign, Officer)));
        Assert.Equal(Outcome.Kept, Commitment(Do(Start(), 15121, FleetPost, Both, true)).Outcome);
    }

    [Fact]
    public void Doing_nothing_about_an_officer_who_is_elsewhere_is_the_leaders_fault()
    {
        var file = Sample();
        file = file with { Fixture = file.Fixture! with { Meetings = [new("me-1", "st-a1", 15120, Chief, Commander)] } };
        var campaign = At(Start(file), 15120);
        Assert.Equal((true, 44), (Commitment(campaign).IsMakersFault, Trust(campaign, Commander)));
        // A late rescue by the fleet does not take the blame.
        campaign = At(Do(Start(file), 14500, FleetPost, Send("sh-a4", "st-a1")), 15120);
        Assert.Equal((true, 44), (Commitment(campaign).IsMakersFault, Trust(campaign, Commander)));
        Assert.Equal(54, Trust(At(Do(Start(file), 13920, FleetPost, Send("sh-a4", "st-a1")), 15120), Commander));
    }

    [Theory]
    [InlineData(true, 44)]
    [InlineData(false, 50)]
    public void A_leader_with_a_ship_can_be_the_one_who_is_absent(bool byLeader, int trust)
    {
        var file = Sample();
        file = file with { Characters = [.. file.Characters.Select(x => x.Id == Chief ? x with { Station = null, Escort = "sh-a2", Abilities = new(9, 9, 9) } : x)] };
        var campaign = At(Do(Start(file), 14400, FleetPost, Send("sh-a2", "st-a2"), byLeader), 15120);
        Assert.Equal((Outcome.Missed, byLeader, trust), (Commitment(campaign).Outcome, Commitment(campaign).IsMakersFault, Trust(campaign, Officer)));
    }

    [Fact]
    public void A_delay_on_the_way_to_a_meeting_is_nobodys_fault()
    {
        var file = Sample();
        file = file with
        {
            Fixture = file.Fixture! with { Meetings = [new("me-1", "st-a2", 15700, "ch-a0", Officer)] },
            Characters = [.. file.Characters.Select(x => x.Id == Chief ? x with { Station = "st-a2" } : x)]
        };
        Assert.Equal((Outcome.Kept, 54), (Commitment(At(Branch("on-time", file), 15700)).Outcome, Trust(At(Branch("on-time", file), 15700), Officer)));
        var late = At(Branch("interrupted", file), 15700);
        Assert.Equal((Outcome.Missed, false, 50), (Commitment(late).Outcome, Commitment(late).IsMakersFault, Trust(late, Officer)));
        Assert.Equal(Reasons.DelayedAtSea, late.Reports(Officer)[^1].Reason);
        // The leader waits ashore, but the office was told.
        Assert.Equal(Reasons.DelayedAtSea, late.Reports(Chief)[^1].Reason);
        Assert.Equal("Delayed sh-a1@15000", Why(late, EventKind.CommitmentJudged));
    }

    [Theory]
    [InlineData(true, 44)]   // The leader's order could not arrive in time.
    [InlineData(false, 50)]
    public void A_convoy_that_was_sent_too_late_misses_the_promise(bool byLeader, int trust)
    {
        var campaign = At(Do(Start(), 14641, FleetPost, Both, byLeader), 15840);
        Assert.Equal((Outcome.Missed, 0, trust), (Promised(campaign).Outcome, Promised(campaign).Supplied, Trust(campaign, Commander)));
        Assert.Equal(Outcome.Kept, Promised(At(Do(Start(), 14640, FleetPost, Both, byLeader), 15840)).Outcome);
    }

    [Fact]
    public void A_convoy_one_short_costs_the_same_whether_or_not_it_was_also_delayed()
    {
        var campaign = At(Start(), 14399);
        Submit(campaign, FleetPost, WithoutHer, true);
        At(campaign, 14999).Disrupt("di-1");
        Assert.Equal((Outcome.Missed, 47), (Promised(At(campaign, 15840)).Outcome, Trust(campaign, Commander)));
    }

    [Fact]
    public void A_convoy_that_never_sailed_is_missed_and_an_extra_escort_does_no_harm()
    {
        var campaign = At(Start(), 15840);
        Assert.Equal((Outcome.Missed, 50), (Promised(campaign).Outcome, Trust(campaign, Commander)));
        Assert.Equal((Reasons.NotSailed, Reasons.NotArrived), (campaign.Reports(FleetPost)[^1].Reason, campaign.Reports(Receiver)[^1].Reason));
        campaign = At(Do(Start(), 14400, FleetPost, Sail("cv-1", "sh-a1", "sh-a2", "sh-a3"), true), 15840);
        Assert.Equal((Outcome.Kept, 3), (Promised(campaign).Outcome, Promised(campaign).Supplied));
    }

    [Fact]
    public void An_officer_whom_someone_else_sent_away_long_before_costs_the_leader_nothing()
    {
        // She arrives elsewhere long before the meeting, and nobody brings her back.
        var campaign = At(Do(Start(), 100, FleetPost, Send("sh-a1", "st-a2")), 15120);
        Assert.Equal((Outcome.Missed, false, 50), (Commitment(campaign).Outcome, Commitment(campaign).IsMakersFault, Trust(campaign, Officer)));
        Assert.Contains("Arrived:sh-a1@1300:ARRIVED_IN_TIME", Seen(campaign, Officer));
    }

    // When she writes

    [Fact]
    public void A_kept_meeting_brings_a_letter_only_about_a_convoy_that_left_her_behind_before_it()
    {
        // The convoy leaves after the meeting, or in its minute.
        Assert.Null(Mail(At(Do(Start(), 15121, FleetPost, WithoutHer, true), 30000)));
        Assert.Equal(new SimTime(15120), Mail(At(Do(Start(), 15120, FleetPost, WithoutHer, true), 30000))!.Sent);
        // The convoy was never to include her.
        Assert.Null(Mail(At(Do(Start(WithConvoys(new Convoy("cv-2", "fl-a", "st-a1", "st-a2", ["sh-a3"]))), 14400, FleetPost, Sail("cv-2", "sh-a3"), true), 30000)));
        // She sailed with it and came back in time.
        var campaign = Do(Start(), 100, FleetPost, Both, true);
        Do(campaign, 2000, FleetPost, Send("sh-a1", "st-a1"));
        Assert.Equal(Outcome.Kept, Commitment(At(campaign, 30000)).Outcome);
        Assert.Null(Mail(campaign));
    }

    [Theory]
    [InlineData(8060, 54800, 57600)]     // She lands at 54700. The due minute stays.
    [InlineData(8060, 57599, 57600)]
    [InlineData(8060, 57600, 100800)]    // Answered in the due minute itself. Thirty days from the answer.
    [InlineData(8800, 58500, 100800)]    // She lands at 58400.
    public void A_promise_after_a_very_long_voyage_still_gets_time(int distance, long answered, long due)
    {
        var file = Sample();
        file = file with
        {
            Routes = [.. file.Routes.Select(x => x with { DistanceNm = distance })],
            Escorts = [.. file.Escorts.Select(x => x with { BurnMilliPerNm = 1 })]
        };
        var campaign = At(Do(Start(file), 14400, FleetPost, Both, true), 14400 + distance * 5);
        Assert.Equal(new SimTime(14400 + distance * 5), Mail(campaign)!.Sent);
        Do(campaign, answered, Chief, new AnswerLetter(Letter, LetterAnswer.Promise));
        Assert.Equal(new SimTime(due), Commitment(campaign, Offer).Due);
        Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(file), campaign.Save()).Checksum());
    }

    // The new commitment

    private static Campaign PromisedAgain(string branch) => Do(Branch(branch, Longer()), 17000, Chief, new AnswerLetter(Letter, LetterAnswer.Promise));

    [Fact]
    public void A_new_meeting_is_kept_as_soon_as_she_is_back()
    {
        var campaign = Do(PromisedAgain("on-time"), 20000, FleetPost, Send("sh-a1", "st-a1"));
        Assert.Equal(Outcome.Open, Commitment(At(campaign, 21199), Offer).Outcome);
        Assert.False(Commitment(campaign).IsSettled);
        Assert.Equal((Outcome.Kept, 49), (Commitment(At(campaign, 21200), Offer).Outcome, Trust(campaign, Officer)));
        Assert.True(Commitment(campaign).IsSettled);
        Assert.Equal(49, Trust(At(campaign, 60000), Officer));
        Assert.Single(campaign.View().People.Letters);
    }

    [Theory]
    [InlineData(56400, Outcome.Kept, 49)]
    [InlineData(56401, Outcome.Missed, 39)]
    public void A_new_meeting_must_be_kept_by_its_due_minute(long leaves, Outcome outcome, int trust)
    {
        var campaign = Do(PromisedAgain("on-time"), leaves, FleetPost, Send("sh-a1", "st-a1"));
        Assert.Equal((outcome, trust), (Commitment(At(campaign, 57600), Offer).Outcome, Trust(campaign, Officer)));
        Assert.Equal(outcome == Outcome.Kept, Commitment(campaign).IsSettled);
        Assert.Equal(outcome == Outcome.Missed, Commitment(campaign, Offer).IsMakersFault);
        Assert.Equal(trust, Trust(At(campaign, 60000), Officer));
    }

    [Fact]
    public void A_place_in_the_next_convoy_is_kept_when_she_sails()
    {
        var campaign = Do(PromisedAgain("at-home"), 20000, FleetPost, Sail("cv-2", "sh-a1", "sh-a3"));
        Assert.Equal((Outcome.Kept, 59), (Commitment(campaign, Offer).Outcome, Trust(campaign, Officer)));
        Assert.Equal(59, Trust(At(campaign, 60000), Officer));
    }

    [Theory]
    [InlineData(null, true, 49)]
    [InlineData(true, true, 49)]
    [InlineData(false, false, 55)]
    public void A_place_in_the_next_convoy_is_missed_by_silence_or_by_the_order_that_left_her_behind(bool? byLeader, bool isFault, int trust)
    {
        var campaign = PromisedAgain("at-home");
        if (byLeader is { } instructed) Do(campaign, 20000, FleetPost, Sail("cv-2", "sh-a3"), instructed);
        // To travel alone is no place in a convoy.
        Do(campaign, 21000, FleetPost, Send("sh-a1", "st-a2"));
        Assert.Equal(Outcome.Open, Commitment(At(campaign, 57599), Offer).Outcome);
        At(campaign, 57600);
        Assert.Equal((Outcome.Missed, isFault, trust), (Commitment(campaign, Offer).Outcome, Commitment(campaign, Offer).IsMakersFault, Trust(campaign, Officer)));
    }

    private static ScenarioV2 WithConvoys(params Convoy[] convoys)
    {
        var file = Longer();
        return file with { Fixture = file.Fixture! with { Convoys = [file.Fixture.Convoys[0], .. convoys] } };
    }

    [Fact]
    public void Only_the_first_convoy_of_her_own_fleet_can_leave_her_behind()
    {
        var file = WithConvoys(new("cv-2", "fl-a", "st-a1", "st-a2", ["sh-a1"]), new("cv-3", "fl-a", "st-a1", "st-a2", ["sh-a5"]), new("cv-4", "fl-d", "st-a1", "st-a2", ["sh-a3"]));
        file = file with
        {
            Fleets = [.. file.Fleets, new("fl-d", "gov-a")],
            Posts = [.. file.Posts, new("po-ad", Post.FleetKind, "fl-d", "ch-a2")],
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a3" ? x with { Fleet = "fl-d" } : x)]
        };
        file = Held(file, Harbor, null);
        Campaign Again() => Do(Do(Start(file), 14400, FleetPost, WithoutHer, true), 17000, Chief, new AnswerLetter(Letter, LetterAnswer.Promise));

        // The fleet's own order was first. A later instruction does not move the blame.
        var campaign = Do(Do(Again(), 20000, FleetPost, Sail("cv-3", "sh-a5")), 21000, FleetPost, Sail("cv-2", "sh-a4", "sh-a1"), true);
        Assert.Equal(OrderCodes.Elsewhere, Refused(campaign));
        Do(campaign, 22300, FleetPost, Send("sh-a5", "st-a1"));
        Do(campaign, 24000, FleetPost, Sail("cv-2", "sh-a5"), true);
        Assert.Equal((Outcome.Missed, false), (Commitment(At(campaign, 57600), Offer).Outcome, Commitment(campaign, Offer).IsMakersFault));

        // The convoy of another fleet is no reason.
        campaign = At(Do(Again(), 20000, "po-ad", Sail("cv-4", "sh-a3")), 57600);
        Assert.True(Commitment(campaign, Offer).IsMakersFault);
        Assert.Equal(Reasons.NoOrder, campaign.Reports(Officer)[^1].Reason);
    }

    // Letters

    [Fact]
    public void Only_the_addressee_answers_and_only_once()
    {
        var campaign = At(Branch("on-time"), 15599);
        var explain = new AnswerLetter(Letter, LetterAnswer.Explain);
        Assert.Equal(OrderCodes.UnknownLetter, campaign.Preview(explain, Chief));
        At(campaign, 16000);
        Assert.Equal(OrderCodes.Command, campaign.Submit(new(Chief, 1, new AnswerLetter(Letter, LetterAnswer.NoReply))).Rejection);
        Assert.Equal(OrderCodes.Command, campaign.Submit(new(Chief, 1, new AnswerLetter(Letter, (LetterAnswer)9))).Rejection);

        Do(campaign, 17000, Chief, explain);
        var once = campaign.Checksum();
        // The same order delivered twice.
        campaign.Submit(new(Chief, 1, explain));
        Assert.Equal(once, campaign.Checksum());
        Assert.Equal(OrderCodes.AlreadyAnswered, Refused(Do(campaign, 18440, Chief, new AnswerLetter(Letter, LetterAnswer.Promise))));
        Assert.Equal((47, LetterAnswer.Explain), (Trust(At(campaign, 30000), Officer), Mail(campaign)!.Answer));
    }

    [Fact]
    public void A_stranger_cannot_find_out_whether_a_letter_was_written()
    {
        var explain = new AnswerLetter(Letter, LetterAnswer.Explain);
        foreach (var stranger in new[] { "ch-b1", Officer, "ch-a2", Leader, FleetPost })
        {
            Campaign written = At(Branch("on-time"), 17000), none = At(Start(), 100);
            Assert.Equal((true, false), (Mail(written) is not null, Mail(none) is not null));
            foreach (var campaign in new[] { written, none })
            {
                Assert.Equal(OrderCodes.UnknownLetter, campaign.Preview(explain, stranger));
                Assert.Equal(OrderCodes.UnknownLetter, Refused(Do(campaign, campaign.Now.Minutes + 1, stranger, explain)));
                Assert.Equal(OrderCodes.UnknownLetter, campaign.Reports(stranger)[^1].Reason);
            }
        }
    }

    [Fact]
    public void The_newer_of_two_answers_in_one_minute_counts()
    {
        var campaign = At(Branch("on-time"), 16999);
        Submit(campaign, Chief, new AnswerLetter(Letter, LetterAnswer.Explain));
        Submit(campaign, Chief, new AnswerLetter(Letter, LetterAnswer.Promise));
        Assert.Equal((LetterAnswer.Promise, 45), (Mail(At(campaign, 17000))!.Answer, Trust(campaign, Officer)));
        Assert.Equal(1, campaign.Reports(Chief).Count(x => x.Kind == EventKind.Replaced));
    }

    [Fact]
    public void An_answer_in_the_last_minute_counts_and_the_default_applies_after_it()
    {
        Assert.Equal(47, Trust(Do(Branch("on-time"), 19920, Chief, new AnswerLetter(Letter, LetterAnswer.Explain)), Officer));
        var campaign = At(Branch("on-time"), 19919);
        Assert.Null(Mail(campaign)!.Answer);
        Assert.Equal(LetterAnswer.NoReply, Mail(campaign)!.Default);
        Assert.Equal(LetterAnswer.NoReply, Mail(At(campaign, 19920))!.Answer);
        Assert.Equal(Reasons.Default, campaign.Reports(Officer)[^1].Reason);
        Assert.Equal(OrderCodes.Expired, Refused(Do(campaign, 19921, Chief, new AnswerLetter(Letter, LetterAnswer.Explain))));
        Assert.Equal(44, Trust(campaign, Officer));
    }

    // Trust

    [Fact]
    public void Trust_stays_within_its_limits_and_the_deeds_of_a_minute_are_added_first()
    {
        Society Weigh(int from, params Deed[] deeds) => deeds.Aggregate(new Society { Trusts = Society.Sorted([new Trust("a", "b", from)], Society.Key) },
            (society, deed) => society.Remember("a", "b", deed)).WeighDeeds();
        Assert.Equal(100, Weigh(98, Deed.KeptCommitment).TrustOf("a", "b").Value);
        Assert.Equal(0, Weigh(5, Deed.FailedConvoy).TrustOf("a", "b").Value);
        Assert.Equal(97, Weigh(99, Deed.KeptCommitment, Deed.BrokeCommitment).TrustOf("a", "b").Value);
        Assert.Equal(97, Weigh(99, Deed.BrokeCommitment, Deed.KeptCommitment).TrustOf("a", "b").Value);
        // One direction only, nothing toward oneself, and no trace at the start value.
        Assert.Equal(50, Weigh(98, Deed.KeptCommitment).TrustOf("b", "a").Value);
        Assert.Empty(new Society().Remember("a", "a", Deed.KeptCommitment).Deeds);
        Assert.Empty(Weigh(47, Deed.Explained).Trusts);
    }

    // Posts

    [Fact]
    public void An_officer_takes_a_post_when_she_is_present_and_the_old_holder_acts_until_then()
    {
        var campaign = Do(Start(), 100, Leader, new AppointOfficer(Commander, Harbor));
        Assert.Equal(new PostView(Harbor, "ch-a2", Commander), Held(campaign, Harbor));
        Assert.Equal(OrderCodes.AlreadyAppointed, campaign.Preview(new AppointOfficer(Commander, Harbor), Leader));
        Do(campaign, 200, FleetPost, Send("sh-a4", "st-a1"));
        Assert.Equal("ch-a2", Held(At(campaign, 1399), Harbor).Holder);
        Submit(campaign, Harbor, new SetFuelReserve(new("st-a1"), 70));
        At(campaign, 1400);
        Assert.Equal((new PostView(Harbor, Commander, null), new PostView(Receiver, null, null)), (Held(campaign, Harbor), Held(campaign, Receiver)));

        // The order of that minute was still the old holder's. She no longer holds a post, and her old post is empty.
        var set = campaign.State.Events.Kept.Single(x => x.Kind == EventKind.TookPost);
        Assert.Equal(["ch-a0", "ch-a2", Commander, Leader, Harbor, Receiver], Knowing(campaign, set));
        Assert.Equal(OrderCodes.Vacant, campaign.Preview(new SetFuelReserve(new("st-a2"), 5), Receiver));
        Assert.Equal(OrderCodes.Vacant, Refused(Do(campaign, 1500, Receiver, new SetFuelReserve(new("st-a2"), 5))));
        // The leader acts for a post that nobody holds.
        Assert.Equal(5, Do(campaign, 1600, Receiver, new SetFuelReserve(new("st-a2"), 5), instructed: true).View().Stations.Single(x => x.Id.Value == "st-a2").Reserve);
        Assert.Equal(OrderCodes.AlreadyAppointed, campaign.Preview(new AppointOfficer(Commander, Harbor), Leader));
        // Going to sea does not cost her the post.
        Assert.Equal(Commander, Held(At(Do(campaign, 1700, FleetPost, Send("sh-a4", "st-a2")), 3000), Harbor).Holder);
    }

    [Fact]
    public void A_fleet_can_be_taken_over_in_any_port_but_not_at_sea()
    {
        var campaign = Do(Start(), 100, FleetPost, Send("sh-a4", "st-a1"));
        Assert.Equal(FleetCommander, Held(At(Do(campaign, 200, Leader, new AppointOfficer(Commander, FleetPost)), 1299), FleetPost).Holder);
        Assert.Equal(Commander, Held(At(campaign, 1300), FleetPost).Holder);
        Assert.Equal(Commander, Held(Do(Start(), 100, Leader, new AppointOfficer(Commander, FleetPost)), FleetPost).Holder);
    }

    [Fact]
    public void The_newest_appointment_counts()
    {
        // For one officer.
        var campaign = At(Start(), 99);
        Submit(campaign, Leader, new AppointOfficer(Officer, FleetPost));
        Submit(campaign, Leader, new AppointOfficer(Officer, Harbor));
        At(campaign, 100);
        Assert.Equal((Officer, FleetCommander), (Held(campaign, Harbor).Holder, Held(campaign, FleetPost).Holder));
        // For one post, and in a later minute.
        campaign = At(Start(), 99);
        Submit(campaign, Leader, new AppointOfficer(Officer, FleetPost));
        Submit(campaign, Leader, new AppointOfficer("ch-a2", FleetPost));
        Assert.Equal(("ch-a2", null), (Held(At(campaign, 100), FleetPost).Holder, Held(campaign, Harbor).Holder));
        campaign = Do(Do(Start(), 100, Leader, new AppointOfficer(Officer, Receiver)), 200, Leader, new AppointOfficer(Officer, FleetPost));
        Assert.Equal((Officer, null), (Held(campaign, FleetPost).Holder, Held(campaign, Receiver).Appointed));
        // To confirm the holder withdraws her successor.
        campaign = Do(Do(Start(), 100, Leader, new AppointOfficer(Officer, Receiver)), 200, Leader, new AppointOfficer(Commander, Receiver));
        Assert.Equal(new PostView(Receiver, Commander, null), Held(campaign, Receiver));
        // To confirm an officer in her post withdraws her own new appointment.
        campaign = Do(Do(Start(), 100, Leader, new AppointOfficer(Commander, Harbor)), 200, Leader, new AppointOfficer(Commander, Receiver));
        Assert.Equal((new PostView(Receiver, Commander, null), null), (Held(campaign, Receiver), Held(campaign, Harbor).Appointed));
    }

    [Fact]
    public void Two_officers_can_exchange_their_posts()
    {
        var campaign = At(Start(), 99);
        Submit(campaign, Leader, new AppointOfficer("ch-a2", FleetPost));
        Submit(campaign, Leader, new AppointOfficer(FleetCommander, Harbor));
        At(campaign, 100);
        Assert.Equal(("ch-a2", FleetCommander), (Held(campaign, FleetPost).Holder, Held(campaign, Harbor).Holder));
    }

    [Theory]
    [InlineData("ch-x", FleetPost, Leader, OrderCodes.UnknownOfficer)]
    [InlineData(Officer, "po-x", Leader, OrderCodes.UnknownPost)]
    [InlineData(Officer, Leader, Leader, OrderCodes.UnknownPost)]
    [InlineData(Officer, Officer, Leader, OrderCodes.UnknownPost)]
    [InlineData(Chief, FleetPost, Leader, OrderCodes.NotAnOfficer)]
    [InlineData("ch-b1", FleetPost, Leader, OrderCodes.NotAnOfficer)]
    [InlineData(FleetCommander, FleetPost, Leader, OrderCodes.AlreadyAppointed)]
    [InlineData(Officer, FleetPost, "leader:gov-b", OrderCodes.NotAuthorized)]
    [InlineData(Officer, FleetPost, FleetPost, OrderCodes.NotAuthorized)]
    [InlineData(Officer, FleetPost, Chief, OrderCodes.NotAuthorized)]
    public void An_appointment_needs_an_officer_a_post_and_the_leader(string officer, string post, string office, string code)
    {
        var campaign = Start();
        Assert.Equal(code, campaign.Preview(new AppointOfficer(officer, post), office));
        Assert.Equal(code, Refused(Do(campaign, 1, office, new AppointOfficer(officer, post))));
        Assert.Equal(Start().View().People.Posts, campaign.View().People.Posts);
    }

    [Fact]
    public void Nobody_acts_for_a_government_without_a_leader()
    {
        var file = Sample();
        file = file with
        {
            Names = ImmutableDictionary<string, string>.Empty,
            Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { Leader = null } : x)],
            Characters = [.. file.Characters.Where(x => x.Id != Chief)],
            Fixture = file.Fixture! with { Meetings = [] }
        };
        var campaign = Start(file);
        Assert.Equal(OrderCodes.Vacant, Refused(Do(campaign, 1, Leader, new SetFleetPriority(new("fl-a"), 1))));
        Assert.Equal(OrderCodes.Vacant, Refused(Do(campaign, 2, FleetPost, WithoutHer, instructed: true)));
        Assert.Equal(new SimTime(3), Do(campaign, 3, FleetPost, WithoutHer).View().Convoys[0].Departed);
        Assert.Equal(Outcome.PartlyKept, Promised(At(campaign, 15840)).Outcome);
        Assert.Empty(campaign.View().People.Standings);
    }

    // Reports

    private static IEnumerable<string> Seen(Campaign campaign, string observer) =>
        campaign.Reports(observer).Select(x => $"{x.Kind}:{x.Facts.Ship ?? x.Facts.Subject}@{x.Time.Minutes}:{x.Reason}");

    [Fact]
    public void Each_observer_learns_only_what_the_rules_say()
    {
        var campaign = At(Branch("interrupted"), 30000);
        string[] sailed = ["sh-a1", "sh-a2"];
        IEnumerable<string> All(EventKind kind, long time, string reason) => sailed.Select(ship => $"{kind}:{ship}@{time}:{reason}");
        string[] movers = [.. All(EventKind.Departed, 14400, Reasons.ByLeader), .. All(EventKind.Delayed, 15000, Reasons.RouteInterrupted),
            $"PromiseJudged:pr-1@15840:{Reasons.RouteInterrupted}", .. All(EventKind.Arrived, 16320, Reasons.DelayedAtSea)];
        Assert.Equal(movers, Seen(campaign, FleetPost));
        Assert.Equal(movers, Seen(campaign, Leader));
        Assert.Equal([.. All(EventKind.Departed, 14400, Reasons.ConvoySailed), $"PromiseJudged:pr-1@15840:{Reasons.NotArrived}",
            .. All(EventKind.Arrived, 16320, Reasons.DelayedAtSea)], Seen(campaign, Receiver));
        Assert.Equal(All(EventKind.Departed, 14400, Reasons.ByLeader), Seen(campaign, Harbor));
        Assert.Equal(["Departed:sh-a1@14400:ORDERED_BY_LEADER", "Delayed:sh-a1@15000:ROUTE_INTERRUPTED", "CommitmentJudged:me-1@15120:ORDERED_BY_LEADER",
            "Arrived:sh-a1@16320:DELAYED_AT_SEA", "LetterSent:letter:me-1@16320:AFTER_MEETING", "LetterClosed:letter:me-1@20640:DEFAULT"], Seen(campaign, Officer));
        // The leader knows what the office was told, and the meeting. Nobody else hears of the meeting or the letter.
        Assert.Equal(movers.Length + 3, campaign.Reports(Chief).Count);
        foreach (var outsider in new[] { "leader:gov-b", "po-b1", "ch-b2", "nobody" }) Assert.Empty(campaign.Reports(outsider));
        Assert.Empty(campaign.State.Events.Kept.Where(x => x.Kind == EventKind.Interrupted).SelectMany(x => Knowing(campaign, x)));
    }

    /// <summary>Two interruptions that differ only in what caused them read alike, to everyone.</summary>
    [Fact]
    public void No_report_tells_or_hints_at_the_cause_of_a_delay()
    {
        var file = Sample();
        Campaign Struck(string cause)
        {
            var world = file with { Fixture = file.Fixture! with { Disruptions = [new(cause, "cv-1", file.Fixture.Disruptions[0].Delay)] } };
            var campaign = Do(Start(world), 14400, FleetPost, Sail("cv-1", "sh-a1", "sh-a2"), instructed: true);
            Assert.Null(At(campaign, 14999).Disrupt(cause).Rejection);
            return At(campaign, 30000);
        }
        var (storm, wreck) = (Struck("storm"), Struck("a-wreck"));
        Assert.NotEqual(storm.Checksum(), wreck.Checksum());
        var known = new[] { typeof(Reasons), typeof(OrderCodes) }.SelectMany(x => x.GetFields()).Select(x => (string)x.GetRawConstantValue()!).ToHashSet();
        var everyone = file.Posts.Select(x => x.Id).Concat(file.Characters.Select(x => x.Id)).Concat(file.Governments.Select(x => $"leader:{x.Id}"));
        foreach (var observer in everyone)
        {
            Assert.Equal(storm.Reports(observer), wreck.Reports(observer));
            Assert.All(storm.Reports(observer), x => Assert.Contains(x.Reason, known));
        }
        // Those aboard, the fleet's office and the leader's, with the people in those two. contracts/README.md lists them.
        Assert.Equal($"{Chief} {Officer} ch-a4 {Leader} {FleetPost}", string.Join(' ', everyone.Where(x => storm.Reports(x).Any(report => report.Kind == EventKind.Delayed)).Order(StringComparer.Ordinal)));
    }

    [Fact]
    public void A_report_holds_the_facts_of_the_voyage_and_an_order_number_for_its_office_only()
    {
        var campaign = At(Branch("at-home"), 30000);
        var told = campaign.Reports(Receiver)[0];
        Assert.Equal(new(1, EventKind.Assigned, new(14400), new(14400), Reasons.ByLeader, new()
        {
            Office = FleetPost,
            Given = new(14399),
            Ship = "sh-a1",
            Person = Officer,
            From = "st-a1",
            To = "st-a2",
            Convoy = "cv-1",
            Planned = new(15600),
            Deadline = new(15840),
            Asked = 2,
            Supplied = 1,
            Outcome = "WITHDRAWN"
        }, null), told);
        Assert.Equal([1L, 1L, 1L, null], campaign.Reports(FleetPost).Select(x => x.OrderNumber));
        Assert.All(campaign.Reports(Leader).Concat(campaign.Reports(Officer)), x => Assert.Null(x.OrderNumber));
        var added = At(Do(Start(), 14400, FleetPost, Sail("cv-1", "sh-a1", "sh-a2", "sh-a3")), 14400).Reports("ch-a2")[0];
        Assert.Equal(("ADDED", "sh-a3", Reasons.ByOffice), (added.Facts.Outcome, added.Facts.Ship, added.Reason));
        foreach (var observer in Observers)
            Assert.Equal(Enumerable.Range(1, campaign.Reports(observer).Count).Select(x => (long)x), campaign.Reports(observer).Select(x => x.Number));
    }

    [Fact]
    public void A_departure_names_the_earliest_promise_of_its_convoy()
    {
        var file = Sample();
        var first = file.Fixture!.Promises[0];
        file = file with { Fixture = file.Fixture with { Promises = [first with { Deadline = 17000, Escorts = 1 }, first with { Id = "pr-2" }, first with { Id = "pr-3", Deadline = 18000 }] } };
        Assert.All(Branch("on-time", file).Reports(FleetPost), x => Assert.Equal((new SimTime(15840), 2), (x.Facts.Deadline, x.Facts.Asked)));
    }

    [Fact]
    public void Only_the_leaders_office_reads_the_fuel_accounts()
    {
        var campaign = At(Branch("interrupted"), 30000);
        foreach (var observer in new[] { Leader, Chief })
            Assert.Equal([(12L, 176), (12L, 176)], campaign.Reports(observer).Where(x => x.Facts.Fuel is not null).Select(x => (x.Facts.Fuel!.Value, x.Facts.FuelLeft!.Value)));
        foreach (var observer in new[] { Officer, FleetPost, Harbor, Receiver, FleetCommander })
            Assert.All(campaign.Reports(observer), x => Assert.Equal((null, null), (x.Facts.Fuel, x.Facts.FuelLeft)));
    }

    private static string Why(Campaign campaign, EventKind kind, string? subject = null)
    {
        var item = campaign.State.Events.Kept.Last(x => x.Kind == kind && (subject is null || x.Facts.Subject == subject));
        return item.Cause is not { } id ? "none" : campaign.State.Events[id] is var cause
            ? $"{cause.Kind} {cause.Facts.Subject ?? cause.Facts.Ship ?? cause.Facts.Convoy}@{cause.Time.Minutes}" : "";
    }

    [Fact]
    public void An_event_keeps_what_caused_it_for_the_audit()
    {
        var campaign = At(Branch("interrupted"), 30000);
        Assert.Equal("Interrupted cv-1@15000", Why(campaign, EventKind.Delayed));
        Assert.Equal("Departed sh-a2@14400", Why(campaign, EventKind.Arrived));
        Assert.Equal("Delayed sh-a2@15000", Why(campaign, EventKind.PromiseJudged));
        Assert.Equal("Departed sh-a1@14400", Why(campaign, EventKind.CommitmentJudged));
        Assert.Equal("CommitmentJudged me-1@15120", Why(campaign, EventKind.LetterSent));
        Assert.Equal("LetterSent letter:me-1@16320", Why(campaign, EventKind.LetterClosed));
        Assert.Equal("Departed sh-a2@14400", Why(At(Branch("on-time"), 15840), EventKind.PromiseJudged));
        Assert.Equal(("none", "none"), (Why(At(Start(), 15840), EventKind.PromiseJudged), Why(At(Start(), 15840), EventKind.CommitmentJudged)));
        Assert.Equal("Departed sh-a1@20000", Why(Do(PromisedAgain("at-home"), 20000, FleetPost, Sail("cv-2", "sh-a1", "sh-a3")), EventKind.CommitmentJudged, Offer));
        Assert.Equal("Appointed po-af@100", Why(Do(Start(), 100, Leader, new AppointOfficer(Officer, FleetPost)), EventKind.TookPost));

        // Of two delays, the later one.
        var file = Sample();
        var twice = Branch("interrupted", file with { Fixture = file.Fixture! with { Disruptions = [.. file.Fixture.Disruptions, new("di-2", "cv-1", 60)] } });
        At(twice, 15199).Disrupt("di-2");
        Assert.Equal("Delayed sh-a2@15200", Why(At(twice, 15840), EventKind.PromiseJudged));
        Assert.Equal([15000L, 15200L], twice.Reports(Leader).Where(x => x.Kind == EventKind.Delayed).Select(x => x.Time.Minutes).Distinct());

        // The same for a person who is kept from a meeting. Planned for 14200, she comes at 15420, and the meeting is at 15120.
        twice = Start(file with
        {
            Fixture = file.Fixture with
            {
                Convoys = [.. file.Fixture.Convoys, new("cv-9", "fl-a", "st-a2", "st-a1", ["sh-a4"])],
                Meetings = [file.Fixture.Meetings[0] with { To = Commander }],
                Disruptions = [new("di-1", "cv-9", 720), new("di-2", "cv-9", 500)]
            }
        });
        Do(twice, 13000, FleetPost, Sail("cv-9", "sh-a4"));
        At(twice, 13099).Disrupt("di-1");
        At(twice, 13199).Disrupt("di-2");
        Assert.Equal("Delayed sh-a4@13200", Why(At(twice, 15120), EventKind.CommitmentJudged));
    }

    [Fact]
    public void Nobody_ashore_can_tell_an_interrupted_convoy_before_it_is_late()
    {
        Campaign onTime = At(Branch("on-time"), 15599), interrupted = At(Branch("interrupted"), 15599);
        foreach (var observer in new[] { Receiver, Commander, Harbor, "ch-a2", "leader:gov-b" }) Assert.Equal(onTime.Reports(observer), interrupted.Reports(observer));
        // Those who hear of the delay hear no new arrival time and no cause. The planned time stays as it was.
        var delayed = interrupted.Reports(Leader).Where(x => x.Kind == EventKind.Delayed).ToList();
        Assert.Equal(2, delayed.Count);
        Assert.All(delayed, x => Assert.Equal((new SimTime(15600), null, null), (x.Facts.Planned, x.Facts.Outcome, x.Facts.Subject)));
    }

    [Fact]
    public void Who_decided_an_order_shows_in_no_report()
    {
        var runs = new[] { Decider.Player, Decider.Ai }.Select(by =>
        {
            var campaign = At(Start(), 14399);
            Submit(campaign, FleetPost, Both, true, by);
            return At(campaign, 30000);
        }).ToList();
        Assert.NotEqual(runs[0].Checksum(), runs[1].Checksum());
        foreach (var observer in Observers) Assert.Equal(runs[0].Reports(observer), runs[1].Reports(observer));
        Assert.Equal(runs[0].View().People.Standings, runs[1].View().People.Standings);
    }

    [Fact]
    public void An_office_learns_that_its_order_was_refused_or_replaced_and_so_does_the_leader_who_instructed_it()
    {
        var campaign = At(Start(), 99);
        Submit(campaign, FleetPost, Sail("cv-1", "sh-a4"));
        Submit(campaign, FleetPost, Sail("cv-1", "sh-a4"), instructed: true);
        At(campaign, 100);
        Assert.Equal(["Refused:cv-1@100:ESCORT_ELSEWHERE", "Replaced:cv-1@100:NEWER_ORDER"], Seen(campaign, FleetPost));
        Assert.Equal(["Refused:cv-1@100:ESCORT_ELSEWHERE"], Seen(campaign, Leader));
        Assert.Equal([2L, 1L], campaign.Reports(FleetCommander).Select(x => x.OrderNumber!.Value));
        Assert.Empty(campaign.Reports(Harbor));
    }

    [Fact]
    public void Reports_stay_with_the_post_and_memories_with_the_person()
    {
        var campaign = Do(Branch("on-time"), 14500, Leader, new AppointOfficer("ch-a2", FleetPost));
        At(campaign, 30000);
        Assert.Contains("Departed:sh-a2@14400:ORDERED_BY_LEADER", Seen(campaign, FleetCommander));
        Assert.DoesNotContain("Arrived:sh-a2@15600:ARRIVED_IN_TIME", Seen(campaign, FleetCommander));
        Assert.Contains("Arrived:sh-a2@15600:ARRIVED_IN_TIME", Seen(campaign, "ch-a2"));
        Assert.Contains("Departed:sh-a2@14400:ORDERED_BY_LEADER", Seen(campaign, FleetPost));
    }

    // Forecast

    private static string[] Forecast(Campaign campaign, string office, Command command, bool instructed = true) =>
        [.. campaign.Forecast(new(office, campaign.NextNumber(office), command) { InstructedBy = instructed ? Leader : null })
            .Select(x => $"{x.Id} {x.Outcome}{(x.IsLeadersFault ? " by leader" : "")}")];

    [Fact]
    public void A_forecast_names_what_an_order_would_break_and_changes_nothing()
    {
        var campaign = At(Start(), 14399);
        var before = campaign.Checksum();
        Assert.Equal(["me-1 Missed by leader", "pr-1 Kept"], Forecast(campaign, FleetPost, Both));
        Assert.Equal(["me-1 Kept", "pr-1 PartlyKept by leader"], Forecast(campaign, FleetPost, WithoutHer));
        // The commander answers for the promise. The meeting is the leader's affair.
        Assert.Equal(["pr-1 Kept"], Forecast(campaign, FleetPost, Both, false));
        Assert.Empty(Forecast(campaign, "po-x", Both, false));
        Assert.Equal(before, campaign.Checksum());
        // It is what then happens.
        foreach (var command in new[] { Both, WithoutHer })
        {
            var real = At(Do(At(Start(), 14399), 14400, FleetPost, command, true), 15840);
            Assert.Equal(Forecast(campaign, FleetPost, command), new[] {
                $"me-1 {Commitment(real).Outcome}{(Commitment(real).IsMakersFault ? " by leader" : "")}",
                $"pr-1 {Promised(real).Outcome}{(Trust(real, Commander) < 50 ? " by leader" : "")}" });
        }
    }

    [Fact]
    public void A_forecast_gives_no_hint_of_an_interruption()
    {
        // Known to the script only.
        Campaign quiet = At(Branch("on-time"), 14600), struck = At(Branch("on-time"), 14600);
        struck.Disrupt("di-1");
        var idle = new SetFuelReserve(new("st-a1"), 61);
        Assert.Equal(["me-1 Missed by leader", "pr-1 Kept"], Forecast(quiet, Harbor, idle));
        Assert.Equal(Forecast(quiet, Harbor, idle), Forecast(struck, Harbor, idle));
        // The delay is known, its end is not.
        Assert.Empty(Forecast(At(struck, 14601), Harbor, idle));
        Assert.Equal(["me-1 Missed by leader", "pr-1 Kept"], Forecast(At(quiet, 14601), Harbor, idle));
        // After her arrival a forecast is possible again.
        Do(struck, 17000, Chief, new AnswerLetter(Letter, LetterAnswer.Promise));
        Assert.Equal(["offer:me-1 Missed by leader"], Forecast(struck, Harbor, idle));
    }

    [Fact]
    public void Only_those_who_answer_for_an_item_and_hear_of_delays_get_its_forecast()
    {
        Campaign quiet = At(Branch("on-time"), 14600), struck = At(Branch("on-time"), 14600);
        struck.Disrupt("di-1");
        foreach (var campaign in new[] { At(Start(), 10), At(quiet, 14700), At(struck, 14700) })
        {
            foreach (var (post, station) in new[] { (Harbor, "st-a1"), (Receiver, "st-a2"), ("po-b1", "st-b1") })
                Assert.Empty(Forecast(campaign, post, new SetFuelReserve(new(station), 30), false));
            Assert.Empty(Forecast(campaign, "leader:gov-b", new SetFleetPriority(new("fl-b"), 1), false));
        }
        Assert.Equal(["me-1 Missed by leader", "pr-1 Kept"], Forecast(quiet, Leader, new SetFleetPriority(new("fl-a"), 1), false));
        Assert.Equal(["pr-1 Kept"], Forecast(quiet, FleetPost, Send("sh-a3", "st-a2"), false));
        Assert.Empty(Forecast(struck, FleetPost, Send("sh-a3", "st-a2"), false));
        // An empty post gives no orders.
        Assert.Empty(Forecast(At(Start(Held(Sample(), FleetPost, null)), 10), FleetPost, Both, false));
        // A promise made by another post does not tell that post about the sea.
        var file = Sample();
        file = file with { Fixture = file.Fixture! with { Promises = [file.Fixture.Promises[0] with { By = Harbor }] } };
        Assert.Empty(Forecast(At(Start(file), 10), Harbor, new SetFuelReserve(new("st-a1"), 61), false));
        Assert.Equal(["pr-1 Missed"], Forecast(At(Start(file), 10), FleetPost, Send("sh-a3", "st-a2"), false));
        var late = At(Branch("interrupted", file), 15840);
        Assert.Equal((Reasons.NotArrived, Reasons.NotArrived, Reasons.RouteInterrupted),
            (late.Reports(Harbor)[^1].Reason, late.Reports(Receiver)[^1].Reason, late.Reports(Leader)[^1].Reason));
    }

    /// <summary>The check at loading uses the same function, so it could not notice.</summary>
    [Fact]
    public void A_new_voyage_leaves_the_delay_of_the_last_one_behind()
    {
        var campaign = At(Branch("interrupted"), 17000);
        Assert.NotNull(campaign.State.Passages.Ships["sh-a1"].Delay);
        Assert.Null(Do(campaign, 17001, FleetPost, Send("sh-a1", "st-a1")).State.Passages.Ships["sh-a1"].Delay);
    }

    /// <summary>The leader sails in the convoy to meet ch-a3, who waits ashore.</summary>
    private static ScenarioV2 LeaderAboard(int delay)
    {
        var file = Sample();
        return file with
        {
            Characters = [.. file.Characters.Select(x => x.Id == Chief ? x with { Station = null, Escort = "sh-a2", Abilities = new(9, 9, 9) } : x)],
            Fixture = file.Fixture! with
            {
                Meetings = [new("me-1", "st-a2", 15700, Chief, Commander)],
                Disruptions = [file.Fixture.Disruptions[0] with { Delay = delay }]
            }
        };
    }

    [Theory]
    [InlineData(10)]
    [InlineData(720)]
    public void A_delayed_leader_gives_nothing_away(int delay)
    {
        var campaign = At(Branch("on-time", LeaderAboard(delay)), 14600);
        Assert.Equal(["me-1 Kept", "pr-1 Kept"], Forecast(campaign, Leader, new SetFleetPriority(new("fl-a"), 1), false));
        campaign.Disrupt("di-1");
        Assert.Empty(Forecast(At(campaign, 14700), Leader, new SetFleetPriority(new("fl-a"), 1), false));
        if (delay == 10)
        {
            Assert.Equal(["me-1 Kept", "pr-1 Kept"], Forecast(At(campaign, 15610), Leader, new SetFleetPriority(new("fl-a"), 1), false));
            return;
        }
        // The officer ashore sees only that the leader is not there.
        At(campaign, 15700);
        Assert.Equal((Reasons.NotArrived, Reasons.DelayedAtSea), (campaign.Reports(Commander)[^1].Reason, campaign.Reports(Chief)[^1].Reason));
        Assert.Equal("Delayed sh-a2@14601", Why(campaign, EventKind.CommitmentJudged));
    }

    [Fact]
    public void An_officer_who_was_once_delayed_does_not_mistake_it_for_the_leaders_delay()
    {
        var file = LeaderAboard(720);
        file = file with
        {
            Stations = [.. file.Stations.Select(x => x with { Fuel = 500 })],
            Fixture = file.Fixture! with
            {
                Convoys = [file.Fixture.Convoys[0], new("cv-2", "fl-a", "st-a2", "st-a1", ["sh-a4"])],
                Disruptions = [file.Fixture.Disruptions[0], new("di-2", "cv-2", 60)]
            }
        };
        var campaign = At(Do(Start(file), 100, FleetPost, Sail("cv-2", "sh-a4")), 200);
        campaign.Disrupt("di-2");
        Do(campaign, 2000, FleetPost, Send("sh-a4", "st-a2"));
        At(Do(campaign, 14400, FleetPost, Both, true), 14600).Disrupt("di-1");
        Assert.Equal(Reasons.NotArrived, At(campaign, 15700).Reports(Commander)[^1].Reason);
    }

    [Fact]
    public void A_forecast_looks_at_one_order_alone()
    {
        var campaign = At(Start(), 14399);
        Submit(campaign, FleetPost, Both, true);
        Assert.Equal(["me-1 Kept", "pr-1 Missed"], Forecast(campaign, Harbor, new SetFuelReserve(new("st-a1"), 61)));
        Assert.Equal(["me-1 Kept", "pr-1 PartlyKept by leader"], Forecast(campaign, FleetPost, WithoutHer));
    }

    // Saves

    [Fact]
    public void A_government_keeps_its_ships_in_its_own_stations()
    {
        void Refuse(string code, ScenarioV2 file) => Assert.Equal(code, Assert.Throws<InvalidDataException>(() => Start(file)).Message);
        var file = Sample();
        Refuse("FOREIGN", file with { Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a5" ? x with { Station = "st-b1" } : x)] });
        var script = file.Fixture!;
        Refuse("CONVOY", file with { Fixture = script with { Convoys = [script.Convoys[0] with { To = "st-b1" }] } });
        Refuse("MEETING", file with { Fixture = script with { Meetings = [script.Meetings[0] with { Station = "st-b1" }] } });
        Refuse("MEETING", file with { Fixture = script with { Meetings = [script.Meetings[0] with { By = "ch-a2" }] } });
        Refuse("MEETING", file with { Fixture = script with { Meetings = [script.Meetings[0] with { To = "ch-b1" }] } });
        Refuse("HOLDER", Held(file, Harbor, FleetCommander));
        Assert.Null(Held(Start(Held(file, Harbor, null)), Harbor).Holder);
    }

    [Fact]
    public void Orders_that_wait_must_all_be_there_and_all_be_possible()
    {
        var campaign = At(Start(), 10);
        Submit(campaign, FleetPost, Send("sh-a1", "st-a2"));
        Submit(campaign, FleetPost, Send("sh-a2", "st-a2"));
        Submit(campaign, FleetPost, Send("sh-a3", "st-a2"));
        foreach (var edit in new Action<JsonNode>[]
        {
            s => s["waiting"]!.AsArray().RemoveAt(2),
            s => s["waiting"]!.AsArray().RemoveAt(1),
            // Not the last one of its office, and nothing that could have been accepted.
            s => s["waiting"]![0]!["instructedBy"] = "leader:gov-b"
        }) Refuse(campaign, "waiting", edit);
    }

    private static void Refuse(Campaign campaign, string label, Action<JsonNode> edit, ScenarioV2? file = null)
    {
        var scenario = Scenario.From(file ?? Sample());
        Assert.Equal(campaign.Checksum(), Campaign.Load(scenario, SaveTests.Edited(campaign.Save(), _ => { })).Checksum());
        var error = Record.Exception(() => Campaign.Load(scenario, SaveTests.Edited(campaign.Save(), edit)));
        Assert.True(error is InvalidDataException { Message: SaveCodes.Invalid }, $"{label}: {error}");
    }

    private static JsonNode Find(JsonNode state, string list, string id) => state[list]!.AsArray().Single(x => (string)x!["id"]! == id)!;

    private static void CopyDeadline(JsonNode state, int phase)
    {
        var copy = state["pending"]!.AsArray().Single(x => x!["commitment"] is not null)!.DeepClone();
        (copy["phase"], copy["sequence"]) = (phase, (long)state["lastSequence"]! + 1);
        state["lastSequence"] = (long)state["lastSequence"]! + 1;
        state["pending"]!.AsArray().Add(copy);
    }

    private static void MoveOffer(JsonNode state, long due)
    {
        Find(state, "commitments", Offer)["due"] = due;
        state["pending"]!.AsArray().Single(x => x!["commitment"] is not null)!["time"] = due;
    }

    private static JsonNode Told(JsonNode state, EventKind kind) => state["events"]!.AsArray().First(x => (int)x!["kind"]! == (int)kind)!;

    private static string[] Knowing(Campaign campaign, EventRecord item) =>
        [.. campaign.State.Knowledge.Readers.Keys.Where(x => campaign.State.Knowledge.Of(x).Exists(known => known.Event == item.Id))];

    private static JsonNode Reads(JsonNode state, string reader) => Find(state, "readers", reader);

    private static void Unlearn(JsonNode state, JsonNode item)
    {
        foreach (var reader in state["readers"]!.AsArray().ToList())
        {
            var numbers = reader!["events"]!.AsArray().Select(x => (long)x!).ToList();
            if (numbers.IndexOf((long)item["id"]!) is not (>= 0 and var at)) continue;
            foreach (var list in new[] { "events", "reasons", "as" }) reader[list]!.AsArray().RemoveAt(at);
            if (numbers.Count == 1) state["readers"]!.AsArray().Remove(reader);
        }
    }

    /// <summary>Someone learns of an event as she learned of the first one, in its place in the sequence.</summary>
    private static void Learn(JsonNode state, string reader, long item)
    {
        var node = Reads(state, reader);
        var at = node["events"]!.AsArray().Count(x => (long)x! < item);
        node["events"]!.AsArray().Insert(at, item);
        foreach (var list in new[] { "reasons", "as" }) node[list]!.AsArray().Insert(at, node[list]![0]!.DeepClone());
    }

    /// <summary>The events that follow close the gap and nothing refers to it, so only its absence shows.</summary>
    private static void Forget(JsonNode state, EventKind kind)
    {
        var item = Told(state, kind);
        var gone = (long)item["id"]!;
        Unlearn(state, item);
        state["events"]!.AsArray().Remove(item);
        foreach (var other in state["events"]!.AsArray()) other!.AsObject().Remove("cause");
        foreach (var list in new[] { "passages", "convoyPassages" })
            if (state[list] is JsonArray passages) foreach (var passage in passages.Where(x => (long)x!["departure"]! == gone).ToList()) passages.Remove(passage);
        foreach (var reader in state["readers"]!.AsArray())
            for (var index = 0; index < reader!["events"]!.AsArray().Count; index++) reader["events"]![index] = Closer((long)reader["events"]![index]!);
        foreach (var (list, field) in new[] { ("events", "id"), ("passages", "departure"), ("convoyPassages", "departure"),
            ("commitments", "judgement"), ("letters", "sending"), ("posts", "appointment") })
            if (state[list] is JsonArray entries)
                foreach (var entry in entries)
                    if (entry![field] is { } number) entry[field] = Closer((long)number);
        foreach (var delay in Delays("passages", "delay").Concat(Delays("convoyPassages", "delays"))) delay!["event"] = Closer((long)delay["event"]!);

        IEnumerable<JsonNode?> Delays(string list, string field) => (state[list]?.AsArray() ?? []).SelectMany(x => x![field] is JsonArray many ? [.. many] : new[] { x[field] }).Where(x => x is not null).ToList();

        long Closer(long number) => number > gone ? number - 1 : number;
    }

    /// <summary>A letter and its offer, copied for a meeting that does not exist.</summary>
    private static void Invent(JsonNode state, int kind)
    {
        JsonNode offer = Find(state, "commitments", Offer).DeepClone(), letter = state["letters"]![0]!.DeepClone();
        (offer["id"], offer["after"], offer["kind"]) = ("offer:zz", "zz", kind);
        if (kind == 1) offer.AsObject().Remove("station");
        (letter["id"], letter["commitment"], letter["offer"]) = ("letter:zz", "zz", kind);
        state["commitments"]!.AsArray().Add(offer);
        state["letters"]!.AsArray().Add(letter);
    }

    public static TheoryData<string, Action<JsonNode>> Contradictions => new()
    {
        { "meeting offered for nothing", s => Invent(s, 0) },
        { "voyage offered for nothing", s => Invent(s, 1) },
        { "offer due beyond the end of time", s => MoveOffer(s, 2000000000000) },
        { "offer due early with its deadline", s => MoveOffer(s, 30000) },
        { "offer due late with its deadline", s => MoveOffer(s, 57601) },
        { "all events lost", s => s.AsObject().Remove("events") },
        { "departure forgotten", s => Forget(s, EventKind.Departed) },
        { "arrival forgotten", s => Forget(s, EventKind.Arrived) },
        { "convoy judgement forgotten", s => Forget(s, EventKind.PromiseJudged) },
        { "meeting judgement forgotten", s => Forget(s, EventKind.CommitmentJudged) },
        { "letter forgotten", s => Forget(s, EventKind.LetterSent) },
        { "answer forgotten", s => Forget(s, EventKind.LetterClosed) },
        { "event known to nobody", s => Unlearn(s, Told(s, EventKind.PromiseJudged)) },
        { "knowledge lost", s => s.AsObject().Remove("readers") },
        { "event known twice", s => Learn(s, Chief, (long)Told(s, EventKind.PromiseJudged)["id"]!) },
        { "event that never happened", s => Learn(s, Chief, 99) },
        { "events known out of sequence", s => (Reads(s, Chief)["events"]![0], Reads(s, Chief)["events"]![1]) = (2, 1) },
        { "reader without an event", s => s["readers"]!.AsArray().Insert(0, JsonNode.Parse("""{"id":"ch-a0","events":[],"reasons":[],"as":[]}""")) },
        { "reader twice", s => s["readers"]!.AsArray().Insert(0, s["readers"]![0]!.DeepClone()) },
        { "reason missing", s => Reads(s, Chief)["reasons"]!.AsArray().RemoveAt(0) },
        { "mark missing", s => Reads(s, Chief)["as"]!.AsArray().RemoveAt(0) },
        { "mark of an unknown kind", s => Reads(s, Chief)["as"]![0] = 4 + (int)Reads(s, Chief)["as"]![0]! },
        { "order of another office", s => Reads(s, Receiver)["as"]![0] = 1 },
        { "fuel shown to a station", s => Reads(s, Receiver)["as"]![0] = 2 },
        { "judgement read as if by the office that gave its order", s =>
            {
                var reader = Reads(s, Officer);
                var judged = (long)Told(s, EventKind.CommitmentJudged)["id"]!;
                reader["as"]![reader["events"]!.AsArray().Select(x => (long)x!).ToList().IndexOf(judged)] = 1;
            }
        },
        { "fuel accounts read by an officer", s => Reads(s, Officer)["as"]!.AsArray()[0] = 2 },
        { "silence nobody knows of", s => Reads(s, Officer)["silences"] = new JsonArray("po-af/1") },
        { "passage lost", s => s["passages"]!.AsArray().RemoveAt(0) },
        { "all passages lost", s => s.AsObject().Remove("passages") },
        { "passage of another departure", s => s["passages"]![0]!["departure"] = 2 },
        { "passage by another decider", s => s["passages"]![0]!["decidedBy"] = 1 },
        { "passage with a delay", s => s["passages"]![0]!["delay"] = new JsonObject { ["event"] = 2, ["time"] = 14400 } },
        { "convoy passage lost", s => s.AsObject().Remove("convoyPassages") },
        { "convoy that sailed in silence", s => s["convoyPassages"]![0]!["wasLeaderSilent"] = true },
        { "judged by no event", s => Find(s, "commitments", "me-1").AsObject().Remove("judgement") },
        { "judged by another event", s => Find(s, "commitments", "me-1")["judgement"] = 1 },
        { "judged by a missing event", s => Find(s, "commitments", "me-1")["judgement"] = 99 },
        { "open but judged", s => Find(s, "commitments", Offer)["judgement"] = 3 },
        { "letter sent by another event", s => s["letters"]![0]!["sending"] = 1 },
        { "caused by another departure", s => Find(s, "commitments", "me-1")["cause"]!["departure"] = 2 },
        { "caused by a silence that was none", s => Find(s, "commitments", "me-1")["cause"]!["wasLeaderSilent"] = true },
        { "promise broken by the leader", s => s["promises"]![0]!["isLeadersFault"] = true },
        { "departure of another ship", s => Told(s, EventKind.Departed)["facts"]!["ship"] = "sh-a3" },
        { "miss settled by nothing", s => Find(s, "commitments", "me-1")["isSettled"] = true },
        { "unknown holder", s => Find(s, "posts", FleetPost)["holder"] = "ch-x" },
        { "foreign holder", s => Find(s, "posts", FleetPost)["holder"] = "ch-b1" },
        { "leader without a ship as holder", s => Find(s, "posts", FleetPost)["holder"] = Chief },
        { "one holder for two posts", s => Find(s, "posts", FleetPost)["holder"] = "ch-a2" },
        { "unknown post", s => Find(s, "posts", FleetPost)["id"] = "po-x" },
        { "null post", s => s["posts"]![0] = null },
        { "appointed although present", s => Find(s, "posts", FleetPost)["appointed"] = Officer },
        { "meeting missing", s => s["commitments"]!.AsArray().RemoveAt(0) },
        { "meeting moved", s => Find(s, "commitments", "me-1")["due"] = 15000 },
        { "meeting with someone else", s => Find(s, "commitments", "me-1")["to"] = "ch-a2" },
        { "meeting reopened", s => Find(s, "commitments", "me-1")["outcome"] = 0 },
        { "meeting half kept", s => Find(s, "commitments", "me-1")["outcome"] = 2 },
        { "caused by nobody", s => Find(s, "commitments", "me-1")["cause"]!["person"] = "ch-x" },
        { "caused by an order never given", s => Find(s, "commitments", "me-1")["cause"]!["order"] = "po-af/2" },
        { "caused by an order written otherwise", s => Find(s, "commitments", "me-1")["cause"]!["order"] = "po-af/+1" },
        { "offer missing", s => s["commitments"]!.AsArray().RemoveAt(1) },
        { "offer at another station", s => Find(s, "commitments", Offer)["station"] = "st-a2" },
        { "offer of another kind", s => Find(s, "commitments", Offer)["kind"] = 1 },
        { "offer already missed", s => Find(s, "commitments", Offer)["outcome"] = 3 },
        { "offer due another minute", s => Find(s, "commitments", Offer)["due"] = 57601 },
        { "offer without its deadline", s => s["pending"]!.AsArray().Remove(s["pending"]!.AsArray().Single(x => x!["commitment"] is not null)) },
        { "deadline twice", s => CopyDeadline(s, 4) },
        { "deadline again in another phase", s => CopyDeadline(s, 5) },
        { "offer missed too early", s =>
            {
                Find(s, "commitments", Offer)["outcome"] = 3;
                s["pending"]!.AsArray().Clear();
            }
        },
        { "offer kept and at fault", s =>
            {
                (Find(s, "commitments", Offer)["outcome"], Find(s, "commitments", Offer)["isMakersFault"]) = (1, true);
                s["pending"]!.AsArray().Clear();
            }
        },
        { "promise without its offer", s =>
            {
                s["commitments"]!.AsArray().RemoveAt(1);
                s["pending"]!.AsArray().Clear();
            }
        },
        { "offer made before the letter", s => Find(s, "commitments", Offer)["made"] = 15599 },
        { "offer made in the future", s => Find(s, "commitments", Offer)["made"] = 17001 },
        { "letter before the meeting", s => (s["letters"]![0]!["sent"], s["letters"]![0]!["replyBy"]) = (15119, 19439) },
        { "letter about nothing", s => Find(s, "commitments", "me-1")["isMakersFault"] = false },
        { "event before the first order", s => s["events"]![0]!["time"] = 0 },
        { "event of order zero", s => s["events"]![0]!["order"] = "po-af/0" },
        { "appointed from another government", s => Find(s, "posts", Receiver)["appointed"] = "ch-b1" },
        { "appointed but unknown", s => Find(s, "posts", Receiver)["appointed"] = "ch-x" },
        { "deadline in another phase", s => s["pending"]!.AsArray().Single(x => x!["commitment"] is not null)!["phase"] = 60 },
        { "letter to someone else", s => s["letters"]![0]!["to"] = "ch-a2" },
        { "letter reopened", s => s["letters"]![0]!.AsObject().Remove("answer") },
        { "letter answered in an unknown way", s => s["letters"]![0]!["answer"] = 3 },
        { "letter with another deadline", s => s["letters"]![0]!["replyBy"] = 19921 },
        { "letter from the future", s => (s["letters"]![0]!["sent"], s["letters"]![0]!["replyBy"]) = (17001, 21321) },
        { "letter offering a voyage", s => s["letters"]![0]!["offer"] = 1 },
        { "promise not judged", s => s.AsObject().Remove("promises") },
        { "promise judged otherwise", s => s["promises"]![0]!["outcome"] = 2 },
        { "promise with fewer than none", s => (s["promises"]![0]!["outcome"], s["promises"]![0]!["supplied"]) = (3, -1) },
        { "trust above the limit", s => s["trusts"]![0]!["value"] = 101 },
        { "trust below the limit", s => s["trusts"]![0]!["value"] = -1 },
        { "trust at the start value", s => s["trusts"]![0]!["value"] = 50 },
        { "trust in nobody", s => s["trusts"]![0]!["to"] = "ch-x" },
        { "trust in oneself", s => s["trusts"]![0]!["to"] = Officer },
        { "event missing", s => s["events"]!.AsArray().RemoveAt(1) },
        { "last departure missing", s => s["events"] = new JsonArray() },
        { "event of an unknown kind", s => s["events"]![0]!["kind"] = 99 },
        { "event by an unknown decider", s => s["events"]![0]!["decidedBy"] = 3 },
        { "event before its cause", s => s["events"]![0]!["cause"] = 2 },
        { "event in the future", s => s["events"]!.AsArray()[^1]!["time"] = 17001 },
        { "events out of sequence", s => s["events"]![0]!["time"] = 15121 },
        { "event known to nobody we know", s => Reads(s, Officer)["id"] = "ch-a1x" },
        { "event known to a null", s => s["readers"]![0] = null },
        { "event known for a null", s => s["readers"]![0]!["reasons"]![0] = null },
        { "event of an order never given", s => s["events"]![0]!["order"] = "po-af/9" },
        { "event of a broken order reference", s => s["events"]![0]!["order"] = "po-af" },
        { "convoy sent by nobody", s => s["convoys"]![0]!["by"] = "ch-x" },
        { "ship in a foreign station", s => s["escorts"]![2]!["station"] = "st-b1" }
    };

    [Theory]
    [MemberData(nameof(Contradictions), DisableDiscoveryEnumeration = true)]
    public void A_save_with_impossible_people_is_refused(string label, Action<JsonNode> edit) =>
        Refuse(Do(Branch("on-time"), 17000, Chief, new AnswerLetter(Letter, LetterAnswer.Promise)), label, edit);

    [Fact]
    public void A_ship_at_sea_has_a_departure_and_a_v1_world_has_no_people()
    {
        Refuse(Branch("on-time"), "departure", s => s["events"]!.AsArray().RemoveAt(1));
        Refuse(Branch("on-time"), "departure at another time", s => s["events"]![0]!["time"] = 14399);
        Refuse(At(Start(), 100), "meeting kept before its minute", s =>
        {
            Find(s, "commitments", "me-1")["outcome"] = 1;
            s["pending"]!.AsArray().Remove(s["pending"]!.AsArray().Single(x => x!["commitment"] is not null));
        });
        var explained = Do(Branch("on-time"), 17000, Chief, new AnswerLetter(Letter, LetterAnswer.Explain));
        Refuse(explained, "default before its time", s => s["letters"]![0]!["answer"] = 0);
        Refuse(explained, "explained but not settled", s => Find(s, "commitments", "me-1")["isSettled"] = false);
        var kept = Do(PromisedAgain("on-time"), 20000, FleetPost, Send("sh-a1", "st-a1"));
        Refuse(At(kept, 21200), "kept but not settled", s => Find(s, "commitments", "me-1")["isSettled"] = false, Longer());
        var late = At(PromisedAgain("on-time"), 57600);
        Refuse(late, "missed offer settled", s => Find(s, "commitments", Offer)["isSettled"] = true, Longer());
        Refuse(late, "offer made after the last reply", s => Find(s, "commitments", Offer)["made"] = 19921, Longer());
        // A judgement before its deadline.
        Refuse(At(Start(), 100), "judged early", s => s["events"] = JsonNode.Parse("""[{"id":1,"kind":9,"time":50,"decidedBy":0,"facts":{"subject":"pr-1"}}]"""));
        Refuse(Branch("interrupted"), "refusal invented", s => Told(s, EventKind.Departed)["kind"] = (int)EventKind.Refused);
        var struck = At(Branch("interrupted"), 15100);
        Refuse(struck, "interruption forgotten", s => Forget(s, EventKind.Interrupted));
        Refuse(struck, "interruption known", s => Learn(s, Receiver, (long)Told(s, EventKind.Interrupted)["id"]!));
        Refuse(struck, "delay forgotten by the ship", s => s["passages"]![0]!.AsObject().Remove("delay"));
        Refuse(struck, "delay forgotten by the convoy", s => s["convoyPassages"]![0]!["delays"]!.AsArray().RemoveAt(0));
        Refuse(struck, "delay at another time", s => s["passages"]![0]!["delay"]!["time"] = 15001);
        var turned = Do(Start(), 100, FleetPost, Sail("cv-1", "sh-a4"));
        Refuse(turned, "refusal forgotten", s => Forget(s, EventKind.Refused));
        var replaced = At(Start(), 99);
        Submit(replaced, FleetPost, Both);
        Submit(replaced, FleetPost, WithoutHer);
        Refuse(At(replaced, 100), "replacement forgotten", s => Forget(s, EventKind.Replaced));
        // The holder of a post is at sea, where nobody takes a post.
        var absent = Do(Do(Start(), 100, FleetPost, Send("sh-a4", "st-a1")), 200, Leader, new AppointOfficer(Officer, Receiver));
        Refuse(absent, "appointed to her own post", s => Find(s, "posts", Receiver)["appointed"] = Commander);
        Refuse(absent, "appointment forgotten", s => Forget(s, EventKind.Appointed));
        Refuse(absent, "appointment without its event", s => Find(s, "posts", Receiver).AsObject().Remove("appointment"));
        Refuse(absent, "appointment by another event", s => Find(s, "posts", Receiver)["appointment"] = 1);
        Refuse(explained, "letter in the future", s => (s["letters"]![0]!["sent"], s["letters"]![0]!["replyBy"]) = (17001, 21321));
        var campaign = Campaign.Start(CampaignTests.Harbor(), 7);
        Assert.Empty(campaign.View().People.Posts);
        Assert.Empty(campaign.Reports("player"));
        Assert.Equal(OrderCodes.Command, campaign.Submit(new("player", 1, new AppointOfficer("a", "b"))).Rejection);
        foreach (var (name, value) in new[] { ("posts", """[{"id":"po-a1"}]"""), ("trusts", """[{"from":"a","to":"b","value":1}]"""),
            ("promises", """[{"id":"a","outcome":3,"supplied":0}]"""), ("events", """[{"id":1,"kind":0,"time":1,"decidedBy":0,"facts":{}}]"""),
            ("readers", """[{"id":"po-a1","events":[1],"reasons":["ORDERED"],"as":[0]}]"""), ("convoyPassages", """[{"convoy":"cv-1","departure":1,"order":"po-af/1","wasLeaderSilent":false}]"""),
            ("passages", """[{"ship":"sh-a1","departure":1,"order":"po-af/1","decidedBy":0,"facts":{}}]""") })
            Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(CampaignTests.Harbor(),
                SaveTests.Edited(campaign.Save(), s => s[name] = JsonNode.Parse(value)))).Message);
    }

    [Fact]
    public void Random_appointments_and_answers_survive_reloads()
    {
        var file = Longer();
        file = file with
        {
            Fixture = file.Fixture! with
            {
                Meetings = [new("me-1", "st-a1", 1500, Chief, Officer), new("me-2", "st-a1", 2600, Chief, "ch-a2")],
                Promises = [file.Fixture.Promises[0] with { Deadline = 1700 }]
            }
        };
        var scenario = Scenario.From(file);
        var random = new Random(3);
        var kinds = new HashSet<EventKind>();
        for (var trial = 0; trial < 60; trial++)
        {
            Campaign plain = Campaign.Start(scenario, 1), reloaded = Campaign.Start(scenario, 1);
            for (var round = 0; round < 40; round++)
            {
                for (var count = random.Next(3); count > 0; count--)
                {
                    var ship = $"sh-a{random.Next(1, 6)}";
                    var (office, command) = random.Next(9) switch
                    {
                        6 => ("leader:gov-b", new SetAccess("gov-a", random.Next(2) == 0)),
                        7 => (FleetPost, new StayAt(new("fl-a"), new(random.Next(2) == 0 ? "st-a1" : "st-a2"), new(random.Next(2) == 0 ? "st-a1" : "st-a2"), random.Next(1, 3))),
                        8 => (FleetPost, new RecallFleet(new("fl-a"), new(random.Next(2) == 0 ? "st-a1" : "st-a2"))),
                        0 => (FleetPost, Sail("cv-1", random.Next(2) == 0 ? ["sh-a1", "sh-a2"] : ["sh-a2"])),
                        1 => (FleetPost, Sail("cv-2", random.Next(2) == 0 ? ["sh-a1", "sh-a3"] : ["sh-a3"])),
                        2 => (Leader, new AppointOfficer($"ch-a{random.Next(1, 5)}", random.GetItems(["po-a1", "po-a2", FleetPost], 1)[0])),
                        3 => (Chief, new AnswerLetter($"letter:me-{random.Next(1, 3)}", (LetterAnswer)random.Next(1, 3))),
                        _ => ((string, Command))(FleetPost, Send(ship, random.Next(2) == 0 ? "st-a1" : "st-a2"))
                    };
                    var instructed = office == FleetPost && random.Next(2) == 0;
                    Submit(plain, office, command, instructed);
                    Submit(reloaded, office, command, instructed);
                }
                if (random.Next(15) == 0) Assert.Equal(plain.Disrupt("di-1"), reloaded.Disrupt("di-1"));
                reloaded = Campaign.Load(scenario, reloaded.Save());
                var minutes = random.Next(400);
                At(plain, plain.Now.Minutes + minutes);
                At(reloaded, reloaded.Now.Minutes + minutes);
                Assert.Equal(plain.Checksum(), reloaded.Checksum());
            }
            // Before the cut takes them away.
            kinds.UnionWith(plain.State.Events.Kept.Select(x => x.Kind));
            Campaign.Load(scenario, At(plain, 60000).Save());
            Assert.DoesNotContain(plain.View().People.Commitments, x => x.Outcome == Outcome.Open);
            Assert.DoesNotContain(plain.View().People.Letters, x => x.Answer is null);
            kinds.UnionWith(plain.State.Events.Kept.Select(x => x.Kind));
        }
        // Shortages need an economy. HistoryTests plays such campaigns.
        Assert.Equal(YardTests.OnlyWithAnEconomy, Enum.GetValues<EventKind>().Where(kind => !kinds.Contains(kind)));
    }
}
