using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>
/// The texts a leader reads. Facts come from reports. The quoted lines are writing chosen by an outcome and
/// add no fact.
/// </summary>
internal sealed class Texts(LeaderFacts facts)
{
    private const string ClosedLate = "closed late";

    /// <summary>What a report on the promise is called, by what she knew then.</summary>
    public static string ClosingOf(Story story) => story.Arrived is not { } arrived ? "deadline passed"
        : story.Judged is { } judged && arrived.Time > judged.Time ? ClosedLate : "closed";

    public string National(SimTime asOf)
    {
        var story = new Story(facts, asOf);
        var state = ClosingOf(story);
        var late = state == ClosedLate;
        var text = Head($"NATIONAL REPORT · {story.Name} · {state}", asOf);
        text += Block("Decision", DecisionLine(story));
        if (story.Sailed is not { } sailed)
        {
            text += Block("Convoy", $"It has not left {story.From}.");
        }
        else
        {
            var course = new List<(SimTime Time, string Text)> { (sailed.Time, $"Left {story.From} {At(sailed.Time)}.") };
            if (story.Delayed is { } delayed)
                course.Add((delayed.Time, $"{At(delayed.Time)}: delayed at sea between {story.From} and {story.To}. Reason given: the route was interrupted. No new arrival time was given."));
            if (story.Arrived is null || late) course.Add((story.Deadline, $"{At(story.Deadline)}: the deadline. Not arrived."));
            if (story.Arrived is { } there) course.Add((there.Time, $"Reached {story.To} {At(there.Time)}, {Against(there.Time, story.Deadline)}."));
            text += Block("Convoy", [.. course.OrderBy(x => x.Time).Select(x => x.Text)]);
            var missing = story.Promise.Escorts - story.Departures.Count;
            text += Block("Escort", $"{story.Departures.Count} of {story.Promise.Escorts} asked for: {story.NamesOf(story.Departures.Select(x => x.Facts.Ship!))}. "
                + (missing > 0 ? $"{missing} short, {Cause(sailed.Reason)}." : "None short."));
            text += Block("Fuel", $"{story.From} gave {story.Fuel} t in {Count(story.Departures.Count, "charge")}. It had {sailed.Facts.FuelLeft + story.Fuel} t before and {sailed.Facts.FuelLeft} t after."
                + (story.Delayed is null ? "" : " Nothing more was charged for the delay."));
        }
        text += Block("Promises", PromiseLine(story), MeetingLine(story));
        text += Block("People", $"{story.NameOf(story.Officer)}: {story.Whereabouts(story.OfficersShip)}.");
        text += Block("Counted", Counted(story) + ".");
        if (story.Delayed is not null) text += Block("Not known", "What interrupted the route. No report of the cause has reached you.");
        return text;
    }

    /// <summary>Only the present standing is known, so it stands beside a report and not in it.</summary>
    public string StandingNow(Story story) => $"Standing as you read this: {story.NameOf(story.Officer)}: {Of(facts.StandingOf(story.Officer))}."
        + (facts.HolderOf(story.Receiver) is { } receiver ? $" {story.NameOf(receiver)}: {Of(facts.StandingOf(receiver))}." : "");

    /// <summary>The receiving commander writes only what the post was told, up to the minute of writing.</summary>
    public string Station(SimTime asOf)
    {
        var story = new Story(facts, asOf);
        var told = facts.ToldTo(story.Receiver).Where(x => x.Told <= asOf && x.Facts.Convoy == story.Plan.Id).ToList();
        var departures = told.Where(x => x.Kind == EventKind.Departed).ToList();
        var arrivals = told.Where(x => x.Kind == EventKind.Arrived).ToList();
        var judged = told.LastOrDefault(x => x.Kind == EventKind.PromiseJudged);
        var isLate = arrivals.Count > 0 && arrivals[0].Time > story.Deadline;
        var text = Head($"STATION REPORT · {story.To} · {story.HolderName(story.Receiver)}", asOf)
            + Block("To", $"The head of state. About your promise of {Count(story.Promise.Escorts, "escort")} with {story.Name}.");
        var news = new List<string>();
        foreach (var change in told.Where(x => x.Kind == EventKind.Assigned && x.Facts.Outcome == "WITHDRAWN"))
            news.Add($"{At(change.Time)}: one escort was withdrawn {(Reasons.IsLeaders(change.Reason) ? "by your order, through the fleet command" : "by the fleet command")}. I was not told why.");
        if (departures.Count > 0) news.Add($"{At(departures[0].Time)}: the convoy has sailed with {Count(departures.Count, "escort")}.");
        if (news.Count == 0) news.Add("Nothing.");
        text += Block("I was told", [.. news]);
        if (arrivals.Count == 0 || isLate) text += Block("Deadline", $"{At(story.Deadline)}. The convoy was not here. I recorded the promise as missed.");
        if (arrivals.Count > 0)
        {
            text += Block("Arrived", $"{At(arrivals[0].Time)}, {Against(arrivals[0].Time, story.Deadline)}: {story.NamesOf(arrivals.Select(x => x.Facts.Ship!))}."
                + (arrivals[0].Reason == Reasons.DelayedAtSea ? " Reason given on arrival: delayed at sea." : ""));
            var missing = story.Promise.Escorts - arrivals.Count;
            text += Block("Escort", $"Asked for {story.Promise.Escorts}. {arrivals.Count} arrived. {(missing > 0 ? $"{missing} short." : "None short.")}");
        }
        var outcome = judged is null ? Outcome.Open : judged.Facts.Outcome switch { "KEPT" => Outcome.Kept, "PARTLY_KEPT" => Outcome.PartlyKept, _ => Outcome.Missed };
        text += Block("Promise", $"{Of(outcome)[2..]}." + (judged is not null && Reasons.IsLeaders(judged.Reason) ? " Recorded against you, because the decision was yours." : ""));
        var isDelayed = arrivals.Count > 0 && arrivals[0].Reason == Reasons.DelayedAtSea;
        if (isDelayed) text += Block("Not known", "To me: what delayed them, and where.");
        return text + Block("My view", (outcome, isLate, isDelayed) switch
        {
            (Outcome.Kept, _, _) => "\"You gave a number and the number came in. That is all I ask of a promise.\"",
            (Outcome.PartlyKept, _, _) => "\"The convoy is in. One ship watched both sides of it the whole way. I will plan for fewer next time than I am promised.\"",
            (_, _, true) => "\"They are in, and late. I had nothing to tell the harbour all night, because nobody had told me why.\"",
            (_, true, _) => "\"They are in, and late. They left too late to be anything else.\"",
            _ => "\"The berths are empty. I would like to know what to tell the harbour.\""
        });
    }

    public string LetterText(LetterView letter)
    {
        var story = new Story(facts, letter.Sent);
        var about = facts.Commitments.Single(x => x.Id == letter.Commitment);
        var text = letter.Offer == CommitmentKind.Voyage
            ? "I was glad of the hour with you. Then I went down to the harbour and counted the ships that were out. There should have been one more. Tell me why, or tell me I sail with the next."
            : !facts.WasDelayed(letter.From, story.OfficersShip.Id, about.Due)
                ? "We were well out when the hour came round. I kept my watch and thought of the empty chair. I know why ships are sent. I should like to hear it from you all the same."
                : "First the engines stopped, and then the hour came and went. It was a long night to think about an empty chair. I should like to hear from you why it had to be me.";
        return Head($"LETTER · from {story.NameOf(letter.From)}", letter.Sent) + string.Join('\n', Wrap($"\"{text}\"", 72)) + "\n\n"
            + Block("About", $"Your meeting at {story.NameOf(about.Station!)}, {At(about.Due)}: {MeetingOutcome(story, facts.WasDelayed(letter.From, story.OfficersShip.Id, about.Due))}");
    }

    public string Journal(SimTime asOf)
    {
        var story = new Story(facts, asOf);
        var name = story.NameOf(story.Officer);
        var service = new List<string>();
        var history = new List<string> { $"Before the run: you promised to meet at {story.NameOf(story.Meeting.Station!)}, {At(story.Meeting.Due)}." };
        foreach (var report in story.Told.Where(x => x.Facts.Person == story.Officer))
        {
            var when = At(report.Time);
            switch (report.Kind)
            {
                case EventKind.Departed:
                    service.Add($"{when}: sailed from {story.NameOf(report.Facts.From!)} for {story.NameOf(report.Facts.To!)}{(report.Facts.Convoy is { } convoy ? " with " + Story.ConvoyName(convoy) : "")}, {Cause(report.Reason)}.");
                    break;
                case EventKind.Assigned:
                    service.Add($"{when}: left out of {(report.Facts.Convoy is { } left ? Story.ConvoyName(left) : story.Name)}, {Cause(report.Reason)}.");
                    break;
                case EventKind.Delayed:
                    service.Add($"{when}: delayed at sea. Reason given: the route was interrupted.");
                    break;
                case EventKind.Arrived:
                    service.Add($"{when}: arrived at {story.NameOf(report.Facts.Station!)}.");
                    break;
                case EventKind.CommitmentJudged when report.Facts.Subject == story.Meeting.Id:
                    history.Add($"{when}: the meeting. {Capital(MeetingOutcome(story))} Counted once.");
                    break;
                case EventKind.CommitmentJudged:
                    history.Add($"{when}: a promise. {CommitmentLine(story, report)}");
                    break;
                case EventKind.LetterSent:
                    history.Add($"{when}: {name} wrote to you.");
                    break;
                case EventKind.LetterClosed:
                    history.Add($"{when}: {AnswerGiven(report.Facts.Outcome)}");
                    break;
            }
        }
        if (service.Count == 0) service.Add(facts.IsCut ? "Nothing on the days that are kept." : "Nothing yet.");
        // This run has no archive, so what was cut is gone. The player must read that and not guess it.
        var older = facts.Kept is { FromDay: { } from } kept
            ? Block("Older days", $"Days before Day {from} are no longer kept{(kept.IsShorter ? ", because there were too many records" : "")}. Only what still matters of them is here.") : "";
        return Head($"JOURNAL · {name}", asOf) + older + Block("Service", [.. service]) + Block("With you", [.. history])
            + Block("Standing", $"{name} is {Of(facts.StandingOf(story.Officer)).Replace("unchanged", "as before")} with you.")
            + Block("Open", [.. Open(story)]);
    }

    private IEnumerable<string> Open(Story story)
    {
        var open = facts.Commitments.Where(x => x.To == story.Officer && x.Outcome == Outcome.Open).Select(x => $"{story.Title(x)}, by {At(x.Due)}.").ToList();
        if (story.Letter is { Answer: null } letter) open.Insert(0, $"A letter waits for your answer until {At(letter.ReplyBy)}. Without one: no reply.");
        return open.Count == 0 ? ["Nothing waits."] : open;
    }

    /// <summary>How any commitment ended, as the leader was told.</summary>
    public string CommitmentLine(Story story, Report judged)
    {
        if (judged.Facts.Subject == story.Meeting.Id) return MeetingLine(story);
        var about = facts.Commitments.Single(x => x.Id == judged.Facts.Subject);
        return $"{story.Title(about)}, due {At(about.Due)}: {(judged.Facts.Outcome == "KEPT" ? "kept" : "missed")}, {Cause(judged.Reason)}.";
    }

    public static string AnswerGiven(string? outcome) => outcome switch
    {
        "EXPLAIN" => "you answered the letter and explained.",
        "PROMISE" => "you answered the letter with a new promise.",
        _ => "the letter closed without a reply. The default was taken."
    };

    public string DecisionLine(Story story)
    {
        var acted = facts.Sailings.LastOrDefault(x => x.Entry is OrderCarriedOut && x.Entry.Time <= story.AsOf);
        if (acted.Order is not { Command: SailConvoy sail } order) return "No order for the convoy was carried out.";
        var ships = story.NamesOf(sail.Escorts.Select(x => x.Value));
        var isPlan = sail.Escorts.Select(x => x.Value).ToHashSet().SetEquals(story.Plan.Escorts);
        return order.AskedLeader is not null
            ? $"You gave no instruction, and the fleet's plan stood: sail with {ships}. In force from {At(acted.Entry!.Time)}."
            : $"{At(story.Sailed!.Facts.Given!.Value)}. You told the fleet to sail with {ships}. In force from {At(acted.Entry!.Time)}. "
                + (isPlan ? "This was the fleet's own plan." : $"The fleet had planned to send {story.NamesOf(story.Plan.Escorts)}.");
    }

    public string PromiseLine(Story story)
    {
        var what = $"To {story.HolderName(story.Receiver)}, {Count(story.Promise.Escorts, "escort")} by {At(story.Deadline)}: ";
        if (story.Judged is not { } judged) return what + "open.";
        return what + judged.Facts.Outcome switch
        {
            "KEPT" => "kept.",
            "PARTLY_KEPT" => $"partly kept, {judged.Facts.Asked - judged.Facts.Supplied} short, {Cause(judged.Reason)}.",
            _ => $"missed, {Cause(judged.Reason)}."
        };
    }

    public string MeetingLine(Story story) =>
        $"To {story.NameOf(story.Officer)}, a meeting at {story.NameOf(story.Meeting.Station!)} on {At(story.Meeting.Due)}: {MeetingOutcome(story)}";

    /// <summary>A sentence without its subject, for example "missed. She was at sea by your instruction."</summary>
    private static string MeetingOutcome(Story story, bool isDelayKnown = false)
    {
        if (story.MeetingJudged is not { } judged) return "open.";
        if (judged.Facts.Outcome == "KEPT") return "kept. Both were present.";
        return Reasons.IsLeaders(judged.Reason)
            ? $"missed, {Cause(judged.Reason)}. {story.NameOf(story.Officer)} was away. You are the cause."
                + (!isDelayKnown && !story.WasOfficerDelayed ? "" : " The delay is not: the hour fell inside the planned voyage too.")
            : $"missed, {Cause(judged.Reason)}.";
    }

    public static string Counted(Story story)
    {
        var parts = new List<string>
        {
            Count(story.Departures.Count, "departure"), Count(story.Arrivals.Count, "arrival"), Count(story.Departures.Count(x => x.Facts.Fuel > 0), "fuel charge")
        };
        if (story.Delayed is not null) parts.Add("1 delay");
        if (story.MeetingJudged is { } judged) parts.Add(judged.Facts.Outcome == "KEPT" ? "1 meeting held" : "1 meeting missed");
        return string.Join(", ", parts);
    }

    private static string Head(string title, SimTime time) => $"{title}\n{At(time)}\n\n";
}
