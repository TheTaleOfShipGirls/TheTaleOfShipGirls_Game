using System.Collections.Immutable;

namespace Maritime.Simulation.Narrative;

/// <summary>What the narrator can be asked with.</summary>
internal static class NarrativeCheck
{
    /// <summary>Keeps every sum of days far from overflow.</summary>
    private const long Most = 1_000_000_000;

    public static ImmutableArray<NarrativeProblem> Problems(ImmutableArray<EventDefinition> events) => Sorted(Written(events));

    public static ImmutableArray<NarrativeProblem> Problems(ImmutableArray<EventDefinition> events, NarrativeState? state)
    {
        var problems = Written(events);
        if (state is null || !All(state.Occurrences, x => Named(x.Event))) problems.Add(new(NarrativeCodes.Incomplete, null));
        if (problems.Any(x => x.Code == NarrativeCodes.Incomplete)) return Sorted(problems.Where(x => x.Code == NarrativeCodes.Incomplete));

        if (state!.LastDay is < 0 or > 3 * Most) problems.Add(new(NarrativeCodes.FigureRange, null));
        foreach (var id in Twice(state.Occurrences.Select(x => x.Event))) problems.Add(new(NarrativeCodes.DuplicateId, id));
        var names = events.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        foreach (var x in state.Occurrences.Where(x => !names.Contains(x.Event))) problems.Add(new(NarrativeCodes.UnknownEvent, x.Event));
        // The rest compares with events that make sense.
        var faulty = problems.Select(x => x.Event).ToHashSet();
        var records = state.Occurrences.ToLookup(x => x.Event, StringComparer.Ordinal);
        foreach (var x in events.Where(x => !faulty.Contains(x.Id)))
        {
            var kept = records[x.Id].SingleOrDefault();
            if (kept is null ? x.LastDay <= state.LastDay : !Fits(kept, x, state.LastDay)) problems.Add(new(NarrativeCodes.StateBroken, x.Id));
        }
        return Sorted(problems);
    }

    /// <summary>Whether a fact is missing a name or was told twice.</summary>
    public static bool Unclear(ImmutableArray<Fact> facts) => !All(facts, x => Named(x.Name)) || Twice(facts.Select(x => x.Name)).Any();
    public static bool IsCode(string text) => Named(text) && Readable(text);

    private static ImmutableArray<NarrativeProblem> Sorted(IEnumerable<NarrativeProblem> problems) =>
        [.. problems.OrderBy(x => x.Code, StringComparer.Ordinal).ThenBy(x => x.Event, StringComparer.Ordinal)];

    private static HashSet<NarrativeProblem> Written(ImmutableArray<EventDefinition> events)
    {
        if (events.IsDefault) return [new(NarrativeCodes.Incomplete, null)];
        var problems = events.Where(x => !Complete(x)).Select(x => new NarrativeProblem(NarrativeCodes.Incomplete, Named(x?.Id) ? x!.Id : null)).ToHashSet();
        if (problems.Count > 0) return problems;
        foreach (var x in events)
            Written(x, (wrong, code) =>
            {
                if (wrong) problems.Add(new(code, x.Id));
            });
        problems.UnionWith(Twice(events.Select(x => x.Id)).Select(id => new NarrativeProblem(NarrativeCodes.DuplicateId, id)));
        return problems;
    }

    private static void Written(EventDefinition x, Action<bool, string> refuse)
    {
        var effects = x.Choices.SelectMany(c => c.Effects).ToImmutableArray();
        refuse(Twice(x.Choices.Select(c => c.Id)).Any() || effects.Any(e => Twice(e.Values.Select(v => v.Name)).Any()), NarrativeCodes.DuplicateId);
        refuse(!Readable([x.Id, x.Office, x.Title, .. x.Requirements.Select(r => r.Fact), .. x.Choices.Select(c => c.Id), .. effects.SelectMany(e => e.Values.Select(v => v.Name).Append(e.Module).Append(e.Command))]),
            NarrativeCodes.UnreadableName);
        refuse(x.FirstDay < 1 || x.LastDay > Most || x.DaysToAnswer < 1 || x.DaysToAnswer > Most || x.Requirements.Any(r => !Enum.IsDefined(r.Kind)), NarrativeCodes.FigureRange);
        refuse(x.LastDay < x.FirstDay, NarrativeCodes.WindowReversed);
        refuse(x.Choices.Length < 2, NarrativeCodes.TooFewChoices);
        refuse(x.Choices.All(c => c.Id != x.DefaultChoice), NarrativeCodes.UnknownChoice);
        refuse(x.Choices.Any(c => c.Id == x.DefaultChoice && c.Accepts), NarrativeCodes.DefaultAccepts);
    }

    /// <summary>Whether playing the event by its rules can have left this after a day.</summary>
    private static bool Fits(Occurrence kept, EventDefinition x, long day)
    {
        if (kept.Status == OccurrenceStatus.Lapsed) return kept is { Opened: null, Choice: null, Refusal: null } && kept.Closed == x.LastDay && x.LastDay <= day;
        if (kept.Opened is not { } opened || opened < x.FirstDay || opened > x.LastDay || opened > day) return false;
        var last = opened + x.DaysToAnswer;
        return kept.Status switch
        {
            // On the last of its days its default is due.
            OccurrenceStatus.Open => kept is { Closed: null, Choice: null, Refusal: null } && day <= last,
            OccurrenceStatus.Answered => kept.Closed >= opened && kept.Closed < last && kept.Closed <= day && kept.Refusal is null && x.Choices.Any(c => c.Id == kept.Choice),
            OccurrenceStatus.Defaulted => kept.Closed == last && last <= day && kept.Choice == x.DefaultChoice && (kept.Refusal is null || IsCode(kept.Refusal)),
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
