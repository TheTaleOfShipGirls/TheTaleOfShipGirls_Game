using System.Text;
using Maritime.Desk;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

public class DeskTests
{
    private static readonly Demonstration Demo = Demonstration.Convoy(Sample(), File.ReadAllBytes(Repo.PathTo("tests/fixtures/convoy-14399.json")));
    private static readonly string[] Both = ["sh-a1", "sh-a2"], WithoutHer = ["sh-a2"];
    private const string Letter = "letter:me-1";

    private static Scenario Sample()
    {
        using var file = File.OpenRead(Repo.PathTo("samples/convoy.json"));
        return new JsonScenarioSource(allowFixture: true).Load(file);
    }

    private static Desk.Desk Open(RunKind kind = RunKind.Calm, DeskStore? store = null) => Desk.Desk.Open(Demo, store ?? new(), kind);

    private static void To(Desk.Desk desk, long minute)
    {
        desk.Advance(minute - desk.Now.Minutes);
        Assert.Equal(minute, desk.Now.Minutes);
    }

    private static string Pinned(string branch)
    {
        var file = System.Text.Json.Nodes.JsonNode.Parse(File.ReadAllText(Repo.PathTo("tests/fixtures/convoy-expected.json")))!;
        return (string)file["branches"]![branch]!["checksums"]!["player"]!;
    }

    [Theory]
    [InlineData("A", RunKind.Calm, true, 17039, LetterAnswer.Explain, 7)]
    [InlineData("A", RunKind.Calm, true, 17039, LetterAnswer.Explain, 100_000)]
    [InlineData("B", RunKind.Calm, false, 16559, LetterAnswer.Promise, 7)]
    [InlineData("C", RunKind.Interrupted, true, 17759, LetterAnswer.Promise, 7)]
    [InlineData("C", RunKind.Interrupted, true, 17759, LetterAnswer.Promise, 100_000)]
    public void A_played_branch_ends_like_the_pinned_run(string branch, RunKind kind, bool withHer, long answerAt, LetterAnswer answer, long step)
    {
        var desk = Open(kind);
        Assert.True(desk.InstructConvoy(withHer ? Both : WithoutHer).IsQueued);
        while (desk.Now.Minutes < answerAt) desk.Advance(Math.Min(step, answerAt - desk.Now.Minutes));
        Assert.True(desk.Answer(Letter, answer).IsQueued);
        while (!desk.IsFinished) desk.Advance(step);
        Assert.Equal(43200, desk.Now.Minutes);
        Assert.Equal(Pinned(branch), desk.Checksum);
    }

    [Fact]
    public void Time_waits_until_the_leader_instructs_or_accepts_the_default()
    {
        var desk = Open();
        desk.Advance(500);
        Assert.Equal(14399, desk.Now.Minutes);
        var question = desk.Question;
        Assert.NotNull(question);
        Assert.True(question.Accept());
        Assert.Null(desk.Question);
        Assert.False(question.Accept());
        desk.Advance(1);
        var order = Assert.Single(desk.Campaign.View().Log.OfType<OrderCarriedOut>()).Order;
        Assert.Equal(("po-af", null, "leader:gov-a"), (order.Issuer, order.InstructedBy, order.AskedLeader));
        Assert.Equal(new SailConvoy(new("cv-1"), Both.Select(ship => new EscortId(ship))), order.Command);
    }

    [Fact]
    public void A_run_that_accepts_the_default_ends_like_the_pinned_run()
    {
        var desk = Open();
        Assert.True(desk.Question!.Accept());
        desk.Advance(100_000);
        Assert.Equal(Pinned("D"), desk.Checksum);
    }

    [Fact]
    public void A_question_cannot_be_accepted_after_an_instruction()
    {
        var desk = Open();
        var question = desk.Question!;
        desk.InstructConvoy(WithoutHer);
        Assert.Null(desk.Question);
        Assert.False(question.Accept());
        desk.Advance(1);
        Assert.Null(Assert.Single(desk.Campaign.View().Log.OfType<OrderCarriedOut>()).Order.AskedLeader);
    }

    [Fact]
    public void An_order_for_one_ship_does_not_answer_the_question()
    {
        var desk = Open();
        desk.InstructShip("sh-a3", "st-a2");
        Assert.NotNull(desk.Question);
    }

    [Theory]
    [InlineData(14399)]
    [InlineData(14998)]
    [InlineData(14999)]
    [InlineData(15000)]
    [InlineData(16000)]
    public void A_resumed_run_keeps_its_interruption(long minute)
    {
        var store = new DeskStore();
        var desk = Open(RunKind.Interrupted, store);
        desk.InstructConvoy(Both);
        To(desk, minute);
        desk.Save();
        var resumed = Desk.Desk.Resume(Demo, store);
        To(desk, 17759);
        To(resumed, 17759);
        Assert.Equal(desk.Checksum, resumed.Checksum);
        Assert.Single(resumed.Campaign.View().Log.OfType<ConvoyDelayed>());
        resumed.Answer(Letter, LetterAnswer.Promise);
        To(resumed, 43200);
        Assert.Equal(Pinned("C"), resumed.Checksum);
    }

    [Fact]
    public void A_calm_run_is_never_interrupted()
    {
        var store = new DeskStore();
        var desk = Open(RunKind.Calm, store);
        desk.InstructConvoy(Both);
        To(desk, 14999);
        desk.Save();
        var resumed = Desk.Desk.Resume(Demo, store);
        To(resumed, 43200);
        Assert.Empty(resumed.Campaign.View().Log.OfType<ConvoyDelayed>());
    }

    [Fact]
    public void A_damaged_save_is_named_and_the_one_before_it_can_be_resumed()
    {
        var folder = Directory.CreateTempSubdirectory("desk-");
        try
        {
            var store = new FileCampaignStore(folder.FullName);
            var desk = Desk.Desk.Open(Demo, store, RunKind.Interrupted);
            desk.Save();
            var first = desk.Checksum;
            desk.InstructConvoy(Both);
            To(desk, 14500);
            desk.Save();
            var file = Path.Combine(folder.FullName, "convoy.json");
            File.WriteAllText(file, File.ReadAllText(file).Replace("\"now\":14500", "\"now\":14501", StringComparison.Ordinal));
            Assert.Equal(SaveCodes.Corrupt, Assert.Throws<InvalidDataException>(() => Desk.Desk.Resume(Demo, store)).Message);
            var resumed = Desk.Desk.Resume(Demo, store, previous: true);
            Assert.Equal(first, resumed.Checksum);
            // A crash after the first of the two writes. The good save must not lose its entry.
            var broken = new DeskStore();
            foreach (var slot in new[] { "convoy", "convoy-run" }) broken.Slots[slot] = store.Read(slot);
            broken.Slots["convoy.previous"] = store.Read("convoy", previous: true);
            var again = Desk.Desk.Resume(Demo, broken, previous: true);
            To(again, 14399);
            again.InstructConvoy(WithoutHer);
            broken.WritesLeft = 1;
            Assert.Throws<IOException>(again.Save);
            Assert.Equal(first, Desk.Desk.Resume(Demo, broken, previous: true).Checksum);
            // Saving again replaces the damaged one.
            resumed.Save();
            Assert.Equal(first, Desk.Desk.Resume(Demo, store).Checksum);
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }

    private static string Refused(DeskStore store) => Assert.Throws<InvalidDataException>(() => Desk.Desk.Resume(Demo, store)).Message;

    [Fact]
    public void A_save_without_its_companion_is_refused()
    {
        var store = new DeskStore();
        Assert.Equal(SaveCodes.Missing, Refused(store));
        var desk = Open(RunKind.Interrupted, store);
        desk.Save();
        var companion = store.Slots["convoy-run"];

        store.Slots.Remove("convoy-run");
        Assert.Equal(RunCodes.Missing, Refused(store));

        // Another save of the same run, copied over this one.
        store.Slots["convoy-run"] = companion;
        desk.InstructConvoy(Both);
        store.Slots["convoy"] = desk.Campaign.Save();
        Assert.Equal(RunCodes.Mismatch, Refused(store));
        store.Slots["convoy-run"] = "[]"u8.ToArray();
        Assert.Equal(RunCodes.Mismatch, Refused(store));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[null]")]
    [InlineData("""[{"Save":"x","Kind":"Stormy","Read":[]}]""")]
    [InlineData("""[{"Save":"x","Kind":1,"Read":[]}]""")]
    [InlineData("""[{"Save":"x","Read":[]}]""")]
    [InlineData("""[{"Save":null,"Kind":"Calm","Read":[]}]""")]
    [InlineData("""[{"Save":"x","Kind":"Calm","Read":[null]}]""")]
    [InlineData("""[{"Save":"x","Kind":"Calm","Read":[],"More":1}]""")]
    public void A_damaged_companion_is_refused(string text)
    {
        var store = new DeskStore();
        Open(RunKind.Interrupted, store).Save();
        store.Slots["convoy-run"] = Encoding.UTF8.GetBytes(text);
        Assert.Equal(RunCodes.Unreadable, Refused(store));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void A_save_that_stops_halfway_leaves_the_old_run_usable(int writes)
    {
        var store = new DeskStore();
        var desk = Open(RunKind.Interrupted, store);
        desk.Save();
        var old = desk.Checksum;
        desk.InstructConvoy(Both);
        To(desk, 14500);
        store.WritesLeft = writes;
        Assert.Throws<IOException>(desk.Save);
        store.WritesLeft = int.MaxValue;
        var resumed = Desk.Desk.Resume(Demo, store);
        Assert.Equal(old, resumed.Checksum);
        resumed.InstructConvoy(Both);
        To(resumed, 15000);
        Assert.Single(resumed.Campaign.View().Log.OfType<ConvoyDelayed>());
    }
}

/// <summary>A store in memory that can stop working.</summary>
internal sealed class DeskStore : ICampaignStore
{
    public Dictionary<string, byte[]> Slots { get; } = [];
    public int WritesLeft { get; set; } = int.MaxValue;
    public void Write(string slot, ReadOnlySpan<byte> save)
    {
        if (WritesLeft-- <= 0) throw new IOException("The disk is full.");
        Slots[slot] = save.ToArray();
    }
    public byte[] Read(string slot, bool previous = false) => Slots.GetValueOrDefault(previous ? slot + ".previous" : slot) ?? throw new InvalidDataException(SaveCodes.Missing);
}
