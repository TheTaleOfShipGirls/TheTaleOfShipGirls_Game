using System.Collections.Immutable;

namespace Maritime.Simulation.People;

/// <summary>Whether loaded commitments, trust and letters fit the scenario, the clock and each other.</summary>
internal sealed class SocietyCheck(ImmutableSortedDictionary<string, Character> characters, ImmutableSortedDictionary<string, ConvoyPromise> promises,
    ImmutableSortedDictionary<string, Meeting> meetings)
{
    /// <param name="isReference">Whether a text names an order that was given.</param>
    /// <param name="isLost">Whether a person was lost with her ship and the news of it have arrived.</param>
    public bool Fits(Society society, SimTime now, Predicate<string> isReference, Predicate<string> isLost)
    {
        return meetings.Keys.All(society.Commitments.ContainsKey) && society.Commitments.Values.All(FitsScenario)
            && society.Letters.Values.All(FitsLetter)
            && society.Promises.Keys.SequenceEqual(promises.Values.Where(x => x.Deadline <= now.Minutes).Select(x => x.Id))
            && society.Promises.Values.All(x => x.Supplied >= 0 && x.Outcome == (x.Supplied >= promises[x.Id].Escorts ? Outcome.Kept
                : x.Supplied > 0 ? Outcome.PartlyKept : Outcome.Missed))
            && society.Trusts.Values.All(x => IsPerson(x.From) && IsPerson(x.To) && x.From != x.To && x.Value is >= 0 and <= Trust.Highest and not Trust.Start);

        bool FitsScenario(Commitment x)
        {
            // Nothing waits for someone who is lost.
            if (isLost(x.To) ? x.Outcome == Outcome.Open : x.Outcome == Outcome.Lapsed) return false;
            if (x.Outcome is not (Outcome.Open or Outcome.Kept or Outcome.Missed or Outcome.Lapsed) || (x.Outcome is Outcome.Open or Outcome.Lapsed) != (x.Judgement is null)
                || (x.Outcome == Outcome.Missed && x.Due > now) || (x.Outcome != Outcome.Missed && (x.IsMakersFault || x.IsSettled))
                || (x.Cause is not null && (!IsPerson(x.Cause.Person) || !isReference(x.Cause.Order)))) return false;
            if (x.After is null)
                return meetings.TryGetValue(x.Id, out var meeting) && (x.Outcome != Outcome.Kept || x.Due <= now)
                    && x.IsSettled == (x.Outcome == Outcome.Missed && (society.Letters.GetValueOrDefault(Society.LetterFor(x.Id))?.Answer == LetterAnswer.Explain
                        || society.Commitments.GetValueOrDefault(Society.OfferFor(x.Id))?.Outcome == Outcome.Kept))
                    && Society.Scripted(meeting) == x with { Outcome = Outcome.Open, Cause = null, IsMakersFault = false, IsSettled = false, Judgement = null };
            return meetings.ContainsKey(x.After) && x.Id == Society.OfferFor(x.After) && society.Letters.GetValueOrDefault(Society.LetterFor(x.After)) is { Answer: LetterAnswer.Promise } letter
                && (x.Kind, x.By, x.To) == (letter.Offer, letter.To, letter.From) && x.Made >= letter.Sent && x.Made <= now && x.Made <= letter.ReplyBy
                && x.Due == Society.OfferDue(society.Commitments[x.After], x.Made) && !x.IsSettled
                && x.Station == (x.Kind == CommitmentKind.Meeting ? meetings[x.After].Station : null);
        }

        bool FitsLetter(Letter x) => meetings.TryGetValue(x.Commitment, out var meeting) && x.Id == Society.LetterFor(x.Commitment)
            && (x.From, x.To) == (meeting.To, meeting.By) && x.Sent.Minutes >= meeting.Start && x.Sent <= now && x.ReplyBy == x.Sent.Plus(Society.ReplyMinutes)
            && society.Commitments[x.Commitment] is var about && x.Offer == (about.Outcome == Outcome.Missed ? CommitmentKind.Meeting : CommitmentKind.Voyage)
            && (about.Outcome == Outcome.Kept || about.IsMakersFault)
            && x.Answer switch
            {
                // The pending deadline proves that an open letter is not overdue.
                null => !isLost(x.From),
                LetterAnswer.Lapsed => isLost(x.From),
                LetterAnswer.NoReply => x.ReplyBy <= now,
                LetterAnswer.Explain => true,
                LetterAnswer.Promise => society.Commitments.ContainsKey(Society.OfferFor(x.Commitment)),
                _ => false
            };
    }

    private bool IsPerson(string id) => characters.ContainsKey(id);
}
