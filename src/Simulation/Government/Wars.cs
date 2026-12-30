using System.Collections.Immutable;

namespace Maritime.Simulation.Government;

/// <summary>
/// Who is at war with whom, of the wars that have begun. It follows from the scenario and the clock, so no save holds it. One that is
/// still to come is not in it, so nothing that anybody asks can tell of it.
/// </summary>
internal sealed record Wars
{
    /// <summary>The minute in which each began, by both governments, once in each direction.</summary>
    public ImmutableSortedDictionary<string, long> Since { get; init; } = ImmutableSortedDictionary.Create<string, long>(StringComparer.Ordinal);

    /// <summary>All wars of a scenario, the first to begin first. One and Other are in ordinal order.</summary>
    public static ImmutableArray<(string One, string Other, long Since)> Of(ScenarioV2? file) => [.. (file?.Wars ?? [])
        .Select(x => string.CompareOrdinal(x.Sides[0], x.Sides[1]) < 0 ? (x.Sides[0], x.Sides[1], StartOf(x.Day)) : (x.Sides[1], x.Sides[0], StartOf(x.Day)))
        .OrderBy(x => x.Item3).ThenBy(x => x.Item1, StringComparer.Ordinal).ThenBy(x => x.Item2, StringComparer.Ordinal)];

    /// <summary>Those that have begun by the end of this minute.</summary>
    public static Wars At(ScenarioV2? file, SimTime now) => Of(file).Where(x => x.Since <= now.Minutes).Aggregate(new Wars(), (all, x) => all.With(x.One, x.Other, x.Since));

    public Wars With(string one, string other, long since) => new() { Since = Since.SetItem(KeyOf(one, other), since).SetItem(KeyOf(other, one), since) };

    public bool AreEnemies(string one, string other) => !Since.IsEmpty && Since.ContainsKey(KeyOf(one, other));

    /// <summary>The same at an earlier time.</summary>
    public bool AreEnemies(string one, string other, SimTime then) => !Since.IsEmpty && Since.TryGetValue(KeyOf(one, other), out var since) && since <= then.Minutes;

    /// <summary>Its first minute. They are enemies.</summary>
    public SimTime Began(string one, string other) => new(Since[KeyOf(one, other)]);

    public long SinceDay(string one, string other) => Began(one, other).Minutes / SimTime.MinutesPerDay + 1;

    /// <summary>Day 1 begins in minute 0.</summary>
    private static long StartOf(int day) => (day - 1L) * SimTime.MinutesPerDay;

    /// <summary>A space never appears in an identifier.</summary>
    private static string KeyOf(string one, string other) => $"{one} {other}";
}
