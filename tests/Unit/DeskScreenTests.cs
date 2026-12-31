using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>What the leader is shown, and what she must not be shown.</summary>
public class DeskScreenTests
{
    private static readonly string[] Both = ["sh-a1", "sh-a2"], WithoutHer = ["sh-a2"];
    private const string Letter = "letter:me-1";

    private static Desk.Desk Open(RunKind kind = RunKind.Calm, int delay = 720, DeskStore? store = null, int news = 0, Action<JsonNode>? change = null)
    {
        var sample = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/convoy.json")))!;
        sample["fixture"]!["disruptions"]![0]!["delay"] = delay;
        sample["newsDelay"] = news;
        change?.Invoke(sample);
        var scenario = new JsonScenarioSource(allowFixture: true).Load(new MemoryStream(Encoding.UTF8.GetBytes(sample.ToJsonString())));
        var campaign = Campaign.Start(scenario, 7);
        campaign.AdvanceTo(new(14399));
        return Desk.Desk.Open(Demonstration.Convoy(scenario, campaign.Save()), store ?? new(), kind);
    }

    [Fact]
    public void The_journal_says_when_older_days_are_not_kept()
    {
        var whole = Open();
        var brief = Open(change: sample => sample["historyDays"] = 2);
        foreach (var desk in new[] { whole, brief })
        {
            Assert.DoesNotContain("no longer kept", desk.Journal.Body, StringComparison.Ordinal);
            Assert.True(desk.InstructConvoy(Both).IsQueued);
            To(desk, 25000);
        }
        // Minute 25,000 is on day 18.
        Assert.Contains("Days before Day 16 are no longer kept. Only what still matters", Flat(brief.Journal.Body), StringComparison.Ordinal);
        Assert.DoesNotContain("no longer kept", whole.Journal.Body, StringComparison.Ordinal);
        // She sailed on day 11, and the convoy's voyage still matters.
        Assert.Contains("sailed from Amber Quay for Saltmere", Flat(brief.Journal.Body), StringComparison.Ordinal);
        Assert.All(brief.Journal.Body.Split('\n'), line => Assert.InRange(line.Length, 0, 79));
    }

    /// <summary>Nine records are less than the sample leaves in two days, so the number cuts and not the period.</summary>
    [Fact]
    public void The_journal_says_when_the_number_of_records_cut_the_days()
    {
        var desk = Open(change: sample => sample["historyDays"] = 2);
        desk.Campaign.MostRecords = 9;
        Assert.True(desk.InstructConvoy(Both).IsQueued);
        To(desk, 17000);
        Assert.True(desk.Campaign.View().History.IsShorter);
        Assert.Contains("are no longer kept, because there were too many records.", Flat(desk.Journal.Body), StringComparison.Ordinal);
    }

    /// <summary>
    /// The leader sends Plover away on day 10, and so the convoy cannot sail. With one day kept that order is gone, and
    /// the page may neither clear her nor offer another choice.
    /// </summary>
    [Fact]
    public void The_end_blames_nobody_when_older_days_are_not_kept()
    {
        Desk.Desk Play(Action<JsonNode>? change)
        {
            var desk = Open(change: change);
            Assert.True(desk.InstructShip("sh-a2", "st-a2").IsQueued);
            DeskTests.LetStand(desk);
            desk.Advance(100_000);
            Assert.True(desk.IsFinished);
            return desk;
        }
        var whole = Play(null).Ending!;
        Assert.Contains(whole, x => x.Label == "Missed" && x.Text.Contains("You had sent Plover away alone. That was your doing.", StringComparison.Ordinal));
        Assert.DoesNotContain(whole, x => x.Label == "Older days");

        var brief = Play(sample => sample["historyDays"] = 1).Ending!;
        Assert.Contains(brief, x => x.Label == "Older days" && x.Text.Contains("are not kept", StringComparison.Ordinal));
        Assert.EndsWith("The convoy never sailed.", brief.First(x => x.Label == "Missed" && x.Text.Contains("escorts by", StringComparison.Ordinal)).Text, StringComparison.Ordinal);
        Assert.DoesNotContain(brief, x => x.Label is "You also" or "The other choice");

        // A promise that was kept needs no such excuse.
        var kept = Open(change: sample => sample["historyDays"] = 1);
        Sails(kept, Both);
        Assert.EndsWith("it is missing here.", End(kept).Single(x => x.StartsWith("Older days", StringComparison.Ordinal)), StringComparison.Ordinal);
    }

    /// <summary>Teal is sent away on day 11. With one day kept that order is gone, and her page may not say that there was none.</summary>
    [Fact]
    public void An_officers_page_says_when_older_orders_are_not_kept()
    {
        var desk = Open(change: sample => sample["historyDays"] = 1);
        string Told() => On(desk.Panel(Place.Person, "ch-a1")!).Single(x => x.StartsWith("Told", StringComparison.Ordinal));
        Assert.Equal("Told: Nothing by your office yet", Told());
        Gives(desk, "sh-a1", "st-a2");
        DeskTests.LetStand(desk);
        To(desk, 14500);
        Assert.Contains("orders to sail: Send Teal to Saltmere", Told(), StringComparison.Ordinal);
        End(desk);
        Assert.Equal("Told: Nothing by your office on the days that are kept", Told());
    }

    /// <summary>Another convoy of hers sails after the first. What the screens say of her convoy must not turn to it.</summary>
    [Fact]
    public void Another_convoy_of_hers_is_not_taken_for_this_one()
    {
        var desk = Open(change: sample =>
        {
            sample["fixture"]!["convoys"]!.AsArray().Add(new JsonObject { ["id"] = "cv-2", ["fleet"] = "fl-a", ["from"] = "st-a1", ["to"] = "st-a2", ["escorts"] = new JsonArray("sh-a3") });
        });
        Assert.True(desk.InstructConvoy(Both).IsQueued);
        To(desk, 14450);
        Assert.True(desk.Campaign.Submit(new("po-af", desk.Campaign.NextNumber("po-af"), new SailConvoy(new("cv-2"), [new("sh-a3")])) { InstructedBy = "leader:gov-a" }).IsQueued);
        To(desk, 14460);
        Assert.Contains(desk.Orders, x => (x.What, x.State) == ("Sail Convoy CV-2 with Marrow", "✓ In force"));
        desk.Advance(100_000);
        Assert.Equal("Sail with Teal and Plover", desk.Column!.Rows.Single(x => x.Label == "Your instruction").Text);
        Assert.False(desk.Column.IsOnScript);
        Assert.Contains("to send Teal and Plover with", desk.Ending![0].Text, StringComparison.Ordinal);
    }

    /// <summary>Teal stays when the first convoy leaves and sails with the second.</summary>
    [Fact]
    public void The_journal_names_the_convoy_she_sailed_with()
    {
        var desk = Open(change: sample => sample["fixture"]!["convoys"]!.AsArray().Add(new JsonObject
        { ["id"] = "cv-2", ["fleet"] = "fl-a", ["from"] = "st-a1", ["to"] = "st-a2", ["escorts"] = new JsonArray("sh-a1") }));
        Sails(desk, WithoutHer);
        To(desk, 14450);
        Assert.True(desk.Campaign.Submit(new("po-af", desk.Campaign.NextNumber("po-af"), new SailConvoy(new("cv-2"), [new("sh-a1")])) { InstructedBy = "leader:gov-a" }).IsQueued);
        To(desk, 14460);
        Assert.Contains("for Saltmere with Convoy CV-2,", Flat(desk.Journal.Body), StringComparison.Ordinal);
        Assert.Contains("left out of Convoy CV-1,", Flat(desk.Journal.Body), StringComparison.Ordinal);
    }

    /// <summary>Every command there is, so that a new one cannot break the list again.</summary>
    [Fact]
    public void The_orders_list_can_show_every_command()
    {
        var desk = Open();
        Command[] commands =
        [
            new AppointOfficer("ch-a4", "po-a1"), new SetFuelReserve(new("st-a1"), 50), new SetFleetPriority(new("fl-a"), 2), new SetFleetDelegation(new("fl-a"), true),
            new SetReserve(new("st-a1"), "steel", 5), new LayDownHull(new("st-a1"), "escort", new("fl-a")), new BeginProject(new("st-a1")),
            new SendCargo(new("st-a1"), new("st-a2"), new([KeyValuePair.Create("steel", 5L)])),
            new SetShipment(new("st-a1"), new("st-a2"), "steel", 5), new SetShipment(new("st-a1"), new("st-a2"), "steel", 0),
            new MoveFleet(new("fl-a"), new("st-a1"), new("st-a2")), new SetAccess("gov-b", true), new SetAccess("gov-b", false),
            new StayAt(new("fl-a"), new("st-a1"), new("st-a2"), 3), new RecallFleet(new("fl-a"), new("st-a2"))
        ];
        foreach (var command in commands) Assert.True(desk.Campaign.Submit(new("leader:gov-a", desk.Campaign.NextNumber("leader:gov-a"), command)).IsQueued, command.ToString());
        Assert.Equal(["Appoint Fulmar to command Amber Quay", "Keep 50 t of fuel back at Amber Quay", "Give First Flotilla priority 2 for fuel", "Let First Flotilla decide on its convoys alone",
                "Keep 5 of steel back at Amber Quay", "Lay down a hull (escort) at Amber Quay for First Flotilla", "Begin the project for Amber Quay", "Send 5 steel from Amber Quay to Saltmere",
                "Send 5 steel from Amber Quay to Saltmere every day", "End the daily shipments of steel from Amber Quay to Saltmere", "Send First Flotilla from Amber Quay to Saltmere", "Let the warships of Birch Compact use our stations", "No longer let the warships of Birch Compact use our stations",
                "Send First Flotilla from Amber Quay to stay in the waters of Saltmere for 3 days", "Call First Flotilla back from the waters of Saltmere"],
            desk.Orders.Reverse().Select(x => x.What));
        Assert.All(desk.Orders, x => Assert.Equal("Your office", x.Through));
        desk.Advance(1);
        Assert.Equal(commands.Length, desk.Orders.Count);
        // An answer to a letter that has not come. The window never gives one.
        Assert.True(desk.Campaign.Submit(new("ch-a0", desk.Campaign.NextNumber("ch-a0"), new AnswerLetter(Letter, LetterAnswer.Explain))).IsQueued);
        Assert.Equal("Answer a letter you do not have: explain", desk.Orders[0].What);
        // Those above, and the three that other tests show.
        Assert.Equal(commands.DistinctBy(x => x.GetType()).Count() + 3, typeof(Command).Assembly.GetTypes().Count(x => x.IsSubclassOf(typeof(Command))));
    }

    private static void To(Desk.Desk desk, long minute) => desk.Advance(minute - desk.Now.Minutes);

    /// <summary>Everything a scene can draw, as text.</summary>
    private static string Shown(Desk.Desk desk)
    {
        var text = new StringBuilder();
        void Add(object? screen) => text.Append(JsonSerializer.Serialize(screen)).Append('\n');
        Add(desk.Top);
        Add(desk.Map);
        foreach (var kind in Enum.GetValues<ListKind>()) Add(desk.List(kind));
        Add(desk.Inbox);
        Add(desk.Decision);
        Add(desk.Orders);
        Add(desk.Promises);
        Add(desk.Journal);
        Add(desk.Column);
        Add(desk.Ending);
        Add(desk.Question?.Text);
        foreach (var ship in desk.Ships)
        {
            Add(ship);
            foreach (var (station, name) in ship.Destinations) Add((name, desk.Ship(ship.Ship, station)!).ToString());
        }
        foreach (var station in desk.Map.Stations) Add(desk.Panel(Place.Station, station.Id));
        foreach (var person in new[] { "ch-a1", "ch-a2", "ch-a3", "ch-a4" }) Add(desk.Panel(Place.Person, person));
        Add(desk.Panel(Place.Convoy, "cv-1"));
        Add(desk.Panel(Place.Fleet, "fl-a"));
        foreach (var item in desk.Inbox.SelectMany(x => x.Items)) Add(desk.Read(item.Key));
        return text.ToString();
    }

    private static string Body(Desk.Desk desk, string key) => desk.Read(key)!.Body.ReplaceLineEndings("\n");

    /// <summary>A text without its line breaks.</summary>
    private static string Flat(string body) => string.Join(' ', body.Split((char[])[' ', '\n'], StringSplitOptions.RemoveEmptyEntries));
    private static void Gives(Desk.Desk desk, string ship, string station) => Assert.True(desk.InstructShip(ship, station).IsQueued);
    private static void Sails(Desk.Desk desk, string[] escorts) => Assert.True(desk.InstructConvoy(escorts).IsQueued);

    [Fact]
    public void The_desk_does_not_show_an_interruption_before_it_strikes()
    {
        var (calm, interrupted) = (Open(), Open(RunKind.Interrupted));
        foreach (var desk in new[] { calm, interrupted }) desk.InstructConvoy(Both);
        foreach (var minute in new[] { 14399, 14400, 14998, 14999 })
        {
            To(calm, minute);
            To(interrupted, minute);
            Assert.Equal(Shown(calm), Shown(interrupted));
        }
        To(calm, 15000);
        To(interrupted, 15000);
        Assert.NotEqual(Shown(calm), Shown(interrupted));
    }

    [Fact]
    public void The_desk_does_not_show_how_long_a_delay_is()
    {
        var (shorter, longer) = (Open(RunKind.Interrupted, 720), Open(RunKind.Interrupted, 1440));
        foreach (var desk in new[] { shorter, longer }) desk.InstructConvoy(Both);
        // The shorter one ends at 16320.
        foreach (var minute in new[] { 15000, 15600, 15840, 16319 })
        {
            To(shorter, minute);
            To(longer, minute);
            Assert.Equal(Shown(shorter), Shown(longer));
        }
        To(shorter, 16320);
        To(longer, 16320);
        Assert.NotEqual(Shown(shorter), Shown(longer));
    }

    [Fact]
    public void The_desk_does_not_show_what_another_government_does()
    {
        var (quiet, busy) = (Open(), Open());
        Assert.True(busy.Campaign.Submit(new("po-bf", 1, new DispatchEscort(new("sh-b1"), new("st-b2")))).IsQueued);
        foreach (var desk in new[] { quiet, busy }) desk.InstructConvoy(Both);
        foreach (var minute in new[] { 14399, 14400, 15600, 15840 })
        {
            To(quiet, minute);
            To(busy, minute);
            Assert.Equal(Shown(quiet), Shown(busy));
        }
        Assert.NotEqual(quiet.Checksum, busy.Checksum);
        Assert.Null(quiet.Panel(Place.Person, "ch-b1"));
        Assert.Equal([new("Belongs to", "Birch Compact"), new("Not known", "Its commander, its stores and its ships")], quiet.Panel(Place.Station, "st-b1")!.Lines);
    }

    [Theory]
    [InlineData(0, "✕ Missed", "✓ Kept")]
    [InlineData(1, "✓ Kept", "◐ Partly kept")]
    public void Each_choice_ends_as_it_said(int index, string meeting, string promise)
    {
        var desk = Open();
        var choice = desk.Decision.Choices[index];
        string Effect(string label) => choice.Effects.Single(x => x.Label == label).Text;
        Assert.Null(choice.Warning);
        Assert.Equal(index == 0, choice.IsDefault);
        Assert.StartsWith(meeting[2..] == "Kept" ? "Can happen" : "Cannot happen. You would be the cause", Effect("Meeting"), StringComparison.Ordinal);
        Assert.StartsWith(promise[2..] == "Kept" ? "Stays on course" : "Partly kept. You would be the cause", Effect("Promise"), StringComparison.Ordinal);
        desk.InstructConvoy(choice.Escorts);
        To(desk, 15841);
        Assert.StartsWith($"{choice.Escorts.Count * 12} t,", Effect("Fuel"), StringComparison.Ordinal);
        Assert.Equal(200 - choice.Escorts.Count * 12, desk.Map.Stations.Single(x => x.Id == "st-a1").Fuel);
        Assert.Equal(promise, desk.Promises.Single(x => x.Id == "pr-1").State);
        Assert.Equal(meeting, desk.Promises.Single(x => x.Id == "me-1").State);
    }

    [Fact]
    public void The_texts_of_every_ending_are_pinned()
    {
        var text = new StringBuilder();
        foreach (var (title, kind, escorts, at, answer) in new (string, RunKind, string[]?, long, LetterAnswer?)[]
        {
            ("All escorts, explained", RunKind.Calm, Both, 17039, LetterAnswer.Explain),
            ("Without the officer, promised", RunKind.Calm, WithoutHer, 16559, LetterAnswer.Promise),
            ("All escorts, interrupted, promised", RunKind.Interrupted, Both, 17759, LetterAnswer.Promise),
            ("No instruction, no reply", RunKind.Calm, null, 17039, null),
            ("Without the officer, interrupted, no reply", RunKind.Interrupted, WithoutHer, 16559, null)
        })
        {
            var desk = Open(kind);
            if (escorts is null) DeskTests.LetStand(desk);
            else desk.InstructConvoy(escorts);
            To(desk, at);
            if (answer is { } given) Assert.True(desk.Answer(Letter, given).IsQueued);
            desk.Advance(100_000);
            text.Append($"######## {title}\n\n");
            foreach (var item in desk.Inbox.SelectMany(x => x.Items).Where(x => x.Target.Place == Place.Reading).OrderBy(x => x.Reached))
            {
                var reading = desk.Read(item.Key)!;
                Assert.All(reading.Body.Split('\n'), line => Assert.True(line.Length <= 79, line));
                text.Append($"==== {reading.Title}\n{reading.Body}{(reading.Note is null ? "" : $"[{reading.Note}]\n")}\n");
            }
            text.Append($"==== Journal\n{desk.Journal.Body}\n==== What you decided, and what it cost\n");
            foreach (var line in desk.Ending!) text.Append($"{line.Label}: {line.Text}\n");
            text.Append($"\n==== Comparison: {desk.Column!.Heading}\n");
            foreach (var row in desk.Column.Rows) text.Append($"{row.Label}: {row.Text}\n");
            text.Append('\n');
        }
        // Read this file before you accept a new version of it.
        File.WriteAllText(Path.Combine(AppContext.BaseDirectory, "desk-texts.txt"), text.ToString());
        Assert.Equal(File.ReadAllText(Repo.PathTo("tests/fixtures/desk-texts.txt")), text.ToString());
    }

    [Fact]
    public void A_report_keeps_what_was_known_when_it_was_written()
    {
        var desk = Open(RunKind.Interrupted);
        desk.InstructConvoy(Both);
        To(desk, 15840);
        var (national, station, sailed) = (Body(desk, "national:15840"), Body(desk, "station:15840"), Body(desk, "Departed:14400:cv-1"));
        Assert.StartsWith("NATIONAL REPORT · Convoy CV-1 · deadline passed\n", national, StringComparison.Ordinal);
        Assert.DoesNotContain("Reached", national, StringComparison.Ordinal);
        Assert.DoesNotContain("delayed", station, StringComparison.Ordinal);
        To(desk, 17000);
        Assert.Equal(national, Body(desk, "national:15840"));
        Assert.Equal(station, Body(desk, "station:15840"));
        Assert.Equal(sailed, Body(desk, "Departed:14400:cv-1"));
    }

    [Fact]
    public void An_item_is_new_until_it_is_opened_and_stays_read_after_a_reload()
    {
        var store = new DeskStore();
        var desk = Open(store: store);
        desk.InstructConvoy(Both);
        To(desk, 14400);
        string Mark(Desk.Desk of) => of.Inbox.SelectMany(x => x.Items).Single(x => x.Key == "Departed:14400:cv-1").Mark;
        Assert.Equal(("NEW", 1), (Mark(desk), desk.Top.NewItems));
        Assert.Null(desk.Read("no such item"));
        desk.Read("Departed:14400:cv-1");
        Assert.Equal(("read", 0), (Mark(desk), desk.Top.NewItems));
        desk.Save();
        Assert.Equal("read", Mark(Desk.Desk.Resume(desk.Script, store)));
    }

    [Fact]
    public void A_letter_waits_first_and_shows_what_was_answered()
    {
        var desk = Open();
        desk.InstructConvoy(Both);
        To(desk, 15600);
        var item = desk.Inbox[0].Items.Single();
        Assert.Equal(("Needs your answer", Letter, "ANSWER BY Day 14 · 20:00"), (desk.Inbox[0].Title, item.Key, item.Mark));
        Assert.Contains("no reply", item.Default, StringComparison.Ordinal);
        Assert.Equal(2, desk.Read(Letter)!.Answers.Count);
        desk.Answer(Letter, LetterAnswer.Explain);
        Assert.StartsWith("Answer given: Explain", desk.Read(Letter)!.Note, StringComparison.Ordinal);
        // Until it takes effect the leader may choose again.
        desk.Answer(Letter, LetterAnswer.Promise);
        Assert.StartsWith("Answer given: Promise", desk.Read(Letter)!.Note, StringComparison.Ordinal);
        To(desk, 15601);
        Assert.Empty(desk.Read(Letter)!.Answers);
        Assert.Equal(["✓ In force", "↺ Replaced"], desk.Orders.Take(2).Select(x => x.State));
        Assert.DoesNotContain(desk.Inbox, x => x.Title == "Needs your answer");
        Assert.Contains(desk.Promises, x => x.What == "New meeting with Teal at Amber Quay" && x.State == "○ Open");
    }

    [Fact]
    public void A_refused_order_says_why_and_that_nothing_changed()
    {
        var desk = Open();
        desk.InstructConvoy(Both);
        Assert.Contains(OrderCodes.Committed, desk.Ship("sh-a1", "st-a2")!.Warning, StringComparison.Ordinal);
        Assert.Null(desk.Ship("sh-a3", "st-a2")!.Warning);
        desk.InstructShip("sh-a1", "st-a2");
        var notices = desk.Advance(1);
        Assert.StartsWith("Order refused: Send Teal to Saltmere.", Assert.Single(notices, x => x.IsUrgent).Text, StringComparison.Ordinal);
        var row = Assert.Single(desk.Orders, x => x.State == "✕ Refused");
        Assert.Contains("(SHIP_COMMITTED)", row.Refusal!.Single(x => x.Label == "Why").Text, StringComparison.Ordinal);
        Assert.Equal(176, desk.Map.Stations.Single(x => x.Id == "st-a1").Fuel);
    }

    [Fact]
    public void A_default_that_is_refused_is_not_called_carried_out()
    {
        var desk = Open();
        desk.InstructShip("sh-a1", "st-a2");
        DeskTests.LetStand(desk);
        desk.Advance(100_000);
        Assert.Contains(desk.Inbox.SelectMany(x => x.Items), x => x.Subject.EndsWith("the order was refused", StringComparison.Ordinal));
        Assert.Contains("It has not left Amber Quay.", Body(desk, "national:15840"), StringComparison.Ordinal);
        Assert.Contains("the convoy did not sail", Flat(Body(desk, "national:15840")), StringComparison.Ordinal);
        Assert.False(desk.Column!.IsOnScript);
        Assert.Equal("1", desk.Column.Rows.Single(x => x.Label == "Orders refused").Text);
    }

    [Fact]
    public void Finished_runs_stand_side_by_side()
    {
        var store = new DeskStore();
        Assert.Empty(FinishedRuns.Read(store));
        Assert.Throws<InvalidOperationException>(Open(store: store).Remember);
        void Play(RunKind kind, string[] escorts, bool alsoOther = false)
        {
            var desk = Open(kind, store: store);
            desk.InstructConvoy(escorts);
            if (alsoOther) desk.InstructShip("sh-a3", "st-a2");
            desk.Advance(100_000);
            desk.Remember();
        }
        Play(RunKind.Calm, Both);
        Play(RunKind.Calm, WithoutHer);
        Play(RunKind.Interrupted, Both);
        Play(RunKind.Calm, Both);
        Assert.Equal(["All escorts", "All escorts, interrupted", "Without Teal"], FinishedRuns.Read(store).Select(x => x.Heading));
        Play(RunKind.Calm, Both, alsoOther: true);
        Assert.Equal(["Off the script", "All escorts", "All escorts, interrupted"], FinishedRuns.Read(store).Select(x => x.Heading));

        foreach (var text in new[] { "", "null", "[null]", """[{"Heading":"x","IsOnScript":true}]""" })
        {
            store.Slots["convoy-finished"] = Encoding.UTF8.GetBytes(text);
            Assert.Equal(RunCodes.Unreadable, Assert.Throws<InvalidDataException>(() => FinishedRuns.Read(store)).Message);
        }
        Play(RunKind.Calm, Both);
        Assert.Single(FinishedRuns.Read(store));
    }

    // The strip and the lists

    [Fact]
    public void The_bar_says_who_the_player_is_and_where()
    {
        var desk = Open();
        Assert.Equal(("You lead the Amber League", "You are at Amber Quay", new Link(Place.Station, "st-a1", "")), (desk.Top.You, desk.Top.Here, desk.Top.HereLink));
        Assert.Contains(new Line("You", "You are here, with Teal, Marrow and Fulmar"), desk.Panel(Place.Station, "st-a1")!.Lines);
        Assert.DoesNotContain(desk.Panel(Place.Station, "st-a2")!.Lines, x => x.Label == "You");
    }

    [Fact]
    public void The_lists_show_what_the_leader_has_and_nothing_of_the_others()
    {
        var desk = Open();
        Assert.Equal((3, 1, 5, 6), (desk.List(ListKind.Nation).Count, desk.List(ListKind.Fleets).Count, desk.List(ListKind.Ships).Count, desk.List(ListKind.Stations).Count));
        Assert.Equal(["Amber Quay", "Saltmere"], desk.List(ListKind.Stations).Take(2).Select(x => x.Title));
        Assert.Equal(["Birch Compact", "Birch Compact", "Cinder Union", "Cinder Union"],
            desk.List(ListKind.Stations).Skip(2).Select(x => x.Text.Replace(". Commander, stores and ships: not known.", "", StringComparison.Ordinal)));
        Assert.Equal("You lead it, as Ines Venn. You are at Amber Quay. It has 2 stations, 1 fleet and 5 ships.", desk.List(ListKind.Nation)[0].Text);
        Assert.Equal("Another nation. Holds Birch Haven and Coldwater. Its ships and plans are not known.", desk.List(ListKind.Nation)[1].Text);
        Assert.Equal("Commanded by Fulmar. 5 ships: 4 at Amber Quay and 1 at Saltmere. Convoy CV-1: in port.", desk.List(ListKind.Fleets)[0].Text);
    }

    /// <summary>An action never disappears: it says why it cannot be done.</summary>
    [Fact]
    public void A_ship_at_sea_keeps_its_order_with_the_reason()
    {
        var desk = Open(RunKind.Interrupted);
        Assert.NotNull(Send("sh-a1").Link);
        desk.InstructConvoy(Both);
        To(desk, 14401);
        Assert.Equal(new ListAction("Send her alone", null, "Teal cannot be ordered: the ship is at sea."), Send("sh-a1"));
        Assert.NotNull(Send("sh-a3").Link);
        Assert.Equal("Commanded by Fulmar. 5 ships: 2 at Amber Quay, 1 at Saltmere and 2 at sea. Convoy CV-1: under way.", desk.List(ListKind.Fleets)[0].Text);
        // Every link leads to something that exists.
        foreach (var link in Enum.GetValues<ListKind>().SelectMany(desk.List).SelectMany(x => x.Actions).Select(x => x.Link).OfType<Link>().Where(x => x.Place is not (Place.Decision or Place.Promises)))
            Assert.NotNull(desk.Panel(link.Place, link.Id));

        ListAction Send(string ship) => desk.List(ListKind.Ships).Single(x => x.Id == ship).Actions[0];
    }

    /// <summary>The leader lives aboard one of the convoy's escorts.</summary>
    private static void Aboard(JsonNode sample)
    {
        var leader = sample["characters"]!.AsArray().Single(one => (string?)one!["id"] == "ch-a0")!.AsObject();
        leader.Remove("station");
        leader["escort"] = "sh-a2";
        leader["abilities"] = JsonNode.Parse("""{ "tactics": 9, "logistics": 9, "administration": 9 }""");
    }

    /// <summary>The leader aboard a sixth ship, which can sail after the convoy.</summary>
    private static void Behind(JsonNode sample)
    {
        Aboard(sample);
        sample["characters"]!.AsArray().Single(one => (string?)one!["id"] == "ch-a0")!["escort"] = "sh-a6";
        var ship = sample["escorts"]!.AsArray().Single(one => (string?)one!["id"] == "sh-a2")!.DeepClone();
        ship["id"] = "sh-a6";
        sample["escorts"]!.AsArray().Add(ship);
        sample["names"]!["sh-a6"] = "Dotterel";
    }

    /// <summary>The leader aboard a ship, a fleet without a commander, and a ship that has moved.</summary>
    [Fact]
    public void The_lists_follow_the_leader_the_posts_and_the_ships()
    {
        var desk = Open(change: Aboard);
        Sails(desk, Both);
        To(desk, 14401);
        Assert.Equal(("You are at sea", null), (desk.Top.Here, desk.Top.HereLink));
        Assert.Equal("You are at sea.", desk.List(ListKind.Nation)[0].Actions[0].Why);
        To(desk, 16000);
        Assert.Equal("You are at Saltmere", desk.Top.Here);
        Assert.Equal("Yours. 40 t of fuel, 3 ships in port. You are here.", desk.List(ListKind.Stations)[1].Text);

        var vacant = Open(change: x => x["posts"]!.AsArray().Single(one => (string?)one!["id"] == "po-af")!["holder"] = null);
        Assert.StartsWith("Its post is vacant.", vacant.List(ListKind.Fleets)[0].Text, StringComparison.Ordinal);
    }

    /// <summary>The leader gives the orders of a post that nobody holds, for the convoy and for one ship.</summary>
    [Fact]
    public void A_fleet_whose_post_is_vacant_takes_her_instructions()
    {
        static Desk.Desk Vacant() => Open(change: x => x["posts"]!.AsArray().Single(one => (string?)one!["id"] == "po-af")!["holder"] = null);
        var desk = Vacant();
        Assert.Equal(("Instruct", Place.Decision, null), (desk.List(ListKind.Fleets)[0].Actions[0].Label, desk.List(ListKind.Fleets)[0].Actions[0].Link!.Place, desk.List(ListKind.Fleets)[0].Actions[0].Why));
        Assert.Equal(("Send her alone", new Link(Place.Decision, "sh-a5", ""), null), (desk.List(ListKind.Ships)[4].Actions[0].Label, desk.List(ListKind.Ships)[4].Actions[0].Link, desk.List(ListKind.Ships)[4].Actions[0].Why));
        Assert.Equal("Without an instruction the convoy stays in port, because nobody commands the fleet.", desk.Decision.Default);
        Assert.Contains(desk.Decision.Background.SelectMany(x => x.Lines), x => x.Text == "Its post is vacant, so only your instruction orders the escorts.");
        Sails(desk, Both);
        To(desk, 14401);
        Assert.Contains("under way", desk.List(ListKind.Fleets)[0].Text, StringComparison.Ordinal);

        // Without one the convoy stays, as the text says, and a ship sent alone sails.
        var alone = Vacant();
        Assert.True(alone.InstructShip("sh-a5", "st-a2").IsQueued);
        var question = alone.Question!;
        Assert.EndsWith("because nobody commands the fleet.", question.Text, StringComparison.Ordinal);
        Assert.True(question.Accept());
        To(alone, 14401);
        Assert.DoesNotContain("under way", alone.List(ListKind.Fleets)[0].Text, StringComparison.Ordinal);
        Assert.Contains("At sea", alone.List(ListKind.Ships)[4].Text, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void A_finished_run_takes_no_order()
    {
        var desk = Open();
        desk.InstructConvoy(Both);
        desk.Advance(100_000);
        Assert.Equal("The run is over. Nothing can be ordered any more.", desk.List(ListKind.Ships)[4].Actions[0].Why);
        Assert.False(desk.InstructShip("sh-a5", "st-a2").IsQueued);
        Assert.False(desk.Panel(Place.Fleet, "fl-a")!.CanInstruct);
    }

    /// <summary>With news that take six hours no screen shows a delay, an outcome or a letter before the leader hears of it.</summary>
    [Fact]
    public void No_screen_is_ahead_of_the_news()
    {
        var (calm, late) = (Open(news: 360), Open(RunKind.Interrupted, news: 360));
        foreach (var desk in new[] { calm, late }) desk.InstructConvoy(Both);
        foreach (var minute in new[] { 14400, 15000, 15119, 15359 })
        {
            foreach (var desk in new[] { calm, late }) To(desk, minute);
            Assert.Equal(Shown(calm), Shown(late));
        }
        To(late, 15360);
        Assert.Contains("Delayed", Shown(late), StringComparison.Ordinal);
        // The promise is broken at 15840, and the leader hears of it at 16200.
        To(late, 16199);
        Assert.Equal("○ Open", late.Promises[0].State);
        To(late, 16200);
        Assert.EndsWith("Missed", late.Promises[0].State, StringComparison.Ordinal);
        // Her letter is written when the officer comes to port, and here only the calm run is that far.
        To(calm, 15959);
        Assert.DoesNotContain("Letter from", Shown(calm), StringComparison.Ordinal);
        To(calm, 15960);
        Assert.Contains("Reached you Day 12 · 02:00", calm.Inbox[0].Items[0].Times, StringComparison.Ordinal);
        foreach (var desk in new[] { calm, late })
            for (var minute = 17000; minute <= 43200; minute += 1310) { To(desk, minute); _ = Shown(desk); }
    }

    /// <summary>
    /// Two runs in which the leader was told the same show the same, whatever happened elsewhere: an interruption, or a ship that the
    /// fleet sends away without her. As long as the pages agree with the reports, nothing on them is ahead of the news.
    /// </summary>
    [Theory]
    [InlineData("st-a1", "", "")]
    [InlineData("st-a1", "sh-a4", "st-a1")]
    [InlineData("st-a2", "", "")]
    [InlineData("st-a2", "sh-a1", "st-a2")]
    [InlineData("st-a2", "sh-a3", "st-a2")]
    public void What_she_was_not_told_changes_no_screen(string where, string ship, string to)
    {
        void Ashore(JsonNode sample)
        {
            sample["characters"]!.AsArray().Single(one => (string?)one!["id"] == "ch-a0")!["station"] = where;
            sample["fixture"]!["meetings"]![0]!["station"] = where;
        }
        // Every report takes a day, longer than a voyage. So a ship can arrive elsewhere before her sailing is told.
        var (one, other) = (Open(news: 1440, change: Ashore), Open(ship == "" ? RunKind.Interrupted : RunKind.Calm, news: 1440, change: Ashore));
        foreach (var desk in new[] { one, other })
        {
            Sails(desk, WithoutHer);
            To(desk, 14410);
        }
        if (ship != "") Assert.True(other.Campaign.Submit(new("po-af", other.Campaign.NextNumber("po-af"), new DispatchEscort(new(ship), new(to)))).IsQueued);
        var (hidden, arrivals) = (0, 0);
        for (var minute = 14411L; minute <= 17280; minute += 89)
        {
            foreach (var desk in new[] { one, other }) To(desk, minute);
            if (Known(one) != Known(other)) break;
            Assert.Equal(Shown(one), Shown(other));
            if (one.Campaign.Checksum() == other.Campaign.Checksum()) continue;
            hidden++;
            if (Ports(one) != Ports(other)) arrivals++;
        }
        Assert.True(hidden >= 7, $"only {hidden} comparisons had something to hide");
        // At Saltmere she hears of the convoy in the minute in which it comes.
        if ((where, ship) != ("st-a2", "")) Assert.True(arrivals >= 3, $"only {arrivals} of {hidden} had a ship elsewhere");

        static string Ports(Desk.Desk desk) => string.Join(' ', desk.Campaign.View().Escorts.Select(x => x.Station?.Value ?? "sea"));
        static string Known(Desk.Desk desk) => string.Join('\n', desk.Campaign.Reports("ch-a0").Select(x => $"{x.Kind} {x.Time} {x.Told} {x.Reason} {x.Facts}"));
    }

    /// <summary>The leader lands at Saltmere, and Lark's ship has sailed from there. She sees that before any report tells her.</summary>
    [Fact]
    public void A_ship_gone_from_her_own_port_is_not_said_to_lie_there()
    {
        var desk = Open(news: 1440, change: Aboard);
        Sails(desk, Both);
        To(desk, 15000);
        Assert.True(desk.Campaign.Submit(new("po-af", desk.Campaign.NextNumber("po-af"), new DispatchEscort(new("sh-a4"), new("st-a1")))).IsQueued);
        string Where() => On(desk.Panel(Place.Person, "ch-a3")!).Single(x => x.StartsWith("Where", StringComparison.Ordinal));
        string Row() => desk.List(ListKind.Ships).Single(x => x.Id == "sh-a4").Text;
        To(desk, 15500);
        Assert.Equal("Where: Saltmere, since before the run", Where());
        To(desk, 15700);
        Assert.Equal("You are at Saltmere", desk.Top.Here);
        Assert.Equal("Where: Gone from Saltmere. No report says yet where she went", Where());
        Assert.Contains("Gone from Saltmere. No report says yet where she went.", Row(), StringComparison.Ordinal);
        Assert.Contains(On(desk.Panel(Place.Fleet, "fl-a")!), x => x.Contains("Gone from Saltmere", StringComparison.Ordinal));
        Assert.Equal("Lark cannot be ordered: the ship is gone from Saltmere.", desk.List(ListKind.Ships).Single(x => x.Id == "sh-a4").Actions[0].Why);
        // The report of her departure comes a day after it.
        To(desk, 16500);
        Assert.StartsWith("Where: At sea between Saltmere and Amber Quay", Where(), StringComparison.Ordinal);
    }

    /// <summary>The leader sails to Saltmere a little after the convoy. When she lands, it lies there and nobody has told of it yet.</summary>
    [Fact]
    public void A_ship_that_she_sees_in_port_is_said_to_be_there()
    {
        var desk = Open(news: 1440, change: Behind);
        Sails(desk, Both);
        To(desk, 14405);
        Gives(desk, "sh-a6", "st-a2");
        To(desk, 15700);
        Assert.Equal("You are at Saltmere", desk.Top.Here);
        Assert.Contains("Where: Saltmere, as you can see", On(desk.Panel(Place.Person, "ch-a1")!));
    }

    /// <summary>With news that take a day: the leader aboard reads the station's report before she knows how the promise ended.</summary>
    [Fact]
    public void Each_writes_what_they_knew_and_not_what_the_leader_knew()
    {
        var aboard = Open(RunKind.Interrupted, news: 1440, change: Aboard);
        aboard.InstructConvoy(Both);
        for (var minute = 14400; minute <= 20000; minute += 480) { To(aboard, minute); _ = Shown(aboard); }

        var ashore = Open(RunKind.Interrupted, news: 1440);
        ashore.InstructConvoy(Both);
        To(ashore, 20000);
        Assert.Contains("First the engines stopped", Flat(Body(ashore, Letter)), StringComparison.Ordinal);
        Assert.Contains("The delay is not", Flat(Body(ashore, Letter)), StringComparison.Ordinal);
    }

    /// <summary>The station writes when it happens, and its report travels as long as the news.</summary>
    [Fact]
    public void A_station_report_is_as_old_as_the_news()
    {
        var ashore = Open(RunKind.Interrupted, news: 360);
        ashore.InstructConvoy(Both);
        To(ashore, 16199);
        Assert.DoesNotContain(ashore.Inbox.SelectMany(x => x.Items), x => x.Key.StartsWith("station", StringComparison.Ordinal));
        To(ashore, 16200);
        Assert.Contains("The berths are empty", Flat(Body(ashore, "station:16200")), StringComparison.Ordinal);
        Assert.Equal("Happened Day 12 · 00:00 · Reached you Day 12 · 06:00", ashore.Inbox.SelectMany(x => x.Items).Single(x => x.Key == "station:16200").Times);

        // She docks after the convoy and before the deadline. Kept says that it is in, which she has not heard yet.
        var behind = Open(news: 360, change: Behind);
        Sails(behind, Both);
        To(behind, 14450);
        Gives(behind, "sh-a6", "st-a2");
        To(behind, 15840);
        Assert.Equal("You are at Saltmere", behind.Top.Here);
        Assert.DoesNotContain(behind.Inbox.SelectMany(x => x.Items), x => x.Key.StartsWith("station", StringComparison.Ordinal) || x.Key.StartsWith("national", StringComparison.Ordinal));
        To(behind, 15960);
        Assert.Contains("Reached Saltmere", Flat(Body(behind, "national:15960")), StringComparison.Ordinal);

        // Aboard, she is in port before she reads of the missed deadline. Then one report says it all.
        var aboard = Open(RunKind.Interrupted, news: 1440, change: Aboard);
        aboard.InstructConvoy(Both);
        To(aboard, 17280);
        var reports = aboard.Inbox.SelectMany(x => x.Items).Where(x => x.Key.StartsWith("station", StringComparison.Ordinal) || x.Key.StartsWith("national", StringComparison.Ordinal)).ToList();
        Assert.Equal(["National report · closed late", "Station report from Saltmere"], reports.Select(x => x.Subject).Order());
        Assert.Contains("They are in, and late", Flat(Body(aboard, "station:17280")), StringComparison.Ordinal);
    }

    /// <summary>Every link opens something, and no station's report is ahead of the news.</summary>
    [Fact]
    public void Whatever_the_delay_every_link_opens_and_no_report_is_ahead()
    {
        var found = new SortedSet<string>();
        foreach (var delay in new[] { 0, 360, 1440 })
            foreach (var leader in new[] { "ashore", "aboard", "behind" })
                foreach (var kind in new[] { RunKind.Calm, RunKind.Interrupted })
                {
                    var desk = Open(kind, news: delay, change: leader switch { "aboard" => Aboard, "behind" => Behind, _ => null });
                    // Behind: her ship sails alone after the convoy, and is in port before the deadline.
                    Sails(desk, Both);
                    To(desk, 14450);
                    if (leader == "behind") Gives(desk, "sh-a6", "st-a2");
                    for (var minute = 14460; minute <= 18000; minute += 120)
                    {
                        To(desk, minute);
                        var at = $"{delay} {leader} {kind}";
                        try
                        {
                            foreach (var link in LinksOf(desk))
                            {
                                if (link.Place == Place.Reading && desk.Read(link.Id) is null) found.Add($"{at}: nothing under {link.Id.Split(':')[0]}");
                                if (link.Place is Place.Station or Place.Person or Place.Fleet or Place.Convoy && desk.Panel(link.Place, link.Id) is null) found.Add($"{at}: no panel {link.Id}");
                            }
                            var isKnown = desk.Campaign.Reports("ch-a0").Any(x => x.Kind == EventKind.Arrived && x.Facts.Convoy == "cv-1" && x.Told <= desk.Now);
                            foreach (var item in desk.Inbox.SelectMany(x => x.Items).Where(x => x.Key.StartsWith("station", StringComparison.Ordinal)))
                                if (!isKnown && Body(desk, item.Key).Contains("arrived", StringComparison.OrdinalIgnoreCase)) found.Add($"{at}: the station is ahead");
                        }
                        catch (Exception error) when (error is NullReferenceException or InvalidOperationException) { found.Add($"{at}: {error.GetType().Name} {error.StackTrace!.Split('\n')[0].Trim()}"); }
                    }
                }
        Assert.Empty(found);
    }

    [Fact]
    public void After_a_late_arrival_the_promise_links_the_first_report_and_the_convoy_the_last()
    {
        var desk = Open(RunKind.Interrupted, news: 360);
        Sails(desk, Both);
        To(desk, 18000);
        var national = desk.Inbox.SelectMany(x => x.Items).Where(x => x.Key.StartsWith("national", StringComparison.Ordinal)).OrderBy(x => x.Reached).ToList();
        Assert.Equal(["National report · deadline passed", "National report · closed late"], national.Select(x => x.Subject));
        Assert.Equal(national[0].Key, desk.Promises[0].Link.Id);
        Assert.Contains(desk.Panel(Place.Convoy, "cv-1")!.Links, x => x.Id == national[1].Key);
    }

    /// <summary>The delay happened before the hour of the meeting, and the news of it come after.</summary>
    [Fact]
    public void A_notice_does_not_change_after_it_was_read()
    {
        var desk = Open(RunKind.Interrupted, news: 360);
        Sails(desk, Both);
        To(desk, 15120);
        var key = desk.Inbox.SelectMany(x => x.Items).Single(x => x.Key.StartsWith("CommitmentJudged", StringComparison.Ordinal)).Key;
        var before = Body(desk, key);
        To(desk, 18000);
        Assert.Equal(before, Body(desk, key));
    }

    /// <summary>What every screen offers to open.</summary>
    private static List<Link> LinksOf(Desk.Desk desk)
    {
        List<Link> links = [.. desk.Promises.Select(x => x.Link), .. desk.Inbox.SelectMany(x => x.Items).Select(x => x.Target), .. desk.Journal.Links,
            .. Enum.GetValues<ListKind>().SelectMany(x => desk.List(x)).SelectMany(x => x.Actions).Select(x => x.Link).OfType<Link>(),
            .. new[] { desk.Top.HereLink, desk.Top.NextLink }.OfType<Link>()];
        foreach (var (place, id) in new[] { (Place.Convoy, "cv-1"), (Place.Person, "ch-a1"), (Place.Person, "ch-a2"), (Place.Person, "ch-a3"), (Place.Person, "ch-a4"), (Place.Fleet, "fl-a"), (Place.Station, "st-a1"), (Place.Station, "st-a2") }) links.AddRange(desk.Panel(place, id)!.Links);
        foreach (var item in desk.Inbox.SelectMany(x => x.Items).Where(x => x.Target.Place == Place.Reading)) links.AddRange(desk.Read(item.Key)!.Links);
        return [.. links.Distinct()];
    }

    private static List<string> End(Desk.Desk desk)
    {
        desk.Advance(100_000);
        return [.. desk.Ending!.Select(x => $"{x.Label}: {x.Text}")];
    }

    /// <summary>The last minute has no summary yet, and each run says whose decision broke what.</summary>
    [Fact]
    public void The_end_says_who_decided_and_what_it_cost()
    {
        var desk = Open();
        desk.InstructConvoy(Both);
        To(desk, 43199);
        Assert.Null(desk.Ending);
        desk.Advance(1);
        Assert.Equal(["Who decided", "Missed", "Kept", "The clash", "Afterwards", "The other choice"], desk.Ending!.Select(x => x.Label));
        Assert.StartsWith("You. You told First Flotilla to send Teal and Plover", desk.Ending![0].Text, StringComparison.Ordinal);
        Assert.EndsWith("by your instruction. That was your doing.", desk.Ending[1].Text, StringComparison.Ordinal);
    }

    /// <summary>One escort was kept back and the route was interrupted. A report names only the first of the two.</summary>
    [Fact]
    public void The_end_names_every_cause_of_a_missed_promise()
    {
        var desk = Open(RunKind.Interrupted);
        desk.InstructConvoy(WithoutHer);
        var end = End(desk);
        Assert.Contains("Missed: Your promise to Lark: 2 escorts by Day 12 · 00:00. The convoy came 8 h late, because the route was interrupted. "
            + "Only 1 escort sailed with it, because you kept Teal back. The first was not your doing, the second was.", end);
        Assert.EndsWith("and the promise to Lark kept. Nobody could foresee the interruption then.", end[^1], StringComparison.Ordinal);
        Assert.DoesNotContain(end, x => x.StartsWith("The clash", StringComparison.Ordinal));
    }

    // Runs that leave the four pinned paths

    [Fact]
    public void The_end_does_not_say_kept_back_of_a_ship_that_was_sent_away()
    {
        var desk = Open();
        Gives(desk, "sh-a1", "st-a2");
        Sails(desk, WithoutHer);
        var end = End(desk);
        Assert.Contains("Partly kept: Your promise to Lark: 2 escorts by Day 12 · 00:00. The convoy came 4 h early, but only 1 escort sailed with it, "
            + "because you had sent Teal away alone. That was your doing.", end);
        Assert.Contains("You also: Day 11 · 00:00: sent Teal alone to Saltmere.", end);
    }

    [Fact]
    public void The_end_blames_only_the_ship_that_the_convoy_needed()
    {
        var desk = Open();
        Gives(desk, "sh-a5", "st-a2");
        Gives(desk, "sh-a1", "st-a2");
        DeskTests.LetStand(desk);
        var end = End(desk);
        Assert.Contains(end, x => x.Contains("sent Fulmar alone", StringComparison.Ordinal));
        Assert.Contains(end, x => x.Contains("The convoy never sailed. You had sent Teal away alone.", StringComparison.Ordinal));
    }

    /// <summary>It left too late to be in time, and then the route was interrupted as well.</summary>
    [Fact]
    public void The_end_blames_a_late_departure_and_not_only_the_interruption()
    {
        List<string> Late(RunKind kind)
        {
            var desk = Open(kind);
            Gives(desk, "sh-a1", "st-a2");
            DeskTests.LetStand(desk);
            To(desk, 14700);
            Sails(desk, WithoutHer);
            return End(desk);
        }
        const string promise = "Missed: Your promise to Lark: 2 escorts by Day 12 · 00:00. ";
        const string short1 = "Only 1 escort sailed with it, because you had sent Teal away alone. ";
        Assert.Contains(promise + "The convoy came 1 h 1 min late, because it left only Day 11 · 05:01. " + short1 + "That was your doing.", Late(RunKind.Calm));
        Assert.Contains(promise + "The convoy came 13 h 1 min late, because the route was interrupted. Without that it would still have come 1 h 1 min late, "
            + "because it left only Day 11 · 05:01. " + short1 + "The first was not your doing, the rest was.", Late(RunKind.Interrupted));
    }

    [Theory]
    [InlineData("sh-a1", "Teal")]
    [InlineData("sh-a2", "Plover")]
    public void The_end_says_that_a_ship_sent_away_kept_the_convoy_in_port(string ship, string name)
    {
        var desk = Open();
        Gives(desk, ship, "st-a2");
        DeskTests.LetStand(desk);
        var end = End(desk);
        Assert.Equal($"Who decided: You. You had sent {name} away alone, and then the convoy could not sail with that escort. It never left Amber Quay.", end[0]);
        Assert.Contains($"You also: Day 11 · 00:00: sent {name} alone to Saltmere.", end);
        Assert.Contains($"Missed: Your promise to Lark: 2 escorts by Day 12 · 00:00. The convoy never sailed. You had sent {name} away alone. That was your doing.", end);
        Assert.DoesNotContain(desk.Ending!, x => x.Label is "The clash" or "The other choice");
    }

    [Fact]
    public void The_end_sees_no_clash_if_the_convoy_left_after_the_meeting()
    {
        var desk = Open();
        Gives(desk, "sh-a1", "st-a2");
        DeskTests.LetStand(desk);
        To(desk, 15700);
        Gives(desk, "sh-a1", "st-a1");
        To(desk, 17000);
        Sails(desk, Both);
        var end = End(desk);
        Assert.EndsWith("It left Day 12 · 19:21.", end[0], StringComparison.Ordinal);
        Assert.Contains(end, x => x.Contains("The convoy had not sailed by then. You had sent Teal away alone. That was your doing.", StringComparison.Ordinal));
        Assert.DoesNotContain(desk.Ending!, x => x.Label is "The clash" or "The other choice");
    }

    [Fact]
    public void The_end_tells_a_new_promise_and_a_refused_order_as_what_they_were()
    {
        var desk = Open();
        Sails(desk, Both);
        To(desk, 15600);
        desk.Answer(Letter, LetterAnswer.Promise);
        To(desk, 15601);
        Gives(desk, "sh-a1", "st-a1");
        desk.Advance(2);
        // She is at sea, so this one is refused.
        Gives(desk, "sh-a1", "st-a1");
        var end = End(desk);
        Assert.Contains("Kept: New meeting with Teal at Amber Quay, which you promised in your answer.", end);
        Assert.Single(end, x => x.StartsWith("You also", StringComparison.Ordinal));
        // The ship was sent long after the decision, so the other choice stands.
        Assert.StartsWith("The other choice: Send Plover only.", end[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void A_sailing_after_the_deadline_does_not_change_the_report_of_the_deadline()
    {
        var desk = Open();
        Gives(desk, "sh-a1", "st-a2");
        Sails(desk, Both);
        To(desk, 16000);
        var before = Body(desk, "national:15840");
        Assert.Contains("No order for the convoy was carried out.", Flat(before), StringComparison.Ordinal);
        Sails(desk, WithoutHer);
        desk.Advance(1);
        Assert.Equal(before, Body(desk, "national:15840"));
        desk.Advance(100_000);
        Assert.Equal(before, Body(desk, "national:15840"));
        var late = Flat(Body(desk, "national:17201"));
        Assert.Contains("Day 12 · 00:00: the deadline. Not arrived. Left Amber Quay Day 12 · 02:41. Reached Saltmere Day 12 · 22:41", late, StringComparison.Ordinal);
        Assert.False(desk.Column!.IsOnScript);
    }

    [Fact]
    public void A_convoy_that_only_left_late_is_not_called_delayed()
    {
        var desk = Open();
        Gives(desk, "sh-a1", "st-a2");
        Sails(desk, Both);
        To(desk, 14900);
        Assert.Contains("At risk: not sailed", desk.Promises[0].Detail, StringComparison.Ordinal);
        Sails(desk, WithoutHer);
        desk.Advance(1);
        Assert.Contains("Cannot be kept", desk.Promises[0].Detail, StringComparison.Ordinal);
        desk.Advance(100_000);
        var report = Flat(Body(desk, "station:16101"));
        Assert.Contains("They left too late", report, StringComparison.Ordinal);
        Assert.DoesNotContain("delayed", report, StringComparison.Ordinal);
        Assert.DoesNotContain("told me", report, StringComparison.Ordinal);
        Assert.False(desk.Column!.IsOnScript);
    }

    [Fact]
    public void A_new_meeting_that_takes_place_is_told_as_kept()
    {
        var desk = Open();
        Sails(desk, Both);
        To(desk, 15600);
        desk.Answer(Letter, LetterAnswer.Promise);
        To(desk, 15601);
        Assert.Contains("New meeting with Teal at Amber Quay, by Day 41", Flat(desk.Journal.Body), StringComparison.Ordinal);
        Gives(desk, "sh-a1", "st-a1");
        desk.Advance(100_000);
        var item = desk.Inbox.SelectMany(x => x.Items).Single(x => x.Subject == "New meeting held");
        Assert.Contains("New meeting with Teal at Amber Quay, due Day 41 · 00:00: kept, both were present.", Flat(desk.Read(item.Key)!.Body), StringComparison.Ordinal);
        Assert.Contains("a promise. New meeting with Teal at Amber Quay", Flat(desk.Journal.Body), StringComparison.Ordinal);
        Assert.Contains("Nothing waits.", desk.Journal.Body, StringComparison.Ordinal);
        Assert.Equal("New meeting with Teal at Amber Quay: ✓ Kept", desk.Column!.Rows.Single(x => x.Label == "New promises").Text);
    }

    [Fact]
    public void A_delay_of_the_convoy_is_not_told_as_the_officers_if_she_sailed_alone()
    {
        var desk = Open(RunKind.Interrupted);
        Sails(desk, WithoutHer);
        Gives(desk, "sh-a1", "st-a2");
        desk.Advance(100_000);
        Assert.DoesNotContain("engines", desk.Read(Letter)!.Body, StringComparison.Ordinal);
        Assert.DoesNotContain("delay", desk.Read(Letter)!.Body, StringComparison.Ordinal);
        Assert.Contains(desk.Inbox, x => x.Title == "Single ships" && x.Items.Count == 2);
    }

    [Fact]
    public void The_decision_shows_the_order_that_acted()
    {
        string Shown(Desk.Desk desk) => desk.Inbox.SelectMany(x => x.Items).Single(x => x.Key == "decision").Subject;
        var refused = Open();
        Sails(refused, Both);
        refused.Advance(1);
        Assert.Equal(OrderCodes.ConvoySailed, refused.Campaign.Preview(new SailConvoy(new("cv-1"), [new("sh-a2")])));
        Assert.Empty(refused.Decision.Choices);
        Assert.Contains("has sailed", refused.Decision.When, StringComparison.Ordinal);
        Sails(refused, WithoutHer);
        refused.Advance(1);
        Assert.EndsWith("you instructed the fleet", Shown(refused), StringComparison.Ordinal);

        var replaced = Open();
        DeskTests.LetStand(replaced);
        Assert.EndsWith("the fleet's plan stood", Shown(replaced), StringComparison.Ordinal);
        Sails(replaced, WithoutHer);
        Assert.EndsWith("you instructed the fleet", Shown(replaced), StringComparison.Ordinal);
        replaced.Advance(1);
        Assert.EndsWith("you instructed the fleet", Shown(replaced), StringComparison.Ordinal);
    }

    [Fact]
    public void A_waiting_order_can_leave_too_little_fuel_for_the_next()
    {
        var desk = Open();
        Sails(desk, Both);
        To(desk, 15600);
        Assert.Null(desk.Ship("sh-a2", "st-a1")!.Warning);
        Gives(desk, "sh-a1", "st-a1");
        Assert.Equal("This order would be refused: The station has too little fuel to spare. (FUEL_RESERVE)", desk.Ship("sh-a2", "st-a1")!.Warning);
        Gives(desk, "sh-a2", "st-a1");
        desk.Advance(1);
        Assert.Equal("✕ Refused", desk.Orders[0].State);
    }

    [Fact]
    public void The_question_says_when_the_plan_cannot_stand()
    {
        var desk = Open();
        Assert.Contains("the fleet's plan stands", desk.Question!.Text, StringComparison.Ordinal);
        Assert.Contains("Convoy CV-1", desk.Ship("sh-a2", "st-a2")!.Effects[^1].Label, StringComparison.Ordinal);
        Gives(desk, "sh-a2", "st-a2");
        Assert.Contains("the convoy stays in port", desk.Question!.Text, StringComparison.Ordinal);
        Assert.Contains(OrderCodes.Committed, desk.Decision.Default, StringComparison.Ordinal);
    }

    [Fact]
    public void Only_offered_choices_and_open_letters_are_accepted()
    {
        var desk = Open();
        foreach (var escorts in new string[][] { [], ["sh-a1"], ["sh-a1", "sh-a2", "sh-a3"], ["sh-a1", "sh-a1", "sh-a2"] })
            Assert.Equal(OrderCodes.ConvoyEscorts, desk.InstructConvoy(escorts).Rejection);
        foreach (var letter in new[] { Letter, "letter:none" })
            Assert.Equal(OrderCodes.UnknownLetter, desk.Answer(letter, LetterAnswer.Explain).Rejection);
        Assert.Empty(desk.Orders);
        Sails(desk, Both);
        desk.Advance(long.MaxValue);
        Assert.True(desk.IsFinished);
        Assert.Equal(OrderCodes.UnknownLetter, desk.Answer(Letter, LetterAnswer.Explain).Rejection);
    }

    [Fact]
    public void An_order_that_would_be_refused_does_not_cancel_a_waiting_one()
    {
        var desk = Open();
        Sails(desk, WithoutHer);
        Gives(desk, "sh-a1", "st-a2");
        var choice = desk.Decision.Choices[0];
        Assert.Contains(OrderCodes.Committed, choice.Warning, StringComparison.Ordinal);
        Assert.Equal("None. Your waiting order stays: Sail Convoy CV-1 with Plover.", choice.Effects.Single().Text);
        Assert.Null(desk.Decision.Default);
        Assert.Equal(OrderCodes.Committed, desk.InstructConvoy(Both).Rejection);

        Gives(desk, "sh-a3", "st-a2");
        Assert.Equal("None. Your waiting order stays: Send Marrow to Saltmere.", desk.Ship("sh-a3", "st-b1")!.Effects.Single().Text);
        Assert.NotNull(desk.InstructShip("sh-a3", "st-b1").Rejection);
        desk.Advance(1);
        Assert.All(desk.Orders, x => Assert.Equal("✓ In force", x.State));
        Assert.Equal(3, desk.Orders.Count);
    }

    [Fact]
    public void A_waiting_order_for_a_ship_at_sea_does_not_tell_when_she_arrives()
    {
        var (shorter, longer) = (Open(RunKind.Interrupted, 720), Open(RunKind.Interrupted, 1440));
        foreach (var desk in new[] { shorter, longer })
        {
            Sails(desk, Both);
            To(desk, 16319);
            Gives(desk, "sh-a1", "st-a1");
            Assert.Null(desk.Ship("sh-a4", "st-a1")!.Warning);
        }
        Assert.Equal(Shown(shorter), Shown(longer));
    }

    [Fact]
    public void An_old_report_does_not_learn_where_a_ship_went_later()
    {
        var desk = Open();
        Sails(desk, WithoutHer);
        To(desk, 15840);
        var before = Body(desk, "national:15840");
        Assert.Contains("Teal: Amber Quay, since before the run.", before, StringComparison.Ordinal);
        Gives(desk, "sh-a1", "st-a2");
        foreach (var minute in new[] { 15841, 20000 })
        {
            To(desk, minute);
            Assert.Equal(before, Body(desk, "national:15840"));
        }
        // Later events change the standing, so it stands beside the report.
        Assert.StartsWith("Standing as you read this: Teal: ", desk.Read("national:15840")!.Note, StringComparison.Ordinal);
    }

    /// <summary>In the minute before she arrives an order for her can still act. Nobody can tell the leader which minute that is.</summary>
    [Theory]
    [InlineData(15000, "✕ Refused")]
    [InlineData(15599, "✓ In force")]
    public void An_order_for_a_ship_at_sea_ends_as_the_desk_said(long minute, string state)
    {
        var desk = Open();
        Sails(desk, Both);
        To(desk, minute);
        var choice = desk.Ship("sh-a1", "st-a1")!;
        Assert.Equal("Teal is at sea. This order is refused unless every ship it needs is in port when it acts. Even then it can be refused for another reason. (ESCORT_UNDER_WAY)", choice.Warning);
        Assert.Equal("None if it is refused. Otherwise it is carried out.", Assert.Single(choice.Effects).Text);
        Gives(desk, "sh-a1", "st-a1");
        // The second would be refused at Saltmere and would first cancel the good one.
        var second = desk.Ship("sh-a1", "st-a2")!;
        Assert.StartsWith("This order would be refused", second.Warning, StringComparison.Ordinal);
        Assert.Equal("None. Your waiting order stays: Send Teal to Amber Quay.", Assert.Single(second.Effects).Text);
        Assert.Equal(OrderCodes.UnderWay, desk.InstructShip("sh-a1", "st-a2").Rejection);
        // An order for another ship can lose its fuel to the one that may act.
        Assert.Contains("Send Teal to Amber Quay", desk.Ship("sh-a4", "st-a1")!.Effects.Single(x => x.Label == "Not known").Text, StringComparison.Ordinal);
        desk.Advance(1);
        Assert.Equal(state, desk.Orders[0].State);
        Assert.Equal(2, desk.Orders.Count);
    }

    /// <summary>The convoy did not sail, because Teal was sent away. She comes back while it can still be ordered.</summary>
    [Fact]
    public void A_convoy_order_does_not_tell_when_a_ship_it_needs_arrives()
    {
        var desk = Open();
        Gives(desk, "sh-a1", "st-a2");
        DeskTests.LetStand(desk);
        for (var left = 5000; desk.Campaign.View().Escorts.Single(x => x.Id.Value == "sh-a1").Voyage is not { } voyage || voyage.Arrives.Minutes != desk.Now.Minutes + 1; left--)
        {
            Assert.True(left > 0);
            desk.Advance(1);
        }
        var choice = desk.Decision.Choices[0];
        Assert.StartsWith("Teal is at sea.", choice.Warning, StringComparison.Ordinal);
        desk.Advance(1);
        Assert.StartsWith("This order would be refused: A ship of the convoy is not at the port", desk.Decision.Choices[0].Warning, StringComparison.Ordinal);
    }

    [Fact]
    public void A_ship_that_is_not_hers_has_no_choice()
    {
        var desk = Open();
        Assert.Null(desk.Ship("sh-b1", "st-a1"));
        Assert.Null(desk.Ship("no such ship", "st-a1"));
        Assert.Null(desk.Ship("sh-a1", "no such station"));
        Assert.NotNull(desk.Ship("sh-a1", "st-b1")!.Warning);
    }

    [Fact]
    public void An_order_row_says_who_decided_and_when_it_acts()
    {
        var desk = Open();
        DeskTests.LetStand(desk);
        Sails(desk, WithoutHer);
        Assert.Equal([("You", "… Waiting", "takes effect Day 11 · 00:00"), ("You, by letting the fleet's plan stand", "… Waiting", "takes effect Day 11 · 00:00")],
            desk.Orders.Select(x => (x.DecidedBy, x.State, x.Since)));
        Assert.All(desk.Orders, x => Assert.Equal(("Day 10 · 23:59", "First Flotilla command"), (x.Given, x.Through)));
        desk.Advance(1);
        // The plan did not stand in the end, so its row must not say that it did.
        Assert.Equal([("You", "✓ In force", "Day 11 · 00:00"), ("You, by letting the fleet's plan stand", "↺ Replaced", "Day 11 · 00:00")],
            desk.Orders.Select(x => (x.DecidedBy, x.State, x.Since)).Order());
        Assert.All(desk.Orders, x => Assert.Equal("Day 10 · 23:59", x.Given));
        To(desk, 15600);
        desk.Answer(desk.Inbox.SelectMany(x => x.Items).First(x => x.Default is not null).Key, LetterAnswer.Explain);
        Assert.Equal(("You", "You, in person"), (desk.Orders[0].DecidedBy, desk.Orders[0].Through));
    }

    [Fact]
    public void A_ship_at_sea_looks_the_same_until_she_arrives()
    {
        var (shorter, longer) = (Open(RunKind.Interrupted, 720), Open(RunKind.Interrupted, 1440));
        foreach (var desk in new[] { shorter, longer })
        {
            Sails(desk, Both);
            To(desk, 16319);
            foreach (var station in new[] { "st-a1", "st-a2" }) Assert.Contains(OrderCodes.UnderWay, desk.Ship("sh-a1", station)!.Warning, StringComparison.Ordinal);
        }
    }

    [Fact]
    public void Deadlines_and_a_delayed_convoy_are_shown_where_they_matter()
    {
        var desk = Open(RunKind.Interrupted);
        Sails(desk, Both);
        To(desk, 15000);
        Assert.StartsWith("At risk: delayed", desk.Promises[0].Detail, StringComparison.Ordinal);
        Assert.Contains("no new arrival time", desk.Panel(Place.Station, "st-a2")!.Lines.Single(x => x.Label == "Due in").Text, StringComparison.Ordinal);
        To(desk, 16320);
        Assert.StartsWith("Next: Answer Teal's letter, Day 15 · 08:00", desk.Top.Next, StringComparison.Ordinal);
    }

    /// <summary>
    /// After one order that waits, everything the desk says about a second one comes true: a refusal, the fuel,
    /// the arrival, the meeting and the promise.
    /// </summary>
    [Theory]
    [InlineData(null, null)]
    [InlineData("plan", null)]
    [InlineData("both", null)]
    [InlineData("both, then sh-a1", null)]
    [InlineData("one", null)]
    [InlineData("sh-a1", "st-a2")]
    [InlineData("sh-a2", "st-a2")]
    [InlineData("sh-a3", "st-a2")]
    [InlineData("sh-a4", "st-a1")]
    public void Every_effect_comes_true(string? first, string? station)
    {
        Desk.Desk Prepared()
        {
            var desk = Open();
            if (first is null) return desk;
            if (first == "plan") DeskTests.LetStand(desk);
            else if (station is null) Sails(desk, first == "one" ? WithoutHer : Both);
            else Gives(desk, first, station);
            if (first == "both, then sh-a1") Gives(desk, "sh-a1", "st-a2");
            return desk;
        }
        var ships = Prepared().Ships.SelectMany(ship => ship.Destinations.Select(x => (ship.Ship, x.Station))).ToList();
        Assert.Equal(5, ships.Count);
        var warnings = 0;
        var number = Prepared().Orders.Count + 1;
        for (var index = 0; index < 2 + ships.Count; index++)
        {
            var desk = Prepared();
            var choice = index < 2 ? desk.Decision.Choices[index] : desk.Ship(ships[index - 2].Ship, ships[index - 2].Station)!;
            string? Effect(string label) => choice.Effects.SingleOrDefault(x => x.Label == label)?.Text;
            var given = index < 2 ? desk.InstructConvoy(choice.Escorts) : desk.InstructShip(ships[index - 2].Ship, ships[index - 2].Station);
            Assert.Equal(given.IsQueued, Effect("Effect")?.Contains("waiting order stays", StringComparison.Ordinal) is not true);
            if (!given.IsQueued)
            {
                warnings++;
                Assert.Contains(given.Rejection!, choice.Warning, StringComparison.Ordinal);
                desk.Advance(1);
                Assert.Equal("✓ In force", desk.Orders.Single(x => x.Key == "po-af:1").State);
                continue;
            }
            if (desk.Question is { } question)
            {
                var stays = Effect("Convoy CV-1") is not null || first is "sh-a1" or "sh-a2";
                Assert.Equal(stays, question.Text.Contains("stays in port", StringComparison.Ordinal));
                question.Accept();
                desk.Advance(1);
                Assert.Equal(stays, desk.Orders[0].State == "✕ Refused");
            }
            desk.Advance(1);
            if (choice.Warning is not null && first is not null) Assert.Equal("✓ In force", desk.Orders.Single(x => x.Key == "po-af:1").State);
            Assert.Equal(choice.Warning is null ? "✓ In force" : "✕ Refused", desk.Orders.Single(x => x.Key == $"po-af:{number}").State);
            // An accepted plan is lost if one of its ships is sent away, and the desk has said so.
            if (first == "plan" && index >= 2) Assert.Equal(Effect("Convoy CV-1") is null ? "✓ In force" : "✕ Refused", desk.Orders.Single(x => x.Key == "po-af:1").State);
            if (choice.Warning is { } warning)
            {
                warnings++;
                Assert.Contains(desk.Campaign.View().Log.OfType<OrderRefused>().Single(x => x.Order.Number == number).Code, warning, StringComparison.Ordinal);
                continue;
            }
            var left = desk.Campaign.View().Log.OfType<EscortDeparted>().Where(x => choice.Escorts.Contains(x.Escort.Value)).ToList();
            Assert.StartsWith($"{left.Sum(x => x.Fuel)} t", Effect("Fuel"), StringComparison.Ordinal);
            var planned = index < 2 ? desk.Panel(Place.Convoy, "cv-1")!.Lines.Single(x => x.Label == "Planned").Text : Effect("Planned")!;
            Assert.Contains(Words.At(left[0].Planned), planned, StringComparison.Ordinal);
            if (index < 2)
            {
                Assert.Contains(Words.At(left[0].Planned), Prepared().Decision.Background[0].Lines[1].Text, StringComparison.Ordinal);
                var hers = desk.Campaign.View().Log.OfType<EscortDeparted>().Any(x => x.Escort.Value == "sh-a1");
                Assert.StartsWith(hers ? "Leaves" : "Stays", Effect("Teal"), StringComparison.Ordinal);
            }
            To(desk, 15840);
            var isKept = desk.Promises.Single(x => x.Id == "me-1").State == "✓ Kept";
            if (index < 2) Assert.StartsWith(isKept ? "Can happen" : "Cannot happen", Effect("Meeting"), StringComparison.Ordinal);
            else if (choice.Escorts[0] == "sh-a1") Assert.Contains("cannot happen", Effect("Meeting"), StringComparison.Ordinal);
            if (index < 2)
                Assert.StartsWith(desk.Promises.Single(x => x.Id == "pr-1").State == "✓ Kept" ? "Stays on course" : "Partly kept", Effect("Promise"), StringComparison.Ordinal);
        }
        Assert.Equal(first is "both" or "one" or "both, then sh-a1" or "sh-a1" or "sh-a2", warnings > 0);
    }

    /// <summary>A convoy order waits for a ship that is on her way back. It may take a ship or fuel from an order given after it.</summary>
    [Theory]
    [InlineData("sh-a1", "sh-a2")]
    [InlineData("sh-a2", "sh-a1")]
    public void A_waiting_convoy_order_for_a_ship_at_sea_is_named_as_not_known(string away, string other)
    {
        var desk = Open();
        Gives(desk, away, "st-a2");
        DeskTests.LetStand(desk);
        desk.Advance(1);
        To(desk, Arrival(desk)!.Value);
        Gives(desk, away, "st-a1");
        desk.Advance(1);
        To(desk, Arrival(desk)!.Value - 1);
        Sails(desk, Both);
        var choice = desk.Ship(other, "st-a2")!;
        Assert.Null(choice.Warning);
        Assert.Equal("Whether your waiting order acts first and takes fuel or a ship that this one needs: Sail Convoy CV-1 with Teal and Plover.",
            choice.Effects.Single(x => x.Label == "Not known").Text);
        // Orders for the same convoy replace the waiting one, so that one cannot act first.
        Assert.DoesNotContain(desk.Decision.Choices.SelectMany(x => x.Effects), x => x.Label == "Not known");
        Gives(desk, other, "st-a2");
        desk.Advance(1);
        Assert.Equal(["✕ Refused", "✓ In force"], desk.Orders.Take(2).Select(x => x.State));
    }

    [Fact]
    public void A_convoy_choice_names_a_waiting_order_for_a_ship_at_sea()
    {
        var desk = Open();
        Gives(desk, "sh-a1", "st-a2");
        DeskTests.LetStand(desk);
        desk.Advance(100);
        Gives(desk, "sh-a1", "st-a1");
        Assert.Contains("Send Teal to Amber Quay", desk.Decision.Choices[1].Effects.Single(x => x.Label == "Not known").Text, StringComparison.Ordinal);
    }

    [Fact]
    public void Every_text_names_the_minute_in_which_an_order_acts()
    {
        var desk = Open();
        Assert.Equal("Takes effect Day 11 · 00:00, one minute after you confirm.", desk.Decision.TakesEffect);
        Sails(desk, Both);
        To(desk, 15600);
        desk.Answer(Letter, LetterAnswer.Explain);
        Assert.Contains("It takes effect at Day 11 · 20:01.", desk.Read(Letter)!.Note, StringComparison.Ordinal);
        desk.Advance(1);
        Assert.Equal("Day 11 · 20:01", desk.Orders[0].Since);
    }

    /// <summary>The minute in which the next ship of any government arrives. Only a test may know it.</summary>
    private static long? Arrival(Desk.Desk desk) => desk.Campaign.View().Escorts.Select(x => x.Voyage?.Arrives.Minutes).Min();

    /// <summary>In random situations, half of them one minute before an arrival, every offered order ends as the desk said.</summary>
    [Fact]
    public void Whatever_the_desk_says_about_an_order_comes_true()
    {
        var (sure, unsure, spoilt, refused, kept) = (0, 0, 0, 0, 0);
        for (var seed = 0; seed < 20; seed++)
        {
            var random = new Random(seed);
            var store = new DeskStore();
            var desk = Open(random.Next(2) == 0 ? RunKind.Calm : RunKind.Interrupted, store: store);
            for (var step = 0; step < 30; step++)
            {
                if (random.Next(2) == 0)
                {
                    var offered = Offers(desk);
                    offered[random.Next(offered.Count)].Give(desk);
                }
                else if (random.Next(2) == 0 && Arrival(desk) is { } arrival) desk.Advance(arrival - 1 - desk.Now.Minutes);
                else desk.Advance(random.Next(1, 700));
                if (desk.Question is { } question) Assert.True(question.Text.Length > 0 && question.Accept());
                desk.Save();
                for (var index = 0; index < Offers(desk).Count; index++)
                {
                    var copy = Desk.Desk.Resume(desk.Script, store);
                    var (choice, give) = Offers(copy)[index];
                    var before = copy.Orders.Count;
                    var notKnown = choice.Effects.Where(x => x.Label == "Not known").Select(x => x.Text).ToList();
                    var atSea = copy.Campaign.View().Escorts.Where(x => x.Voyage is not null && x.Id.Value.StartsWith("sh-a", StringComparison.Ordinal))
                        .Select(x => copy.Ship(x.Id.Value, "st-a1")!.Title.Split(' ')[1]).ToList();
                    Assert.All(notKnown, text => Assert.Contains(atSea, name => text.Contains(name, StringComparison.Ordinal)));
                    int Acted() => copy.Orders.Count(x => x.State == "✓ In force" && notKnown.Any(text => text.EndsWith($": {x.What}.", StringComparison.Ordinal)));
                    var acted = Acted();
                    var given = give(copy);
                    if (choice.Effects.Any(x => x.Text.Contains("waiting order stays", StringComparison.Ordinal)))
                    {
                        Assert.Contains(given.Rejection!, choice.Warning, StringComparison.Ordinal);
                        kept++;
                        continue;
                    }
                    Assert.True(given.IsQueued);
                    copy.Advance(1);
                    // The newest number, because orders of one minute are not listed in the order they were given.
                    var state = copy.Orders.Where(x => x.Key.StartsWith("po-af:", StringComparison.Ordinal)).MaxBy(x => long.Parse(x.Key[6..]))!.State;
                    Assert.Equal(before + 1, copy.Orders.Count);
                    if (choice.Warning is { } warning && !warning.Contains("at sea. This", StringComparison.Ordinal))
                    {
                        Assert.Equal("✕ Refused", state);
                        refused++;
                    }
                    else if (choice.Warning is not null) unsure++;
                    else if (notKnown.Count > 0)
                    {
                        // Only the order that it names can have spoilt this one.
                        Assert.True(state == "✓ In force" || Acted() > acted, $"{choice.Title}: {state}");
                        spoilt += state == "✓ In force" ? 0 : 1;
                        unsure++;
                    }
                    else
                    {
                        Assert.Equal("✓ In force", state);
                        sure++;
                    }
                }
            }
        }
        Assert.True(sure > 100 && unsure > 100 && refused > 100 && kept > 100 && spoilt > 0, $"{sure} {unsure} {spoilt} {refused} {kept}");

        static List<(Choice Choice, Func<Desk.Desk, Submission> Give)> Offers(Desk.Desk desk) =>
        [
            .. desk.Decision.Choices.Select(x => (x, (Func<Desk.Desk, Submission>)(to => to.InstructConvoy(x.Escorts)))),
            .. from ship in new[] { "sh-a1", "sh-a2", "sh-a3", "sh-a4" }
               from station in new[] { "st-a1", "st-a2" }
               select (desk.Ship(ship, station)!, (Func<Desk.Desk, Submission>)(to => to.InstructShip(ship, station)))
        ];
    }

    /// <summary>Whatever is ordered, every screen can be drawn, and the interruption stays hidden until it strikes.</summary>
    [Fact]
    public void Random_runs_never_break_a_screen_or_tell_of_the_interruption()
    {
        var answered = 0;
        for (var seed = 0; seed < 40; seed++)
        {
            var random = new Random(seed);
            var store = new DeskStore();
            var (calm, struck) = (Open(), Open(RunKind.Interrupted, store: store));
            var bodies = new Dictionary<string, string>();
            // The longest of these runs takes 98 steps. Every step draws every screen, so a high limit would never end.
            for (var left = 200; !struck.IsFinished; left--)
            {
                Assert.True(left > 0, "The run stands still.");
                var action = random.Next(8);
                var ships = calm.Ships.Where(x => x.Destinations.Count > 0).ToList();
                var ship = ships.Count == 0 ? null : ships[random.Next(ships.Count)].Ship;
                var station = random.Next(2) == 0 ? "st-a1" : "st-a2";
                var (escorts, answer) = (random.Next(2) == 0 ? Both : WithoutHer, random.Next(2) == 0 ? LetterAnswer.Explain : LetterAnswer.Promise);
                var minutes = random.Next(4) switch { 0 => 1, 1 => random.Next(1, 60), 2 => random.Next(60, 1500), _ => random.Next(1500, 9000) };
                foreach (var desk in new[] { calm, struck })
                {
                    if (action == 0) desk.InstructConvoy(escorts);
                    else if (action <= 2 && ship is not null) desk.InstructShip(ship, station);
                    else if (action == 3 && desk.Question is { } question) Assert.True(question.Text.Length > 0 && question.Accept());
                    else if (action == 4) answered += desk.Answer(Letter, answer).IsQueued ? 1 : 0;
                    else desk.Advance(minutes);
                }
                if (action == 5)
                {
                    struck.Save();
                    struck = Desk.Desk.Resume(struck.Script, store);
                }
                var shown = Shown(struck);
                if (struck.Now.Minutes <= 14999) Assert.Equal(Shown(calm), shown);
                Assert.DoesNotContain("di-1", shown, StringComparison.Ordinal);
                // Whatever was written once reads the same for ever.
                foreach (var item in struck.Inbox.SelectMany(x => x.Items).Where(x => x.Target.Place == Place.Reading))
                {
                    var body = struck.Read(item.Key)!.Body;
                    Assert.Equal(bodies.GetValueOrDefault(item.Key, body), body);
                    bodies[item.Key] = body;
                }
            }
        }
        Assert.True(answered > 0);
    }

    private static WorldChart World(Action<JsonNode>? change = null)
    {
        var file = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/world.json")))!;
        change?.Invoke(file);
        return new(JsonWorldSource.Load(new MemoryStream(Encoding.UTF8.GetBytes(file.ToJsonString()))));
    }

    [Fact]
    public void Land_goes_with_a_station_and_a_station_with_its_holder()
    {
        var chart = World();
        string? Owner(double latitude, double longitude) => chart.Holders.LandAt(chart.PlaceOf(latitude, longitude))?.Id;
        // Both sides of a border, both sides of the date line, and a turn of the globe farther.
        Assert.Equal(["st-w1", "st-b2", "st-w2", "st-w2", "st-w2"], new[] { Owner(52.5, 89.9), Owner(52.5, 90.1), Owner(-22.5, 179), Owner(-22.5, -179), Owner(-22.5, 541) });
        // Open sea, an inland sea, and land that the file gives to nobody.
        Assert.Equal([null, null, null], new[] { Owner(-40, 60), Owner(45.5, 82.5), Owner(40, -90) });
        // The coast lies up to a cell beyond what the file gives away.
        Assert.Equal("st-w1", Owner(36.6, 51.8));

        // Cell (0, 0) goes to one station and (1, 2) to another. Between them (1, 1) shares a corner with the first and a side with the second.
        WorldChart Two(string outline) => World(x =>
        {
            x["land"] = new JsonArray(JsonNode.Parse(outline));
            x["holdings"] = JsonNode.Parse("""[{"lat":0,"runs":[[0,1,"st-w1"]]},{"lat":1,"runs":[[2,3,"st-b2"]]}]""");
        });
        var coast = Two("""{"kind":"land","outline":[[0,0],[0,3],[2,3],[1.3,1.8],[1.2,1.1],[1,0]]}""");
        Assert.Equal("st-b2", coast.Holders.LandAt(coast.PlaceOf(1.1, 1.5))?.Id);
        // The same cell full of land was left to nobody on purpose.
        var full = Two("""{"kind":"land","outline":[[0,0],[0,3],[2,3],[2,0]]}""");
        Assert.True(full.IsLand(full.PlaceOf(1.1, 1.5)));
        Assert.Null(full.Holders.LandAt(full.PlaceOf(1.1, 1.5)));

        var fallen = World(x => x["stations"]!.AsArray().Single(one => (string)one!["id"]! == "st-w1")!["nation"] = "gov-c");
        Assert.Equal("Cinder Union", fallen.Nations[fallen.Holders.LandAt(fallen.PlaceOf(52.5, 60))!.Nation]);
        Assert.False(World(x => x.AsObject().Remove("holdings")).Holders.HasLand);
    }

    [Fact]
    public void Neighbours_share_one_border_and_it_has_no_stairs()
    {
        // A border of steps, one degree each: 30 rows, and each reaches a degree farther east than the one below it.
        var rows = Enumerable.Range(0, 30).Select(x => $$"""{"lat":{{x}},"runs":[[0,{{20 + x}},"st-w1"],[{{20 + x}},60,"st-b2"]]}""");
        var chart = World(x => x["holdings"] = JsonNode.Parse($"[{string.Join(',', rows)}]"));
        var random = new Random(5);
        for (var index = 0; index < 5000; index++)
        {
            var (latitude, longitude) = (1 + 28 * random.NextDouble(), 60 * random.NextDouble());
            // The straight line through the middle of every step.
            var east = longitude - latitude - 19.5;
            if (Math.Abs(east) < 1e-6) continue;
            Assert.Equal(east < 0 ? "st-w1" : "st-b2", chart.Holders.CellAt(chart.PlaceOf(latitude, longitude))?.Id);
        }
        // Where four lands meet two by two, nobody's corner is cut, or a press could not tell whose the middle is.
        var crossed = World(x => x["holdings"] = JsonNode.Parse("""[{"lat":0,"runs":[[0,5,"st-w1"],[5,10,"st-b2"]]},{"lat":1,"runs":[[0,5,"st-b2"],[5,10,"st-w1"]]}]"""));
        Assert.Equal(["st-w1", "st-b2", "st-b2", "st-w1"], new[] { (0.95, 4.95), (0.95, 5.05), (1.05, 4.95), (1.05, 5.05) }.Select(x => crossed.Holders.CellAt(crossed.PlaceOf(x.Item1, x.Item2))!.Id));
        // A border that runs straight stays where the file has it, up to its end.
        var straight = World(x => x["holdings"] = JsonNode.Parse("""[{"lat":0,"runs":[[0,9,"st-w1"],[9,20,"st-b2"]]},{"lat":1,"runs":[[0,9,"st-w1"],[9,20,"st-b2"]]}]"""));
        foreach (var latitude in new[] { 0.01, 0.5, 1.0, 1.99 })
            Assert.Equal(["st-w1", "st-b2"], new[] { 8.99, 9.01 }.Select(x => straight.Holders.CellAt(straight.PlaceOf(latitude, x))!.Id));
    }

    [Fact]
    public void The_latitude_of_a_place_is_the_one_it_was_drawn_at()
    {
        var chart = World();
        foreach (var latitude in new[] { -60, -22.5, 0, 0.5, 45, 65 }) Assert.Equal(latitude, chart.LatitudeOf(chart.PlaceOf(latitude, 10)), 1e-9);
    }

    [Fact]
    public void Home_waters_have_two_stations_of_one_nation_and_none_of_another()
    {
        static string?[] Homes(WorldChart chart) => [.. chart.Zones.Select(x => chart.Holders.HomeOf(x.Id) is { } nation ? chart.Nations[nation] : null)];
        Assert.Equal(["Amber League", "Birch Compact", "Cinder Union", null, null, null, null, null, null], Homes(World()));
        // A second nation's station ends them, and a second station of one's own makes them.
        Assert.Equal([null, "Birch Compact", "Cinder Union", null], Homes(World(x => x["stations"]![0]!["nation"] = "gov-b"))[..4]);
        Assert.Equal([null, "Birch Compact", "Cinder Union", "Amber League"], Homes(World(x => x["stations"]![0]!["zone"] = "zo-4"))[..4]);
    }

    [Fact]
    public void Each_name_stands_on_the_largest_land_of_its_nation()
    {
        var chart = World();
        Assert.Equal([0, 1, 2], chart.Holders.Names.Select(x => x.Nation));
        Assert.Equal(["st-w1", "st-b2", "st-c1"], chart.Holders.Names.Select(x => chart.Holders.LandAt(x.At)!.Id));
        // Of two lands of one station that do not touch, the larger one.
        Assert.InRange(chart.LatitudeOf(chart.Holders.Names[0].At), 40, 50);
    }

    private static string[] On(Panel page) => [.. page.Lines.Select(x => $"{x.Label}: {x.Text}")];

    [Fact]
    public void An_officers_page_says_who_she_is_and_what_she_can_do()
    {
        var desk = Open(change: x => x["characters"]![2]!["picture"] = "officer-a2");
        var page = desk.Panel(Place.Person, "ch-a2")!;
        Assert.Equal(("Marrow", new Portrait("M", "officer-a2")), (page.Title, page.Portrait));
        Assert.Equal(["Post: Commands Amber Quay", "Where: Amber Quay, since before the run", "With you: Unchanged", "Told: Nothing by your office yet", "Promises: None between you",
            "Abilities: Of 20: tactics 7, logistics 13, administration 16"], On(page));
        Assert.Equal([new(Place.Fleet, "fl-a", "First Flotilla"), new(Place.Station, "st-a1", "Amber Quay")], page.Links);
        Assert.Equal("Post: None now", On(desk.Panel(Place.Person, "ch-a1")!)[0]);
        Assert.Equal("Post: Commands First Flotilla", On(desk.Panel(Place.Person, "ch-a4")!)[0]);
        Assert.Contains("Promises: To Lark, 2 escorts by Day 12 · 00:00: open.", On(desk.Panel(Place.Person, "ch-a3")!));
        // Only an officer has a picture.
        Assert.Null(desk.Panel(Place.Station, "st-a1")!.Portrait);
    }

    [Theory]
    [InlineData("Ines Venn", "IV")]
    [InlineData("teal", "T")]
    [InlineData("Ana de la Mar", "AM")]
    [InlineData("\u00d6rn", "\u00d6")]
    public void Initials_are_those_of_the_first_and_the_last_name(string name, string initials) =>
        Assert.Equal(initials, Open(change: x => x["names"]!["ch-a1"] = name).Panel(Place.Person, "ch-a1")!.Portrait!.Initials);

    [Fact]
    public void An_officer_was_told_only_what_the_leaders_office_sent_her()
    {
        string[] Told(Desk.Desk desk, string person) => [.. On(desk.Panel(Place.Person, person)!).Where(x => x.StartsWith("Told: ", StringComparison.Ordinal)).Select(x => x[6..])];
        var desk = Open();
        Sails(desk, Both);
        // It still waits and has reached nobody.
        Assert.Equal(["Nothing by your office yet"], Told(desk, "ch-a1"));
        To(desk, 14400);
        Assert.Equal(["Day 11 · 00:00, orders to sail: Sail Convoy CV-1 with Teal and Plover"], Told(desk, "ch-a1"));
        Assert.Equal(["Day 11 · 00:00, your instruction: Sail Convoy CV-1 with Teal and Plover"], Told(desk, "ch-a4"));
        // She commands the port they left, and nobody in the leader's office wrote to her.
        Assert.Equal(["Nothing by your office yet"], Told(desk, "ch-a2"));
        To(desk, 17039);
        Assert.True(desk.Answer(Letter, LetterAnswer.Explain).IsQueued);
        To(desk, 17040);
        Assert.Equal(["Day 12 · 20:00, your answer to her letter: you explained", "Day 11 · 00:00, orders to sail: Sail Convoy CV-1 with Teal and Plover"], Told(desk, "ch-a1"));
        Assert.Equal(["Nothing by your office yet"], Told(desk, "ch-a2"));

        // A replaced instruction acted on nothing. Of two in one minute the later one stands first.
        desk = Open();
        Sails(desk, Both);
        Sails(desk, WithoutHer);
        Assert.StartsWith("Post: None now", On(desk.Panel(Place.Person, "ch-a1")!)[0], StringComparison.Ordinal);
        Gives(desk, "sh-a3", "st-a2");
        To(desk, 14400);
        Assert.Equal(2, Told(desk, "ch-a4").Length);
        Assert.Equal([.. desk.Campaign.View().Log.OfType<OrderCarriedOut>().Select(x => x.Order.Command is DispatchEscort).Reverse()],
            Told(desk, "ch-a4").Select(x => x.Contains("Send Marrow", StringComparison.Ordinal)));
    }

    [Fact]
    public void An_escort_is_one_until_she_arrives()
    {
        var desk = Open();
        Sails(desk, Both);
        To(desk, 14400);
        Assert.Equal("Post: None. Escort to Convoy CV-1", On(desk.Panel(Place.Person, "ch-a1")!)[0]);
        To(desk, 15841);
        Assert.Equal("Post: None now", On(desk.Panel(Place.Person, "ch-a1")!)[0]);
    }

    [Fact]
    public void Only_the_last_three_things_she_was_told_are_shown_and_a_refusal_is_one()
    {
        var desk = Open();
        Sails(desk, Both);
        To(desk, 14400);
        foreach (var minute in new[] { 14401, 14402, 14403 })
        {
            Gives(desk, "sh-a1", "st-a2");
            To(desk, minute);
        }
        var told = On(desk.Panel(Place.Person, "ch-a4")!).Where(x => x.StartsWith("Told: ", StringComparison.Ordinal)).ToList();
        Assert.Equal(["00:03", "00:02", "00:01"], told.Select(x => x[15..20]));
        Assert.All(told, x => Assert.EndsWith("your instruction: Send Teal to Saltmere. It was refused", x, StringComparison.Ordinal));
        // A refused order never reached the ship.
        Assert.Single(On(desk.Panel(Place.Person, "ch-a1")!), x => x.StartsWith("Told: ", StringComparison.Ordinal));
    }

    [Fact]
    public void No_answer_is_nothing_told_and_a_plan_that_stood_was_no_instruction()
    {
        var desk = Open();
        Assert.True(desk.Question is { } question && question.Text.Length > 0 && question.Accept());
        To(desk, 20000);
        Assert.Contains(desk.Inbox.SelectMany(x => x.Items), x => x.Subject.EndsWith("no reply", StringComparison.Ordinal));
        Assert.Contains("Told: Nothing by your office yet", On(desk.Panel(Place.Person, "ch-a4")!));
        Assert.Contains("Told: Nothing by your office yet", On(desk.Panel(Place.Person, "ch-a1")!));
    }

    [Fact]
    public void Open_promises_to_an_officer_come_first()
    {
        var desk = Open();
        Sails(desk, Both);
        To(desk, 17039);
        Assert.True(desk.Answer(Letter, LetterAnswer.Promise).IsQueued);
        To(desk, 17040);
        var promises = On(desk.Panel(Place.Person, "ch-a1")!).Where(x => x.StartsWith("Promises: ", StringComparison.Ordinal)).ToList();
        Assert.Equal(2, promises.Count);
        Assert.StartsWith("Promises: New meeting with Teal at Amber Quay", promises[0], StringComparison.Ordinal);
        Assert.EndsWith("○ Open", promises[0], StringComparison.Ordinal);
        Assert.EndsWith("✕ Missed", promises[1], StringComparison.Ordinal);
    }

    /// <summary>Whoever is named as commander can be opened there, also while she is away.</summary>
    [Fact]
    public void A_commander_can_be_opened_from_wherever_she_is_named()
    {
        var desk = Open();
        Link marrow = new(Place.Person, "ch-a2", "Marrow"), lark = new(Place.Person, "ch-a3", "Lark");
        Assert.Contains(marrow, desk.Panel(Place.Station, "st-a1")!.Links);
        // Without an instruction for the convoy the clock would stand.
        Sails(desk, WithoutHer);
        Gives(desk, "sh-a3", "st-a2");
        To(desk, 14400);
        Assert.StartsWith("Where: At sea", On(desk.Panel(Place.Person, "ch-a2")!)[1], StringComparison.Ordinal);
        Assert.Single(desk.Panel(Place.Station, "st-a1")!.Links, marrow);
        Assert.Single(desk.Panel(Place.Fleet, "fl-a")!.Links, x => x.Id == "ch-a4");
        Assert.Contains(lark, desk.Panel(Place.Convoy, "cv-1")!.Links);
        Assert.Contains(new("About Marrow", new(Place.Person, "ch-a2", "")), desk.List(ListKind.Stations).Single(x => x.Id == "st-a1").Actions);
        Assert.Contains(new("About Fulmar", new(Place.Person, "ch-a4", "")), desk.List(ListKind.Fleets).Single().Actions);
        // At sea there is no station to open from her page.
        Assert.DoesNotContain(desk.Panel(Place.Person, "ch-a2")!.Links, x => x.Place == Place.Station);
        To(desk, 15841);
        Assert.Contains(lark, desk.Read("station:15840")!.Links);
    }

    [Fact]
    public void Nobody_is_named_where_a_post_is_vacant()
    {
        var desk = Open(change: x => x["posts"]!.AsArray().Single(post => (string)post!["id"]! == "po-a1")!["holder"] = null);
        Assert.Contains(new("Commander", "nobody"), desk.Panel(Place.Station, "st-a1")!.Lines);
        Assert.Equal(["Open"], desk.List(ListKind.Stations).Single(x => x.Id == "st-a1").Actions.Select(x => x.Label));
        Assert.Contains("Post: None now", On(desk.Panel(Place.Person, "ch-a2")!));
    }
}
