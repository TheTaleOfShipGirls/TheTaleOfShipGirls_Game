using System.Collections.Immutable;

namespace Maritime.Simulation.Narrative;

/// <summary>What the narrator can be asked with.</summary>
internal static class NarrativeCheck
{
    /// <summary>Keeps every sum of days far from overflow.</summary>
    private const long Most = 1_000_000_000;

    /// <summary>Every problem, by code and then event.</summary>
    public static ImmutableArray<NarrativeProblem> Problems(ImmutableArray<EventDefinition> events, NarrativeState? state, NarrativeDay? today)
    {
        var problems = new HashSet<NarrativeProblem>();
        void Refuse(bool wrong, string code, string? name = null)
        {
            if (wrong) problems.Add(new(code, name));
        }

        if (events.IsDefault) return [new(NarrativeCodes.Incomplete, null)];
        foreach (var x in events) Refuse(!Complete(x), NarrativeCodes.Incomplete, Named(x?.Id) ? x!.Id : null);
        Refuse(state is null || !All(state.Occurrences, x => Named(x.Event)), NarrativeCodes.Incomplete);
        Refuse(today is null || !All(today.Facts, x => Named(x.Name)) || !All(today.Answers, x => Named(x.Event, x.Choice)) || !All(today.Blocked, x => Named(x.Event, x.Choice, x.Code)), NarrativeCodes.Incomplete);
        if (problems.Count > 0) return Sorted();

        foreach (var x in events) Written(x, (wrong, code) => Refuse(wrong, code, x.Id));
        foreach (var id in Twice(events.Select(x => x.Id))) Refuse(true, NarrativeCodes.DuplicateId, id);
        foreach (var id in Twice(state!.Occurrences.Select(x => x.Event))) Refuse(true, NarrativeCodes.DuplicateId, id);
        Refuse(Twice(today!.Facts.Select(x => x.Name)).Any(), NarrativeCodes.DuplicateId);
        foreach (var x in today.Blocked.GroupBy(x => (x.Event, x.Choice)).Where(x => x.Count() > 1)) Refuse(true, NarrativeCodes.DuplicateId, x.Key.Event);
        Refuse(state.NextDay is < 0 or > 3 * Most, NarrativeCodes.FigureRange);
        Refuse(today.Today != state.NextDay, NarrativeCodes.WrongDay);

        foreach (var x in today.Blocked)
        {
            var choices = events.Where(e => e.Id == x.Event).SelectMany(e => e.Choices).Select(c => c.Id).ToImmutableArray();
            Refuse(choices.IsEmpty, NarrativeCodes.UnknownEvent, x.Event);
            Refuse(!choices.IsEmpty && !choices.Contains(x.Choice, StringComparer.Ordinal), NarrativeCodes.UnknownChoice, x.Event);
            Refuse(!Readable(x.Code), NarrativeCodes.UnreadableName, x.Event);
        }
        foreach (var x in state.Occurrences) Refuse(events.All(e => e.Id != x.Event), NarrativeCodes.UnknownEvent, x.Event);
        // The rest compares with events that make sense.
        foreach (var x in events.Where(x => problems.All(p => p.Event != x.Id)).ToImmutableArray())
        {
            var kept = state.Occurrences.SingleOrDefault(o => o.Event == x.Id);
            Refuse(kept is null ? x.LastDay < state.NextDay : !Fits(kept, x, state.NextDay), NarrativeCodes.StateBroken, x.Id);
            Refuse(kept is null && x.FirstDay <= state.NextDay && x.LastDay >= state.NextDay && x.Requirements.Any(need => today.Facts.All(fact => fact.Name != need.Fact)), NarrativeCodes.MissingFact, x.Id);
        }
        return Sorted();

        ImmutableArray<NarrativeProblem> Sorted() => [.. problems.OrderBy(x => x.Code, StringComparer.Ordinal).ThenBy(x => x.Event, StringComparer.Ordinal)];
    }

    private static void Written(EventDefinition x, Action<bool, string> refuse)
    {
        var effects = x.Choices.SelectMany(c => c.Effects).ToImmutableArray();
        refuse(Twice(x.Choices.Select(c => c.Id)).Any() || effects.Any(e => Twice(e.Values.Select(v => v.Name)).Any()), NarrativeCodes.DuplicateId);
        refuse(!Readable([x.Id, x.Office, x.Title, .. x.Requirements.Select(r => r.Fact), .. x.Choices.Select(c => c.Id), .. effects.SelectMany(e => e.Values.Select(v => v.Name).Append(e.Module).Append(e.Command))]),
            NarrativeCodes.UnreadableName);
        refuse(x.FirstDay < 0 || x.LastDay > Most || x.DaysToAnswer < 1 || x.DaysToAnswer > Most || x.Requirements.Any(r => !Enum.IsDefined(r.Kind)), NarrativeCodes.FigureRange);
        refuse(x.LastDay < x.FirstDay, NarrativeCodes.WindowReversed);
        refuse(x.Choices.Length < 2, NarrativeCodes.TooFewChoices);
        refuse(x.Choices.All(c => c.Id != x.DefaultChoice), NarrativeCodes.UnknownChoice);
        refuse(x.Choices.Any(c => c.Id == x.DefaultChoice && c.Accepts), NarrativeCodes.DefaultAccepts);
    }

    /// <summary>Whether playing the event by its rules can have left this before the next day.</summary>
    private static bool Fits(Occurrence kept, EventDefinition x, long next)
    {
        if (kept.Status == OccurrenceStatus.Lapsed) return kept is { Opened: null, Choice: null, Refusal: null } && kept.Closed == x.LastDay && x.LastDay < next;
        if (kept.Opened is not { } opened || opened < x.FirstDay || opened > x.LastDay || opened >= next) return false;
        var last = opened + x.DaysToAnswer;
        return kept.Status switch
        {
            OccurrenceStatus.Open => kept is { Closed: null, Choice: null, Refusal: null } && last >= next,
            OccurrenceStatus.Answered => kept.Closed > opened && kept.Closed <= last && kept.Closed < next && kept.Refusal is null && x.Choices.Any(c => c.Id == kept.Choice),
            OccurrenceStatus.Defaulted => kept.Closed == last && last < next && kept.Choice == x.DefaultChoice && (kept.Refusal is null || Named(kept.Refusal)),
            _ => false,
        };
    }

    private static bool Complete(EventDefinition? x) => x is not null && Named(x.Id, x.Office, x.Title, x.Text, x.DefaultChoice)
        && All(x.Requirements, r => Named(r.Fact))
        && All(x.Choices, c => Named(c.Id, c.Text) && All(c.Effects, e => Named(e.Module, e.Command) && All(e.Values, v => Named(v.Name) && v.Value is not null)));

    private static bool All<T>(ImmutableArray<T> list, Func<T, bool> complete) where T : class => !list.IsDefault && list.All(x => x is not null && complete(x));
    private static bool Named(params string?[] names) => names.All(name => !string.IsNullOrWhiteSpace(name));

    /// <summary>Without a line break or another control character, which would break the one line of a reason.</summary>
    private static bool Readable(params string[] names) => !names.Any(name => name.Any(c => char.IsControl(c) || c is '\u2028' or '\u2029'));

    private static IEnumerable<string> Twice(IEnumerable<string> names) => names.GroupBy(x => x, StringComparer.Ordinal).Where(x => x.Count() > 1).Select(x => x.Key);
}
