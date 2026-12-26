using Maritime.Simulation;
using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>
/// The end of a run in plain sentences: who decided, what that kept and broke, and what the other choice was.
/// Everything comes from what the leader was told, and from the forecast she could read when she decided.
/// </summary>
internal sealed class Ending(LeaderFacts facts, Demonstration demonstration, SimTime now)
{
    private readonly Story story = new(facts, now);
    private readonly (Order Order, CampaignEntry Entry)[] settled = [.. facts.Orders.Where(x => x.Order.Command is not SailConvoy).Concat(facts.Sailings)
        .Where(x => x.Entry is OrderCarriedOut or OrderRefused).Select(x => (x.Order, x.Entry!))];

    public IReadOnlyList<Line> Lines()
    {
        var (acted, entry) = settled.LastOrDefault(x => x.Entry is OrderCarriedOut && x.Order.Command is SailConvoy);
        var lines = new List<Line> { new("Who decided", Decision(acted)) };
        if (facts.Kept.FromDay is { } from) lines.Add(new("Older days", $"Days before Day {from} are not kept. If you sent a ship away alone then, it is missing here"
            + (story.Judged is { Facts.Outcome: not "KEPT" } ? ", so this page does not say what broke the promise of escorts." : ".")));
        lines.AddRange(settled.Where(x => x.Entry is OrderCarriedOut && x.Order.Command is DispatchEscort).Select(x => (x.Entry.Time, One: (DispatchEscort)x.Order.Command))
            .Select(x => new Line("You also", $"{At(x.Time)}: sent {story.NameOf(x.One.Escort.Value)} alone to {story.NameOf(x.One.Destination.Value)}.")));
        foreach (var judged in story.Told.Where(x => x.Kind is EventKind.PromiseJudged or EventKind.CommitmentJudged))
            lines.Add(judged.Kind == EventKind.PromiseJudged ? Promise(judged, acted) : judged.Facts.Subject == story.Meeting.Id ? Meeting(judged) : Later(judged));
        lines.AddRange(facts.Commitments.Where(x => x.Outcome == Outcome.Open).Select(x => new Line("Still open", $"{story.Title(x)}, by {At(x.Due)}. That is after the end of this run.")));
        if (Clash() is { } clash) lines.Add(new("The clash", clash));
        if (Letter() is { } letter) lines.Add(new("Afterwards", letter));
        if (acted?.Command is SailConvoy sail && Other(sail, entry.Time) is { } other) lines.Add(new("The other choice", other));
        return lines;
    }

    private string Decision(Order? acted)
    {
        var (fleet, holder) = (story.NameOf(story.Plan.Fleet), story.HolderName(facts.FleetPost));
        if (acted?.Command is SailConvoy sail)
        {
            var ships = story.NamesOf(sail.Escorts.Select(x => x.Value));
            return (acted.AskedLeader is not null
                ? $"You, by giving no instruction. So the plan of {fleet} stood, and {holder}, who commands it, sent {ships} with {story.Name}."
                : $"You. You told {fleet} to send {ships} with {story.Name}, and {holder}, who commands it, carried it out.") + $" It left {At(story.Sailed!.Time)}.";
        }
        if (settled.LastOrDefault(x => x.Entry is OrderRefused && x.Order.Command is SailConvoy) is not { Entry: OrderRefused refused })
            return $"Nobody. No order for {story.Name} was given, and it never left {story.From}.";
        return SentAway() is { } away ? $"You. {away}, and then the convoy could not sail with that escort. It never left {story.From}."
            : $"The order for {story.Name} was refused, and it never left {story.From}. {Refusal(refused.Code)}";
    }

    /// <summary>Which ships of a refused convoy order the leader had sent elsewhere before, as the start of a sentence.</summary>
    private string? SentAway()
    {
        if (settled.FirstOrDefault(x => x.Entry is OrderRefused && x.Order.Command is SailConvoy) is not { Order.Command: SailConvoy sail } refused) return null;
        var gone = Gone(refused.Entry.Time).Intersect(sail.Escorts.Select(x => x.Value)).ToList();
        return gone.Count == 0 ? null : $"You had sent {story.NamesOf(gone)} away alone";
    }

    /// <summary>The ships that the leader had sent alone by this minute.</summary>
    private IEnumerable<string> Gone(SimTime by) => settled.Where(x => x.Entry is OrderCarriedOut && x.Entry.Time <= by)
        .Select(x => x.Order.Command).OfType<DispatchEscort>().Select(x => x.Escort.Value).Distinct();

    /// <summary>More than one thing can break a promise, and the reason in a report names only the first.</summary>
    private Line Promise(Report judged, Order? acted)
    {
        var what = $"Your promise to {story.HolderName(story.Receiver)}: {Count(story.Promise.Escorts, "escort")} by {At(story.Deadline)}.";
        if (judged.Facts.Outcome == "KEPT") return new("Kept", $"{what} They arrived {Against(story.Arrived!.Time, story.Deadline)}.");
        var word = judged.Facts.Outcome == "PARTLY_KEPT" ? "Partly kept" : "Missed";
        // An order that is no longer kept may be the cause, so nobody can be named.
        if (facts.IsCut) return new(word, $"{what} " + (story.Sailed is null ? "The convoy never sailed."
            : $"{Count(story.Departures.Count, "escort")} sailed with the convoy. It {(story.Arrived is { } came ? $"came {Against(came.Time, story.Deadline)}" : "had not come by the end")}."));
        var (yours, others) = (new List<string>(), new List<string>());
        if (story.Sailed is not { } sailed || sailed.Time > story.Deadline)
        {
            var never = story.Sailed is null ? "The convoy never sailed" : "The convoy had not sailed by then";
            if (SentAway() is { } away) yours.Add($"{never}. {away}.");
            else others.Add($"{never}.");
        }
        else
        {
            var isLate = !(story.Arrived?.Time <= story.Deadline);
            var came = story.Arrived is { } arrived ? $"The convoy came {Against(arrived.Time, story.Deadline)}" : "The convoy had not come by the end";
            if (isLate && story.Delayed is not null)
            {
                others.Add($"{came}, because the route was interrupted.");
                if (sailed.Facts.Planned is { } planned && planned > story.Deadline)
                    yours.Add($"Without that it would still have come {Against(planned, story.Deadline)}, because it left only {At(sailed.Time)}.");
            }
            else if (isLate) yours.Add($"{came}, because it left only {At(sailed.Time)}.");
            var missing = acted?.Command is SailConvoy sail ? story.Plan.Escorts.Except(sail.Escorts.Select(x => x.Value)).ToList() : [];
            if (missing.Count > 0)
            {
                var away = missing.Intersect(Gone(sailed.Time)).ToList();
                var isYours = away.Count > 0 || Reasons.IsLeaders(sailed.Reason);
                (isYours ? yours : others).Add((isLate ? "Only" : $"{came}, but only") + $" {Count(story.Departures.Count, "escort")} sailed with it, because "
                    + (away.Count > 0 ? $"you had sent {story.NamesOf(away)} away alone." : $"{(isYours ? "you kept" : "the fleet kept")} {story.NamesOf(missing)} back."));
            }
        }
        return new(word, string.Join(' ', [what, .. others, .. yours, Blame(yours.Count, others.Count)]));
    }

    /// <summary>Under a text that names the causes of others first.</summary>
    private static string Blame(int yours, int others) => (yours, others) switch
    {
        (1, 1) => "The first was not your doing, the second was.",
        ( > 1, 1) => "The first was not your doing, the rest was.",
        ( > 0, 0) => "That was your doing.",
        _ => "That was not your doing."
    };

    private Line Meeting(Report judged)
    {
        var officer = story.NameOf(story.Officer);
        var what = $"Your meeting with {officer} at {story.NameOf(story.Meeting.Station!)}, {At(story.Meeting.Due)}.";
        if (judged.Facts.Outcome == "KEPT") return new("Kept", $"{what} Both of you were there.");
        var then = new Story(facts, story.Meeting.Due);
        return new("Missed", $"{what} At that hour {officer} was {then.Whereabouts(story.OfficersShip).Split(", since")[0]}, {Cause(judged.Reason)}. {Whose(judged)}");
    }

    private static string Whose(Report judged) => Reasons.IsLeaders(judged.Reason) ? Blame(1, 0) : Blame(0, 1);

    private Line Later(Report judged)
    {
        var about = facts.Commitments.Single(x => x.Id == judged.Facts.Subject);
        return judged.Facts.Outcome == "KEPT" ? new("Kept", $"{story.Title(about)}, which you promised in your answer.")
            : new("Missed", $"{story.Title(about)}, which you promised in your answer, {Cause(judged.Reason)}. {Whose(judged)}");
    }

    /// <summary>One ship could not do both, so one decision settled both promises. Only if the convoy was at sea at the hour of the meeting.</summary>
    private string? Clash()
    {
        if (story.MeetingJudged is not { } meeting || story.Sailed is not { } sailed || sailed.Time > story.Meeting.Due || story.Arrived?.Time < story.Meeting.Due) return null;
        var officer = story.NameOf(story.Officer);
        var went = story.Departures.Any(x => x.Facts.Ship == story.OfficersShip.Id);
        if (went && meeting.Facts.Outcome != "KEPT" && Reasons.IsLeaders(meeting.Reason))
            return $"{officer} could not sail with the convoy and meet you in the same hours."
                + (story.Judged is { Facts.Outcome: "KEPT" } ? " The one decision kept one promise and broke the other." : "");
        return !went && meeting.Facts.Outcome == "KEPT" && story.Judged is { Facts.Outcome: "PARTLY_KEPT" }
            ? $"{officer} could meet you only by staying behind, and then the convoy was one escort short. The one decision kept one promise and broke half of the other." : null;
    }

    private string? Letter()
    {
        var officer = story.NameOf(story.Officer);
        var standing = $"{officer} is {Now(story.Officer)}"
            + (facts.HolderOf(story.Receiver) is { } receiver ? $", {story.NameOf(receiver)} is {Now(receiver)}." : ".");
        var wrote = story.Letter is not { } letter ? "" : $"{officer} wrote to you, and " + letter.Answer switch
        {
            LetterAnswer.Explain => "you explained. ",
            LetterAnswer.Promise => "you made a new promise. ",
            LetterAnswer.NoReply => "you did not answer. ",
            _ => "the letter still waits. "
        };
        return wrote + standing;

        string Now(string person) => facts.StandingOf(person) switch
        {
            Standing.Cooler => "cooler towards you than before",
            Standing.Warmer => "warmer towards you than before",
            _ => "as before"
        };
    }

    /// <summary>
    /// The choice that was not taken, as the decision showed it. Nothing if the leader had already sent a ship alone,
    /// or if the convoy sailed later than planned, because that forecast was made for another case. After a cut nobody can say.
    /// </summary>
    private string? Other(SailConvoy sail, SimTime since)
    {
        if (facts.IsCut || since.Minutes > demonstration.DecideBefore || settled.Any(x => x.Entry is OrderCarriedOut && x.Entry.Time <= since && x.Order.Command is DispatchEscort)) return null;
        var start = new LeaderFacts(Campaign.Load(demonstration.Scenario, demonstration.Start), demonstration);
        var choices = new[] { story.Plan.Escorts, [.. story.Plan.Escorts.Where(x => x != story.OfficersShip.Id)] };
        var ships = sail.Escorts.Select(x => x.Value).ToHashSet();
        if (choices.FirstOrDefault(x => !ships.SetEquals(x)) is not { } other || !choices.Any(ships.SetEquals)) return null;
        var forecast = start.Expect(start.Sail(other)).ToDictionary(x => x.Id, x => x.Outcome);
        if (!forecast.TryGetValue(story.Meeting.Id, out var meeting) || !forecast.TryGetValue(story.Promise.Id, out var promise)) return null;
        return $"Send {story.NamesOf(other)}{(other.Length < story.Plan.Escorts.Length ? " only" : "")}. As far as you could know when you decided, the meeting with {story.NameOf(story.Officer)} would have been {Word(meeting)}"
            + $" and the promise to {story.HolderName(story.Receiver)} {Word(promise)}." + (story.Delayed is null ? "" : " Nobody could foresee the interruption then.");

        static string Word(Outcome outcome) => outcome switch { Outcome.Kept => "kept", Outcome.PartlyKept => "partly kept", _ => "missed" };
    }
}
