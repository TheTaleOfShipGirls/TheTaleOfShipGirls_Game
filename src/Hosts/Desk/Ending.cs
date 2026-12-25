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

    public IReadOnlyList<Line> Lines()
    {
        var acted = facts.Orders.LastOrDefault(x => x.Entry is OrderCarriedOut && x.Order.Command is SailConvoy).Order;
        var lines = new List<Line> { new("Who decided", Decision(acted)) };
        lines.AddRange(facts.Orders.Where(x => x.Entry is OrderCarriedOut).Select(x => x.Order.Command).OfType<DispatchEscort>()
            .Select(one => new Line("You also", $"sent {story.NameOf(one.Escort.Value)} alone to {story.NameOf(one.Destination.Value)}.")));
        foreach (var judged in story.Told.Where(x => x.Kind is EventKind.PromiseJudged or EventKind.CommitmentJudged))
            lines.Add(judged.Kind == EventKind.PromiseJudged ? Promise(judged) : judged.Facts.Subject == story.Meeting.Id ? Meeting(judged) : Later(judged));
        lines.AddRange(facts.Commitments.Where(x => x.Outcome == Outcome.Open).Select(x => new Line("Still open", $"{story.Title(x)}, by {At(x.Due)}.")));
        if (Link() is { } link) lines.Add(new("The clash", link));
        if (Letter() is { } letter) lines.Add(new("Afterwards", letter));
        if (acted?.Command is SailConvoy sail && Other(sail) is { } other) lines.Add(new("The other choice", other));
        return lines;
    }

    private string Decision(Order? acted)
    {
        var fleet = $"{story.HolderName(facts.FleetPost)}, who commands {story.NameOf(story.Plan.Fleet)},";
        if (acted?.Command is not SailConvoy sail) return $"Nobody. No order for {story.Name} was carried out, and it never left {story.From}.";
        var ships = story.NamesOf(sail.Escorts.Select(x => x.Value));
        return acted.AskedLeader is not null
            ? $"You, by giving no instruction. So the fleet's own plan stood: {fleet} sent {ships} with {story.Name}."
            : $"You. You told the fleet to send {ships} with {story.Name}, and {fleet} carried it out.";
    }

    private Line Promise(Report judged)
    {
        var receiver = story.HolderName(story.Receiver);
        var asked = $"{Count(story.Promise.Escorts, "escort")} by {At(story.Deadline)}";
        return judged.Facts.Outcome switch
        {
            "KEPT" => new("Kept", $"Your promise to {receiver}: {asked}. {(story.Promise.Escorts == 2 ? "Both" : "All")} arrived in time."),
            "PARTLY_KEPT" => new(Broken("Half broken", judged), $"Your promise to {receiver}: {asked}. {judged.Facts.Supplied} came, {Cause(judged.Reason)}."),
            _ => new(Broken("Broken", judged), $"Your promise to {receiver}: {asked}. The convoy was not there, {Cause(judged.Reason)}.")
        };
    }

    private Line Meeting(Report judged)
    {
        var officer = story.NameOf(story.Officer);
        var what = $"Your meeting with {officer} at {story.NameOf(story.Meeting.Station!)}, {At(story.Meeting.Due)}.";
        if (judged.Facts.Outcome == "KEPT") return new("Kept", $"{what} Both of you were there.");
        var then = new Story(facts, story.Meeting.Due);
        return new(Broken("Broken", judged), $"{what} At that hour {officer} was {then.Whereabouts(story.OfficersShip).Split(", since")[0]}, {Cause(judged.Reason)}.");
    }

    private Line Later(Report judged)
    {
        var about = facts.Commitments.Single(x => x.Id == judged.Facts.Subject);
        return judged.Facts.Outcome == "KEPT" ? new("Kept", $"{story.Title(about)}, which you promised in your answer.")
            : new(Broken("Broken", judged), $"{story.Title(about)}, which you promised in your answer. Missed, {Cause(judged.Reason)}.");
    }

    private static string Broken(string word, Report judged) => $"{word} by {(Reasons.IsLeaders(judged.Reason) ? "you" : "events")}";

    /// <summary>One ship could not do both, so one decision settled both promises.</summary>
    private string? Link()
    {
        if (story.MeetingJudged is not { } meeting || story.Sailed is null) return null;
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

    /// <summary>The choice that was not taken, as the decision showed it. Nothing if the leader had already acted otherwise.</summary>
    private string? Other(SailConvoy sail)
    {
        var start = new LeaderFacts(Campaign.Load(demonstration.Scenario, demonstration.Start), demonstration);
        var choices = new[] { story.Plan.Escorts, [.. story.Plan.Escorts.Where(x => x != story.OfficersShip.Id)] };
        var ships = sail.Escorts.Select(x => x.Value).ToHashSet();
        if (choices.FirstOrDefault(x => !ships.SetEquals(x)) is not { } other || !choices.Any(ships.SetEquals)
            || facts.Orders.Any(x => x.Entry is OrderCarriedOut && x.Order.Command is DispatchEscort)) return null;
        var forecast = start.Expect(start.Sail(other)).ToDictionary(x => x.Id, x => x.Outcome);
        if (!forecast.TryGetValue(story.Meeting.Id, out var meeting) || !forecast.TryGetValue(story.Promise.Id, out var promise)) return null;
        return $"Send {story.NamesOf(other)}{(other.Length < story.Plan.Escorts.Length ? " only" : "")}. By the plan, the meeting with {story.NameOf(story.Officer)} would have been {Word(meeting)}"
            + $" and the promise to {story.HolderName(story.Receiver)} {Word(promise)}.";

        static string Word(Outcome outcome) => outcome switch { Outcome.Kept => "kept", Outcome.PartlyKept => "half broken", _ => "broken" };
    }
}
