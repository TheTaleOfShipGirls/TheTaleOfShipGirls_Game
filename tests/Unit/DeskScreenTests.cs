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

    private static Desk.Desk Open(RunKind kind = RunKind.Calm, int delay = 720, DeskStore? store = null)
    {
        var sample = JsonNode.Parse(File.ReadAllText(Repo.PathTo("samples/convoy.json")))!;
        sample["fixture"]!["disruptions"]![0]!["delay"] = delay;
        var scenario = new JsonScenarioSource(allowFixture: true).Load(new MemoryStream(Encoding.UTF8.GetBytes(sample.ToJsonString())));
        var campaign = Campaign.Start(scenario, 7);
        campaign.AdvanceTo(new(14399));
        return Desk.Desk.Open(Demonstration.Convoy(scenario, campaign.Save()), store ?? new(), kind);
    }

    private static void To(Desk.Desk desk, long minute) => desk.Advance(minute - desk.Now.Minutes);

    /// <summary>Everything a scene can draw, as text.</summary>
    private static string Shown(Desk.Desk desk)
    {
        var text = new StringBuilder();
        void Add(object? screen) => text.Append(JsonSerializer.Serialize(screen)).Append('\n');
        Add(desk.Top);
        Add(desk.Map);
        Add(desk.Inbox);
        Add(desk.Decision);
        Add(desk.Orders);
        Add(desk.Promises);
        Add(desk.Journal);
        Add(desk.Column);
        Add(desk.Question?.Text);
        foreach (var ship in desk.Ships)
        {
            Add(ship);
            foreach (var (station, name) in ship.Destinations) Add((name, desk.Ship(ship.Ship, station)).ToString());
        }
        foreach (var station in desk.Map.Stations) Add(desk.Panel(Place.Station, station.Id));
        foreach (var person in new[] { "ch-a1", "ch-a2", "ch-a3", "ch-a4" }) Add(desk.Panel(Place.Person, person));
        Add(desk.Panel(Place.Convoy, "cv-1"));
        Add(desk.Panel(Place.Fleet, "fl-a"));
        foreach (var item in desk.Inbox.SelectMany(x => x.Items)) Add(desk.Read(item.Key));
        return text.ToString();
    }

    private static string Body(Desk.Desk desk, string key) => desk.Read(key)!.Body.ReplaceLineEndings("\n");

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
        Assert.Equal([new("Belongs to", "Birch Compact")], quiet.Panel(Place.Station, "st-b1")!.Lines);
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
        Assert.StartsWith($"{desk.Decision.Choices[index].Escorts.Count * 12} t,", Effect("Fuel"), StringComparison.Ordinal);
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
            ("No instruction, no reply", RunKind.Calm, null, 17039, null)
        })
        {
            var desk = Open(kind);
            if (escorts is null) Assert.True(desk.Question!.Accept());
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
            text.Append($"==== Journal\n{desk.Journal.Body}\n==== Comparison: {desk.Column!.Heading}\n");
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
        Assert.Contains(OrderCodes.Committed, desk.Ship("sh-a1", "st-a2").Warning, StringComparison.Ordinal);
        Assert.Null(desk.Ship("sh-a3", "st-a2").Warning);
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
        desk.Question!.Accept();
        desk.Advance(100_000);
        Assert.Contains(desk.Inbox.SelectMany(x => x.Items), x => x.Subject.EndsWith("the order was refused", StringComparison.Ordinal));
        Assert.Contains("It has not left Amber Quay.", Body(desk, "national:15840"), StringComparison.Ordinal);
        Assert.Contains("the convoy did not sail", Body(desk, "national:15840").Replace("\n           ", " ", StringComparison.Ordinal), StringComparison.Ordinal);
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
}
