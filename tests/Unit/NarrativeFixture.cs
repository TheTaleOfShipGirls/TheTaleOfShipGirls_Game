using System.Collections.Immutable;
using Maritime.Simulation.Narrative;
using Xunit;

namespace Maritime.Tests;

/// <summary>Invented events. Days are given as the clock shows them, one higher than in the types.</summary>
internal static class NarrativeFixture
{
    public static EventChoice Choice(string id, params EventEffect[] effects) => new(id, $"Text of {id}", false, [.. effects]);
    public static EventEffect Ask(string module, string command, params (string Name, string Value)[] values) => new(module, command, [.. values.Select(x => new EffectValue(x.Name, x.Value))]);

    public static readonly EventEffect ThirtyBarrels = Ask("Economy", "SendOil", ("to", "lighthouse"), ("barrels", "30"));

    /// <summary>From day 10 to day 14, with at most 20 barrels, and 3 days to answer.</summary>
    public static readonly EventDefinition Oil = Event("oil", 10, 14, new Requirement("barrels", RequirementKind.AtMost, 20));

    public static EventDefinition Event(string id, long first, long last, params Requirement[] requirements) =>
        new(id, "keeper", $"Title of {id}", "Two\nlines.", first - 1, last - 1, [.. requirements], 3, [Choice("send", ThirtyBarrels), Choice("refuse")], "refuse");

    /// <summary>Nothing has happened, and this day is next.</summary>
    public static NarrativeState Before(long day) => new(day - 1, []);
    public static NarrativeDay Day(long day, long barrels = 0, Answer[]? answers = null, BlockedChoice[]? blocked = null) =>
        new(day - 1, [new("barrels", barrels)], [.. answers ?? []], [.. blocked ?? []]);

    public static NarrativeResult Play(ImmutableArray<EventDefinition> events, NarrativeState state, NarrativeDay day)
    {
        var result = Narrator.Step(events, state, day);
        Assert.Equal([], result.Problems);
        return result;
    }

    /// <summary>What happened on several days in a row, one line for each thing.</summary>
    public static string[] Story(ImmutableArray<EventDefinition> events, params NarrativeDay[] days)
    {
        var state = new NarrativeState(days[0].Today, []);
        var story = new List<string>();
        foreach (var day in days)
        {
            var result = Play(events, state, day);
            story.AddRange(Lines(result).Select(line => $"{day.Today + 1}: {line}"));
            state = result.State;
        }
        return [.. story];
    }

    public static string[] Lines(NarrativeResult x) => [
        .. x.RefusedAnswers.Select(a => $"{a.Answer.Event} {a.Answer.Choice} refused {a.Code}"),
        .. x.Closed.Select(c => $"{c.Event} closed {c.Choice}{(c.ByDefault ? " by default" : "")}{(c.Refusal is null ? "" : $" but {c.Refusal}")}"),
        .. x.Requests.Select(r => $"{r.Office} asks {r.Effect.Module} {r.Effect.Command} {string.Join(' ', r.Effect.Values.Select(v => $"{v.Name}={v.Value}"))}"),
        .. x.Opened.Select(o => $"{o.Event} opened until {o.AnswerBy + 1}"),
        .. x.Lapsed.Select(l => $"{l.Event} lapsed")];
}
