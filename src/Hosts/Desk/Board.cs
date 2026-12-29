using Maritime.Simulation;
using Maritime.Simulation.Operations;
using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>Builds every screen for one minute.</summary>
internal sealed class Board(LeaderFacts facts, Demonstration demonstration, SimTime now, IReadOnlySet<string> read)
{
    private const string DecisionKey = "decision";
    private readonly Story story = new(facts, now);
    private readonly Texts texts = new(facts);
    private readonly Lists lists = new(facts, new(facts, now), now.Minutes >= demonstration.End);

    public IReadOnlyList<ListRow> List(ListKind kind) => lists.Of(kind);

    public TopBar Top()
    {
        var deadlines = new List<(SimTime Due, string What, Link Link)>();
        if (facts.IsUndecided && now.Minutes < demonstration.DecideBefore) deadlines.Add((new(demonstration.DecideBefore), "Escort decision", new(Place.Decision, "", "")));
        deadlines.AddRange(facts.Letters.Where(x => x.Answer is null).Select(x => (x.ReplyBy, $"Answer {story.NameOf(x.From)}'s letter", new Link(Place.Reading, x.Id, ""))));
        deadlines.AddRange(facts.Commitments.Where(x => x.Outcome == Outcome.Open).Select(x => (x.Due, story.Title(x), new Link(Place.Promises, x.Id, ""))));
        if (facts.Promise is { Outcome: Outcome.Open } promise) deadlines.Add((promise.Deadline, $"Promise to {story.HolderName(story.Receiver)}", new(Place.Promises, promise.Id, "")));
        var next = deadlines.Where(x => x.Due.Minutes <= demonstration.End).OrderBy(x => x.Due).FirstOrDefault();
        return new($"You lead the {story.NameOf(facts.Government)}", lists.Here, facts.LeadersPort is { } port ? new(Place.Station, port, "") : null, At(now), next.What is null ? null : $"Next: {next.What}, {At(next.Due)} ({Until(now, next.Due)})", next.Link,
            Inbox().SelectMany(x => x.Items).Count(x => x.Mark == "NEW" || (x.Default is not null && !read.Contains(x.Key))), facts.Orders.Count, Promises().Count(x => x.State == Of(Outcome.Open)));
    }

    public MapScreen Map()
    {
        var governments = facts.World.Governments.Select(x => x.Id).ToList();
        var stations = facts.World.Stations.Select(x =>
        {
            var stock = facts.Stock(x.Id);
            return new StationMark(x.Id, story.NameOf(x.Id), story.NameOf(x.Government), MarkOf(governments.IndexOf(x.Government)), stock is not null,
                stock is null ? null : story.HolderName(CommandOf(x.Id)), stock?.Fuel, stock is null ? null : ShipsIn(x.Id).Count());
        });
        var atSea = story.Sailed is not null && story.Arrived is null;
        // Both directions of a route are one line.
        var routes = facts.World.Routes.Where(x => string.CompareOrdinal(x.From, x.To) < 0)
            .Select(x => new RouteMark(x.From, x.To, x.DistanceNm, atSea && Same(x.From, x.To, story.Plan.From, story.Plan.To)));
        return new([.. stations], [.. routes], new(story.Plan.Id, story.Name, story.Plan.From, story.Plan.To, story.Status, story.Departures.Count,
            atSea ? null : story.Arrived is null ? story.Plan.From : story.Plan.To, story.Share));
    }

    /// <summary>There are more nations than letters in a large scenario. The rest share a dot, and their names tell them apart.</summary>
    private static char MarkOf(int government) => government < 26 ? (char)('A' + government) : '•';

    public string Introduction() => $"You lead the {story.NameOf(facts.Government)}. {story.NameOf(story.Plan.Fleet)} is to sail {story.Name}, "
        + $"and you promised to meet {story.NameOf(story.Officer)} at {story.NameOf(story.Meeting.Station!)}.";

    public IReadOnlyList<InboxGroup> Inbox()
    {
        List<InboxItem> waiting = [], convoy = [], officer = [], ships = [];
        var start = new SimTime(demonstration.DecideBefore - 1);
        // The order that acted, or else the one that will act, or else the last that failed.
        var sails = facts.Sailings.ToList();
        var ordered = sails.Where(x => x.Entry is OrderCarriedOut).Concat(sails.Where(x => x.Entry is null && x.Order.InstructedBy is not null).Reverse())
            .Concat(sails.Where(x => x.Entry is null)).Concat(sails.Where(x => x.Entry is OrderRefused)).FirstOrDefault();
        var fleet = $"{story.NameOf(story.Plan.Fleet)} command";
        var decision = new InboxItem(DecisionKey, "", $"Decision: escort for {story.Name}", fleet, start, start, null, new(Place.Decision, "", ""));
        if (ordered.Order is not null)
        {
            var how = ordered.Entry is OrderRefused ? "the order was refused" : ordered.Order.AskedLeader is null ? "you instructed the fleet" : "the fleet's plan stood";
            convoy.Add(decision with { Mark = "DONE", Subject = $"{decision.Subject} · {how}" });
        }
        else if (now.Minutes < demonstration.DecideBefore)
            waiting.Add(decision with { Mark = $"ANSWER BY {At(start)}", Default = Default });

        foreach (var told in story.Told.GroupBy(x => (x.Kind, x.Time, Of: x.Facts.Subject ?? x.Facts.Convoy ?? x.Facts.Ship)))
        {
            var report = told.First();
            var isConvoy = report.Facts.Convoy == story.Plan.Id;
            var name = isConvoy ? story.Name : report.Facts.Ship is { } ship ? story.NameOf(ship) : "";
            var list = isConvoy ? convoy : ships;
            var key = $"{told.Key.Kind}:{told.Key.Time.Minutes}:{told.Key.Of}";
            switch (report.Kind)
            {
                case EventKind.Departed:
                    list.Add(Item(key, $"{name} has sailed", fleet, report.Time, report.Told));
                    break;
                case EventKind.Delayed:
                    list.Add(Item(key, $"{name} is delayed at sea", fleet, report.Time, report.Told));
                    break;
                case EventKind.Arrived:
                    list.Add(Item(key, $"{name} has arrived", fleet, report.Time, report.Told));
                    break;
                case EventKind.CommitmentJudged:
                    var what = report.Facts.Subject == story.Meeting.Id ? "Meeting" : facts.Commitments.Single(x => x.Id == report.Facts.Subject).Kind == CommitmentKind.Meeting ? "New meeting" : "Promised place";
                    officer.Add(Item(key, $"{what} {(report.Facts.Outcome != "KEPT" ? "missed" : what == "Promised place" ? "kept" : "held")}", "your staff", report.Time, report.Told));
                    break;
            }
        }
        foreach (var (reached, written) in story.Closings)
        {
            convoy.Add(Item($"national:{reached.Minutes}", $"National report · {Texts.ClosingOf(new Story(facts, reached))}", "your staff", reached, reached));
            convoy.Add(Item($"station:{reached.Minutes}", $"Station report from {story.To}", story.HolderName(story.Receiver), written, reached));
        }
        foreach (var letter in facts.Letters)
        {
            var item = Item(letter.Id, $"Letter from {story.NameOf(letter.From)}", story.NameOf(letter.From), letter.Sent, story.Told.First(x => x.Kind == EventKind.LetterSent && x.Facts.Subject == letter.Id).Told);
            if (letter.Answer is null) waiting.Add(item with { Mark = $"ANSWER BY {At(letter.ReplyBy)}", Default = "Without an answer: no reply. Nothing is promised." });
            else officer.Add(item with { Mark = "DONE", Subject = item.Subject + $" · {AnswerWord(letter)}" });
        }
        return [.. new InboxGroup[] { new("Needs your answer", waiting), new(story.Name, Newest(convoy)), new(story.NameOf(story.Officer), Newest(officer)), new("Single ships", Newest(ships)) }
            .Where(x => x.Items.Count > 0)];

        InboxItem Item(string key, string subject, string from, SimTime time, SimTime told) =>
            new(key, read.Contains(key) ? "read" : "NEW", subject, from, time, told, null, new(Place.Reading, key, subject));

        static IReadOnlyList<InboxItem> Newest(List<InboxItem> items) => [.. items.OrderByDescending(x => x.Reached)];
    }

    /// <returns>Null for an unknown key.</returns>
    public Reading? Read(string key)
    {
        if (Inbox().SelectMany(x => x.Items).FirstOrDefault(x => x.Key == key) is not { Target.Place: Place.Reading } item) return null;
        Link[] links = [new(Place.Convoy, story.Plan.Id, story.Name), new(Place.Person, story.Officer, story.NameOf(story.Officer)),
            new(Place.Promises, "", "Promises"), new(Place.Journal, story.Officer, "Journal")];
        var reading = new Reading(item.Subject, item.Times, "", null, [], links);
        if (facts.Letters.FirstOrDefault(x => x.Id == key) is { } letter) return Letter(letter, reading);
        var kind = key.Split(':')[0];
        var body = kind switch
        {
            "national" => texts.National(item.Reached),
            "station" => texts.Station(item.Happened),
            _ => Notice(key)
        };
        return reading with { Body = body, Links = kind == "station" ? [.. ReceiverLink, .. links] : links, Note = kind == "national" ? texts.StandingNow(story) : null };
    }

    private Reading Letter(LetterView letter, Reading reading)
    {
        reading = reading with { Body = texts.LetterText(letter) };
        if (letter.Answer is { } given)
        {
            var closed = given == LetterAnswer.NoReply ? $"Default taken: no reply, {At(letter.ReplyBy)}." : $"You answered: {AnswerWord(letter)}.";
            return reading with { Note = closed + " The letter is closed." };
        }
        var meeting = facts.Commitments.Single(x => x.Id == letter.Commitment);
        var promise = letter.Offer == CommitmentKind.Voyage ? "Promise a place in the next convoy." : $"Offer a new meeting at {story.NameOf(meeting.Station!)}.";
        AnswerChoice[] answers =
        [
            new(LetterAnswer.Explain, "Explain", letter.Offer == CommitmentKind.Voyage ? "Say why you kept her in port." : "Say why you needed her at sea."),
            new(LetterAnswer.Promise, "Promise", promise + " This opens a new promise.")
        ];
        var waiting = facts.Orders.LastOrDefault(x => x.Entry is null && x.Order.Command is AnswerLetter answer && answer.Letter == letter.Id).Order;
        var note = waiting is { Command: AnswerLetter { Answer: var chosen } }
            ? $"Answer given: {answers.Single(x => x.Answer == chosen).Label}. It takes effect at {At(now.Plus(1))}. You can change it until then."
            : $"ANSWER BY {At(letter.ReplyBy)} ({Until(now, letter.ReplyBy)}). Without an answer: no reply. Nothing is promised. DEFAULT";
        // At the last minute an answer still arrives in time, because it acts in the next one.
        return reading with { Note = note, Answers = answers };
    }

    private string Notice(string key)
    {
        var told = story.Told.Where(x => key == $"{x.Kind}:{x.Time.Minutes}:{x.Facts.Subject ?? x.Facts.Convoy ?? x.Facts.Ship}").ToList();
        var report = told[0];
        var names = story.NamesOf(told.Select(x => x.Facts.Ship).OfType<string>());
        var text = report.Kind switch
        {
            EventKind.Departed => Block("Sailed", $"{names} left {story.NameOf(report.Facts.From!)} for {story.NameOf(report.Facts.To!)}, {Cause(report.Reason)}.")
                + Block("Planned", $"To arrive {At(report.Facts.Planned!.Value)}. A planned time is an estimate.")
                + Block("Fuel", $"{told.Sum(x => x.Facts.Fuel ?? 0)} t. {story.NameOf(report.Facts.From!)} has {report.Facts.FuelLeft} t left."),
            EventKind.Delayed => Block("Delayed", $"{names}, at sea between {story.NameOf(report.Facts.From!)} and {story.NameOf(report.Facts.To!)}.")
                + Block("Reason", "The route was interrupted.") + Block("Not known", "What interrupted it, and when the ships will arrive."),
            EventKind.Arrived => Block("Arrived", $"{names} at {story.NameOf(report.Facts.Station!)}."
                + (report.Facts.Planned is { } planned ? $" Planned for {At(planned)}." : "")),
            // What she reads later does not change what she read then.
            _ => Block("Promise", texts.CommitmentLine(new(facts, report.Told), report))
        };
        return $"{At(report.Time)}\n\n{text}";
    }

    /// <summary>The fleet's plan, and the same without the officer the leader promised to meet.</summary>
    public string[][] EscortChoices => [[.. story.Plan.Escorts], [.. story.Plan.Escorts.Where(ship => ship != story.OfficersShip.Id)]];

    /// <summary>What happens without an instruction. A waiting order of the leader's can make the plan impossible.</summary>
    public string Default => facts.RefusalOf(facts.Sail(story.Plan.Escorts)) is not { } code
        ? $"Without an instruction the fleet's plan stands: sail with {story.NamesOf(story.Plan.Escorts)}."
        : $"Without an instruction the convoy stays in port, because the fleet's plan would be refused: {Refusal(code)} ({code})";

    public Decision Decision()
    {
        var ships = story.Plan.Escorts;
        var title = $"Instruct {story.NameOf(story.Plan.Fleet)} ({story.HolderName(facts.FleetPost)})";
        var minutes = Fleet.TravelMinutes(story.Miles, ships.Min(ship => facts.World.Escorts.Single(x => x.Id == ship).SpeedKnots));
        var isOpen = now.Minutes < demonstration.DecideBefore;
        var route = new Line("Route", $"{story.From} to {story.To}, {story.Miles} nautical miles, {Span(minutes)}.");
        if (story.Sailed is { } sailed)
            return new(title, "The convoy has sailed. Its escort can no longer be changed.", null,
                [new("The convoy", [route, new("Left", $"{At(sailed.Time)} with {story.NamesOf(story.Departures.Select(x => x.Facts.Ship!))}.")])], [], "");
        var leaves = new SimTime(Math.Max(demonstration.DecideBefore, now.Minutes + 1));
        var stock = facts.Stock(story.Plan.From)!;
        var background = new List<Section>
        {
            new("The convoy",
            [
                route,
                new("Planned", $"Leaves {At(leaves)}, arrives {At(leaves.Plus(minutes))}."),
                new("Promised", $"{Count(story.Promise.Escorts, "escort")} to {story.HolderName(story.Receiver)} by {At(story.Deadline)}.")
            ]),
            new("The escort",
            [
                new("Plan", $"The fleet plans to send {story.NamesOf(ships)}."),
                new("Others", "The fleet's other ships hold posts of their own and are not offered for this convoy.")
            ]),
            new("Who decides what",
            [
                new("Fleet", $"{story.HolderName(facts.FleetPost)} orders the escorts. Your instruction outranks that order."),
                new("Fuel", $"{story.From} has {stock.Fuel} t and keeps {stock.Reserve} t back. The sailing order releases the fuel."),
                new("Receiver", $"{story.HolderName(story.Receiver)} asked for the escorts and does not command them.")
            ])
        };
        if (story.Meeting.Outcome == Outcome.Open)
            background.Insert(2, new("What this crosses",
                [new("", $"{story.NameOf(story.Officer)}: a meeting with you at {story.NameOf(story.Meeting.Station!)}, {At(story.Meeting.Due)}, in person.")]));
        return new(title,
            isOpen ? $"Decide before {At(new(demonstration.DecideBefore))} ({Until(now, new(demonstration.DecideBefore))})" : "The fleet's own time to sail has passed.",
            isOpen && facts.IsUndecided ? Default : null, background,
            [Option(EscortChoices[0], $"Sail with {story.NamesOf(ships)}", isOpen), Option(EscortChoices[1], $"Sail with {story.NamesOf(EscortChoices[1])} only", false)],
            $"Takes effect {At(now.Plus(1))}, one minute after you confirm.");
    }

    private Choice Option(string[] ships, string title, bool isDefault)
    {
        var command = facts.Sail(ships);
        if (Foreseen(command) is { } warning) return Refused(command, title, isDefault, ships, warning);
        var forecast = facts.Expect(command).ToDictionary(x => x.Id);
        var missing = story.Promise.Escorts - ships.Length;
        var lines = new List<Line>
        {
            new("Escorts", $"{ships.Length} of {story.Promise.Escorts}. " + (missing > 0 ? $"{missing} short, by your instruction." : "None short.")),
            new("Fuel", $"{ships.Sum(ship => FuelFor(ship, story.Miles))} t, {FuelFor(ships[0], story.Miles)} t for each escort."),
            new(story.NameOf(story.Officer), WhereNext(story.OfficersShip, ships))
        };
        if (forecast.GetValueOrDefault(story.Meeting.Id) is { } meeting)
            lines.Add(new("Meeting", meeting.Outcome == Outcome.Kept ? "Can happen." : $"Cannot happen. {Fault(meeting)}"));
        if (forecast.GetValueOrDefault(story.Promise.Id) is { } promise)
            lines.Add(new("Promise", promise.Outcome == Outcome.Kept ? "Stays on course."
                : $"{Of(promise.Outcome)[2..]}. {Fault(promise)}" + (promise.IsLeadersFault ? $" {story.HolderName(story.Receiver)} would be cooler towards you." : "")));
        return new(title, isDefault, ships, [.. lines, .. NotKnown(command)], null);

        static string Fault(Forecast forecast) => forecast.IsLeadersFault ? "You would be the cause." : "You would not be the cause.";
    }

    /// <summary>What a ship does in the next minute if the convoy sails with these escorts.</summary>
    private string WhereNext(Ship ship, string[] sailing)
    {
        if (facts.PortOf(ship) is not { } port) return story.GoneFrom(ship) is { } left ? $"Has left {story.NameOf(left)}." : "Is at sea.";
        if (sailing.Contains(ship.Id)) return $"Leaves {story.NameOf(port)} {At(now.Plus(1))}.";
        var other = facts.Waiting.Select(x => x.Command).OfType<DispatchEscort>().LastOrDefault(x => x.Escort.Value == ship.Id);
        return other is not null && facts.ActsBesideNewSailing(other)
            ? $"Leaves {story.NameOf(port)} for {story.NameOf(other.Destination.Value)} {At(now.Plus(1))}, by your other order." : $"Stays at {story.NameOf(port)}.";
    }

    private Choice Refused(Command command, string title, bool isDefault, string[] ships, string warning) => new(title, isDefault, ships,
        [new("Effect", facts.ReplacedBy(command) is { } waiting ? $"None. Your waiting order stays: {What(waiting)}."
            : facts.AtSea(command).Any() ? "None if it is refused. Otherwise it is carried out." : "None. A refused order changes nothing.")], warning);

    /// <summary>
    /// A refusal the leader can see coming, from the present state and her own waiting orders. A ship at sea may be in
    /// port one minute later, when the order acts. Nobody can tell the leader, so the text says the same in every minute.
    /// </summary>
    private string? Foreseen(Command command)
    {
        if (facts.RefusalOf(command) is not { } code) return null;
        // The desk does not take an order that would first cancel a waiting one.
        return facts.AtSea(command).Select(x => x.Id).ToList() is { Count: > 0 } ships && facts.ReplacedBy(command) is null
            ? $"{story.NamesOf(ships)} {(ships.Count == 1 ? "is" : "are")} at sea. This order is refused unless every ship it needs is in port when it acts. Even then it can be refused for another reason. ({code})"
            : $"This order would be refused: {Refusal(code)} ({code})";
    }

    /// <summary>An order for a ship at sea may act after all, before this one.</summary>
    private IEnumerable<Line> NotKnown(Command command) => facts.UnsureBefore(command)
        .Select(x => new Line("Not known", $"Whether your waiting order acts first and takes fuel or a ship that this one needs: {What(x)}."));

    public IReadOnlyList<ShipChoice> Ships() => [.. facts.ShipsOfHers.Where(ship => ship.Fleet == story.Plan.Fleet)
        .Select(ship => (Ship: ship, Port: facts.PortOf(ship))).Where(x => x.Port is not null)
        .Select(x => new ShipChoice(x.Ship.Id, story.NameOf(x.Ship.Id), [.. facts.World.Routes
            .Where(route => route.From == x.Port && facts.IsOwnStation(route.To)).Select(route => (route.To, story.NameOf(route.To)))]))];

    /// <summary>What sending one ship would mean. Null for a ship that is not hers, or an unknown station.</summary>
    public Choice? Ship(string shipId, string station)
    {
        if (facts.ShipsOfHers.FirstOrDefault(x => x.Id == shipId) is not { } ship || facts.World.Stations.All(x => x.Id != station)) return null;
        var command = new DispatchEscort(new(shipId), new(station));
        var title = $"Send {story.NameOf(shipId)} to {story.NameOf(station)}";
        if (Foreseen(command) is { } warning) return Refused(command, title, false, [shipId], warning);
        // An order that is not refused has a port and a route.
        var port = facts.PortOf(ship)!;
        var miles = facts.World.Routes.Single(x => (x.From, x.To) == (port, station)).DistanceNm;
        var minutes = Fleet.TravelMinutes(miles, ship.SpeedKnots);
        var lines = new List<Line>
        {
            new("Route", $"{story.NameOf(port)} to {story.NameOf(station)}, {miles} nautical miles, {Span(minutes)}."),
            new("Planned", $"Leaves {At(now.Plus(1))}, arrives {At(now.Plus(1 + minutes))}."),
            new("Fuel", $"{FuelFor(shipId, miles)} t.")
        };
        if (shipId == story.OfficersShip.Id && facts.Expect(command).Any(x => x.Id == story.Meeting.Id && x.Outcome == Outcome.Missed))
            lines.Add(new("Meeting", $"Your meeting with {story.NameOf(story.Officer)} cannot happen."));
        if (now.Minutes < demonstration.DecideBefore && facts.IsPlanStanding && story.Plan.Escorts.Contains(shipId))
            lines.Add(new(story.Name, $"The fleet's plan needs {story.NameOf(shipId)} and could then not be carried out."));
        return new(title, false, [shipId], [.. lines, .. NotKnown(command)], null);
    }

    public IReadOnlyList<OrderRow> Orders() => [.. facts.Orders.Reverse().Select(x =>
    {
        var (order, entry) = x;
        var row = new OrderRow($"{order.Issuer}:{order.Number}", Given(order, entry), order.Issuer == facts.Leader ? "You, in person" : order.Issuer == facts.LeadersOffice ? "Your office"
                : $"{story.NameOf(facts.World.Posts.Single(x => x.Id == order.Issuer).Of)} command",
            What(order.Command), "", entry is null ? $"takes effect {At(now.Plus(1))}" : At(entry.Time), order.AskedLeader is null ? "You" : "You, by letting the fleet's plan stand", null);
        return entry switch
        {
            null => row with { State = "… Waiting" },
            OrderCarriedOut => row with { State = "✓ In force" },
            OrderReplaced => row with { State = "↺ Replaced" },
            _ => row with
            {
                State = "✕ Refused",
                Refusal =
                [
                    new("Ordered", $"{What(order.Command)}, given {row.Given}."),
                    new("Refused", $"{At(entry.Time)}, when the order was to act."),
                    new("Why", $"{Refusal(((OrderRefused)entry).Code)} ({((OrderRefused)entry).Code})"),
                    new("Changed", "Nothing. No ship was held and no fuel was charged."),
                    new("You can", "Give another instruction, or leave it as it is.")
                ]
            }
        };
    })];

    public IReadOnlyList<PromiseRow> Promises()
    {
        var rows = new List<PromiseRow>();
        if (facts.Promise is { } promise)
        {
            var link = story.Closings is [var first, ..] ? new Link(Place.Reading, $"national:{first.Reached.Minutes}", "Report") : new Link(Place.Convoy, story.Plan.Id, story.Name);
            rows.Add(new(promise.Id, story.HolderName(story.Receiver), $"{Count(promise.Asked, "escort")} with {story.Name} at {story.To}", At(promise.Deadline),
                promise.Outcome == Outcome.Open ? Until(now, promise.Deadline) : "", Of(promise.Outcome), promise.Outcome == Outcome.Open ? Course() : Capital(Cause(story.Judged!.Reason)), link));
        }
        foreach (var commitment in facts.Commitments)
            rows.Add(new(commitment.Id, story.NameOf(commitment.To), story.Title(commitment), At(commitment.Due), commitment.Outcome == Outcome.Open ? Until(now, commitment.Due) : "",
                Of(commitment.Outcome), Detail(commitment), new(Place.Person, commitment.To, story.NameOf(commitment.To))));
        return rows;
    }

    /// <summary>How the convoy promise stands, from planned times and what the leader was told.</summary>
    private string Course()
    {
        if (story.Arrived is not null) return $"Arrived. Judged at {At(story.Deadline)}";
        if (story.Delayed is not null) return "At risk: delayed, no new arrival time";
        if (story.Sailed is not { } sailed) return now.Minutes < demonstration.DecideBefore ? "Not sailed yet" : "At risk: not sailed";
        if (sailed.Facts.Planned > story.Deadline) return "Cannot be kept: the planned arrival is too late";
        return story.Departures.Count < story.Promise.Escorts ? $"Will be {story.Promise.Escorts - story.Departures.Count} short" : "On course";
    }

    private string Detail(CommitmentView commitment)
    {
        if (commitment.Outcome == Outcome.Kept) return "Both were present";
        if (commitment.Outcome != Outcome.Open)
            return $"{(commitment.IsMakersFault ? "You are the cause" : "You are not the cause")} · {(commitment.IsSettled ? "settled" : "not settled")}";
        if (commitment.Kind == CommitmentKind.Voyage) return "Waits for the next convoy";
        if (commitment.Id != story.Meeting.Id) return "Not arranged yet";
        var port = facts.PortOf(story.OfficersShip);
        return port == commitment.Station ? "On course" : port is null ? $"Cannot be kept: {story.NameOf(commitment.To)} is at sea" : $"At risk: {story.NameOf(commitment.To)} is at {story.NameOf(port)}";
    }

    public Panel? Panel(Place place, string id) => place switch
    {
        Place.Station when facts.World.Stations.Any(x => x.Id == id) => StationPanel(id),
        Place.Convoy when id == story.Plan.Id => ConvoyPanel(),
        Place.Person when facts.World.Characters.Any(x => x.Id == id && x.Government == facts.Government && x.Escort is not null) => new OfficerPage(facts, story, texts, What).Of(id),
        Place.Fleet when id == story.Plan.Fleet => FleetPanel(),
        _ => null
    };

    private Panel StationPanel(string id)
    {
        var owner = story.NameOf(facts.World.Stations.Single(x => x.Id == id).Government);
        if (facts.Stock(id) is not { } stock) return new(story.NameOf(id), [new("Belongs to", owner), new("Not known", "Its commander, its stores and its ships")], []);
        var ships = ShipsIn(id).ToList();
        var lines = new List<Line> { new("Belongs to", owner), new("Commander", story.HolderName(CommandOf(id))), new("Fuel", $"{stock.Fuel} t, {stock.Reserve} t kept back"), new("In port", story.NamesOf(ships.Select(x => x.Id))) };
        if (id == facts.LeadersPort)
            lines.Insert(0, new("You", ships.Select(x => story.PersonOf(x.Id)).OfType<string>().Where(x => x != facts.Leader).ToList() is { Count: > 0 } people
                ? $"You are here, with {story.NamesOf(people)}" : "You are here. No officer is with you"));
        if (story.Sailed is not { } sailed) { if (id == story.Plan.From && now.Minutes < demonstration.DecideBefore && facts.IsUndecided) lines.Add(new("Due out", $"{story.Name}, by the fleet's plan {At(new(demonstration.DecideBefore))}")); }
        else if (story.Arrived is null && id == story.Plan.To) lines.Add(new("Due in", story.Delayed is null ? $"{story.Name}, planned {At(sailed.Facts.Planned!.Value)}" : $"{story.Name}, delayed, no new arrival time"));
        if (id == story.Plan.To) lines.Add(new("Promise", texts.PromiseLine(story)));
        if (id == story.Meeting.Station) lines.Add(new("Promise", texts.MeetingLine(story)));
        return new(story.NameOf(id), lines, [.. ships.Select(x => story.PersonOf(x.Id)).Append(facts.HolderOf(CommandOf(id))).OfType<string>().Distinct().Select(PersonLink), new(Place.Convoy, story.Plan.Id, story.Name), FleetLink]);
    }

    private Panel ConvoyPanel()
    {
        var lines = new List<Line> { new("Status", story.Status), new("Route", $"{story.From} to {story.To}, {story.Miles} nautical miles"), new("Fleet", story.NameOf(story.Plan.Fleet)) };
        if (story.Sailed is { } sailed)
        {
            lines.Add(new("Left", At(sailed.Time)));
            lines.Add(new("Planned", $"{At(sailed.Facts.Planned!.Value)}, an estimate"));
            lines.Add(new("Arrived", story.Arrived is { } arrived ? $"{At(arrived.Time)}, {Against(arrived.Time, story.Deadline)} for the deadline" : story.Delayed is null ? "Not yet" : "Not known. No new arrival time was given"));
            lines.Add(new("Escorts", $"{story.Departures.Count} of {story.Promise.Escorts} asked: {story.NamesOf(story.Departures.Select(x => x.Facts.Ship!))}"));
            lines.Add(new("Fuel", $"{story.Fuel} t. {story.From} had {sailed.Facts.FuelLeft + story.Fuel} t, then {sailed.Facts.FuelLeft} t"));
        }
        else
        {
            lines.Add(new("Escorts", $"Planned: {story.NamesOf(story.Plan.Escorts)}"));
        }
        lines.Add(new("Promise", $"{Of(facts.Promise!.Outcome)}. {Promises()[0].Detail}. Due {At(story.Deadline)}"));
        lines.Add(new("Last word", story.LastWord is { } word ? $"{(word.Kind == EventKind.Departed ? "Sailed" : word.Kind == EventKind.Delayed ? "Delayed, the route was interrupted" : "Arrived")}, {At(word.Time)}" : "None"));
        List<Link> links = [PersonLink(story.Officer), .. ReceiverLink, FleetLink, new(Place.Promises, story.Promise.Id, "Promises")];
        if (story.Closings is [.., var last]) links.Add(new(Place.Reading, $"national:{last.Reached.Minutes}", "National report"));
        return new(story.Name, lines, links);
    }

    private Panel FleetPanel()
    {
        var ships = facts.ShipsOfHers.Where(x => x.Fleet == story.Plan.Fleet).ToList();
        return new(story.NameOf(story.Plan.Fleet),
        [
            new("Commander", story.HolderName(facts.FleetPost)),
            .. ships.Select(ship => new Line(story.NameOf(ship.Id), Capital(story.WhereNow(ship)))),
            new("Plan", $"{story.Name} with {story.NamesOf(story.Plan.Escorts)}"),
            new("Orders", "Sails convoys and sends single ships. Your instruction outranks its own order.")
        ], [.. ships.Select(x => story.PersonOf(x.Id)).Append(facts.HolderOf(facts.FleetPost)).OfType<string>().Distinct().Select(PersonLink)], CanInstruct: now.Minutes < demonstration.End);
    }

    public Reading Journal() => new($"Journal of {story.NameOf(story.Officer)}", At(now), texts.Journal(now), null, [],
        [PersonLink(story.Officer), .. story.Letter is { Answer: null } letter ? [new Link(Place.Reading, letter.Id, "Read the letter")] : Array.Empty<Link>()]);

    public Column Column(RunKind kind)
    {
        var acted = facts.Orders.Where(x => x.Entry is OrderCarriedOut && x.Order.Command is not AnswerLetter).ToList();
        var sail = facts.Sailings.LastOrDefault(x => x.Entry is OrderCarriedOut).Order;
        var withHer = story.Departures.Any(x => x.Facts.Ship == story.OfficersShip.Id);
        // The three scripted branches. Refused and replaced orders changed nothing. Only an order that took
        // one of its ships can keep the convoy from sailing on time, so one sailing order alone was on time.
        var onScript = !facts.IsCut && acted.Count == 1 && sail is not null && (withHer || kind == RunKind.Calm);
        // After a cut nobody can say whether another order acted.
        var heading = facts.IsCut ? "" : !onScript ? "Off the script" : withHer ? story.Delayed is null ? "All escorts" : "All escorts, interrupted" : $"Without {story.NameOf(story.Officer)}";
        var officer = story.NameOf(story.Officer);
        var receiver = facts.HolderOf(story.Receiver);
        var meeting = facts.Commitments.Single(x => x.Id == story.Meeting.Id);
        var made = facts.Commitments.Where(x => x.Id != meeting.Id).ToList();
        var letter = story.Letter;
        var answered = letter is null ? null : story.Told.FirstOrDefault(x => x.Kind == EventKind.LetterClosed && x.Facts.Subject == letter.Id);
        return new(heading, onScript,
        [
            new("Your instruction", sail is null ? "No convoy order acted" : sail.AskedLeader is not null ? "None: the fleet's plan stood" : $"Sail with {story.NamesOf(ShipsOf(sail.Command))}"),
            new("Escorts sailed", $"{story.Departures.Count} of {story.Promise.Escorts}"),
            new("Fuel", story.Sailed is { } sailed ? $"{story.Fuel} t in {Count(story.Departures.Count, "charge")}, {sailed.Facts.FuelLeft} t left" : "None"),
            new("Convoy arrived", story.Arrived is { } arrived ? $"{At(arrived.Time)}, {Against(arrived.Time, story.Deadline)}" : "No"),
            new("Delay", story.Delayed is null ? "None" : "1, the route was interrupted"),
            new($"Promise to {story.HolderName(story.Receiver)}", $"{Of(facts.Promise!.Outcome)}, {(story.Judged is { } judged ? Cause(judged.Reason) : "not judged")}"),
            new($"Meeting with {officer}", $"{Of(meeting.Outcome)}{(meeting.Outcome == Outcome.Missed && meeting.IsMakersFault ? ", you are the cause" : "")}"),
            new($"{officer}'s letter", letter is null ? "None" : $"{Capital(AnswerWord(letter))}{(answered is null ? "" : $", {At(answered.Time)}")}"),
            new("Meeting settled", meeting.Outcome == Outcome.Kept ? "Was kept" : meeting.IsSettled ? "Yes" : "No"),
            new("New promises", made.Count == 0 ? "None" : string.Join(", ", made.Select(x => $"{story.Title(x)}: {Of(x.Outcome)}"))),
            new(officer, Capital(Of(facts.StandingOf(story.Officer)))),
            new(story.HolderName(story.Receiver), receiver is null ? "Vacant" : Capital(Of(facts.StandingOf(receiver)))),
            new("Orders refused", $"{facts.Refused}"),
            new("Counted", Texts.Counted(story))
        ]);
    }

    public string What(Command command) => command switch
    {
        SailConvoy sail => $"Sail {Story.ConvoyName(sail.Convoy.Value)} with {story.NamesOf(ShipsOf(sail))}",
        DispatchEscort one => $"Send {story.NameOf(one.Escort.Value)} to {story.NameOf(one.Destination.Value)}",
        AnswerLetter answer => $"Answer {(facts.Letters.FirstOrDefault(x => x.Id == answer.Letter) is { } letter ? $"{story.NameOf(letter.From)}'s letter" : "a letter you do not have")}: {(answer.Answer == LetterAnswer.Explain ? "explain" : "promise")}",
        AppointOfficer appoint => $"Appoint {story.NameOf(appoint.Officer)} to command {(facts.World.Posts.FirstOrDefault(x => x.Id == appoint.Post) is { } post ? story.NameOf(post.Of) : appoint.Post)}",
        SetFuelReserve reserve => $"Keep {reserve.Tonnes} t of fuel back at {story.NameOf(reserve.Station.Value)}",
        SetReserve reserve => $"Keep {reserve.Amount} of {reserve.Good} back at {story.NameOf(reserve.Station.Value)}",
        LayDownHull lay => $"Lay down a hull ({lay.Hull}) at {story.NameOf(lay.Station.Value)} for {story.NameOf(lay.Fleet.Value)}",
        MoveFleet move => $"Send {story.NameOf(move.Fleet.Value)} from {story.NameOf(move.From.Value)} to {story.NameOf(move.To.Value)}",
        SetShipment { Amount: 0 } set => $"End the daily shipments of {set.Good} from {story.NameOf(set.From.Value)} to {story.NameOf(set.To.Value)}",
        SetShipment set => $"Send {set.Amount} {set.Good} from {story.NameOf(set.From.Value)} to {story.NameOf(set.To.Value)} every day",
        SendCargo send => $"Send {send.Goods} from {story.NameOf(send.From.Value)} to {story.NameOf(send.To.Value)}",
        BeginProject begin => $"Begin the project for {story.NameOf(begin.Station.Value)}",
        SetFleetPriority priority => $"Give {story.NameOf(priority.Fleet.Value)} priority {priority.Priority} for fuel",
        SetFleetDelegation delegation => $"{(delegation.IsDelegated ? "Let" : "No longer let")} {story.NameOf(delegation.Fleet.Value)} decide on its convoys alone",
        _ => throw new NotSupportedException(command.GetType().Name)
    };

    /// <summary>An order acts one minute after it was given.</summary>
    private string Given(Order order, CampaignEntry? entry) => At(entry is null ? now : entry.Time.Plus(-1));

    private static string AnswerWord(LetterView letter) => letter.Answer switch
    {
        LetterAnswer.Explain => "you explained",
        LetterAnswer.Promise => "you promised",
        LetterAnswer.NoReply => "no reply",
        _ => "not answered yet"
    };

    private Post CommandOf(string station) => facts.World.Posts.Single(x => x.Kind == Post.StationKind && x.Of == station);
    private IEnumerable<Ship> ShipsIn(string station) => facts.ShipsOfHers.Where(ship => facts.PortOf(ship) == station);
    private Link PersonLink(string id) => new(Place.Person, id, story.NameOf(id));
    private IEnumerable<Link> ReceiverLink => facts.HolderOf(story.Receiver) is { } holder ? [PersonLink(holder)] : [];
    private Link FleetLink => new(Place.Fleet, story.Plan.Fleet, story.NameOf(story.Plan.Fleet));
    private long FuelFor(string ship, int miles) => Fleet.From(demonstration.Scenario).FuelFor(new(ship), miles);
    private static IEnumerable<string> ShipsOf(Command command) => command switch { SailConvoy sail => sail.Escorts.Select(x => x.Value), DispatchEscort one => [one.Escort.Value], _ => [] };
    private static bool Same(string a, string b, string x, string y) => (a, b) == (x, y) || (a, b) == (y, x);
}
