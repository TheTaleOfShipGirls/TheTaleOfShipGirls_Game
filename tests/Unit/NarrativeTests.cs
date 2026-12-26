using System.Collections.Immutable;
using System.Globalization;
using System.Text.Json;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Narrative;
using Xunit;
using static Maritime.Tests.NarrativeFixture;

namespace Maritime.Tests;

public class NarrativeTests
{
    // The examples of docs/plans/narrative.md.

    private const string Barrels = "keeper asks Economy SendOil to=lighthouse barrels=30";

    [Fact]
    public void N1_opens_when_its_requirement_becomes_true_and_not_before()
    {
        Assert.Equal(["12: oil opened until 15"], new Teller([Oil], 10).Days(25, 21, 20).Story);
        Assert.Equal(new("oil", "keeper", 15, "refuse", "oil can open after days 10 to 14, and after day 12 barrels is 20 (at most 20). Without an answer before day 15 closes, refuse is taken."),
            Step([Oil], Before(12), 12, 20).Opened.Single());
    }

    [Fact]
    public void N2_never_opens_outside_its_window()
    {
        Assert.Equal(["14: oil lapsed"], new Teller([Oil], 9).Days(5, 21, 21, 21, 21, 21, 5, 5).Story);
        Assert.Equal("oil could open after days 10 to 14. After the last of them barrels was 21, not at most 20.", Step([Oil], Before(14), 14, 21).Lapsed.Single().Reason);
        // Its first and its last day count.
        Assert.Single(Step([Oil], Before(10), 10).Opened);
        Assert.Single(Step([Oil], Before(14), 14).Opened);
    }

    [Fact]
    public void N3_an_answer_counts_from_the_minute_it_opened_until_its_last_day_closes()
    {
        Assert.Equal(["12: oil opened until 15", "12: oil closed send", "12: " + Barrels], new Teller([Oil], 12).Days(20).Answer("send").Days(0, 0, 0, 0).Story);
        Assert.Equal(["12: oil opened until 15", "14: oil closed send", "14: " + Barrels], new Teller([Oil], 12).Days(20, 0, 0).Answer("send").Days(0, 0).Story);
        var result = Narrator.Close([Oil], Open(12) with { LastDay = 14 }, "oil", "send", false, null);
        const string reason = "oil opened after day 12. The answer after day 14 was send.";
        Assert.Equal(new("oil", "send", false, null, reason), result.Closed);
        Assert.Equal([new("oil", "send", "keeper", ThirtyBarrels, reason)], result.Requests);
        Assert.Equal([new("oil", OccurrenceStatus.Answered, 12, 14, "send", null)], result.State.Occurrences);
    }

    [Fact]
    public void N4_silence_takes_the_default_when_the_last_day_closes()
    {
        Assert.Equal(["12: oil opened until 15", "15: oil closed refuse by default"], new Teller([Oil], 12).Days(20, 0, 0, 0, 0).Story);
        ImmutableArray<EventDefinition> events = [Oil with { DefaultChoice = "send" }];
        var day = Step(events, Open(12) with { LastDay = 14 }, 15);
        Assert.Equal([new("oil", "send")], day.DefaultsDue);
        var result = Narrator.Close(events, day.State, "oil", "send", true, null);
        const string reason = "oil opened after day 12. No answer was accepted before day 15 closed, so the default was taken: send.";
        Assert.Equal(new("oil", "send", true, null, reason), result.Closed);
        Assert.Equal(reason, result.Requests.Single().Reason);
        Assert.Equal([new("oil", OccurrenceStatus.Defaulted, 12, 15, "send", null)], result.State.Occurrences);
    }

    [Fact]
    public void N5_an_answer_after_the_deadline_is_refused() =>
        Assert.Equal(["12: oil opened until 15", "15: oil closed refuse by default", "15: refused AFTER_DEADLINE", "16: refused AFTER_DEADLINE"],
            new Teller([Oil], 12).Days(20, 0, 0, 0).Answer("send").Days(0).Answer("send").Story);

    [Fact]
    public void N6_the_same_event_never_opens_twice() =>
        Assert.Equal(["10: oil opened until 13", "11: oil closed send", "11: " + Barrels, "12: refused ALREADY_ANSWERED"],
            new Teller([Oil], 10).Days(5, 5).Answer("send").Days(5).Answer("send").Days(5, 5, 5, 5).Story);

    [Fact]
    public void N7_a_choice_that_another_module_refuses_cannot_be_picked()
    {
        Assert.Equal(["12: oil opened until 15", "13: refused DEPOT_EMPTY", "15: oil closed refuse by default"], new Teller([Oil], 12).Days(20, 0).Answer("send", "DEPOT_EMPTY").Days(0, 0).Story);
        Assert.Equal(["12: oil opened until 15", "12: refused DEPOT_EMPTY", "13: oil closed send", "13: " + Barrels], new Teller([Oil], 12).Days(20).Answer("send", "DEPOT_EMPTY").Days(0).Answer("send").Story);
        var state = Open(12);
        Assert.Same(state, Narrator.Close([Oil], state, "oil", "send", false, "DEPOT_EMPTY").State);
    }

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
        Assert.Equal(opens, Step([Event("oil", 10, 14, new Requirement("barrels", kind, 20))], Before(10), 10, value).Opened.Length == 1);

    [Fact]
    public void All_requirements_have_to_hold_on_the_same_day()
    {
        ImmutableArray<EventDefinition> both = [Event("oil", 10, 12, new("barrels", RequirementKind.AtMost, 20), new("storm", RequirementKind.Is, 1))];
        DayResult After(long day, long barrels, long storm) => Narrator.Step(both, Before(day), day, [new("storm", storm), new("barrels", barrels)]);
        Assert.Empty(After(10, 20, 0).Opened);
        Assert.Empty(After(11, 21, 1).Opened);
        Assert.Contains(" after day 10 barrels is 5 (at most 20), storm is 1 (exactly 1). ", After(10, 5, 1).Opened.Single().Reason);
        // The first that did not hold is named.
        Assert.EndsWith(" After the last of them storm was 0, not exactly 1.", After(12, 5, 0).Lapsed.Single().Reason);
    }

    [Fact]
    public void Without_requirements_it_opens_after_its_first_day() =>
        Assert.Equal("oil can open after days 10 to 10. Without an answer before day 13 closes, refuse is taken.", Narrator.Step([Event("oil", 10, 10)], Before(10), 10, []).Opened.Single().Reason);

    [Fact]
    public void The_facts_that_will_be_needed_are_named_once_and_in_order()
    {
        Assert.Equal(["Zeal", "barrels", "storm"], Narrator.FactsNeeded([Oil, Event("b", 1, 2, new("storm", RequirementKind.Is, 1), new("Zeal", RequirementKind.Is, 1)), Event("c", 1, 2, new Requirement("barrels", RequirementKind.Is, 1))]));
        Assert.Empty(Narrator.FactsNeeded([Event("oil", 10, 10)]));
    }

    // Answers.

    [Fact]
    public void An_answer_needs_an_open_event_and_one_of_its_choices()
    {
        string? Refused(NarrativeState state, string id, string choice) => Narrator.Close([Oil], state, id, choice, false, "DEPOT_EMPTY").Refused;
        Assert.Equal("NOT_OPEN", Refused(Before(10), "oil", "send"));
        Assert.Equal("NOT_OPEN", Refused(Step([Oil], Before(14), 14, 21).State, "oil", "send"));
        Assert.Equal("UNKNOWN_EVENT", Refused(Open(10), "nothing", "send"));
        Assert.Equal("UNKNOWN_CHOICE", Refused(Open(10), "oil", "burn"));
        Assert.Equal("DEPOT_EMPTY", Refused(Open(10), "oil", "send"));
        // A choice that does not exist is named first, whatever became of the event.
        Assert.Equal("UNKNOWN_CHOICE", Refused(Before(10), "oil", "burn"));
        Assert.Equal("UNKNOWN_CHOICE", Refused(Narrator.Close([Oil], Open(10), "oil", "send", false, null).State, "oil", "burn"));
        // And what became of the event before the code of another module.
        Assert.Equal("ALREADY_ANSWERED", Refused(Narrator.Close([Oil], Open(10), "oil", "send", false, null).State, "oil", "send"));
        Assert.Equal("AFTER_DEADLINE", Refused(Narrator.Close([Oil], Open(10) with { LastDay = 13 }, "oil", "refuse", true, null).State, "oil", "send"));
    }

    [Fact]
    public void A_default_that_another_module_refuses_closes_the_event_and_asks_for_nothing()
    {
        ImmutableArray<EventDefinition> events = [Oil with { DefaultChoice = "send" }];
        var result = Narrator.Close(events, Open(10) with { LastDay = 13 }, "oil", "send", true, "DEPOT_EMPTY");
        Assert.Equal(["oil closed send by default but DEPOT_EMPTY"], Lines(result));
        Assert.Equal("oil opened after day 10. No answer was accepted before day 13 closed, but the default could not be carried out: send, DEPOT_EMPTY.", result.Closed!.Reason);
        Assert.Equal([new("oil", OccurrenceStatus.Defaulted, 10, 13, "send", "DEPOT_EMPTY")], result.State.Occurrences);
        Assert.Empty(Narrator.Problems(events, result.State));
    }

    [Fact]
    public void All_effects_of_a_choice_are_requested_in_the_order_written()
    {
        var two = Oil with { Choices = [Choice("send", Ask("People", "Promise"), ThirtyBarrels, Ask("Economy", "Close")), Choice("refuse")] };
        Assert.Equal(["Promise", "SendOil", "Close"], Narrator.Close([two], Open(10), "oil", "send", false, null).Requests.Select(x => x.Effect.Command));
    }

    [Fact]
    public void Closing_one_event_leaves_the_others_and_their_order_alone()
    {
        Occurrence Kept(string id) => new(id, OccurrenceStatus.Open, 10, null, null, null);
        ImmutableArray<EventDefinition> events = [Oil with { Id = "a" }, Oil with { Id = "b" }, Oil with { Id = "c" }];
        var result = Narrator.Close(events, new(10, [Kept("c"), Kept("b"), Kept("a")]), "b", "refuse", false, null);
        Assert.Equal([Kept("c"), new("b", OccurrenceStatus.Answered, 10, 10, "refuse", null), Kept("a")], result.State.Occurrences);
    }

    // Order.

    [Fact]
    public void Events_of_one_day_go_by_their_first_day_and_then_by_name()
    {
        // Capitals come before small letters.
        ImmutableArray<EventDefinition> events = [.. new[] { Event("b", 9, 12), Event("a", 10, 12), Event("C", 10, 12), Event("d", 8, 12) }
            .Select(x => x with { Requirements = [new("barrels", RequirementKind.AtMost, 20)] })];
        string[] expected = ["d", "b", "C", "a"];
        foreach (var given in new[] { events, [.. events.Reverse()] })
        {
            var opened = Step(given, Before(11), 11);
            Assert.Equal(expected, opened.Opened.Select(x => x.Event));
            Assert.Equal(expected, opened.State.Occurrences.Select(x => x.Event));
            Assert.Equal(expected, Step(given, opened.State with { LastDay = 13 }, 14).DefaultsDue.Select(x => x.Event));
            Assert.Equal(expected, Step(given, Before(12), 12, 21).Lapsed.Select(x => x.Event));
        }
    }

    [Fact]
    public void One_that_opens_is_not_due_on_the_same_day_and_new_ones_are_recorded_last()
    {
        ImmutableArray<EventDefinition> events = [Oil with { Id = "z" }, Oil with { Id = "a", FirstDay = 11, DaysToAnswer = 1 }];
        var day = Step(events, Open(10, "z") with { LastDay = 12 }, 13);
        Assert.Equal([new("z", "refuse")], day.DefaultsDue);
        Assert.Equal("a", day.Opened.Single().Event);
        Assert.Equal(["z", "a"], day.State.Occurrences.Select(x => x.Event));
    }

    // Many days.

    private static (ImmutableArray<EventDefinition> Events, Func<int, int> Next) AnyWorld(ulong seed)
    {
        var random = new RandomStreams(seed);
        int Next(int bound)
        {
            (var value, random) = random.Draw("test", bound);
            return value;
        }
        return ([.. Enumerable.Range(0, 1 + Next(5)).Select(n =>
        {
            var first = 1 + Next(20);
            return new EventDefinition($"{"xYz"[n % 3]}{n}", $"office{n}", "Title", "Text", first, first + Next(6),
                [.. Enumerable.Range(0, Next(3)).Select(k => new Requirement($"fact{k}", (RequirementKind)Next(3), Next(4)))], 1 + Next(5),
                [Choice("yes", Ask("People", "Promise")) with { Accepts = Next(2) == 0 }, Choice("no", Ask("Economy", "Keep"), Ask("People", "Tell")), Choice("later")], Next(2) == 0 ? "no" : "later");
        })], Next);
    }

    /// <summary>Plays 32 days with random facts, answers and refusals, and checks everything against the rules in other words.</summary>
    [Fact]
    public void Over_many_days_every_event_happens_once_and_by_its_rules()
    {
        int answered = 0, defaulted = 0, lapsed = 0, refusals = 0;
        foreach (var seed in Enumerable.Range(1, 1500))
        {
            var (events, next) = AnyWorld((ulong)seed);
            var state = new NarrativeState(0, []);
            var opened = new Dictionary<string, long>();
            var over = new Dictionary<string, string>();
            void Accept(NarrativeState now, int records)
            {
                Assert.Equal([], Narrator.Problems(events, now));
                Assert.Equal(records, now.Occurrences.Length);
                state = now;
            }
            for (var day = 1; day <= 32; day++)
            {
                Fact[] facts = [new("fact0", next(4)), new("fact1", next(4))];
                var result = Narrator.Step(events, state, day, [.. facts]);
                foreach (var x in events.Where(x => !opened.ContainsKey(x.Id) && !over.ContainsKey(x.Id)))
                {
                    var holds = day >= x.FirstDay && x.Requirements.All(r => facts.Single(f => f.Name == r.Fact).Value is var value
                        && r.Kind switch { RequirementKind.AtLeast => value >= r.Value, RequirementKind.AtMost => value <= r.Value, _ => value == r.Value });
                    Assert.Equal(holds, result.Opened.Any(o => o.Event == x.Id));
                    Assert.Equal(!holds && day == x.LastDay, result.Lapsed.Any(l => l.Event == x.Id));
                    if (holds) opened.Add(x.Id, day);
                    else if (day == x.LastDay) over.Add(x.Id, "NOT_OPEN");
                }
                lapsed += result.Lapsed.Length;
                int Records() => opened.Keys.Union(over.Keys).Count();
                Accept(result.State, Records());
                Assert.Equal(events.Where(x => opened.TryGetValue(x.Id, out var since) && !over.ContainsKey(x.Id) && since + x.DaysToAnswer == day).Select(x => new DefaultDue(x.Id, x.DefaultChoice)).OrderBy(x => x.Event),
                    result.DefaultsDue.OrderBy(x => x.Event));
                foreach (var due in result.DefaultsDue)
                {
                    var refusal = next(4) == 0 ? "NOT_NOW" : null;
                    var closed = Narrator.Close(events, state, due.Event, due.Choice, true, refusal);
                    Assert.Equal((null, true, refusal), (closed.Refused, closed.Closed!.ByDefault, closed.Closed.Refusal));
                    Assert.Equal(refusal is null ? events.Single(x => x.Id == due.Event).Choices.Single(x => x.Id == due.Choice).Effects : [], closed.Requests.Select(x => x.Effect));
                    over.Add(due.Event, "AFTER_DEADLINE");
                    defaulted++;
                    Accept(closed.State, Records());
                }
                for (var n = next(3); n > 0; n--)
                {
                    var (id, choice, refusal) = (events[next(events.Length)].Id, new[] { "yes", "no", "later" }[next(3)], next(4) == 0 ? "NOT_NOW" : null);
                    var closed = Narrator.Close(events, state, id, choice, false, refusal);
                    Assert.Equal(over.GetValueOrDefault(id) ?? (opened.ContainsKey(id) ? refusal : "NOT_OPEN"), closed.Refused);
                    Assert.Equal(closed.Refused is null ? events.Single(x => x.Id == id).Choices.Single(x => x.Id == choice).Effects : [], closed.Requests.Select(x => x.Effect));
                    if (closed.Refused is null)
                    {
                        over.Add(id, "ALREADY_ANSWERED");
                        answered++;
                    }
                    else refusals++;
                    Accept(closed.State, Records());
                }
            }
            Assert.Equal(events.Length, over.Count);
        }
        // Otherwise the checks above say nothing.
        Assert.True(answered > 500 && defaulted > 500 && lapsed > 500 && refusals > 500, $"{answered} {defaulted} {lapsed} {refusals}");
    }

    [Fact]
    public void The_same_input_gives_the_same_result_in_any_order_and_language()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            foreach (var seed in Enumerable.Range(1, 200))
            {
                CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
                var expected = All((ulong)seed, false);
                foreach (var name in new[] { "tr-TR", "sv-SE", "ar-SA" })
                {
                    CultureInfo.CurrentCulture = new(name);
                    Assert.Equal(expected, All((ulong)seed, true));
                }
            }
        }
        finally
        {
            CultureInfo.CurrentCulture = culture;
        }
        static string[] All(ulong seed, bool back)
        {
            var (events, next) = AnyWorld(seed);
            var given = back ? [.. events.Reverse()] : events;
            var state = new NarrativeState(0, []);
            var all = new List<string>(Narrator.FactsNeeded(given));
            void Closed(CloseResult x)
            {
                all.AddRange([.. Lines(x), x.Closed?.Reason ?? ""]);
                state = x.State;
            }
            for (var day = 1; day <= 32; day++)
            {
                Fact[] facts = [new("fact0", next(4)), new("fact1", next(4))];
                var x = Narrator.Step(given, state, day, back ? [.. facts.Reverse()] : [.. facts]);
                state = x.State;
                all.AddRange([.. x.Opened.Select(o => o.ToString()), .. x.Lapsed.Select(l => l.ToString())]);
                foreach (var due in x.DefaultsDue) Closed(Narrator.Close(given, state, due.Event, due.Choice, true, null));
                Closed(Narrator.Close(given, state, events[next(events.Length)].Id, "no", false, null));
            }
            return [.. all, .. state.Occurrences.Select(x => x.ToString())];
        }
    }

    // Mistakes of the caller.

    private static void Fails(string part, Action call) => Assert.StartsWith("NARRATIVE_INPUT " + part, Assert.Throws<ArgumentException>(call).Message);

    [Fact]
    public void A_day_cannot_be_played_twice_nor_skipped()
    {
        var after = Step([Oil], Before(10), 10).State;
        foreach (var day in new long[] { 9, 10, 12, long.MaxValue }) Fails("The next day is 11, not ", () => Step([Oil], after, day));
        Assert.Empty(Step([Oil], after, 11).Opened);
    }

    [Fact]
    public void A_day_cannot_pass_while_a_default_is_due()
    {
        var due = Step([Oil], Open(10) with { LastDay = 12 }, 13).State;
        Assert.Empty(Narrator.Problems([Oil], due));
        Fails("The default of oil is still due.", () => Step([Oil], due, 14));
    }

    [Fact]
    public void Defaults_that_are_due_come_before_anything_else_and_in_their_order()
    {
        ImmutableArray<EventDefinition> events = [Oil with { Id = "c", FirstDay = 11 }, Oil with { Id = "b" }, Oil with { Id = "a" }];
        Occurrence Kept(string id, long opened) => new(id, OccurrenceStatus.Open, opened, null, null, null);
        var day = Step(events, new(12, [Kept("a", 10), Kept("b", 10), Kept("c", 11)]), 13);
        Assert.Equal(["a", "b"], day.DefaultsDue.Select(x => x.Event));
        Fails("The default of a is still due.", () => Narrator.Close(events, day.State, "c", "send", false, null));
        Fails("The default of a is still due.", () => Narrator.Close(events, day.State, "a", "send", false, null));
        Fails("The default of a is still due.", () => Narrator.Close(events, day.State, "b", "refuse", true, null));
        var first = Narrator.Close(events, day.State, "a", "refuse", true, null).State;
        Fails("The default of b is still due.", () => Narrator.Close(events, first, "c", "send", false, null));
        var second = Narrator.Close(events, first, "b", "refuse", true, null).State;
        Assert.NotNull(Narrator.Close(events, second, "c", "send", false, null).Closed);
    }

    [Fact]
    public void A_fact_has_to_be_told_once_and_only_while_an_event_could_open()
    {
        Assert.Empty(Narrator.Step([Oil], Before(9), 9, []).Opened);
        Assert.Empty(Narrator.Step([Oil], Open(10), 11, []).Opened);
        foreach (var day in new[] { 10, 14 }) Fails("Nothing was said about barrels, which oil needs.", () => Narrator.Step([Oil], Before(day), day, []));
        Fails("The facts are incomplete or say something twice.", () => Narrator.Step([Oil], Before(9), 9, [new("storm", 1), new("storm", 1)]));
        Fails("The facts are incomplete or say something twice.", () => Narrator.Step([Oil], Before(9), 9, [null!]));
        foreach (var name in new[] { " ", "storm ", "storm\ud800" }) Fails("The facts are incomplete or say something twice.", () => Narrator.Step([Oil], Before(9), 9, [new(name, 1)]));
        Fails("The facts are incomplete or say something twice.", () => Narrator.Step([Oil], Before(9), 9, default));
    }

    [Fact]
    public void A_default_is_closed_only_when_it_is_due_and_only_as_written()
    {
        var due = Open(10) with { LastDay = 13 };
        Assert.NotNull(Narrator.Close([Oil], due, "oil", "refuse", true, null).Closed);
        Fails("No default refuse of oil is due.", () => Narrator.Close([Oil], Open(10) with { LastDay = 12 }, "oil", "refuse", true, null));
        Fails("No default send of oil is due.", () => Narrator.Close([Oil], due, "oil", "send", true, null));
        Fails("The default of oil is still due.", () => Narrator.Close([Oil], due, "nothing", "refuse", true, null));
        Fails("No default refuse of oil is due.", () => Narrator.Close([Oil], Narrator.Close([Oil], due, "oil", "refuse", true, null).State, "oil", "refuse", true, null));
        Fails("No default refuse of oil is due.", () => Narrator.Close([Oil], Before(10), "oil", "refuse", true, null));
        Fails("No default  of oil is due.", () => Narrator.Close([Oil], Open(10), "oil", null!, true, "DEPOT_EMPTY"));
        foreach (var code in new[] { "", " ", "A\nB", "A ", "A\ud800" }) Fails("The code of a refusal is no name.", () => Narrator.Close([Oil], due, "oil", "refuse", true, code));
    }

    [Fact]
    public void Facts_are_asked_only_of_events_without_problems() => Fails("FIGURE_RANGE oil", () => Narrator.FactsNeeded([Oil with { DaysToAnswer = 0 }]));

    // Refusals.

    private static readonly EventDefinition Other = Event("other", 10, 14);
    private static readonly NarrativeState Kept = Open(11) with { LastDay = 12 };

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
        { "UNREADABLE_NAME oil ", Oil with { Id = "oil " } },
        { "UNREADABLE_NAME oil\ud800", Oil with { Id = "oil\ud800" } },
        { "UNREADABLE_NAME oil", Oil with { Office = " keeper" } },
        { "UNREADABLE_NAME oil", Oil with { Title = "Oil\udc00" } },
        { "UNREADABLE_NAME oil", Oil with { Requirements = [new("barrels ", RequirementKind.Is, 1)] } },
        { "UNREADABLE_NAME oil", With(Choice("send ")) },
        { "UNREADABLE_NAME oil", With(Ask("Economy ", "SendOil")) },
        { "UNREADABLE_NAME oil", With(Ask("Economy", "SendOil", ("to ", "a"))) },
        { "CONTRADICTION oil", Needs((RequirementKind.AtLeast, 5), (RequirementKind.AtMost, 4)) },
        { "CONTRADICTION oil", Needs((RequirementKind.Is, 5), (RequirementKind.Is, 6)) },
        { "CONTRADICTION oil", Needs((RequirementKind.Is, 5), (RequirementKind.AtLeast, 6)) },
        { "CONTRADICTION oil", Needs((RequirementKind.AtMost, 4), (RequirementKind.Is, 5)) },
        { "CONTRADICTION oil", Needs((RequirementKind.AtLeast, 1), (RequirementKind.AtMost, 9), (RequirementKind.AtLeast, 10)) },
        { "FIGURE_RANGE oil", Oil with { FirstDay = 0 } },
        { "FIGURE_RANGE oil", Oil with { LastDay = 1_000_000_001 } },
        { "FIGURE_RANGE oil", Oil with { DaysToAnswer = 0 } },
        { "FIGURE_RANGE oil", Oil with { DaysToAnswer = 1_000_000_001 } },
        { "FIGURE_RANGE oil", Oil with { Requirements = [new("barrels", (RequirementKind)3, 1)] } },
        { "WINDOW_REVERSED oil", Oil with { FirstDay = 15 } },
        { "TOO_FEW_CHOICES oil", Oil with { Choices = [Choice("refuse")] } },
        { "UNKNOWN_CHOICE oil", Oil with { DefaultChoice = "burn" } },
        { "DEFAULT_ACCEPTS oil", Oil with { Choices = [Choice("send"), Choice("refuse") with { Accepts = true }] } },
        { "DEFAULT_ACCEPTS oil; FIGURE_RANGE oil; TOO_FEW_CHOICES oil; WINDOW_REVERSED oil", Oil with { FirstDay = 15, DaysToAnswer = 0, Choices = [Choice("refuse") with { Accepts = true }] } },
    };

    private static EventDefinition Needs(params (RequirementKind Kind, long Value)[] needs) => Oil with { Requirements = [.. needs.Select(x => new Requirement("barrels", x.Kind, x.Value))] };

    [Fact]
    public void Requirements_that_can_hold_together_are_no_contradiction()
    {
        Assert.Empty(Narrator.Problems([Needs((RequirementKind.AtLeast, 5), (RequirementKind.AtMost, 5), (RequirementKind.Is, 5), (RequirementKind.AtLeast, long.MinValue), (RequirementKind.AtMost, long.MaxValue))]));
        foreach (var value in new[] { long.MinValue, -5, 0, 5, long.MaxValue })
            foreach (var kind in Enum.GetValues<RequirementKind>()) Assert.Empty(Narrator.Problems([Needs((kind, value))]));
        // Two facts have nothing to do with each other.
        Assert.Empty(Narrator.Problems([Oil with { Requirements = [new("barrels", RequirementKind.Is, 5), new("storm", RequirementKind.Is, 6)] }]));
    }

    [Fact]
    public void An_event_that_only_brings_news_needs_no_effects()
    {
        ImmutableArray<EventDefinition> news = [Oil with { Choices = [Choice("good"), Choice("bad")], DefaultChoice = "bad" }];
        Assert.Empty(Narrator.Problems(news));
        Assert.Equal(["oil closed good"], Lines(Narrator.Close(news, Open(10), "oil", "good", false, null)));
    }

    /// <summary>Half of a character pair does not survive a file, so an event with it in its name must never be played.</summary>
    [Fact]
    public void Every_accepted_state_can_be_written_to_a_file_and_read_again()
    {
        ImmutableArray<EventDefinition> events = [Oil, Oil with { Id = "\u00d6l \ud83d\udee2" }];
        Assert.Empty(Narrator.Problems(events));
        var state = Step(events, Before(10), 10).State;
        var again = JsonSerializer.Deserialize<NarrativeState>(JsonSerializer.Serialize(state))!;
        Assert.Equal(state.Occurrences, again.Occurrences);
        Assert.Empty(Narrator.Problems(events, again));
    }

    private static string Text(ImmutableArray<NarrativeProblem> problems) => string.Join("; ", problems.Select(x => x.Event is null ? x.Code : $"{x.Code} {x.Event}"));

    [Theory]
    [MemberData(nameof(Nonsense), DisableDiscoveryEnumeration = true)]
    public void An_event_that_makes_no_sense_is_refused_with_every_reason(string problems, EventDefinition written)
    {
        Assert.Equal(problems, Text(Narrator.Problems([written, Other])));
        Assert.Equal(problems, Text(Narrator.Problems([written, Other], Before(1))));
    }

    [Fact]
    public void Problems_of_several_events_go_by_code_and_then_by_name() =>
        Assert.Equal("FIGURE_RANGE a; FIGURE_RANGE b; WINDOW_REVERSED a",
            Text(Narrator.Problems([Oil with { Id = "b", DaysToAnswer = 0 }, Oil with { Id = "a", DaysToAnswer = 0, FirstDay = 15 }])));

    [Fact]
    public void A_missing_list_of_events_is_a_problem() => Assert.Equal("NARRATIVE_INCOMPLETE", Text(Narrator.Problems(default)));

    public static TheoryData<string, NarrativeState> BrokenStates => new()
    {
        { "NARRATIVE_INCOMPLETE", null! },
        { "NARRATIVE_INCOMPLETE", Kept with { Occurrences = default } },
        { "NARRATIVE_INCOMPLETE", Kept with { Occurrences = [null!] } },
        { "NARRATIVE_INCOMPLETE", Kept with { Occurrences = [new("", OccurrenceStatus.Open, 11, null, null, null)] } },
        { "UNKNOWN_EVENT nothing", Kept with { Occurrences = Kept.Occurrences.Add(new("nothing", OccurrenceStatus.Open, 11, null, null, null)) } },
        { "DUPLICATE_ID oil", Kept with { Occurrences = Kept.Occurrences.Add(Kept.Occurrences[0]) } },
        { "FIGURE_RANGE", new(-1, []) },
        { "FIGURE_RANGE; STATE_BROKEN oil", new(3_000_000_001, []) },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, null, null) },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 9, null) with { LastDay = 9 } }, // Before its window.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 15, null) with { LastDay = 15 } }, // After its window.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 13, null) }, // Not yet.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 11, 12) },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 11, null, "send") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 11, null, null, "CODE") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Open, 10, null) with { LastDay = 14 } }, // Its default was due after day 13.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 11, null, "send") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 11, 10, "send") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 11, 13, "send") }, // Not yet.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 10, 13, "send") with { LastDay = 14 } }, // After the deadline.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 11, 12, "burn") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Answered, 11, 12, "send", "CODE") },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Defaulted, 10, 12, "refuse") with { LastDay = 13 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Defaulted, 10, 13, "refuse") }, // Not yet.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Defaulted, 10, 13, "send") with { LastDay = 13 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Defaulted, 10, 13, "refuse", " ") with { LastDay = 13 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Defaulted, 10, 13, "refuse", "A\nB") with { LastDay = 13 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, null, 12) },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, null, 14) }, // Not yet.
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, 11, 14) with { LastDay = 14 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, null, 14, "refuse") with { LastDay = 14 } },
        { "STATE_BROKEN oil", One(OccurrenceStatus.Lapsed, null, 14, null, "CODE") with { LastDay = 14 } },
        { "STATE_BROKEN oil", One((OccurrenceStatus)4, 11, null) },
        { "STATE_BROKEN oil", new(14, []) }, // Its last day is over and nothing was recorded.
    };

    private static NarrativeState One(OccurrenceStatus status, long? opened, long? closed, string? choice = null, string? refusal = null) => new(12, [new("oil", status, opened, closed, choice, refusal)]);

    [Theory]
    [MemberData(nameof(BrokenStates), DisableDiscoveryEnumeration = true)]
    public void A_state_that_does_not_fit_the_events_is_refused(string problems, NarrativeState state) =>
        Assert.Equal(problems, Text(Narrator.Problems([Oil], state)));

    [Fact]
    public void The_largest_figures_do_not_overflow()
    {
        const int most = 1_000_000_000;
        ImmutableArray<EventDefinition> last = [Oil with { FirstDay = most, LastDay = most, DaysToAnswer = most, Requirements = [new("barrels", RequirementKind.AtLeast, long.MinValue)] }];
        var opened = Step(last, Before(most), most, long.MaxValue);
        Assert.Equal(2L * most, opened.Opened.Single().AnswerBy);
        var due = Step(last, opened.State with { LastDay = 2L * most - 1 }, 2L * most);
        var over = Narrator.Close(last, due.State, "oil", "refuse", true, null).State;
        Assert.Empty(Narrator.Problems(last, Step(last, over, 2L * most + 1).State));
    }

    [Fact]
    public void A_world_without_events_only_counts_its_days() => Assert.Equal(1, Narrator.Step([], new(0, []), 1, []).State.LastDay);
}
