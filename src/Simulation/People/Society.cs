using System.Collections.Immutable;

namespace Maritime.Simulation.People;

/// <summary>The order that broke a commitment, and the person who decided it.</summary>
/// <param name="Departure">The number of its first departure.</param>
internal sealed record Cause(string Order, string Person, bool WasLeaderSilent, long Departure);

/// <param name="After">The missed or kept commitment that this one was offered for. Null for a scripted one.</param>
/// <param name="Cause">The order that broke it on planned times, until an order mends it.</param>
/// <param name="Judgement">The number of the event that judged it.</param>
internal sealed record Commitment(string Id, CommitmentKind Kind, string By, string To, SimTime Made, SimTime Due,
    Outcome Outcome, bool IsMakersFault, bool IsSettled, string? Station = null, string? After = null, Cause? Cause = null, long? Judgement = null);

/// <summary>Offer is what the answer "promise" would offer. Sending is the number of its event.</summary>
internal sealed record Letter(string Id, string From, string To, string Commitment, CommitmentKind Offer,
    SimTime Sent, SimTime ReplyBy, long Sending, LetterAnswer? Answer = null);

internal sealed record PromiseResult(string Id, Outcome Outcome, int Supplied, bool IsLeadersFault);

/// <summary>A deed waiting to be weighed at the end of its minute.</summary>
internal sealed record DoneDeed(string From, string To, Deed Deed);

/// <summary>Owner of commitments, letters and trust. Empty for a v1 world.</summary>
internal sealed record Society
{
    public const long ReplyMinutes = 3 * 1440;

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
        Commitments = Sorted((scenario.Details?.Fixture?.Meetings ?? []).Select(Scripted), x => x.Id)
    };

    public static Commitment Scripted(Meeting meeting) => new(meeting.Id, CommitmentKind.Meeting, meeting.By, meeting.To,
        new(0), new(meeting.Start), Outcome.Open, false, false, meeting.Station);

    /// <summary>Thirty days after the meeting. Later only if she could write no earlier.</summary>
    public static SimTime OfferDue(Commitment about, SimTime made)
    {
        var due = StartOfDay(about.Due.Plus(30 * 1440));
        return due > made ? due : StartOfDay(made.Plus(30 * 1440));
    }

    private static SimTime StartOfDay(SimTime time) => new(time.Minutes - time.Minutes % 1440);

    public Trust TrustOf(string from, string to) => Trusts.GetValueOrDefault(Key(from, to)) ?? new(from, to, Trust.Start);

    public Society With(Commitment commitment) => this with { Commitments = Commitments.SetItem(commitment.Id, commitment) };
    public Society With(Letter letter) => this with { Letters = Letters.SetItem(letter.Id, letter) };

    /// <summary>What was still open to or from someone who is lost ends, and nobody is judged for it.</summary>
    /// <returns>The commitments and letters that have a deadline no longer.</returns>
    public (Society Next, ImmutableArray<Commitment> Commitments, ImmutableArray<Letter> Letters) Lose(string person)
    {
        ImmutableArray<Commitment> commitments = [.. Commitments.Values.Where(x => x.Outcome == Outcome.Open && x.To == person)];
        ImmutableArray<Letter> letters = [.. Letters.Values.Where(x => x.Answer is null && x.From == person)];
        var next = commitments.Aggregate(this, (all, x) => all.With(x with { Outcome = Outcome.Lapsed }));
        return (letters.Aggregate(next, (all, x) => all.With(x with { Answer = LetterAnswer.Lapsed })), commitments, letters);
    }

    /// <summary>For the look-ahead of someone who has not heard of the loss: the same items, open again.</summary>
    /// <param name="now">What would have ended by now stays closed, because nobody can say how.</param>
    public (Society Next, ImmutableArray<Commitment> Commitments, ImmutableArray<Letter> Letters) Unlose(string person, SimTime now)
    {
        ImmutableArray<Commitment> commitments = [.. Commitments.Values.Where(x => x.Outcome == Outcome.Lapsed && x.To == person && x.Due > now).Select(x => x with { Outcome = Outcome.Open })];
        ImmutableArray<Letter> letters = [.. Letters.Values.Where(x => x.Answer == LetterAnswer.Lapsed && x.From == person && x.ReplyBy > now).Select(x => x with { Answer = null })];
        var next = commitments.Aggregate(this, (all, x) => all.With(x));
        return (letters.Aggregate(next, (all, x) => all.With(x)), commitments, letters);
    }

    /// <summary>A kept offer, or an explanation, settles the miss it was given for.</summary>
    public Society Settle(string id) => Commitments[id] is { Outcome: Outcome.Missed } missed ? With(missed with { IsSettled = true }) : this;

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
}
