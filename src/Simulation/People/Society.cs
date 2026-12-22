using System.Collections.Immutable;

namespace Maritime.Simulation.People;

/// <summary>The order that broke a commitment, and the person who decided it.</summary>
internal sealed record Cause(string Order, string Person);

/// <param name="After">The missed or kept commitment that this one was offered for. Null for a scripted one.</param>
/// <param name="Cause">The order that broke it on planned times, until an order mends it.</param>
internal sealed record Commitment(string Id, CommitmentKind Kind, string By, string To, SimTime Made, SimTime Due,
    Outcome Outcome, bool IsMakersFault, bool IsSettled, string? Station = null, string? After = null, Cause? Cause = null);

/// <summary>Offer is what the answer "promise" would offer.</summary>
internal sealed record Letter(string Id, string From, string To, string Commitment, CommitmentKind Offer,
    SimTime Sent, SimTime ReplyBy, LetterAnswer? Answer = null);

internal sealed record PromiseResult(string Id, Outcome Outcome, int Supplied);

/// <summary>A deed waiting to be weighed at the end of its minute.</summary>
internal sealed record DoneDeed(string From, string To, Deed Deed);

/// <summary>Owner of who holds a post, of commitments, letters and trust. Empty for a v1 world.</summary>
internal sealed record Society
{
    public const long ReplyMinutes = 3 * 1440;

    private static readonly ImmutableSortedDictionary<string, string> NoText = ImmutableSortedDictionary.Create<string, string>(StringComparer.Ordinal);

    /// <summary>By post. A vacant post has no entry.</summary>
    public ImmutableSortedDictionary<string, string> Holders { get; init; } = NoText;
    /// <summary>By post: the officer who takes it once she is present.</summary>
    public ImmutableSortedDictionary<string, string> Appointed { get; init; } = NoText;
    public ImmutableSortedDictionary<string, Commitment> Commitments { get; init; } = Sorted<Commitment>([], x => x.Id);
    public ImmutableSortedDictionary<string, Letter> Letters { get; init; } = Sorted<Letter>([], x => x.Id);
    /// <summary>Convoy promises that were judged.</summary>
    public ImmutableSortedDictionary<string, PromiseResult> Promises { get; init; } = Sorted<PromiseResult>([], x => x.Id);
    /// <summary>Only pairs that differ from the start value.</summary>
    public ImmutableSortedDictionary<string, Trust> Trusts { get; init; } = Sorted<Trust>([], Key);
    /// <summary>Empty between minutes.</summary>
    public ImmutableList<DoneDeed> Deeds { get; init; } = [];

    // Neither character appears in an identifier.
    public static string LetterFor(string commitment) => $"letter:{commitment}";
    public static string OfferFor(string commitment) => $"offer:{commitment}";
    public static string Key(Trust trust) => Key(trust.From, trust.To);
    private static string Key(string from, string to) => $"{from}>{to}";

    public static ImmutableSortedDictionary<string, T> Sorted<T>(IEnumerable<T> items, Func<T, string> id) =>
        items.ToImmutableSortedDictionary(id, x => x, StringComparer.Ordinal);

    public static Society From(Scenario scenario) => new()
    {
        Holders = (scenario.Details?.Posts ?? []).Where(post => post.Holder is not null)
            .ToImmutableSortedDictionary(post => post.Id, post => post.Holder!, StringComparer.Ordinal),
        Commitments = Sorted((scenario.Details?.Fixture?.Meetings ?? []).Select(Scripted), x => x.Id)
    };

    public static Commitment Scripted(Meeting meeting) => new(meeting.Id, CommitmentKind.Meeting, meeting.By, meeting.To,
        new(0), new(meeting.Start), Outcome.Open, false, false, meeting.Station);

    public Trust TrustOf(string from, string to) => Trusts.GetValueOrDefault(Key(from, to)) ?? new(from, to, Trust.Start);

    public Society With(Commitment commitment) => this with { Commitments = Commitments.SetItem(commitment.Id, commitment) };
    public Society With(Letter letter) => this with { Letters = Letters.SetItem(letter.Id, letter) };

    /// <summary>One person did something that another person cares about.</summary>
    public Society Remember(string from, string to, Deed deed) => from == to ? this : this with { Deeds = Deeds.Add(new(from, to, deed)) };

    /// <summary>Weigh the deeds of a minute together, so that their sequence cannot matter at a limit.</summary>
    public Society WeighDeeds()
    {
        var trusts = Trusts;
        foreach (var pair in Deeds.GroupBy(deed => (deed.From, deed.To)))
        {
            var trust = TrustOf(pair.Key.From, pair.Key.To);
            var value = Math.Clamp(trust.Value + pair.Sum(deed => Trust.Change(deed.Deed, trust)), 0, Trust.Highest);
            trusts = value == Trust.Start ? trusts.Remove(Key(trust)) : trusts.SetItem(Key(trust), trust with { Value = value });
        }
        return this with { Trusts = trusts, Deeds = [] };
    }

    /// <summary>The newest appointment replaces others of this officer and to this post. The holder herself just stays.</summary>
    public Society Appoint(string officer, string post)
    {
        var others = Appointed.RemoveRange(Appointed.Where(pair => pair.Value == officer).Select(pair => pair.Key)).Remove(post);
        return this with { Appointed = Holders.GetValueOrDefault(post) == officer ? others : others.Add(post, officer) };
    }

    /// <summary>Whether the appointment would change anything.</summary>
    public bool CanAppoint(string officer, string post) => Appointed.GetValueOrDefault(post) != officer
        && (Holders.GetValueOrDefault(post) != officer || Appointed.ContainsKey(post) || Appointed.ContainsValue(officer));

    /// <summary>An officer holds one post, so she leaves her old one.</summary>
    public Society TakePost(string officer, string post) => this with
    {
        Appointed = Appointed.Remove(post),
        Holders = Holders.RemoveRange(Holders.Where(pair => pair.Value == officer).Select(pair => pair.Key)).SetItem(post, officer)
    };
}
