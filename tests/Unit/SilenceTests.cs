using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.People;
using Xunit;

namespace Maritime.Tests;

/// <summary>A leader who was asked and did not answer has decided.</summary>
public class SilenceTests
{
    private const string Leader = "leader:gov-a", FleetPost = "po-af", Harbor = "po-a1", Receiver = "po-a2";
    private const string Chief = "ch-a0", Officer = "ch-a1", Commander = "ch-a3";
    private static readonly SailConvoy Both = Sail("sh-a1", "sh-a2"), WithoutHer = Sail("sh-a2");

    private enum Source { Office, Instruction, Silence }

    private static SailConvoy Sail(params string[] ships) => new(new("cv-1"), ships.Select(ship => new EscortId(ship)));

    private static Scenario Sample(Func<ScenarioV2, ScenarioV2>? change = null)
    {
        using var file = File.OpenRead(Repo.PathTo("samples/convoy.json"));
        var sample = new JsonScenarioSource(allowFixture: true).Load(file).Details!;
        return Scenario.From(change is null ? sample : change(sample));
    }

    private static Order Give(Campaign campaign, Command command, Source source) => new(FleetPost, campaign.NextNumber(FleetPost), command)
    {
        InstructedBy = source == Source.Instruction ? Leader : null,
        AskedLeader = source == Source.Silence ? Leader : null
    };

    private static Campaign Play(Command command, Source source, long until, Scenario? scenario = null)
    {
        var campaign = Campaign.Start(scenario ?? Sample(), 7);
        campaign.AdvanceTo(new(14399));
        Assert.True(campaign.Submit(Give(campaign, command, source)).IsQueued);
        campaign.AdvanceTo(new(until));
        return campaign;
    }

    private static CommitmentView Meeting(Campaign campaign) => campaign.View().People.Commitments.Single(x => x.Id == "me-1");
    private static EventRecord Judgement(Campaign campaign) => campaign.State.Events.Kept.Single(x => x.Kind == EventKind.CommitmentJudged);
    private static int Trust(Campaign campaign, string from) => campaign.State.Society.TrustOf(from, Chief).Value;
    private static string[] Seen(Campaign campaign, string observer) =>
        [.. campaign.Reports(observer).Select(x => $"{x.Kind}:{x.Facts.Ship ?? x.Facts.Subject}:{x.Reason}")];

    [Fact]
    public void Silence_breaks_a_meeting_at_the_same_cost_as_an_instruction()
    {
        Campaign silent = Play(Both, Source.Silence, 15600), instructed = Play(Both, Source.Instruction, 15600);
        Assert.Equal((Outcome.Missed, true), (Meeting(silent).Outcome, Meeting(silent).IsMakersFault));
        Assert.Equal(44, Trust(silent, Officer));
        Assert.Equal(instructed.View().People.Commitments, silent.View().People.Commitments);
        Assert.Equal(instructed.View().People.Letters, silent.View().People.Letters);
        Assert.Single(silent.View().People.Letters);
        // The judgement points to the sailing, as for an instruction.
        Assert.NotNull(Judgement(silent).Cause);
        Assert.Equal(Judgement(instructed).Cause, Judgement(silent).Cause);
        Assert.Equal(instructed.State.Society.Trusts, silent.State.Society.Trusts);
    }

    [Fact]
    public void Silence_that_leaves_a_convoy_short_costs_the_receiving_commanders_trust()
    {
        // The default itself is one escort short of the promise.
        Assert.Equal(47, Trust(Play(WithoutHer, Source.Instruction, 15840), Commander));
        Assert.Equal(47, Trust(Play(WithoutHer, Source.Silence, 15840), Commander));
        Assert.Equal(50, Trust(Play(WithoutHer, Source.Office, 15840), Commander));
    }

    [Fact]
    public void Silence_that_keeps_every_promise_costs_nothing()
    {
        var campaign = Play(WithoutHer, Source.Silence, 15120, Sample(file => file with
        {
            Fixture = file.Fixture! with { Promises = [.. file.Fixture.Promises.Select(x => x with { Escorts = 1 })] }
        }));
        campaign.AdvanceTo(new(15840));
        Assert.Equal((54, 50), (Trust(campaign, Officer), Trust(campaign, Commander)));
    }

    [Fact]
    public void A_leader_who_was_never_asked_loses_nothing()
    {
        var campaign = Play(Both, Source.Office, 20000);
        Assert.Equal((Outcome.Missed, false), (Meeting(campaign).Outcome, Meeting(campaign).IsMakersFault));
        Assert.Equal(50, Trust(campaign, Officer));
        Assert.Empty(campaign.View().People.Letters);
    }

    [Fact]
    public void A_delay_after_a_silent_default_adds_nothing()
    {
        var campaign = Play(Both, Source.Silence, 14999);
        campaign.Disrupt("di-1");
        campaign.AdvanceTo(new(17000));
        Assert.Equal((44, 50), (Trust(campaign, Officer), Trust(campaign, Commander)));
    }

    [Fact]
    public void Only_the_leader_and_the_office_that_asked_learn_of_the_silence()
    {
        var telling = 0;
        foreach (var command in new[] { Both, WithoutHer })
        {
            Campaign silent = Play(command, Source.Silence, 16000), instructed = Play(command, Source.Instruction, 16000);
            // To everyone else a silent leader looks like one who gave the instruction.
            foreach (var observer in new[] { Officer, "ch-a2", Commander, Harbor, Receiver, "po-b1" })
            {
                Assert.Equal(instructed.Reports(observer), silent.Reports(observer));
                telling += silent.Reports(observer).Count(x => x.Reason == Reasons.ByLeader);
            }
            foreach (var observer in new[] { Leader, Chief, FleetPost, "ch-a4" })
            {
                Assert.Equal(Seen(instructed, observer).Select(line => line.Replace(Reasons.ByLeader, Reasons.LeaderSilent)), Seen(silent, observer));
                Assert.Contains(Seen(silent, observer), line => line.EndsWith(Reasons.LeaderSilent, StringComparison.Ordinal));
            }
            Assert.Contains($"CommitmentJudged:me-1:{(command == Both ? Reasons.LeaderSilent : Reasons.BothPresent)}", Seen(silent, Chief));
        }
        Assert.True(telling > 0);

        // The receiving commander is still told that the leader left the convoy short.
        Assert.Contains("PromiseJudged:pr-1:ORDERED_BY_LEADER", Seen(Play(WithoutHer, Source.Silence, 15840), Receiver));
    }

    private static ScenarioV2 Held(ScenarioV2 file, params (string Post, string? Holder)[] posts) =>
        file with { Posts = [.. file.Posts.Select(x => posts.FirstOrDefault(post => post.Post == x.Id) is { Post: not null } to ? x with { Holder = to.Holder } : x)] };

    private static Campaign Appoint(Campaign campaign, string officer, string post)
    {
        Assert.True(campaign.Submit(new(Leader, campaign.NextNumber(Leader), new AppointOfficer(officer, post))).IsQueued);
        return campaign;
    }

    /// <summary>She commands the fleet when it asks, sails with it, and loses the post at sea.</summary>
    [Fact]
    public void Who_knew_of_the_silence_still_knows_it_without_the_post()
    {
        var campaign = Appoint(Play(Both, Source.Silence, 14500, Sample(file => Held(file, (FleetPost, Officer)))), "ch-a4", FleetPost);
        campaign.AdvanceTo(new(15600));
        Assert.Contains("TookPost:po-af:ORDERED_BY_LEADER", Seen(campaign, "ch-a4"));
        Assert.Contains("Departed:sh-a1:LEADER_SILENT", Seen(campaign, Officer));
        Assert.Contains("CommitmentJudged:me-1:LEADER_SILENT", Seen(campaign, Officer));
    }

    /// <summary>
    /// The leader sails because the fleet's default took the ship, and misses the meeting. The officer who waited has taken over the
    /// fleet since. She hears of the miss in person, holds the office that asked, and had not heard of the silence before.
    /// </summary>
    [Fact]
    public void Whoever_holds_the_office_that_asked_may_read_of_the_silence_in_her_own_affairs()
    {
        var scenario = Sample(file => file with { Characters = [.. file.Characters.Select(x => x.Id == Chief ? x with { Station = null, Escort = "sh-a2", Abilities = new(9, 9, 9) } : x)] });
        foreach (var (post, reason) in new[] { (FleetPost, Reasons.LeaderSilent), (Harbor, Reasons.ByLeader) })
        {
            var campaign = Appoint(Play(WithoutHer, Source.Silence, 14500, scenario), Officer, post);
            campaign.AdvanceTo(new(15119));
            Assert.DoesNotContain(Seen(campaign, Officer), line => line.EndsWith(Reasons.LeaderSilent, StringComparison.Ordinal));
            campaign.AdvanceTo(new(15120));
            Assert.Contains($"CommitmentJudged:me-1:{reason}", Seen(campaign, Officer));
        }
    }

    /// <summary>He commands the fleet when it asks and the receiving port when the promise is judged. The port learns nothing from him.</summary>
    [Fact]
    public void Who_moves_to_another_post_knows_it_and_the_new_post_does_not()
    {
        var campaign = Appoint(Play(WithoutHer, Source.Silence, 14500, Sample(file => Held(file, (FleetPost, Commander), (Receiver, null)))), Commander, Receiver);
        campaign.AdvanceTo(new(15840));
        Assert.Contains("PromiseJudged:pr-1:LEADER_SILENT", Seen(campaign, Commander));
        Assert.Contains("PromiseJudged:pr-1:ORDERED_BY_LEADER", Seen(campaign, Receiver));
    }

    /// <summary>She takes the fleet after the sailing. From then on she reads what the post is told, not what it was told before.</summary>
    [Fact]
    public void Who_takes_the_post_later_learns_of_the_silence_from_the_next_report()
    {
        var campaign = Appoint(Play(WithoutHer, Source.Silence, 14500), "ch-a2", FleetPost);
        campaign.AdvanceTo(new(15840));
        Assert.DoesNotContain(Seen(campaign, "ch-a2"), line => line.StartsWith("Departed:", StringComparison.Ordinal) && line.EndsWith(Reasons.LeaderSilent, StringComparison.Ordinal));
        Assert.Contains("Departed:sh-a2:LEADER_SILENT", Seen(campaign, FleetPost));
        Assert.Equal(["Departed:sh-a2:LEADER_SILENT"], Seen(campaign, "ch-a4").Where(line => line.StartsWith("Departed:", StringComparison.Ordinal)));
    }

    /// <summary>The leader also commands the port that made the promise, and is named there first.</summary>
    [Theory]
    [InlineData(false, "LEADER_SILENT", "ORDERED_BY_LEADER")]
    [InlineData(true, "ROUTE_INTERRUPTED", "NOT_ARRIVED")]
    public void A_leader_with_a_post_reads_the_reason_that_says_more(bool isDelayed, string leaders, string ports)
    {
        var scenario = Sample(file => Held(file, (Harbor, Chief)) with
        {
            Characters = [.. file.Characters.Select(x => x.Id == Chief ? x with { Station = null, Escort = "sh-a3", Abilities = new(9, 9, 9) } : x.Id == "ch-a2" ? x with { Escort = "sh-a2" } : x)],
            Fixture = file.Fixture! with { Promises = [.. file.Fixture.Promises.Select(x => x with { By = Harbor })] }
        });
        var campaign = Play(isDelayed ? Both : WithoutHer, Source.Silence, 14999, scenario);
        if (isDelayed) campaign.Disrupt("di-1");
        campaign.AdvanceTo(new(15840));
        Assert.Contains($"PromiseJudged:pr-1:{leaders}", Seen(campaign, Chief));
        Assert.Contains($"PromiseJudged:pr-1:{leaders}", Seen(campaign, Leader));
        Assert.Contains($"PromiseJudged:pr-1:{ports}", Seen(campaign, Harbor));
    }

    /// <summary>Loading accepted such an office once, and the judgement then failed on it.</summary>
    [Theory]
    [InlineData("nobody")]
    [InlineData("po-a1")]
    [InlineData("")]
    public void A_save_whose_event_names_another_giver_is_refused(string office)
    {
        var save = SaveTests.Edited(Play(Both, Source.Silence, 14400).Save(), state =>
        {
            var facts = state["events"]!.AsArray().Single(x => (string?)x!["facts"]!["ship"] == "sh-a1")!["facts"]!.AsObject();
            // In place, because a save with its properties in another order is refused for that alone.
            if (office != "") facts["office"] = office;
            else Assert.True(facts.Remove("office"));
        });
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Sample(), save)).Message);
    }

    [Fact]
    public void A_replay_keeps_who_was_asked()
    {
        using var file = File.OpenRead(Repo.PathTo("samples/convoy-default.json"));
        var script = JsonReplaySource.Load(file);
        var replay = new Replay(Campaign.Start(Sample(), script.Seed), script);
        replay.StepTo(script.UntilMinute);
        var order = Assert.Single(replay.Campaign.View().Log.OfType<OrderCarriedOut>()).Order;
        Assert.Equal((null, Leader), (order.InstructedBy, order.AskedLeader));
        Assert.Equal(44, Trust(replay.Campaign, Officer));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void An_instruction_of_the_same_minute_replaces_the_default(bool defaultFirst)
    {
        var campaign = Campaign.Start(Sample(), 7);
        campaign.AdvanceTo(new(14399));
        foreach (var isDefault in new[] { defaultFirst, !defaultFirst })
            Assert.True(campaign.Submit(Give(campaign, isDefault ? Both : WithoutHer, isDefault ? Source.Silence : Source.Instruction)).IsQueued);
        campaign.AdvanceTo(new(15120));
        Assert.Equal(Outcome.Kept, Meeting(campaign).Outcome);
        Assert.Contains(campaign.View().Log, entry => entry is OrderReplaced { Order.AskedLeader: Leader });
        // The leader hears that the default no longer stands.
        Assert.Contains("Replaced:cv-1:NEWER_ORDER", Seen(campaign, Leader));
    }

    [Fact]
    public void A_later_instruction_about_something_else_does_not_hide_the_silence()
    {
        var campaign = Campaign.Start(Sample(file => file with
        {
            Stations = [.. file.Stations.Select(x => x with { Fuel = 500 })],
            Fixture = file.Fixture! with { Convoys = [.. file.Fixture.Convoys, new("cv-2", "fl-a", "st-a1", "st-a2", ["sh-a3", "sh-a5"])] }
        }), 7);
        campaign.AdvanceTo(new(14399));
        campaign.Submit(Give(campaign, Sail("sh-a1"), Source.Silence));
        campaign.AdvanceTo(new(14500));
        campaign.Submit(Give(campaign, new SailConvoy(new("cv-2"), [new("sh-a3")]), Source.Instruction));
        campaign.AdvanceTo(new(15840));
        Assert.Equal(2, campaign.View().Log.OfType<OrderCarriedOut>().Count());
        Assert.Contains("CommitmentJudged:me-1:LEADER_SILENT", Seen(campaign, Chief));
        Assert.Contains("PromiseJudged:pr-1:LEADER_SILENT", Seen(campaign, Leader));
    }

    [Fact]
    public void An_instruction_takes_a_ship_before_a_default_of_the_same_minute()
    {
        // Two subjects, so neither order replaces the other. The default was given first.
        var campaign = Campaign.Start(Sample(), 7);
        campaign.AdvanceTo(new(14399));
        campaign.Submit(Give(campaign, Both, Source.Silence));
        campaign.Submit(Give(campaign, new DispatchEscort(new("sh-a2"), new("st-a2")), Source.Instruction));
        campaign.AdvanceTo(new(14400));
        Assert.Equal("sh-a2", Assert.Single(campaign.View().Log.OfType<EscortDeparted>()).Escort.Value);
        var refused = Assert.Single(campaign.View().Log.OfType<OrderRefused>());
        Assert.Equal((Leader, OrderCodes.Committed), (refused.Order.AskedLeader, refused.Code));
    }

    [Fact]
    public void A_forecast_of_the_default_shows_the_leader_its_cost()
    {
        var campaign = Campaign.Start(Sample(), 7);
        campaign.AdvanceTo(new(14399));
        foreach (var command in new[] { Both, WithoutHer })
        {
            var forecast = campaign.Forecast(Give(campaign, command, Source.Silence));
            Assert.Equal(campaign.Forecast(Give(campaign, command, Source.Instruction)), forecast);
            Assert.Contains(forecast, item => item.IsLeadersFault);
        }
    }

    [Fact]
    public void Only_a_posts_own_leader_can_have_been_asked_and_not_beside_an_instruction()
    {
        var campaign = Campaign.Start(Sample(), 7);
        foreach (var order in new Order[]
        {
            new(FleetPost, 1, Both) { AskedLeader = "leader:gov-b" },
            new(FleetPost, 1, Both) { AskedLeader = "po-a1" },
            new(FleetPost, 1, Both) { AskedLeader = Leader, InstructedBy = Leader },
            new(Leader, 1, new SetFleetPriority(new("fl-a"), 1)) { AskedLeader = Leader },
            new(Chief, 1, new AnswerLetter("letter:me-1", LetterAnswer.Explain)) { AskedLeader = Leader }
        }) Assert.Equal(OrderCodes.Instruction, campaign.Submit(order).Rejection);

        using var file = File.OpenRead(Repo.PathTo("samples/harbor.json"));
        var old = Campaign.Start(new JsonScenarioSource().Load(file), 7);
        Assert.Equal(OrderCodes.Instruction, old.Submit(new("player", 1, new DispatchEscort(new("Kestrel"), new("Lantern Bay"))) { AskedLeader = Leader }).Rejection);
    }

    [Fact]
    public void Nobody_can_be_asked_in_a_government_without_a_leader()
    {
        var campaign = Play(Both, Source.Silence, 14400, Sample(file => file with
        {
            Names = System.Collections.Immutable.ImmutableDictionary<string, string>.Empty,
            Governments = [.. file.Governments.Select(x => x.Id == "gov-a" ? x with { Leader = null } : x)],
            Characters = [.. file.Characters.Where(x => x.Id != Chief)],
            Fixture = file.Fixture! with { Meetings = [] }
        }));
        Assert.Equal(OrderCodes.Vacant, Assert.IsType<OrderRefused>(campaign.View().Log[^1]).Code);
    }

    [Theory]
    [InlineData(14399)]
    [InlineData(14400)]
    [InlineData(15120)]
    [InlineData(15600)]
    public void A_save_keeps_who_was_silent(long minute)
    {
        var campaign = Campaign.Load(Sample(), Play(WithoutHer, Source.Silence, minute).Save());
        campaign.AdvanceTo(new(20000));
        Assert.Equal(Play(WithoutHer, Source.Silence, 20000).Checksum(), campaign.Checksum());
        Assert.Equal(47, Trust(campaign, Commander));
    }

    [Fact]
    public void A_save_with_an_impossible_question_is_refused()
    {
        var save = SaveTests.Edited(Play(Both, Source.Silence, 14399).Save(), state =>
        {
            foreach (var order in new JsonNode[] { state["waiting"]![0]!, state["lastOrders"]![0]! }) order["askedLeader"] = "leader:gov-b";
        });
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Sample(), save)).Message);

        // Also in an order that was carried out long ago.
        foreach (var (field, value) in new[] { ("askedLeader", "leader:gov-b"), ("instructedBy", Leader) })
        {
            save = SaveTests.Edited(Play(Both, Source.Silence, 14400).Save(), state =>
                state["log"]!.AsArray().Select(entry => entry!["order"]).OfType<JsonNode>().Single()[field] = value);
            Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Sample(), save)).Message);
        }
    }
}
