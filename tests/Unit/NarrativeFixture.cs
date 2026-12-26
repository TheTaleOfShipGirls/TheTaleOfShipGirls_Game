using System.Collections.Immutable;
using Maritime.Simulation.Narrative;
using Xunit;

namespace Maritime.Tests;

/// <summary>Invented events.</summary>
internal static class NarrativeFixture
{
    public static EventChoice Choice(string id, params EventEffect[] effects) => new(id, $"Text of {id}", false, [.. effects]);
    public static EventEffect Ask(string module, string command, params (string Name, string Value)[] values) => new(module, command, [.. values.Select(x => new EffectValue(x.Name, x.Value))]);

    public static readonly EventEffect ThirtyBarrels = Ask("Economy", "SendOil", ("to", "lighthouse"), ("barrels", "30"));

    /// <summary>After days 10 to 14, with at most 20 barrels, and 3 days to answer.</summary>
    public static readonly EventDefinition Oil = Event("oil", 10, 14, new Requirement("barrels", RequirementKind.AtMost, 20));

    public static EventDefinition Event(string id, long first, long last, params Requirement[] requirements) =>
        new(id, "keeper", $"Title of {id}", "Two\nlines.", first, last, [.. requirements], 3, [Choice("send", ThirtyBarrels), Choice("refuse")], "refuse");

    /// <summary>Nothing has happened, and this day is the next to close.</summary>
    public static NarrativeState Before(long day) => new(day - 1, []);
    /// <summary>One event opened after this day.</summary>
    public static NarrativeState Open(long day, string id = "oil") => new(day, [new(id, OccurrenceStatus.Open, day, null, null, null)]);

    public static DayResult Step(ImmutableArray<EventDefinition> events, NarrativeState state, long day, long barrels = 0) => Narrator.Step(events, state, day, [new("barrels", barrels)]);

    /// <summary>Plays days in a row and writes one line for each thing that happens.</summary>
    public sealed class Teller(ImmutableArray<EventDefinition> events, long firstDay)
    {
        public NarrativeState State { get; private set; } = Before(firstDay);
        public List<string> Story { get; } = [];

        public Teller Days(params long[] barrels)
        {
            foreach (var amount in barrels)
            {
                var day = State.LastDay + 1;
                var result = Step(events, State, day, amount);
                State = result.State;
                Story.AddRange(result.Opened.Select(x => $"{day}: {x.Event} opened until {x.AnswerBy}"));
                Story.AddRange(result.Lapsed.Select(x => $"{day}: {x.Event} lapsed"));
                foreach (var due in result.DefaultsDue) Close(due.Event, due.Choice, true, null);
                Assert.Equal([], Narrator.Problems(events, State));
            }
            return this;
        }

        public Teller Answer(string choice, string? refusal = null, string id = "oil") => Close(id, choice, false, refusal);

        private Teller Close(string id, string choice, bool byDefault, string? refusal)
        {
            var result = Narrator.Close(events, State, id, choice, byDefault, refusal);
            State = result.State;
            Story.AddRange(Lines(result).Select(line => $"{State.LastDay}: {line}"));
            Assert.Equal([], Narrator.Problems(events, State));
            return this;
        }
    }

    public static string[] Lines(CloseResult x) => [
        .. x.Refused is null ? [] : new[] { $"refused {x.Refused}" },
        .. x.Closed is not { } c ? [] : new[] { $"{c.Event} closed {c.Choice}{(c.ByDefault ? " by default" : "")}{(c.Refusal is null ? "" : $" but {c.Refusal}")}" },
        .. x.Requests.Select(r => $"{r.Office} asks {r.Effect.Module} {r.Effect.Command} {string.Join(' ', r.Effect.Values.Select(v => $"{v.Name}={v.Value}"))}")];
}
