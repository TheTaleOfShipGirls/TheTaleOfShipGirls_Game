using System.Collections.Immutable;

namespace Maritime.Simulation.Government;

/// <param name="Event">The number of its event.</param>
internal sealed record Appointment(string Officer, long Event);

/// <summary>Owner of who holds a post and who is appointed to one. Empty for a v1 world.</summary>
internal sealed record Posts
{
    /// <summary>By post. A vacant post has no entry.</summary>
    public ImmutableSortedDictionary<string, string> Holders { get; init; } = ImmutableSortedDictionary.Create<string, string>(StringComparer.Ordinal);
    /// <summary>By post: the officer who takes it once she is present.</summary>
    public ImmutableSortedDictionary<string, Appointment> Appointed { get; init; } = ImmutableSortedDictionary.Create<string, Appointment>(StringComparer.Ordinal);

    public static Posts From(Scenario scenario) => new()
    {
        Holders = (scenario.Details?.Posts ?? []).Where(post => post.Holder is not null)
            .ToImmutableSortedDictionary(post => post.Id, post => post.Holder!, StringComparer.Ordinal)
    };

    /// <summary>The person who acts for an office, or null if it is vacant. A person acts for herself.</summary>
    public string? HolderOf(Offices offices, string office) => offices.Find(office) switch
    {
        { Kind: OfficeKind.Leader } leader => offices.LeaderIn(leader.Government),
        { Kind: OfficeKind.Person } => office,
        _ => Holders.GetValueOrDefault(office)
    };

    public string? HeldBy(string officer) => Holders.FirstOrDefault(pair => pair.Value == officer).Key;

    /// <summary>The newest appointment replaces others of this officer and to this post. The holder herself just stays.</summary>
    public Posts Appoint(string officer, string post, long item)
    {
        var others = Appointed.RemoveRange(Appointed.Where(pair => pair.Value.Officer == officer).Select(pair => pair.Key)).Remove(post);
        return this with { Appointed = Holders.GetValueOrDefault(post) == officer ? others : others.Add(post, new(officer, item)) };
    }

    /// <summary>Whether the appointment would change anything.</summary>
    public bool CanAppoint(string officer, string post) => Appointed.GetValueOrDefault(post)?.Officer != officer
        && (Holders.GetValueOrDefault(post) != officer || Appointed.ContainsKey(post) || Appointed.Values.Any(x => x.Officer == officer));

    /// <summary>An officer holds one post, so she leaves her old one.</summary>
    public Posts Take(string officer, string post) => this with
    {
        Appointed = Appointed.Remove(post),
        Holders = Holders.RemoveRange(Holders.Where(pair => pair.Value == officer).Select(pair => pair.Key)).SetItem(post, officer)
    };

    /// <summary>She is lost. Her post is vacant, and she waits for none.</summary>
    public Posts Without(string officer) => this with
    {
        Appointed = Appointed.RemoveRange(Appointed.Where(pair => pair.Value.Officer == officer).Select(pair => pair.Key)),
        Holders = Holders.RemoveRange(Holders.Where(pair => pair.Value == officer).Select(pair => pair.Key))
    };

    /// <summary>Whether loaded posts exist and go to officers of their government, each to one of her own.</summary>
    /// <param name="governmentOfOfficer">Null for anyone without a ship, and for whoever was lost with hers.</param>
    public bool Fits(Offices offices, Func<string, string?> governmentOfOfficer)
    {
        return AreFitting(Holders) && AreFitting(Appointed.ToImmutableSortedDictionary(x => x.Key, x => x.Value.Officer, StringComparer.Ordinal))
            && Appointed.All(pair => Holders.GetValueOrDefault(pair.Key) != pair.Value.Officer);

        bool AreFitting(ImmutableSortedDictionary<string, string> posts) => posts.Values.Distinct().Count() == posts.Count && posts.All(pair =>
            offices.Find(pair.Key) is { Kind: OfficeKind.Station or OfficeKind.Fleet } post && governmentOfOfficer(pair.Value) == post.Government);
    }
}
