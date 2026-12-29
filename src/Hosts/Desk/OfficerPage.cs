using System.Globalization;
using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>What the leader knows of one officer of hers. See docs/plans/screens.md.</summary>
internal sealed class OfficerPage(LeaderFacts facts, Story story, Texts texts, Func<Command, string> what)
{
    private const int MostTold = 3;

    public Panel Of(string id)
    {
        var (ship, person) = (story.ShipOf(id)!, facts.World.Characters.Single(x => x.Id == id));
        var sails = story.Departures.Any(x => x.Facts.Ship == ship.Id) && story.Arrived is null;
        var posts = facts.World.Posts.Where(x => x.Kind is Post.StationKind or Post.FleetKind && facts.HolderOf(x) == id).Select(x => x.Of).ToList();
        var lines = new List<Line>
        {
            new("Post", posts.Count > 0 ? $"Commands {story.NamesOf(posts)}" : sails ? $"None. Escort to {story.Name}" : "None now"),
            new("Where", Capital(story.WhereNow(ship))),
            new("With you", Capital(Words.Of(facts.StandingOf(id))))
        };
        var links = new List<Link>();
        // Only the fleet of the convoy has a page.
        if (ship.Fleet == story.Plan.Fleet) links.Add(new(Place.Fleet, ship.Fleet, story.NameOf(ship.Fleet)));
        if (facts.PortOf(ship) is { } port) links.Add(new(Place.Station, port, story.NameOf(port)));
        if (facts.Letters.FirstOrDefault(x => x.From == id && x.Answer is null) is { } letter)
        {
            lines.Add(new("Letter", $"Waits for your answer until {At(letter.ReplyBy)}"));
            links.Insert(0, new(Place.Reading, letter.Id, "Read the letter"));
        }
        if (id == story.Officer) links.Insert(0, new(Place.Journal, id, "Journal"));
        lines.AddRange(Labelled("Told", Told(id, ship), facts.IsCut ? "Nothing by your office on the days that are kept" : "Nothing by your office yet"));
        lines.AddRange(Labelled("Promises", Promises(id), "None between you"));
        if (person.Abilities is { } can) lines.Add(new("Abilities", Of(can)));
        return new(story.NameOf(id), lines, links, Portrait: new(Initials(story.NameOf(id)), person.Picture));
    }

    /// <summary>
    /// What the leader's own office sent her, newest first. What others told her is not the leader's to know. An
    /// instruction counts for whoever holds the fleet now, because an office is told and not a person.
    /// </summary>
    private IEnumerable<string> Told(string id, Ship ship)
    {
        var told = new List<(SimTime Time, string Text)>();
        foreach (var (order, entry) in facts.Orders)
        {
            // Without an instruction the fleet follows its own plan, and the office has sent nothing.
            if (entry is not (OrderCarriedOut or OrderRefused) || order.Command is AnswerLetter || order.InstructedBy is null) continue;
            if (facts.HolderOf(facts.FleetPost) == id)
                told.Add((entry.Time, $"your instruction: {what(order.Command)}{(entry is OrderRefused ? ". It was refused" : "")}"));
            else if (entry is OrderCarriedOut && Moves(order.Command, ship))
                told.Add((entry.Time, $"orders to sail: {what(order.Command)}"));
        }
        foreach (var letter in facts.Letters.Where(x => x.From == id && x.Answer is LetterAnswer.Explain or LetterAnswer.Promise))
            if (story.Told.FirstOrDefault(x => x.Kind == EventKind.LetterClosed && x.Facts.Subject == letter.Id) is { } closed)
                told.Add((closed.Time, $"your answer to her letter: {(letter.Answer == LetterAnswer.Explain ? "you explained" : "you promised")}"));
        // Of two orders in one minute the later one comes first.
        return told.AsEnumerable().Reverse().OrderByDescending(x => x.Time).Take(MostTold).Select(x => $"{At(x.Time)}, {x.Text}");
    }

    private static bool Moves(Command command, Ship ship) => command switch
    {
        SailConvoy sail => sail.Escorts.Any(x => x.Value == ship.Id),
        DispatchEscort one => one.Escort.Value == ship.Id,
        _ => false
    };

    private IEnumerable<string> Promises(string id)
    {
        var own = facts.Commitments.Where(x => x.To == id).Select(x => (IsOpen: x.Outcome == Outcome.Open, Text: $"{story.Title(x)}, {At(x.Due)}: {Words.Of(x.Outcome)}"));
        if (facts.Promise is { } toPost && facts.HolderOf(story.Receiver) == id) own = own.Append((toPost.Outcome == Outcome.Open, texts.PromiseLine(story)));
        return own.OrderBy(x => !x.IsOpen).Select(x => x.Text);
    }

    public static string Of(Abilities can) => $"Of 20: tactics {can.Tactics}, logistics {can.Logistics}, administration {can.Administration}";

    private static IEnumerable<Line> Labelled(string label, IEnumerable<string> all, string none) => all.DefaultIfEmpty(none).Select(x => new Line(label, x));

    public static string Initials(string name)
    {
        var words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var parts = words.Length == 1 ? words : [words[0], words[^1]];
        return string.Concat(parts.Select(x => StringInfo.GetNextTextElement(x))).ToUpperInvariant();
    }
}
