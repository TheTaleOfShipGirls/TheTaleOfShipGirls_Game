using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>Who suits a post, who answers for a fleet, and who hears that an appointment was overtaken. See docs/plans/step-two.md.</summary>
public class CommandTests
{
    private const string Leader = "leader:gov-a", FleetPost = "po-af", Chief = "ch-a0", Officer = "ch-a1", Commander = "ch-a3", FleetCommander = "ch-a4";
    private static readonly SailConvoy Both = new(new("cv-1"), [new("sh-a1"), new("sh-a2")]);

    private static ScenarioV2 Sample() => ComparisonTests.Sample().Details!;
    private static Campaign Start(ScenarioV2? file = null) => Campaign.Start(Scenario.From(file ?? Sample()), 7);

    private static void Give(Campaign campaign, long at, string office, Command command, string? asked = null, string? instructed = null)
    {
        if (campaign.Now.Minutes < at) campaign.AdvanceTo(new(at));
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command) { AskedLeader = asked, InstructedBy = instructed }).Rejection);
    }

    private static string[] Seen(Campaign campaign, string observer) =>
        [.. campaign.Reports(observer).Select(x => $"{x.Kind}:{x.Facts.Person}:{x.Facts.Subject}:{x.Reason}")];

    // Abilities

    private static Campaign With(params (string Officer, Abilities Abilities)[] changes) => Start(Sample() with
    {
        Characters = [.. Sample().Characters.Select(x => changes.FirstOrDefault(change => change.Officer == x.Id).Abilities is { } abilities ? x with { Abilities = abilities } : x)]
    });

    [Theory]
    [InlineData(12, 9, 6, 108, 84)]
    [InlineData(7, 13, 16, 94, 136)]
    [InlineData(1, 1, 1, 10, 10)]
    [InlineData(20, 20, 20, 200, 200)]
    public void Fitness_weighs_the_two_abilities_that_the_post_needs(int tactics, int logistics, int administration, int fleet, int station)
    {
        var campaign = With((Officer, new(tactics, logistics, administration)));
        Assert.Equal((fleet, station), (Of(FleetPost), Of("po-a1")));

        int Of(string post) => campaign.Candidates(Leader, post).Single(x => x.Officer == Officer).Fit;
    }

    [Fact]
    public void The_weights_may_be_tuned_under_a_saved_campaign()
    {
        var save = Start().Save();
        var tuned = Campaign.Load(Scenario.From(Sample() with { Fitness = new(new(1, 9), new(9, 1)) }), save);
        Assert.Equal(save, tuned.Save());
        Assert.NotEqual(Start().Candidates(Leader, "po-af").Select(x => x.Fit), tuned.Candidates(Leader, "po-af").Select(x => x.Fit));
    }

    [Fact]
    public void The_weights_come_from_the_scenario()
    {
        var file = Sample() with { Fitness = new(new(10, 0), new(2, 8)) };
        var campaign = Start(file with { Characters = [.. file.Characters.Select(x => x.Id == Officer ? x with { Abilities = new(12, 9, 6) } : x)] });
        Assert.Equal((120, 66), (campaign.Candidates(Leader, FleetPost).Single(x => x.Officer == Officer).Fit,
            campaign.Candidates(Leader, "po-a1").Single(x => x.Officer == Officer).Fit));
    }

    [Theory]
    [InlineData(100, true)]
    [InlineData(99, true)]
    [InlineData(98, false)]
    [InlineData(117, true)]
    [InlineData(118, false)]
    public void Less_than_a_point_apart_there_is_little_to_choose(int other, bool isClose) =>
        Assert.Equal(isClose, new Candidate("a", new(12, 9, 6), 108).IsCloseTo(new("b", new(1, 1, 1), other)));

    [Fact]
    public void The_best_candidate_comes_first_and_equals_by_identifier()
    {
        var equal = new Abilities(9, 9, 9);
        var campaign = With((Officer, equal), ("ch-a2", equal), (Commander, new(20, 20, 20)), (FleetCommander, equal));
        Assert.Equal([Commander, Officer, "ch-a2", FleetCommander], campaign.Candidates(Leader, FleetPost).Select(x => x.Officer));
    }

    [Fact]
    public void Only_a_leader_reads_abilities_and_only_of_officers_of_the_same_government()
    {
        var campaign = Start();
        Assert.Equal([Officer, "ch-a2", Commander, FleetCommander], campaign.Candidates(Leader, FleetPost).Select(x => x.Officer).Order(StringComparer.Ordinal));
        foreach (var (reader, post) in new[] { ("leader:gov-b", FleetPost), (Leader, "po-bf"), (FleetPost, FleetPost), (Chief, FleetPost), (Leader, "po-x"), ("nobody", FleetPost) })
            Assert.Empty(campaign.Candidates(reader, post));
    }

    [Fact]
    public void Abilities_change_no_result()
    {
        string End(Campaign campaign)
        {
            Give(campaign, 14399, FleetPost, Both, asked: Leader);
            campaign.AdvanceTo(new(30000));
            return JsonNode.Parse(campaign.Save())!["state"]!.AsObject() is var state && state.Remove("scenario") ? state.ToJsonString() : "";
        }
        Assert.Equal(End(Start()), End(With((Officer, new(1, 1, 1)), (FleetCommander, new(20, 20, 20)))));
    }

    /// <summary>The second version has no abilities, and is still played.</summary>
    [Fact]
    public void A_scenario_of_the_version_before_is_still_played_and_offers_no_candidates()
    {
        var campaign = Start(Sample() with { SchemaVersion = 2, Fitness = null, NewsDelay = null, Characters = [.. Sample().Characters.Select(x => x with { Abilities = null, Picture = null })] });
        Give(campaign, 14399, FleetPost, Both, instructed: Leader);
        campaign.AdvanceTo(new(30000));
        Assert.Equal(Outcome.Kept, campaign.View().People.Promises.Single().Outcome);
        Assert.Empty(campaign.Candidates(Leader, FleetPost));
    }

    [Fact]
    public void The_version_before_may_not_carry_what_came_after_it()
    {
        var old = Sample() with { SchemaVersion = 2, Fitness = null, NewsDelay = null, Characters = [.. Sample().Characters.Select(x => x with { Abilities = null, Picture = null })] };
        ScenarioV2 With(Func<Character, Character> change) => old with { Characters = [.. old.Characters.Select(x => x.Id == Officer ? change(x) : x)] };
        foreach (var (code, file) in new[]
        {
            ("FITNESS", old with { Fitness = Sample().Fitness }),
            ("NEWS", old with { NewsDelay = 0 }),
            ("ABILITY", With(x => x with { Abilities = new(9, 9, 9) })),
            ("PICTURE", With(x => x with { Picture = "portrait-1" }))
        })
            Assert.Equal(code, Assert.Throws<InvalidDataException>(() => Start(file)).Message);
    }

    [Fact]
    public void A_picture_does_not_make_another_scenario()
    {
        var file = Sample();
        var save = Start(file).Save();
        ScenarioV2 With(string id, Func<Character, Character> change) => file with { Characters = [.. file.Characters.Select(x => x.Id == id ? change(x) : x)] };
        Assert.Equal(save, Start(With(Officer, x => x with { Picture = "portrait-1" })).Save());
        Assert.NotEqual(save, Start(With(Officer, x => x with { Abilities = new(1, 1, 1) })).Save());
    }

    // Overtaken appointments

    /// <summary>Her ship is at sea when she is appointed, so she waits for the post.</summary>
    private static Campaign Waiting()
    {
        var campaign = Start();
        Give(campaign, 14399, FleetPost, Both, asked: Leader);
        Give(campaign, 14999, Leader, new AppointOfficer(Officer, "po-a1"));
        campaign.AdvanceTo(new(15000));
        Assert.Equal(Officer, campaign.View().People.Posts.Single(x => x.Id == "po-a1").Appointed);
        return campaign;
    }

    [Theory]
    [InlineData(Commander)]
    [InlineData("ch-a2")]
    public void The_officer_who_waited_and_the_leader_are_told_when_someone_else_is_appointed(string newer)
    {
        // The second already holds the post, so nothing else changes.
        var campaign = Waiting();
        Give(campaign, 15000, Leader, new AppointOfficer(newer, "po-a1"));
        campaign.AdvanceTo(new(30000));
        var line = $"Overtaken:{Officer}:po-a1:NEWER_ORDER";
        foreach (var reader in new[] { Officer, Leader, Chief }) Assert.Single(Seen(campaign, reader), line);
        foreach (var reader in new[] { "po-a1", FleetPost, newer }) Assert.DoesNotContain(line, Seen(campaign, reader));
        Assert.DoesNotContain(Seen(campaign, Officer), x => x.StartsWith("TookPost", StringComparison.Ordinal));
    }

    [Fact]
    public void An_officer_who_is_sent_to_another_post_was_not_overtaken()
    {
        var campaign = Waiting();
        Give(campaign, 15000, Leader, new AppointOfficer(Officer, "po-a2"));
        campaign.AdvanceTo(new(30000));
        Assert.DoesNotContain(campaign.State.Events.Kept, x => x.Kind == EventKind.Overtaken);
        Assert.Equal(Officer, campaign.View().People.Posts.Single(x => x.Id == "po-a2").Holder);
    }

    // Delegation

    private static Campaign Delegated(bool isDelegated, string? asked = Leader, string? instructed = null, long until = 30000)
    {
        var campaign = Start();
        if (isDelegated) Give(campaign, 100, Leader, new SetFleetDelegation(new("fl-a"), true));
        Give(campaign, 14399, FleetPost, Both, instructed is null ? asked : null, instructed);
        campaign.AdvanceTo(new(until));
        return campaign;
    }

    private static int Trust(Campaign campaign) => campaign.State.Society.TrustOf(Officer, Chief).Value;
    private static CommitmentView Meeting(Campaign campaign) => campaign.View().People.Commitments.Single(x => x.Id == "me-1");

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void The_leader_does_not_answer_for_the_plan_of_a_delegated_fleet(bool isDelegated, bool isLeadersFault)
    {
        var campaign = Delegated(isDelegated);
        Assert.Equal((Outcome.Missed, isLeadersFault), (Meeting(campaign).Outcome, Meeting(campaign).IsMakersFault));
        Assert.Equal(isLeadersFault ? 44 : 50, Trust(campaign));
        Assert.Equal(isLeadersFault, campaign.View().People.Letters.Count == 1);
        // Exactly as if nobody had marked the order, in what is stored too.
        if (isDelegated) Assert.Equal(Without(Delegated(true, asked: null)), Without(campaign));

        static string Without(Campaign campaign)
        {
            var state = JsonNode.Parse(campaign.Save())!["state"]!.AsObject();
            state.Remove("lastOrders");
            return state.ToJsonString();
        }
    }

    [Theory]
    [InlineData("fl-a", false)]
    [InlineData("fl-d", true)]
    public void A_delegation_is_for_one_fleet(string delegated, bool isLeadersFault)
    {
        var campaign = Start(VoyageTests.TwoFleets());
        Give(campaign, 100, Leader, new SetFleetDelegation(new(delegated), true));
        Give(campaign, 14399, FleetPost, Both, asked: Leader);
        campaign.AdvanceTo(new(30000));
        Assert.Equal((isLeadersFault, isLeadersFault ? 44 : 50), (Meeting(campaign).IsMakersFault, Trust(campaign)));
    }

    [Fact]
    public void An_instruction_stays_the_leaders_even_to_a_delegated_fleet()
    {
        var campaign = Delegated(true, instructed: Leader);
        Assert.True(Meeting(campaign).IsMakersFault);
        Assert.Equal(44, Trust(campaign));
    }

    [Fact]
    public void Delegation_can_be_taken_back_and_then_leaves_no_trace()
    {
        var campaign = Start();
        Give(campaign, 0, Leader, new SetFleetDelegation(new("fl-a"), true));
        campaign.AdvanceTo(new(1));
        Assert.Equal([new FleetId("fl-a")], campaign.View().DelegatedFleets);
        Give(campaign, 1, Leader, new SetFleetDelegation(new("fl-a"), false));
        campaign.AdvanceTo(new(2));
        Assert.Empty(campaign.View().DelegatedFleets);
        Assert.DoesNotContain("\"delegated\":[", Encoding.UTF8.GetString(campaign.Save()), StringComparison.Ordinal);
        Give(campaign, 14399, FleetPost, Both, asked: Leader);
        campaign.AdvanceTo(new(30000));
        Assert.True(Meeting(campaign).IsMakersFault);
    }

    /// <summary>The leader's orders act before those of the fleet.</summary>
    [Fact]
    public void A_delegation_counts_for_the_orders_of_its_own_minute()
    {
        var campaign = Start();
        Give(campaign, 14399, FleetPost, Both, asked: Leader);
        Give(campaign, 14399, Leader, new SetFleetDelegation(new("fl-a"), true));
        campaign.AdvanceTo(new(30000));
        Assert.False(Meeting(campaign).IsMakersFault);
    }

    [Fact]
    public void A_replaced_order_of_a_delegated_fleet_is_no_news_for_the_leader()
    {
        foreach (var isDelegated in new[] { false, true })
        {
            var campaign = Start();
            if (isDelegated) Give(campaign, 0, Leader, new SetFleetDelegation(new("fl-a"), true));
            Give(campaign, 100, FleetPost, Both, asked: Leader);
            Give(campaign, 100, FleetPost, new SailConvoy(new("cv-1"), [new("sh-a2")]), asked: Leader);
            campaign.AdvanceTo(new(101));
            Assert.Equal(isDelegated ? 0 : 1, campaign.Reports(Leader).Count(x => x.Kind == EventKind.Replaced));
            Assert.Single(campaign.Reports(FleetPost), x => x.Kind == EventKind.Replaced);
            Assert.Equal(isDelegated ? null : Leader, Assert.Single(campaign.View().Log.OfType<OrderReplaced>()).Order.AskedLeader);
        }
    }

    [Fact]
    public void The_forecast_of_a_delegated_plan_belongs_to_the_fleet()
    {
        var asked = new Order(FleetPost, 1, Both) { AskedLeader = Leader };
        var campaign = Start();
        Assert.Contains(campaign.Forecast(asked), x => x is { Id: "me-1", IsLeadersFault: true });
        Give(campaign, 0, Leader, new SetFleetDelegation(new("fl-a"), true));
        campaign.AdvanceTo(new(1));
        Assert.Equal(campaign.Forecast(asked with { AskedLeader = null }), campaign.Forecast(asked));
        Assert.DoesNotContain(campaign.Forecast(asked), x => x.Id == "me-1");
    }

    [Theory]
    [InlineData(FleetPost, "fl-a", OrderCodes.NotAuthorized)]
    [InlineData(Leader, "fl-b", OrderCodes.NotAuthorized)]
    [InlineData(Leader, "fl-x", OrderCodes.UnknownFleet)]
    [InlineData(Chief, "fl-a", OrderCodes.NotAuthorized)]
    [InlineData(Leader, "fl-a", null)]
    public void Only_the_leader_of_a_fleet_delegates(string office, string fleet, string? code) =>
        Assert.Equal(code, Start().Preview(new SetFleetDelegation(new(fleet), true), office));

    // Saves

    [Fact]
    public void A_delegation_and_an_overtaken_appointment_survive_a_reload()
    {
        var campaign = Waiting();
        Give(campaign, 15000, Leader, new SetFleetDelegation(new("fl-a"), true));
        Give(campaign, 15000, Leader, new AppointOfficer(Commander, "po-a1"));
        var scenario = Scenario.From(Sample());
        var waiting = Campaign.Load(scenario, campaign.Save());
        foreach (var one in new[] { campaign, waiting }) one.AdvanceTo(new(15001));
        var loaded = Campaign.Load(scenario, waiting.Save());
        foreach (var one in new[] { campaign, loaded }) one.AdvanceTo(new(40000));
        Assert.Equal(campaign.Save(), loaded.Save());
        Assert.Equal(Seen(campaign, Officer), Seen(loaded, Officer));
        Assert.Equal([new FleetId("fl-a")], loaded.View().DelegatedFleets);
    }

    public static TheoryData<string, Action<JsonNode>> Forgeries => new()
    {
        { "a fleet that does not exist", s => s["delegated"]![0] = "fl-x" },
        { "a gap in the list", s => s["delegated"]![0] = null },
        { "she overtook herself", s => Overtaken(s)["facts"]!["person"] = Commander },
        { "another post", s => Overtaken(s)["facts"]!["subject"] = "po-a2" },
        { "nothing was overtaken", s => Overtaken(s)["cause"] = 1 },
        { "the order that she was appointed by", s => Overtaken(s)["order"] = "leader:gov-a/1" },
        { "no cause", s => Overtaken(s).AsObject().Remove("cause") }
    };

    private static JsonNode Overtaken(JsonNode state) => state["events"]!.AsArray().Single(x => (int)x!["kind"]! == (int)EventKind.Overtaken)!;

    /// <summary>She waited for another post first, but that is not the wait that ended.</summary>
    [Fact]
    public void An_overtaken_appointment_names_the_one_to_the_same_post()
    {
        var campaign = Start();
        Give(campaign, 14399, FleetPost, Both);
        foreach (var (at, officer, post) in new[] { (14500, Officer, FleetPost), (14600, Officer, "po-a1"), (14700, Commander, "po-a1") }) Give(campaign, at, Leader, new AppointOfficer(officer, post));
        campaign.AdvanceTo(new(14701));
        var numbers = campaign.State.Events.Kept.Where(x => x.Kind == EventKind.Appointed && x.Facts.Person == Officer).Select(x => x.Id).ToList();
        Assert.Equal(numbers[1], campaign.State.Events.Kept.Single(x => x.Kind == EventKind.Overtaken).Cause);
        Load(campaign, _ => { });
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Load(campaign, s => Overtaken(s)["cause"] = numbers[0])).Message);
    }

    /// <summary>The notice before it has the same order and post and another officer, so only its kind tells that nobody was appointed there.</summary>
    [Fact]
    public void Nobody_is_overtaken_twice()
    {
        var campaign = Start();
        for (var minute = 0; minute < 3; minute++) Give(campaign, minute, Leader, new AppointOfficer(new[] { Officer, "ch-a2", "ch-a4" }[minute], "po-a2"));
        campaign.AdvanceTo(new(3));
        var last = campaign.State.Events.Newest;
        Assert.Equal((EventKind.Overtaken, "ch-a2", 2), (last.Kind, last.Facts.Person, campaign.State.Events.Kept.Count(x => x.Kind == EventKind.Overtaken)));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Load(campaign, state =>
        {
            var events = state["events"]!.AsArray();
            var second = events[^1]!.DeepClone();
            (second["id"], second["cause"], second["facts"]!["person"]) = (last.Id + 1, campaign.State.Events.Kept.First(x => x.Kind == EventKind.Overtaken).Cause, Officer);
            events.Add(second);
            foreach (var id in new[] { Officer, Leader, Chief })
            {
                var reader = state["readers"]!.AsArray().Single(x => (string)x!["id"]! == id)!;
                reader["events"]!.AsArray().Add(last.Id + 1);
                reader["reasons"]!.AsArray().Add("NEWER_ORDER");
                reader["as"]!.AsArray().Add(id == Officer ? 0 : 3);
            }
        })).Message);
    }

    [Theory]
    [MemberData(nameof(Forgeries))]
    public void A_save_that_play_could_not_have_made_is_refused(string label, Action<JsonNode> edit)
    {
        var campaign = Waiting();
        Give(campaign, 15000, Leader, new SetFleetDelegation(new("fl-a"), true));
        Give(campaign, 15000, Leader, new AppointOfficer(Commander, "po-a1"));
        campaign.AdvanceTo(new(15001));
        Load(campaign, _ => { });
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Load(campaign, edit)).Message);
        Assert.NotEmpty(label);
    }

    private static void Load(Campaign campaign, Action<JsonNode> change)
    {
        var save = JsonNode.Parse(campaign.Save())!;
        change(save["state"]!);
        save["checksum"] = StateCodec.Checksum(Encoding.UTF8.GetBytes(save["state"]!.ToJsonString()));
        Campaign.Load(Scenario.From(Sample()), Encoding.UTF8.GetBytes(save.ToJsonString()));
    }
}
