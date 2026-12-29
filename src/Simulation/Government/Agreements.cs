using System.Collections.Immutable;

namespace Maritime.Simulation.Government;

/// <summary>What stands between a government and another one whose warships use its stations.</summary>
/// <param name="IsAllowed">Whether they may come to any of its stations and take fuel there.</param>
/// <param name="Owed">The fuel they have taken, in whole tonnes. Nothing asks for it back yet.</param>
internal sealed record Access(string Host, string Guest, bool IsAllowed, long Owed);

/// <summary>Whose warships may use whose stations. A pair without an entry has no agreement and owes nothing.</summary>
internal sealed record Agreements
{
    private static readonly ImmutableSortedDictionary<string, Access> None = ImmutableSortedDictionary.Create<string, Access>(StringComparer.Ordinal);

    /// <summary>By host and guest. An entry that says nothing is not kept, so equal states stay equal.</summary>
    public ImmutableSortedDictionary<string, Access> All { get; init; } = None;

    public static Agreements From(ScenarioV2? file) => Of((file?.Agreements ?? []).Select(x => new Access(x.Host, x.Guest, true, 0)));

    /// <exception cref="ArgumentException">A pair comes twice.</exception>
    public static Agreements Of(IEnumerable<Access> entries) => new() { All = None.AddRange(entries.Select(x => KeyValuePair.Create(KeyOf(x.Host, x.Guest), x))) };

    public Access Between(string host, string guest) => All.GetValueOrDefault(KeyOf(host, guest)) ?? new(host, guest, false, 0);

    /// <summary>Whether the warships of this government may go there. Its own stations are always open to them.</summary>
    public bool Admits(string host, string guest) => host == guest || Between(host, guest).IsAllowed;

    public Agreements Allow(string host, string guest, bool isAllowed) => With(Between(host, guest) with { IsAllowed = isAllowed });

    public Agreements Owe(string host, string guest, long tonnes) => Between(host, guest) is var now ? With(now with { Owed = now.Owed + tonnes }) : this;

    private Agreements With(Access entry) => new()
    {
        All = entry is { IsAllowed: false, Owed: 0 } ? All.Remove(KeyOf(entry.Host, entry.Guest)) : All.SetItem(KeyOf(entry.Host, entry.Guest), entry)
    };

    /// <summary>A space never appears in an identifier.</summary>
    private static string KeyOf(string host, string guest) => $"{host} {guest}";
}
