using System.Collections.Immutable;
using System.Globalization;

namespace Maritime.Simulation.Narrative;

/// <summary>
/// Written events that open, wait for an answer and close. It changes nothing but its own record: an effect is a request to
/// the module that owns the value. See docs/plans/narrative.md for the rules.
/// </summary>
public static class Narrator
{
    /// <summary>Plays one day. It never throws for what it is given, but names every problem.</summary>
    /// <param name="events">All events of the world, the same on every day.</param>
    /// <param name="state">What the last call returned. A new world starts with its first day and no occurrences.</param>
    public static NarrativeResult Step(ImmutableArray<EventDefinition> events, NarrativeState state, NarrativeDay today)
    {
        var problems = NarrativeCheck.Problems(events, state, today);
        if (problems.Length > 0) return new(problems, state, [], [], [], [], []);

        var written = events.ToDictionary(x => x.Id, StringComparer.Ordinal);
        var kept = state.Occurrences.ToDictionary(x => x.Event, StringComparer.Ordinal);
        var blocked = today.Blocked.ToDictionary(x => (x.Event, x.Choice), x => x.Code);
        var facts = today.Facts.ToDictionary(x => x.Name, x => x.Value, StringComparer.Ordinal);
        var closed = ImmutableArray.CreateBuilder<EventClosed>();
        var requests = ImmutableArray.CreateBuilder<EffectRequest>();
        var refused = ImmutableArray.CreateBuilder<RefusedAnswer>();

        void Close(Occurrence open, string choice, OccurrenceStatus status, string? refusal, string reason)
        {
            kept[open.Event] = open with { Status = status, Closed = today.Today, Choice = choice, Refusal = refusal };
            closed.Add(new(open.Event, choice, status == OccurrenceStatus.Defaulted, refusal, reason));
            if (refusal is null)
                requests.AddRange(written[open.Event].Choices.Single(x => x.Id == choice).Effects.Select(x => new EffectRequest(open.Event, choice, written[open.Event].Office, x, reason)));
        }

        foreach (var answer in today.Answers)
        {
            var code = !written.TryGetValue(answer.Event, out var asked) ? NarrativeCodes.UnknownEvent
                : asked.Choices.All(x => x.Id != answer.Choice) ? NarrativeCodes.UnknownChoice
                : kept.GetValueOrDefault(answer.Event)?.Status switch
                {
                    OccurrenceStatus.Open => blocked.GetValueOrDefault((answer.Event, answer.Choice)),
                    OccurrenceStatus.Answered => NarrativeCodes.AlreadyAnswered,
                    OccurrenceStatus.Defaulted => NarrativeCodes.AfterDeadline,
                    _ => NarrativeCodes.NotOpen,
                };
            if (code is null)
                Close(kept[answer.Event], answer.Choice, OccurrenceStatus.Answered, null,
                    Text($"{answer.Event} opened on {Day(kept[answer.Event].Opened!.Value)}. The answer on {Day(today.Today)} was {answer.Choice}."));
            else refused.Add(new(answer, code));
        }

        var inOrder = events.OrderBy(x => x.FirstDay).ThenBy(x => x.Id, StringComparer.Ordinal).ToImmutableArray();
        foreach (var due in inOrder)
        {
            if (kept.GetValueOrDefault(due.Id) is not { Status: OccurrenceStatus.Open, Opened: { } since } open || since + due.DaysToAnswer != today.Today) continue;
            var refusal = blocked.GetValueOrDefault((due.Id, due.DefaultChoice));
            Close(open, due.DefaultChoice, OccurrenceStatus.Defaulted, refusal, Text($"{due.Id} opened on {Day(since)}. No answer was accepted by {Day(today.Today)}, ")
                + (refusal is null ? $"so the default was taken: {due.DefaultChoice}." : $"but the default could not be carried out: {due.DefaultChoice}, {refusal}."));
        }

        var opened = ImmutableArray.CreateBuilder<EventOpened>();
        var lapsed = ImmutableArray.CreateBuilder<EventLapsed>();
        var begun = new List<Occurrence>();
        foreach (var x in inOrder.Where(x => !kept.ContainsKey(x.Id) && x.FirstDay <= today.Today))
        {
            if (x.Requirements.FirstOrDefault(need => !Holds(need, facts[need.Fact])) is { } missing)
            {
                if (x.LastDay != today.Today) continue;
                lapsed.Add(new(x.Id, Text($"{x.Id} could open from {Day(x.FirstDay)} to {Day(x.LastDay)}. On the last day {missing.Fact} was {facts[missing.Fact]}, not {Wanted(missing)}.")));
                begun.Add(new(x.Id, OccurrenceStatus.Lapsed, null, today.Today, null, null));
                continue;
            }
            var met = string.Join(", ", x.Requirements.Select(need => Text($"{need.Fact} is {facts[need.Fact]} ({Wanted(need)})")));
            var last = today.Today + x.DaysToAnswer;
            opened.Add(new(x.Id, x.Office, last, x.DefaultChoice, Text($"{x.Id} can open from {Day(x.FirstDay)} to {Day(x.LastDay)}{(met.Length > 0 ? ", and " : "")}{met}. Without an answer by {Day(last)}, {x.DefaultChoice} is taken.")));
            begun.Add(new(x.Id, OccurrenceStatus.Open, today.Today, null, null, null));
        }

        return new([], new(today.Today + 1, [.. state.Occurrences.Select(x => kept[x.Event]), .. begun]),
            closed.ToImmutable(), opened.ToImmutable(), lapsed.ToImmutable(), requests.ToImmutable(), refused.ToImmutable());
    }

    private static bool Holds(Requirement need, long value) => need.Kind switch
    {
        RequirementKind.AtLeast => value >= need.Value,
        RequirementKind.AtMost => value <= need.Value,
        _ => value == need.Value,
    };

    private static string Wanted(Requirement need) => Text($"{need.Kind switch { RequirementKind.AtLeast => "at least", RequirementKind.AtMost => "at most", _ => "exactly" }} {need.Value}");

    /// <summary>As the clock shows it.</summary>
    private static string Day(long day) => Text($"day {day + 1}");
    /// <summary>The same in every language of the computer.</summary>
    private static string Text(FormattableString text) => text.ToString(CultureInfo.InvariantCulture);
}
