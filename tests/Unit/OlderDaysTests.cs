using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>The reports of cargo go on with the days of the archive. The numbers F11 and so on are those of docs/plans/first-order.md.</summary>
public class OlderDaysTests
{
    private readonly DeskStore store = new();
    private readonly MemoryArchive archive = new();

    private static Scenario Of(int kept) => CargoSheetTests.Scenario(x =>
    {
        x["historyDays"] = kept;
        x["economy"]!["shipments"] = JsonNode.Parse("""
            [{"from":"st-a1","to":"st-a2","good":"steel","amount":5},{"from":"st-a1","to":"st-b1","good":"steel","amount":3},{"from":"st-b1","to":"st-a1","good":"supplies","amount":2}]
            """);
    });

    private OwnSaves Saves() => new(store, archive, Encoding.UTF8.GetBytes("one"));
    private Watch Open(int kept = 2, bool hasPlace = true) => Watch.Open(Of(kept), "gov-a", hasPlace ? Saves() : null);
    private static void ToDay(Watch run, long day) => run.Advance((day - 1) * SimTime.MinutesPerDay + 60 - run.Now.Minutes);
    private static List<string> Days(Watch run) => [.. run.List(ListKind.Cargo).Select(x => x.Title)];

    /// <summary>Each row and the whole page of its day.</summary>
    private static List<string> All(Watch run) => [.. run.List(ListKind.Cargo).Select(x => $"{x.Title}: {x.Text} {string.Join(" | ", run.Panel(Place.Cargo, x.Actions[0].Link!.Id)!.Lines)}")];

    private static void ShowAll(Watch run)
    {
        for (var press = 0; run.Older is { CanShow: true }; press++)
        {
            Assert.True(press < 50);
            run.ShowOlder();
            Assert.Equal(run.CountOf(ListKind.Cargo), run.List(ListKind.Cargo).Count);
        }
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void F11_and_F13_older_days_are_there_once_and_whole_also_after_a_save(bool isSaved)
    {
        var (run, whole) = (Open(), Open(kept: 90));
        Assert.Null(run.Older);
        foreach (var one in new[] { run, whole }) ToDay(one, 8);
        Assert.Null(whole.Older);
        if (isSaved)
        {
            run.Save();
            run = Watch.Resume(Of(2), "gov-a", Saves());
        }
        Assert.Equal(["Day 8", "Day 7", "Day 6"], Days(run));
        Assert.Equal(new("Before Day 6", "Older days are not in this list. Show older looks for them.", true), run.Older);
        Assert.Contains("The reports go back to Day 6. Show older, under Reports, looks for the days before.", run.Panel(Place.Cargo, "day-3")!.Lines.Single().Text, StringComparison.Ordinal);
        ShowAll(run);
        // A day with a cargo that was still at sea has its report in both places.
        Assert.Equal(All(whole), All(run));
        Assert.Equal(new("The first day", "Nothing is older.", false), run.Older);
        run.ShowOlder();
        Assert.Equal(All(whole), All(run));
    }

    /// <summary>A page of the game holds 100 reports, and here a day has more.</summary>
    [Fact]
    public void A_day_that_is_longer_than_a_page_is_shown_whole()
    {
        static Scenario Busy(int kept) => WatchTests.Busy(kept);
        var (run, whole) = (Watch.Open(Busy(3), "gov-3", Saves()), Watch.Open(Busy(90), "gov-3", Saves()));
        foreach (var one in new[] { run, whole }) ToDay(one, 26);
        Assert.Equal("Before Day 23", run.Older!.Title);
        for (var last = 23L; run.Older is { CanShow: true };)
        {
            run.ShowOlder();
            var from = long.Parse(Days(run)[^1][4..], null);
            Assert.True(!run.Older!.CanShow || from <= last - 7 && run.Older.Title == $"Before Day {from}", $"From Day {last} to Day {from}");
            Assert.Equal(All(whole).Take(Days(run).Count), All(run));
            last = from;
        }
        Assert.Equal(All(whole), All(run));
    }

    /// <summary>The first page ends within Day 20, the next one passes over quiet days, and the last is cut short by a missing part.</summary>
    [Fact]
    public void Only_whole_days_count_and_days_without_reports_are_told()
    {
        Queue<EarlierReports> pages = new([new([], new("b", 50, 21), null), new([], new("c", 40, 14), null), new([], new("d", 40, 2), null), new([], null, 2)]);
        List<ReportPlace?> asked = [];
        var older = new OlderDays(21, place => { asked.Add(place); return pages.Dequeue(); });
        Assert.Equal(new("Before Day 21", "Older days are not in this list. Show older looks for them.", true), older.Row(true));
        older.ReadMore();
        Assert.Equal((14, 2), (older.From, asked.Count));
        Assert.Equal(new("Before Day 14", "No cargo on the days that were read last. Show older looks further back.", true), older.Row(false));
        older.ReadMore();
        Assert.Equal((2, true), (older.From, older.HasMore));
        older.ReadMore();
        Assert.Equal([null, "b", "c", "d"], asked.Select(x => x?.Part));
        Assert.Equal(new("Before Day 2", "Nothing before Day 2 can be shown. A part of the archive is missing or damaged.", false), older.Row(false));
    }

    /// <param name="part">The day before the one that the part is of.</param>
    [Theory]
    [InlineData(2, 4, false)]
    [InlineData(2, 4, true)]
    [InlineData(4, 6, false)]
    public void F12_a_missing_or_damaged_part_ends_the_list_and_the_last_row_says_so(long part, long first, bool isDamaged)
    {
        var run = Open();
        ToDay(run, 8);
        run.Save();
        run = Watch.Resume(Of(2), "gov-a", Saves());
        var key = archive.Parts.Single(x => JsonNode.Parse(x.Value)!["day"]!.GetValue<long>() == part).Key;
        if (isDamaged) archive.Parts[key] = "{"u8.ToArray(); else archive.Parts.Remove(key);
        ShowAll(run);
        Assert.Equal(Enumerable.Range((int)first, 9 - (int)first).Reverse().Select(x => $"Day {x}"), Days(run));
        Assert.Equal(new($"Before Day {first}", $"Nothing before Day {first} can be shown. A part of the archive is missing or damaged.", false), run.Older);
        Assert.Equal(run.Older!.Text, run.Panel(Place.Cargo, "day-2")!.Lines.Single().Text);
    }

    [Fact]
    public void After_a_midnight_the_older_days_are_read_anew_and_not_before()
    {
        var (run, whole) = (Open(), Open(kept: 90));
        foreach (var one in new[] { run, whole }) ToDay(one, 8);
        ShowAll(run);
        run.Advance(600);
        whole.Advance(600);
        Assert.Equal(All(whole), All(run));
        foreach (var one in new[] { run, whole }) ToDay(one, 9);
        Assert.Equal(["Day 9", "Day 8", "Day 7"], Days(run));
        Assert.Equal("Before Day 7", run.Older!.Title);
        ShowAll(run);
        Assert.Equal(All(whole), All(run));
    }

    [Fact]
    public void Quiet_days_are_passed_over_and_a_run_without_a_place_for_saves_says_that_older_days_are_gone()
    {
        var run = Watch.Open(CargoSheetTests.Scenario(x => x["historyDays"] = 1), "gov-a", Saves());
        Assert.True(run.Give(run.CargoFrom("st-a1")! with { Amount = 5, IsDaily = false }).IsQueued);
        ToDay(run, 9);
        Assert.Empty(Days(run));
        ShowAll(run);
        Assert.Equal(["Day 2", "Day 1"], Days(run));

        var bare = Open(hasPlace: false);
        ToDay(bare, 8);
        Assert.Equal(new("Before Day 6", "These days are no longer on record.", false), bare.Older);
        bare.ShowOlder();
        Assert.Equal(3, Days(bare).Count);
    }

    /// <summary>The game asks at most 60 parts at once, and what others do makes parts too.</summary>
    [Fact]
    public void Days_on_which_only_others_sailed_are_told_as_days_without_cargo()
    {
        var run = Watch.Open(CargoSheetTests.Scenario(x =>
        {
            x["historyDays"] = 1;
            foreach (var one in x["economy"]!["plan"]!["classes"]!.AsArray()) one!["makes"] = JsonNode.Parse("""{"fuel":60,"supplies":60}""");
            x["economy"]!["shipments"] = JsonNode.Parse("""[{"from":"st-a1","to":"st-a2","good":"supplies","amount":1}]""");
        }), "gov-b", Saves());
        ToDay(run, 80);
        Assert.Equal("Older days are not in this list. Show older looks for them.", run.Older!.Text);
        run.ShowOlder();
        Assert.Empty(Days(run));
        Assert.Equal(new("Before Day 19", "No cargo on the days that were read last. Show older looks further back.", true), run.Older);
    }
}
