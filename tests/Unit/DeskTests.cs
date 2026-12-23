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

    /// <summary>Read the question, then accept the fleet's plan.</summary>
    internal static void LetStand(Desk.Desk desk)
    {
        var question = desk.Question!;
        Assert.NotEmpty(question.Text);
        Assert.True(question.Accept());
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
        for (var left = 43200 / step + 1; left > 0 && desk.Now.Minutes < answerAt; left--) desk.Advance(Math.Min(step, answerAt - desk.Now.Minutes));
        Assert.True(desk.Answer(Letter, answer).IsQueued);
        // A run that stands still must fail and not hang.
        for (var left = 43200 / step + 1; left > 0 && !desk.IsFinished; left--) desk.Advance(step);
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
        Assert.NotEmpty(question.Text);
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
        LetStand(desk);
        desk.Advance(100_000);
        Assert.Equal(Pinned("D"), desk.Checksum);
    }

    [Fact]
    public void A_question_cannot_be_accepted_after_an_instruction()
    {
        var desk = Open();
        var question = desk.Question!;
        Assert.NotEmpty(question.Text);
        desk.InstructConvoy(WithoutHer);
        Assert.Null(desk.Question);
        Assert.False(question.Accept());
        desk.Advance(1);
        Assert.Null(Assert.Single(desk.Campaign.View().Log.OfType<OrderCarriedOut>()).Order.AskedLeader);
    }

    [Fact]
    public void A_question_cannot_be_accepted_unless_its_text_was_read()
    {
        var desk = Open();
        Assert.False(desk.Question!.Accept());
        Assert.Empty(desk.Orders);
        // Another question object does not know what this one told.
        Assert.NotEmpty(desk.Question.Text);
        Assert.False(desk.Question.Accept());
        // An order can make the fleet's plan impossible. Then the text says something else and has to be read again.
        var question = desk.Question;
        Assert.Contains("the fleet's plan stands", question.Text, StringComparison.Ordinal);
        Assert.True(desk.InstructShip("sh-a1", "st-a2").IsQueued);
        Assert.False(question.Accept());
        Assert.Contains("stays in port", question.Text, StringComparison.Ordinal);
        Assert.True(question.Accept());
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
            File.WriteAllText(file, File.ReadAllText(file)[..^40]);
            Assert.Equal(RunCodes.Unreadable, Assert.Throws<InvalidDataException>(() => Desk.Desk.Resume(Demo, store)).Message);
            var resumed = Desk.Desk.Resume(Demo, store, previous: true);
            Assert.Equal(first, resumed.Checksum);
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
    public void A_missing_save_is_named() => Assert.Equal(SaveCodes.Missing, Refused(new()));

    /// <summary>Until the interruption, the campaigns of both kinds of run are equal.</summary>
    [Fact]
    public void Each_save_resumes_as_its_own_kind_of_run()
    {
        var store = new DeskStore();
        var (calm, struck) = (Open(RunKind.Calm, store), Open(RunKind.Interrupted, store));
        Assert.Equal(calm.Campaign.Save(), struck.Campaign.Save());
        int Delays(bool previous)
        {
            var desk = Desk.Desk.Resume(Demo, store, previous);
            desk.InstructConvoy(Both);
            To(desk, 15100);
            return desk.Campaign.View().Log.OfType<ConvoyDelayed>().Count();
        }
        calm.Save();
        struck.Save();
        Assert.Equal((1, 0), (Delays(previous: false), Delays(previous: true)));
        calm.Save();
        Assert.Equal((0, 1), (Delays(previous: false), Delays(previous: true)));
    }

    [Theory]
    [InlineData("\"Calm\"", "\"Interrupted\"")]
    [InlineData("\"Calm\"", "\"calm\"")]
    [InlineData("\"Calm\"", "\" Calm \"")]
    [InlineData("\"Calm\"", "\"Calm, Interrupted\"")]
    [InlineData("\"Calm\"", "\"Stormy\"")]
    [InlineData("\"Calm\"", "0")]
    [InlineData("\"Calm\"", "null")]
    [InlineData("\"Kind\":\"Calm\",", "")]
    [InlineData("\"Kind\":\"Calm\",", "\"Kind\":\"Interrupted\",\"Kind\":\"Calm\",")]
    [InlineData("\"Kind\":\"Calm\",", "\"More\":1,\"Kind\":\"Calm\",")]
    [InlineData("\"Read\":[]", "\"Read\":[null]")]
    [InlineData("\"Read\":[]", "\"Read\":null")]
    [InlineData("\"Read\":[]", "\"Read\":[\"decision\"]")]
    [InlineData("\"Read\":[]", "\"Read\": []")]
    [InlineData("\"Save\":\"", "\"Save\":\"AAAA")]
    public void A_stored_run_that_was_changed_is_refused(string from, string to)
    {
        var store = new DeskStore();
        Open(RunKind.Calm, store).Save();
        var text = Encoding.UTF8.GetString(store.Slots["convoy"]);
        Assert.Contains(from, text, StringComparison.Ordinal);
        store.Slots["convoy"] = Encoding.UTF8.GetBytes(text.Replace(from, to, StringComparison.Ordinal));
        Assert.Equal(RunCodes.Unreadable, Refused(store));
    }

    /// <summary>A kind that was changed together with its checksum is still accepted only if it is written exactly.</summary>
    [Theory]
    [InlineData("calm")]
    [InlineData(" Interrupted ")]
    [InlineData("Calm, Interrupted")]
    [InlineData("0")]
    public void Only_the_exact_name_of_a_kind_is_accepted(string kind)
    {
        var store = new DeskStore();
        Open(RunKind.Calm, store).Save();
        var file = RunFile.Load(store, previous: false).File with { Kind = kind, Checksum = "" };
        var hash = System.Security.Cryptography.SHA256.HashData(System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(file));
        store.Slots["convoy"] = System.Text.Json.JsonSerializer.SerializeToUtf8Bytes(file with { Checksum = Convert.ToHexStringLower(hash) });
        Assert.Equal(RunCodes.Unreadable, Refused(store));
    }

    [Theory]
    [InlineData("")]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("a campaign's own save")]
    public void Something_else_in_the_place_of_a_stored_run_is_refused(string text)
    {
        var store = new DeskStore();
        store.Slots["convoy"] = text.StartsWith('a') ? Open().Campaign.Save() : Encoding.UTF8.GetBytes(text);
        Assert.Equal(RunCodes.Unreadable, Refused(store));
    }

    [Fact]
    public void A_save_that_fails_leaves_the_old_run_usable()
    {
        var store = new DeskStore();
        var desk = Open(RunKind.Interrupted, store);
        desk.Save();
        var old = desk.Checksum;
        desk.InstructConvoy(Both);
        To(desk, 14500);
        store.WritesLeft = 0;
        Assert.Throws<IOException>(desk.Save);
        Assert.Equal(old, Desk.Desk.Resume(Demo, store).Checksum);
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
        if (Slots.TryGetValue(slot, out var old)) Slots[slot + ".previous"] = old;
        Slots[slot] = save.ToArray();
    }
    public byte[] Read(string slot, bool previous = false) => Slots.GetValueOrDefault(previous ? slot + ".previous" : slot) ?? throw new InvalidDataException(SaveCodes.Missing);
}
