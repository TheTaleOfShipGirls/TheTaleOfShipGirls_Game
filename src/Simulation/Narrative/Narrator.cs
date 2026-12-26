using System.Collections.Immutable;
using System.Globalization;

namespace Maritime.Simulation.Narrative;

/// <summary>
/// Written events that open, wait for an answer and close. It changes nothing but its own record: an effect is a request to
/// the module that owns the value. See docs/plans/narrative.md for the rules.
/// </summary>
public static class Narrator
{
    /// <summary>What is wrong with the events, by code and then event. Asked when a scenario is loaded.</summary>
    public static ImmutableArray<NarrativeProblem> Problems(ImmutableArray<EventDefinition> events) => NarrativeCheck.Problems(events);

    /// <summary>The same, and what in the state cannot come from playing these events. The order of the record is not looked at: nothing depends on it. Asked when a save is loaded.</summary>
    public static ImmutableArray<NarrativeProblem> Problems(ImmutableArray<EventDefinition> events, NarrativeState state) => NarrativeCheck.Problems(events, state);

    /// <summary>The names of all facts that a step can ask for.</summary>
    public static ImmutableArray<string> FactsNeeded(ImmutableArray<EventDefinition> events)
    {
        Require(Problems(events));
        return [.. events.SelectMany(x => x.Requirements).Select(x => x.Fact).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal)];
    }

    /// <summary>Asked once after each day has closed. It throws if a problem was not found when loading, or if it is called out of turn.</summary>
    /// <param name="events">All events of the world, the same on every day.</param>
    /// <param name="today">The day that has just closed.</param>
    /// <param name="facts">As they are now. Those of an event are needed as long as it can open.</param>
    public static DayResult Step(ImmutableArray<EventDefinition> events, NarrativeState state, long today, ImmutableArray<Fact> facts)
    {
        Require(Problems(events, state));
        if (today != state.LastDay + 1) throw Mistake($"The next day is {state.LastDay + 1}, not {today}.");
        if (NarrativeCheck.Unclear(facts)) throw Mistake($"The facts are incomplete or say something twice.");
        var kept = state.Occurrences.ToDictionary(x => x.Event, StringComparer.Ordinal);
        var known = facts.ToDictionary(x => x.Name, x => x.Value, StringComparer.Ordinal);
        if (Due(events, state).FirstOrDefault() is { } left) throw Mistake($"The default of {left.Event} is still due.");

        var opened = ImmutableArray.CreateBuilder<EventOpened>();
        var lapsed = ImmutableArray.CreateBuilder<EventLapsed>();
        var begun = new List<Occurrence>();
        foreach (var x in InOrder(events).Where(x => !kept.ContainsKey(x.Id) && x.FirstDay <= today))
        {
            if (x.Requirements.FirstOrDefault(need => !known.ContainsKey(need.Fact)) is { } untold) throw Mistake($"Nothing was said about {untold.Fact}, which {x.Id} needs.");
            if (x.Requirements.FirstOrDefault(need => !Holds(need, known[need.Fact])) is { } missing)
            {
                if (today < x.LastDay) continue;
                lapsed.Add(new(x.Id, Text($"{x.Id} could open after days {x.FirstDay} to {x.LastDay}. After the last of them {missing.Fact} was {known[missing.Fact]}, not {Wanted(missing)}.")));
                begun.Add(new(x.Id, OccurrenceStatus.Lapsed, null, today, null, null));
                continue;
            }
            var met = string.Join(", ", x.Requirements.Select(need => Text($"{need.Fact} is {known[need.Fact]} ({Wanted(need)})")));
            var last = today + x.DaysToAnswer;
            opened.Add(new(x.Id, x.Office, last, x.DefaultChoice, Text($"{x.Id} can open after days {x.FirstDay} to {x.LastDay}")
                + (met.Length > 0 ? Text($", and after day {today} {met}") : "") + Text($". Without an answer before day {last} closes, {x.DefaultChoice} is taken.")));
            begun.Add(new(x.Id, OccurrenceStatus.Open, today, null, null, null));
        }
        var after = new NarrativeState(today, [.. state.Occurrences, .. begun]);
        return new(after, opened.ToImmutable(), lapsed.ToImmutable(), [.. Due(events, after)]);
    }

    /// <summary>
    /// Takes one answer in the minute it is given, or one default that is due. A choice of a player is refused with a code.
    /// It throws for a default that is not due, for anything else while one is due, and if a problem was not found when loading.
    /// </summary>
    /// <param name="refusal">The first code with which the commands of the choice would be refused now, or null.</param>
    public static CloseResult Close(ImmutableArray<EventDefinition> events, NarrativeState state, string id, string choice, bool byDefault, string? refusal)
    {
        Require(Problems(events, state));
        if (refusal is not null && !NarrativeCheck.IsCode(refusal)) throw Mistake($"The code of a refusal is blank or has a line break.");
        var written = events.FirstOrDefault(x => x.Id == id);
        var kept = state.Occurrences.FirstOrDefault(x => x.Event == id);
        var due = Due(events, state).FirstOrDefault();
        if (due is not null && (!byDefault || due.Event != id)) throw Mistake($"The default of {due.Event} is still due.");
        if (byDefault && due?.Choice != choice) throw Mistake($"No default {choice} of {id} is due.");
        if (!byDefault)
        {
            var code = written is null ? NarrativeCodes.UnknownEvent
                : written.Choices.All(x => x.Id != choice) ? NarrativeCodes.UnknownChoice
                : kept?.Status switch
                {
                    OccurrenceStatus.Open => refusal,
                    OccurrenceStatus.Answered => NarrativeCodes.AlreadyAnswered,
                    OccurrenceStatus.Defaulted => NarrativeCodes.AfterDeadline,
                    _ => NarrativeCodes.NotOpen,
                };
            if (code is not null) return new(state, code, null, []);
        }

        var reason = Text($"{id} opened after day {kept!.Opened}. ") + (!byDefault ? Text($"The answer after day {state.LastDay} was {choice}.")
            : Text($"No answer was accepted before day {state.LastDay} closed, ") + (refusal is null ? $"so the default was taken: {choice}." : $"but the default could not be carried out: {choice}, {refusal}."));
        var closed = kept with { Status = byDefault ? OccurrenceStatus.Defaulted : OccurrenceStatus.Answered, Closed = state.LastDay, Choice = choice, Refusal = refusal };
        return new(state with { Occurrences = state.Occurrences.Replace(kept, closed) }, null, new(id, choice, byDefault, refusal, reason),
            refusal is null ? [.. written!.Choices.Single(x => x.Id == choice).Effects.Select(x => new EffectRequest(id, choice, written.Office, x, reason))] : []);
    }

    private static IOrderedEnumerable<EventDefinition> InOrder(ImmutableArray<EventDefinition> events) => events.OrderBy(x => x.FirstDay).ThenBy(x => x.Id, StringComparer.Ordinal);

    /// <summary>The defaults that are due after the last day, in their order.</summary>
    private static IEnumerable<DefaultDue> Due(ImmutableArray<EventDefinition> events, NarrativeState state)
    {
        var open = state.Occurrences.Where(x => x.Status == OccurrenceStatus.Open).ToDictionary(x => x.Event, x => x.Opened!.Value, StringComparer.Ordinal);
        return InOrder(events).Where(x => open.TryGetValue(x.Id, out var since) && since + x.DaysToAnswer == state.LastDay).Select(x => new DefaultDue(x.Id, x.DefaultChoice));
    }

    private static bool Holds(Requirement need, long value) => need.Kind switch
    {
        RequirementKind.AtLeast => value >= need.Value,
        RequirementKind.AtMost => value <= need.Value,
        _ => value == need.Value,
    };

    private static string Wanted(Requirement need) => Text($"{need.Kind switch { RequirementKind.AtLeast => "at least", RequirementKind.AtMost => "at most", _ => "exactly" }} {need.Value}");

    private static void Require(ImmutableArray<NarrativeProblem> problems)
    {
        if (problems.Length > 0) throw Mistake($"{string.Join("; ", problems.Select(x => $"{x.Code} {x.Event}".TrimEnd()))}");
    }

    /// <summary>Of the caller, not of a player.</summary>
    private static ArgumentException Mistake(FormattableString text) => new("NARRATIVE_INPUT " + Text(text));
    /// <summary>The same in every language of the computer.</summary>
    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
