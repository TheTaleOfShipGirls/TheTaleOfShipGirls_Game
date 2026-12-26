using System.Collections.Immutable;
using System.Globalization;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Narrative;
using Xunit;
using static Maritime.Tests.NarrativeFixture;

namespace Maritime.Tests;

public class NarrativeTests
{
    // The examples of docs/plans/narrative.md.

    private static readonly Answer Send = new("oil", "send");
    private const string Barrels = "keeper asks Economy SendOil to=lighthouse barrels=30";

    [Fact]
    public void N1_opens_when_its_requirement_becomes_true_and_not_before()
    {
        Assert.Equal(["12: oil opened until 15"], Story([Oil], Day(10, 25), Day(11, 21), Day(12, 20)));
        var opened = Play([Oil], Before(12), Day(12, 20)).Opened.Single();
        Assert.Equal(new("oil", "keeper", 14, "refuse", "oil can open from day 10 to day 14, and barrels is 20 (at most 20). Without an answer by day 15, refuse is taken."), opened);
    }

    [Fact]
    public void N2_never_opens_outside_its_window()
    {
        Assert.Equal(["14: oil lapsed"], Story([Oil], Day(9, 5), Day(10, 21), Day(11, 21), Day(12, 21), Day(13, 21), Day(14, 21), Day(15, 5), Day(16, 5)));
        Assert.Equal("oil could open from day 10 to day 14. On the last day barrels was 21, not at most 20.", Play([Oil], Before(14), Day(14, 21)).Lapsed.Single().Reason);
        // Its first and its last day count.
        Assert.Equal(["10: oil opened until 13"], Story([Oil], Day(10)));
        Assert.Equal(["14: oil opened until 17"], Story([Oil], Day(14)));
    }

    [Fact]
    public void N3_an_answer_on_the_last_day_counts()
    {
        Assert.Equal(["12: oil opened until 15", "15: oil closed send", "15: " + Barrels], Story([Oil], Day(12), Day(13), Day(14), Day(15, answers: [Send])));
        var result = Play([Oil], Open(12), Day(13, answers: [Send]));
        Assert.Equal("oil opened on day 12. The answer on day 13 was send.", result.Closed.Single().Reason);
        Assert.Equal("oil opened on day 12. The answer on day 13 was send.", result.Requests.Single().Reason);
        Assert.Equal([new("oil", OccurrenceStatus.Answered, 11, 12, "send", null)], result.State.Occurrences);
    }

    [Fact]
    public void N4_silence_takes_the_default_on_the_last_day()
    {
        Assert.Equal(["12: oil opened until 15", "15: oil closed refuse by default"], Story([Oil], Day(12), Day(13), Day(14), Day(15), Day(16)));
        var result = Play([Oil with { DefaultChoice = "send" }], Open(15 - 3) with { NextDay = 14 }, Day(15));
        Assert.Equal("oil opened on day 12. No answer was accepted by day 15, so the default was taken: send.", result.Closed.Single().Reason);
        Assert.Equal(new("oil", "send", "keeper", ThirtyBarrels, result.Closed.Single().Reason), result.Requests.Single());
        Assert.Equal([new("oil", OccurrenceStatus.Defaulted, 11, 14, "send", null)], result.State.Occurrences);
    }

    [Fact]
    public void N5_an_answer_after_the_deadline_is_refused() =>
        Assert.Equal(["12: oil opened until 15", "15: oil closed refuse by default", "16: oil send refused AFTER_DEADLINE"],
            Story([Oil], Day(12), Day(13), Day(14), Day(15), Day(16, answers: [Send]), Day(17)));

    [Fact]
    public void N6_the_same_event_never_opens_twice() =>
        Assert.Equal(["10: oil opened until 13", "11: oil closed send", "11: " + Barrels, "13: oil send refused ALREADY_ANSWERED"],
            Story([Oil], Day(10), Day(11, answers: [Send]), Day(12), Day(13, answers: [Send]), Day(14), Day(15), Day(16)));

    [Fact]
    public void N7_a_blocked_choice_cannot_be_picked()
    {
        BlockedChoice[] empty = [new("oil", "send", "DEPOT_EMPTY")];
        Assert.Equal(["12: oil opened until 15", "13: oil send refused DEPOT_EMPTY", "15: oil closed refuse by default"],
            Story([Oil], Day(12), Day(13, answers: [Send], blocked: empty), Day(14), Day(15)));
        // Only as long as it is blocked, and only that choice.
        Assert.Equal(["13: oil closed send", "13: " + Barrels], Lines(Play([Oil], Open(12), Day(13, answers: [Send]))).Select(x => "13: " + x));
        Assert.Equal(["oil closed refuse"], Lines(Play([Oil], Open(12), Day(13, answers: [new("oil", "refuse")], blocked: empty))));
    }

    /// <summary>The oil event opened on this day, and the day after is next.</summary>
    private static NarrativeState Open(long day, string id = "oil") => new(day, [new(id, OccurrenceStatus.Open, day - 1, null, null, null)]);

    // Openings.

    [Theory]
    [InlineData(RequirementKind.AtLeast, 19, false)]
    [InlineData(RequirementKind.AtLeast, 20, true)]
    [InlineData(RequirementKind.AtLeast, 21, true)]
    [InlineData(RequirementKind.AtMost, 19, true)]
    [InlineData(RequirementKind.AtMost, 20, true)]
    [InlineData(RequirementKind.AtMost, 21, false)]
    [InlineData(RequirementKind.Is, 19, false)]
    [InlineData(RequirementKind.Is, 20, true)]
    [InlineData(RequirementKind.Is, 21, false)]
    public void A_requirement_compares_one_fact(RequirementKind kind, long value, bool opens) =>
        Assert.Equal(opens, Play([Event("oil", 10, 14, new Requirement("barrels", kind, 20))], Before(10), Day(10, value)).Opened.Length == 1);

    [Fact]
    public void All_requirements_have_to_hold_on_the_same_day()
    {
        var both = Event("oil", 10, 12, new("barrels", RequirementKind.AtMost, 20), new("storm", RequirementKind.Is, 1));
        NarrativeDay Told(long day, long barrels, long storm) => Day(day) with { Facts = [new("storm", storm), new("barrels", barrels)] };
        Assert.Equal(["12: oil opened until 15"], Story([both], Told(10, 20, 0), Told(11, 21, 1), Told(12, 20, 1)));
        Assert.Equal("oil can open from day 10 to day 12, and barrels is 5 (at most 20), storm is 1 (exactly 1). Without an answer by day 13, refuse is taken.",
            Play([both], Before(10), Told(10, 5, 1)).Opened.Single().Reason);
        // The first that did not hold is named.
        Assert.EndsWith(" On the last day storm was 0, not exactly 1.", Play([both], Before(12), Told(12, 5, 0)).Lapsed.Single().Reason);
    }

    [Fact]
    public void Without_requirements_it_opens_on_its_first_day()
    {
        var result = Play([Event("oil", 10, 10)], Before(10), new(9, [], [], []));
        Assert.Equal("oil can open from day 10 to day 10. Without an answer by day 13, refuse is taken.", result.Opened.Single().Reason);
    }

    [Fact]
    public void A_fact_has_to_be_told_only_while_an_event_could_open()
    {
        NarrativeDay Silent(long day) => new(day - 1, [], [], []);
        Assert.Empty(Play([Oil], Before(9), Silent(9)).Opened);
        Assert.Equal([new(NarrativeCodes.MissingFact, "oil")], Narrator.Step([Oil], Before(10), Silent(10)).Problems);
        Assert.Equal([new(NarrativeCodes.MissingFact, "oil")], Narrator.Step([Oil], Before(14), Silent(14)).Problems);
        Assert.Empty(Lines(Play([Oil], Open(10), Silent(11))));
    }

    // Answers.

    [Fact]
    public void An_answer_needs_an_open_event_and_one_of_its_choices()
    {
        Assert.Equal(["oil send refused NOT_OPEN"], Lines(Play([Oil], Before(9), Day(9, answers: [Send]))));
        // It opens at the end of this day, after the answers.
        Assert.Equal(["oil send refused NOT_OPEN", "oil opened until 13"], Lines(Play([Oil], Before(10), Day(10, answers: [Send]))));
        Assert.Equal(["14: oil lapsed", "15: oil send refused NOT_OPEN"], Story([Oil], Day(14, 21), Day(15, answers: [Send])));
        Assert.Equal(["nothing send refused UNKNOWN_EVENT", "oil burn refused UNKNOWN_CHOICE"], Lines(Play([Oil], Open(10), Day(11, answers: [new("nothing", "send"), new("oil", "burn")]))));
    }

    [Fact]
    public void The_first_answer_that_can_be_taken_counts()
    {
        Answer refuse = new("oil", "refuse");
        Assert.Equal(["oil refuse refused ALREADY_ANSWERED", "oil closed send", Barrels], Lines(Play([Oil], Open(10), Day(11, answers: [Send, refuse]))));
        Assert.Equal(["oil send refused ALREADY_ANSWERED", "oil closed refuse"], Lines(Play([Oil], Open(10), Day(11, answers: [refuse, Send]))));
        Assert.Equal(["oil send refused DEPOT_EMPTY", "oil closed refuse"], Lines(Play([Oil], Open(10), Day(11, answers: [Send, refuse], blocked: [new("oil", "send", "DEPOT_EMPTY")]))));
    }

    [Fact]
    public void A_blocked_default_closes_the_event_and_asks_for_nothing()
    {
        var result = Play([Oil with { DefaultChoice = "send" }], Open(10) with { NextDay = 12 }, Day(13, blocked: [new("oil", "send", "DEPOT_EMPTY")]));
        Assert.Equal(["oil closed send by default but DEPOT_EMPTY"], Lines(result));
        Assert.Equal("oil opened on day 10. No answer was accepted by day 13, but the default could not be carried out: send, DEPOT_EMPTY.", result.Closed.Single().Reason);
        Assert.Equal([new("oil", OccurrenceStatus.Defaulted, 9, 12, "send", "DEPOT_EMPTY")], result.State.Occurrences);
    }

    [Fact]
    public void All_effects_of_a_choice_are_requested_in_the_order_written()
    {
        var two = Oil with { Choices = [Choice("send", Ask("People", "Promise"), ThirtyBarrels, Ask("Economy", "Close")), Choice("refuse")] };
        Assert.Equal(["Promise", "SendOil", "Close"], Play([two], Open(10), Day(11, answers: [Send])).Requests.Select(x => x.Effect.Command));
    }

    // Order.

    [Fact]
    public void Events_of_one_day_go_by_their_first_day_and_then_by_name()
    {
        // Capitals come before small letters.
        ImmutableArray<EventDefinition> events = [Event("b", 9, 12), Event("a", 10, 12), Event("C", 10, 12), Event("d", 8, 12)];
        ImmutableArray<EventDefinition> late = [.. events.Select(x => x with { Requirements = [new("barrels", RequirementKind.AtMost, 20)] })];
        string[] expected = ["d", "b", "C", "a"];
        foreach (var given in new[] { late, [.. late.Reverse()] })
        {
            var opened = Play(given, Before(11), Day(11));
            Assert.Equal(expected, opened.Opened.Select(x => x.Event));
            Assert.Equal(expected, opened.State.Occurrences.Select(x => x.Event));
            Assert.Equal(expected, Play(given, opened.State with { NextDay = 13 }, Day(14)).Closed.Select(x => x.Event));
            Assert.Equal(expected, Play(given, Before(12), Day(12, 21)).Lapsed.Select(x => x.Event));
        }
    }

    [Fact]
    public void Answers_come_before_defaults_and_defaults_before_openings()
    {
        ImmutableArray<EventDefinition> events = [Oil with { Id = "due", DefaultChoice = "send" }, Oil with { Id = "asked" }, Event("new", 13, 13)];
        var state = new NarrativeState(12, [new("due", OccurrenceStatus.Open, 9, null, null, null), new("asked", OccurrenceStatus.Open, 9, null, null, null)]);
        var result = Play(events, state, Day(13, answers: [new("asked", "send")]));
        Assert.Equal(["asked", "due"], result.Closed.Select(x => x.Event));
        Assert.Equal(["asked", "due"], result.Requests.Select(x => x.Event));
        // The record keeps the order in which they began.
        Assert.Equal(["due", "asked", "new"], result.State.Occurrences.Select(x => x.Event));
    }

    [Fact]
    public void Answers_go_in_the_order_given()
    {
        ImmutableArray<EventDefinition> events = [Oil with { Id = "a" }, Oil with { Id = "b" }];
        var state = new NarrativeState(10, [new("a", OccurrenceStatus.Open, 9, null, null, null), new("b", OccurrenceStatus.Open, 9, null, null, null)]);
        Assert.Equal(["b", "a"], Play(events, state, Day(11, answers: [new("b", "send"), new("a", "send")])).Requests.Select(x => x.Event));
    }

    // Many days.

    private sealed record World(ImmutableArray<EventDefinition> Events, ImmutableArray<NarrativeDay> Days);

    private static World AnyWorld(ulong seed)
    {
        var random = new RandomStreams(seed);
        int Next(int bound)
        {
            (var value, random) = random.Draw("test", bound);
            return value;
        }
        var events = Enumerable.Range(0, 1 + Next(5)).Select(n =>
        {
            var first = Next(20);
            return new EventDefinition($"{"xYz"[n % 3]}{n}", $"office{n}", "Title", "Text", first, first + Next(6),
                [.. Enumerable.Range(0, Next(3)).Select(k => new Requirement($"fact{k}", (RequirementKind)Next(3), Next(4)))], 1 + Next(5),
                [Choice("yes", Ask("People", "Promise")) with { Accepts = Next(2) == 0 }, Choice("no", Ask("Economy", "Keep"), Ask("People", "Tell")), Choice("later")], Next(2) == 0 ? "no" : "later");
        }).ToImmutableArray();
        string Any() => events[Next(events.Length)].Id;
        string Some() => new[] { "yes", "no", "later" }[Next(3)];
        return new(events, [.. Enumerable.Range(0, 32).Select(day => new NarrativeDay(day, [new("fact0", Next(4)), new("fact1", Next(4))],
            [.. Enumerable.Range(0, Next(3)).Select(_ => new Answer(Any(), Some()))],
            [.. Enumerable.Range(0, Next(2)).Select(_ => new BlockedChoice(Any(), Some(), "NOT_NOW"))]))]);
    }

    [Fact]
    public void Over_many_days_every_event_happens_once_and_by_its_rules()
    {
        int answered = 0, defaulted = 0, lapsed = 0, blocked = 0;
        foreach (var seed in Enumerable.Range(1, 1500))
        {
            var world = AnyWorld((ulong)seed);
            var state = new NarrativeState(0, []);
            var opened = new Dictionary<string, long>();
            var over = new HashSet<string>();
            foreach (var day in world.Days)
            {
                var result = Play(world.Events, state, day);
                foreach (var x in result.Closed)
                {
                    var written = world.Events.Single(e => e.Id == x.Event);
                    var last = opened[x.Event] + written.DaysToAnswer;
                    Assert.True(over.Add(x.Event));
                    Assert.True(day.Today > opened[x.Event] && (x.ByDefault ? day.Today == last && x.Choice == written.DefaultChoice : day.Today <= last && day.Answers.Contains(new(x.Event, x.Choice))));
                    var stopped = day.Blocked.Any(b => (b.Event, b.Choice) == (x.Event, x.Choice));
                    Assert.Equal(stopped ? "NOT_NOW" : null, x.Refusal);
                    Assert.Equal(stopped ? [] : written.Choices.Single(c => c.Id == x.Choice).Effects, result.Requests.Where(r => r.Event == x.Event).Select(r => r.Effect));
                    Assert.True(x.ByDefault || !stopped);
                    (answered, defaulted, blocked) = (answered + (x.ByDefault ? 0 : 1), defaulted + (x.ByDefault ? 1 : 0), blocked + (stopped ? 1 : 0));
                }
                Assert.All(result.Requests, r => Assert.Contains(result.Closed, c => c.Event == r.Event));
                Assert.Equal(day.Answers.Length, result.RefusedAnswers.Length + result.Closed.Count(x => !x.ByDefault));
                foreach (var x in world.Events.Where(e => !opened.ContainsKey(e.Id) && !over.Contains(e.Id)).ToArray())
                {
                    var holds = day.Today >= x.FirstDay && x.Requirements.All(r => day.Facts.Single(f => f.Name == r.Fact).Value is var value
                        && r.Kind switch { RequirementKind.AtLeast => value >= r.Value, RequirementKind.AtMost => value <= r.Value, _ => value == r.Value });
                    Assert.Equal(holds, result.Opened.Any(o => o.Event == x.Id));
                    Assert.Equal(!holds && day.Today == x.LastDay, result.Lapsed.Any(l => l.Event == x.Id));
                    if (holds) opened.Add(x.Id, day.Today);
                    else if (day.Today == x.LastDay) lapsed += over.Add(x.Id) ? 1 : 0;
                }
                Assert.Equal(opened.Count + over.Except(opened.Keys).Count(), result.State.Occurrences.Length);
                Assert.Equal(day.Today + 1, result.State.NextDay);
                state = result.State;
            }
            Assert.Equal(world.Events.Length, over.Count);
        }
        // Otherwise the checks above say nothing.
        Assert.True(answered > 500 && defaulted > 500 && lapsed > 500 && blocked > 20, $"{answered} {defaulted} {lapsed} {blocked}");
    }

    [Fact]
    public void The_same_input_gives_the_same_result_in_any_order_and_language()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            foreach (var seed in Enumerable.Range(1, 200))
            {
                var world = AnyWorld((ulong)seed);
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                var expected = All(world.Events, world.Days);
                foreach (var name in new[] { "tr-TR", "sv-SE", "ar-SA" })
                {
                    CultureInfo.CurrentCulture = new(name);
                    Assert.Equal(expected, All([.. world.Events.Reverse()], [.. world.Days.Select(x => x with { Facts = [.. x.Facts.Reverse()], Blocked = [.. x.Blocked.Reverse()] })]));
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
        static string[] All(ImmutableArray<EventDefinition> events, ImmutableArray<NarrativeDay> days)
        {
            var state = new NarrativeState(0, []);
            var all = new List<string>();
            foreach (var day in days)
            {
                var x = Play(events, state, day);
                all.AddRange([.. Lines(x), .. x.Closed.Select(c => c.Reason), .. x.Opened.Select(o => o.Reason), .. x.Lapsed.Select(l => l.Reason), .. x.State.Occurrences.Select(o => o.ToString())]);
                state = x.State;
            }
            return [.. all];
        }
    }

    [Fact]
    public void A_day_cannot_be_played_twice_nor_skipped()
    {
        var after = Play([Oil], Before(10), Day(10)).State;
        foreach (var day in new long[] { 9, 10, 12 }) Assert.Equal([new(NarrativeCodes.WrongDay, null)], Narrator.Step([Oil], after, Day(day)).Problems);
        Assert.Empty(Lines(Play([Oil], after, Day(11))));
    }

    // Refusals.

    private static readonly EventDefinition Other = Event("other", 10, 14);
    private static readonly NarrativeState Kept = new(12, [new("oil", OccurrenceStatus.Open, 10, null, null, null)]);

    private static EventDefinition With(EventChoice choice) => Oil with { Choices = Oil.Choices.SetItem(0, choice) };
    private static EventDefinition With(EventEffect effect) => With(Choice("send", effect));

    public static TheoryData<string, EventDefinition> Nonsense => new()
    {
        { "NARRATIVE_INCOMPLETE", null! },
        { "NARRATIVE_INCOMPLETE oil", Oil with { Office = " " } },
        { "NARRATIVE_INCOMPLETE oil", Oil with { Title = "" } },
        { "NARRATIVE_INCOMPLETE oil", Oil with { Text = null! } },
        { "NARRATIVE_INCOMPLETE oil", Oil with { DefaultChoice = null! } },
        { "NARRATIVE_INCOMPLETE oil", Oil with { Requirements = default } },
        { "NARRATIVE_INCOMPLETE oil", Oil with { Requirements = [null!] } },
        { "NARRATIVE_INCOMPLETE oil", Oil with { Requirements = [new("", RequirementKind.Is, 1)] } },
        { "NARRATIVE_INCOMPLETE oil", Oil with { Choices = default } },
        { "NARRATIVE_INCOMPLETE oil", With((EventChoice)null!) },
        { "NARRATIVE_INCOMPLETE oil", With(Choice("send") with { Id = "" }) },
        { "NARRATIVE_INCOMPLETE oil", With(Choice("send") with { Text = "" }) },
        { "NARRATIVE_INCOMPLETE oil", With(Choice("send") with { Effects = default }) },
        { "NARRATIVE_INCOMPLETE oil", With((EventEffect)null!) },
        { "NARRATIVE_INCOMPLETE oil", With(Ask("", "SendOil")) },
        { "NARRATIVE_INCOMPLETE oil", With(Ask("Economy", "")) },
        { "NARRATIVE_INCOMPLETE oil", With(Ask("Economy", "SendOil") with { Values = default }) },
        { "NARRATIVE_INCOMPLETE oil", With(Ask("Economy", "SendOil") with { Values = [null!] }) },
        { "NARRATIVE_INCOMPLETE oil", With(Ask("Economy", "SendOil", ("", "1"))) },
        { "NARRATIVE_INCOMPLETE oil", With(Ask("Economy", "SendOil", ("to", null!))) },
        { "DUPLICATE_ID other", Other },
        { "DUPLICATE_ID oil", Oil with { Choices = [.. Oil.Choices, Choice("send")] } },
        { "DUPLICATE_ID oil", With(Ask("Economy", "SendOil", ("to", "a"), ("to", "b"))) },
        { "UNREADABLE_NAME o\nil", Oil with { Id = "o\nil" } },
        { "UNREADABLE_NAME oil", Oil with { Office = "keeper\u2028" } },
        { "UNREADABLE_NAME oil", Oil with { Title = "Two\u2029lines" } },
        { "UNREADABLE_NAME oil", Oil with { Requirements = [new("a\tb", RequirementKind.Is, 1)] } },
        { "UNREADABLE_NAME oil", With(Choice("se\rnd")) },
        { "UNREADABLE_NAME oil", With(Ask("Eco\nnomy", "SendOil")) },
        { "UNREADABLE_NAME oil", With(Ask("Economy", "Send\nOil")) },
        { "UNREADABLE_NAME oil", With(Ask("Economy", "SendOil", ("t\no", "a"))) },
        { "FIGURE_RANGE oil", Oil with { FirstDay = -1 } },
        { "FIGURE_RANGE oil", Oil with { LastDay = 1_000_000_001 } },
        { "FIGURE_RANGE oil", Oil with { DaysToAnswer = 0 } },
        { "FIGURE_RANGE oil", Oil with { DaysToAnswer = 1_000_000_001 } },
        { "FIGURE_RANGE oil", Oil with { Requirements = [new("barrels", (RequirementKind)3, 1)] } },
        { "WINDOW_REVERSED oil", Oil with { FirstDay = 14 } },
        { "TOO_FEW_CHOICES oil", Oil with { Choices = [Choice("refuse")] } },
        { "UNKNOWN_CHOICE oil", Oil with { DefaultChoice = "burn" } },
        { "DEFAULT_ACCEPTS oil", Oil with { Choices = [Choice("send"), Choice("refuse") with { Accepts = true }] } },
        { "DEFAULT_ACCEPTS oil; FIGURE_RANGE oil; TOO_FEW_CHOICES oil; WINDOW_REVERSED oil", Oil with { FirstDay = 14, DaysToAnswer = 0, Choices = [Choice("refuse") with { Accepts = true }] } },
    };

    private static string Text(NarrativeResult result) => string.Join("; ", result.Problems.Select(x => $"{x.Code} {x.Event}".TrimEnd()));

    [Theory]
    [MemberData(nameof(Nonsense), DisableDiscoveryEnumeration = true)]
    public void An_event_that_makes_no_sense_is_refused_with_every_reason(string problems, EventDefinition written)
    {
        var state = Before(1);
        var result = Narrator.Step([written, Other], state, Day(1));
        Assert.Equal(problems, Text(result));
        Assert.Same(state, result.State);
        Assert.Empty(Lines(result));
    }

    [Fact]
    public void Problems_of_several_events_go_by_code_and_then_by_name() =>
        Assert.Equal("FIGURE_RANGE a; FIGURE_RANGE b; WINDOW_REVERSED a",
            Text(Narrator.Step([Oil with { Id = "b", DaysToAnswer = 0 }, Oil with { Id = "a", DaysToAnswer = 0, FirstDay = 14 }], Before(1), Day(1))));

    public static TheoryData<string, NarrativeState> BrokenStates => new()
    {
        { "NARRATIVE_INCOMPLETE", null! },
        { "NARRATIVE_INCOMPLETE", Kept with { Occurrences = default } },
        { "NARRATIVE_INCOMPLETE", Kept with { Occurrences = [null!] } },
        { "NARRATIVE_INCOMPLETE", Kept with { Occurrences = [new("", OccurrenceStatus.Open, 10, null, null, null)] } },
        { "UNKNOWN_EVENT nothing", Kept with { Occurrences = Kept.Occurrences.Add(new("nothing", OccurrenceStatus.Open, 10, null, null, null)) } },
        { "DUPLICATE_ID oil", Kept with { Occurrences = Kept.Occurrences.Add(Kept.Occurrences[0]) } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, null, null) },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 8, null) }, // Before its window.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 14, null) with { NextDay = 15 } }, // After its window.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 12, null) }, // Not yet.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 10, 11) },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 10, null, "send") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 10, null, null, "CODE") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 9, null) with { NextDay = 13 } }, // Its default was due on day 13.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 10, null, "send") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 10, 10, "send") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 10, 12, "send") }, // Not yet.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 9, 13, "send") with { NextDay = 14 } }, // After the deadline.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 10, 11, "burn") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 10, 11, "send", "CODE") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Defaulted, 9, 11, "refuse") with { NextDay = 13 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Defaulted, 9, 12, "send") with { NextDay = 13 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Defaulted, 9, 12, "refuse", " ") with { NextDay = 13 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Defaulted, 9, 12, "refuse") }, // Not yet.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, null, 11) },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, null, 13) }, // Not yet.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, 10, 13) with { NextDay = 14 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, null, 13, "refuse") with { NextDay = 14 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, null, 13, null, "CODE") with { NextDay = 14 } },
        { "STATE_BROKEN oil", One((OccurrenceStatus)4, 10, null) },
        { "STATE_BROKEN oil", new(14, []) }, // Its last day is over and nothing was recorded.
    };

    private static NarrativeState One(OccurrenceStatus status, long? opened, long? closed, string? choice = null, string? refusal = null) => new(12, [new("oil", status, opened, closed, choice, refusal)]);

    [Theory]
    [MemberData(nameof(BrokenStates), DisableDiscoveryEnumeration = true)]
    public void A_state_that_does_not_fit_the_events_is_refused(string problems, NarrativeState state) =>
        Assert.Equal(problems, Text(Narrator.Step([Oil], state, Day((state?.NextDay ?? 12) + 1))));

    [Fact]
    public void Every_state_that_the_module_returns_fits()
    {
        Assert.Empty(Narrator.Step([Oil], One(OccurrenceStatus.Answered, 10, 11, "send"), Day(13)).Problems);
        Assert.Empty(Narrator.Step([Oil], One(OccurrenceStatus.Defaulted, 9, 12, "refuse", "CODE") with { NextDay = 13 }, Day(14)).Problems);
        Assert.Empty(Narrator.Step([Oil], One(OccurrenceStatus.Lapsed, null, 13) with { NextDay = 14 }, Day(15)).Problems);
    }

    public static TheoryData<string, NarrativeDay> BadDays => new()
    {
        { "NARRATIVE_INCOMPLETE", null! },
        { "NARRATIVE_INCOMPLETE", Day(13) with { Facts = default } },
        { "NARRATIVE_INCOMPLETE", Day(13) with { Facts = [null!] } },
        { "NARRATIVE_INCOMPLETE", Day(13) with { Facts = [new("", 1)] } },
        { "NARRATIVE_INCOMPLETE", Day(13) with { Answers = default } },
        { "NARRATIVE_INCOMPLETE", Day(13) with { Answers = [null!] } },
        { "NARRATIVE_INCOMPLETE", Day(13) with { Answers = [new("oil", null!)] } },
        { "NARRATIVE_INCOMPLETE", Day(13) with { Blocked = default } },
        { "NARRATIVE_INCOMPLETE", Day(13) with { Blocked = [null!] } },
        { "NARRATIVE_INCOMPLETE", Day(13) with { Blocked = [new("oil", "send", "")] } },
        { "DUPLICATE_ID", Day(13) with { Facts = [new("barrels", 1), new("barrels", 1)] } },
        { "DUPLICATE_ID oil", Day(13, blocked: [new("oil", "send", "A"), new("oil", "send", "B")]) },
        { "UNKNOWN_EVENT nothing", Day(13, blocked: [new("nothing", "send", "A")]) },
        { "UNKNOWN_CHOICE oil", Day(13, blocked: [new("oil", "burn", "A")]) },
        { "UNREADABLE_NAME oil", Day(13, blocked: [new("oil", "send", "A\nB")]) },
        { "MISSING_FACT other; WRONG_DAY", new(13, [], [], []) },
    };

    [Theory]
    [MemberData(nameof(BadDays), DisableDiscoveryEnumeration = true)]
    public void A_day_that_makes_no_sense_is_refused(string problems, NarrativeDay day) =>
        Assert.Equal(problems, Text(Narrator.Step([Oil, Oil with { Id = "other" }], Kept, day)));

    [Fact]
    public void The_largest_figures_do_not_overflow()
    {
        const long most = 1_000_000_000;
        var last = Oil with { FirstDay = most, LastDay = most, DaysToAnswer = (int)most, Requirements = [new("barrels", RequirementKind.AtLeast, long.MinValue)] };
        var opened = Play([last], new(most, []), Day(most + 1, long.MaxValue));
        Assert.Equal(2 * most, opened.Opened.Single().AnswerBy);
        var over = Play([last], opened.State with { NextDay = 2 * most }, Day(2 * most + 1));
        Assert.Single(over.Closed);
        Assert.Empty(Lines(Play([last], over.State, Day(2 * most + 2))));
        Assert.Equal("FIGURE_RANGE", Text(Narrator.Step([], new(3 * most + 1, []), Day(3 * most + 2))));
        Assert.Equal("WRONG_DAY", Text(Narrator.Step([], new(5, []), Day(long.MaxValue))));
        Assert.Equal("FIGURE_RANGE", Text(Narrator.Step([], new(long.MaxValue, []), new(long.MaxValue, [], [], []))));
        Assert.Equal("FIGURE_RANGE", Text(Narrator.Step([], new(-1, []), new(-1, [], [], []))));
    }

    [Fact]
    public void A_world_without_events_only_counts_its_days() => Assert.Equal(1, Play([], new(0, []), new(0, [], [], [])).State.NextDay);
}
