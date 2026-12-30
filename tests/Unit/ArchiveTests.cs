using System.Text;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

/// <summary>Files in memory, which a test can lose, damage or refuse.</summary>
internal sealed class MemoryArchive : IHistoryArchive
{
    public Dictionary<string, byte[]> Parts { get; } = new(StringComparer.Ordinal);

    /// <summary>The disk is full after this many writes.</summary>
    public int Room { get; set; } = int.MaxValue;

    /// <summary>In the order of asking.</summary>
    public List<string> Asked { get; } = [];

    public void Write(string name, ReadOnlySpan<byte> part)
    {
        if (Room-- <= 0) throw new IOException("Full.");
        Parts[name] = part.ToArray();
    }

    public byte[]? Read(string name)
    {
        Asked.Add(name);
        return Parts.GetValueOrDefault(name);
    }

    /// <summary>Newest page first, up to the end.</summary>
    public List<EarlierReports> Pages(Campaign campaign, string reader)
    {
        List<EarlierReports> pages = [campaign.Earlier(this, reader)];
        while (pages[^1].Next is { } next) pages.Add(campaign.Earlier(this, reader, next));
        return pages;
    }

    public List<Report> Whole(Campaign campaign, string reader)
    {
        var pages = Pages(campaign, reader);
        Assert.All(pages, x => Assert.Null(x.LostBefore));
        return [.. pages.SelectMany(x => x.Reports).Concat(campaign.Reports(reader)).OrderBy(x => x.Number)];
    }
}

/// <summary>
/// The days that were cut, beside the saves. The examples are A2 to A8 of docs/plans/bounded-history.md. A1 is the main test of
/// HistoryTests, which plays random campaigns with an archive.
/// </summary>
public sealed class ArchiveTests : IDisposable
{
    private const string Leader = "leader:gov-a", Fleet = "po-af", Other = "po-ad";
    private const long Day = SimTime.MinutesPerDay;
    private readonly string folder = Directory.CreateTempSubdirectory("maritime-").FullName;

    public void Dispose() => Directory.Delete(folder, recursive: true);

    private static Scenario Two(int days = 2) => Scenario.From(HistoryTests.World(days));
    private static Campaign Load(byte[] save) => HistoryTests.Kept(Campaign.Load(Two(), save));

    private static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    /// <summary>One sailing and one landing on each of days 1 to 7. Now it is day 8, and days 1 to 5 were cut.</summary>
    private static Campaign Week() => At(HistoryTests.Traffic(2, 1, 2, 3, 4, 5, 6, 7), 7 * Day);

    private static long[] DaysOf(IEnumerable<Report> reports) => [.. reports.Select(x => x.Time.Minutes / Day + 1).Distinct()];

    [Fact]
    public void A2_the_pages_begin_with_the_newest_and_end()
    {
        Campaign Play(int days)
        {
            var campaign = HistoryTests.Kept(Campaign.Start(Two(days), 7));
            for (var day = 0; day < 42; day++)
            {
                foreach (var ship in new[] { "sh-a1", "sh-a2", "sh-a3", "sh-a4", "sh-a5" })
                {
                    var (office, at) = (ship is "sh-a3" or "sh-a5" ? Other : Fleet, campaign.State.Fleet.Escorts[new(ship)].Station!.Value.Value);
                    campaign.Submit(new(office, campaign.NextNumber(office), new DispatchEscort(new(ship), new(at == "st-a1" ? "st-a2" : "st-a1"))));
                }
                At(campaign, (day + 1) * Day);
            }
            return campaign;
        }
        var (campaign, whole, archive) = (Play(3), Play(3650), new MemoryArchive());
        campaign.Save(archive);
        var pages = archive.Pages(campaign, Leader);
        var cut = campaign.ReportCount(Leader) - campaign.Reports(Leader).Count;
        Assert.InRange(cut, 301, 400);
        Assert.Equal([100, 100, 100, (int)cut - 300], pages.Select(x => x.Reports.Count));
        // Within a page the oldest comes first, and the pages follow each other without a gap.
        var numbers = pages.AsEnumerable().Reverse().SelectMany(x => x.Reports).Select(x => x.Number).ToList();
        Assert.Equal(numbers.Order(), numbers);
        Assert.Equal(whole.Reports(Leader), archive.Whole(campaign, Leader));

        // A full page that is also the last one has no next.
        var exact = campaign.Earlier(archive, Leader, pages[0].Next! with { Below = 101 });
        Assert.Equal((100, null, null), (exact.Reports.Count, exact.Next, exact.LostBefore));
    }

    [Fact]
    public void A3_a_stop_between_the_two_writes_loses_nothing()
    {
        var archive = new MemoryArchive();
        var campaign = At(HistoryTests.Traffic(2, 1, 2, 3, 4), 5 * Day);
        var first = campaign.Save(archive);
        At(campaign, 7 * Day);
        var expected = campaign.Reports(Leader);
        campaign.Save(archive);
        // The bytes of this second save are lost. The first one goes on from where it was.
        var (again, names) = (Load(first), archive.Parts.Keys.ToList());
        Assert.Equal(DaysOf(HistoryTests.Traffic(3650, 1, 2, 3, 4).Reports(Leader)).Take(3), DaysOf(archive.Whole(again, Leader)).Take(3));
        At(again, 7 * Day).Save(archive);
        Assert.Equal(expected, again.Reports(Leader));
        Assert.Equal(names, archive.Parts.Keys);
    }

    [Fact]
    public void A4_a_write_that_fails_leaves_every_day_waiting()
    {
        var campaign = Week();
        var waiting = campaign.Closed;
        var archive = new MemoryArchive { Room = 1 };
        Assert.Throws<IOException>(() => campaign.Save(archive));
        Assert.Same(waiting, campaign.Closed);
        // Until then the reader misses nothing either.
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], DaysOf(new MemoryArchive().Whole(campaign, Leader)));

        archive.Room = int.MaxValue;
        var save = campaign.Save(archive);
        Assert.Equal((5, 0), (archive.Parts.Count, campaign.Closed.Count));
        Assert.Equal(campaign.Save(), save);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], DaysOf(archive.Whole(Load(save), Leader)));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A5_and_A6_a_part_that_is_missing_or_damaged_is_named_by_its_day(bool isDamaged)
    {
        var (campaign, archive) = (Week(), new MemoryArchive());
        var (third, all) = (campaign.Closed[2], archive);
        var save = campaign.Save(archive);
        // Still a day that can be read, with another port in it.
        if (isDamaged) all.Parts[third.Name] = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(third.Content).Replace("st-a1", "st-b1"));
        else all.Parts.Remove(third.Name);

        campaign = Load(save);
        var page = Assert.Single(archive.Pages(campaign, Leader));
        Assert.Equal(4, page.LostBefore);
        // The last word of the ship from day 5 is still with the campaign.
        Assert.Equal([4, 5, 6, 7], DaysOf(page.Reports.Concat(campaign.Reports(Leader))));
        // The game does not care.
        Assert.Equal(At(Week(), 9 * Day).Checksum(), At(campaign, 9 * Day).Checksum());

        // One that still has the day writes it again.
        Week().Save(archive);
        Assert.Equal([1, 2, 3, 4, 5, 6, 7], DaysOf(archive.Whole(Load(save), Leader)));
    }

    [Fact]
    public void A7_two_ways_on_from_one_save_keep_their_own_past()
    {
        var archive = new MemoryArchive();
        var save = At(HistoryTests.Traffic(2, 1, 2), 3 * Day).Save(archive);
        var ends = new List<(byte[] Save, long[] Days)>();
        foreach (var day in new long[] { 4, 5 })
        {
            var campaign = At(Load(save), (day - 1) * Day + 10);
            campaign.Submit(new(Fleet, campaign.NextNumber(Fleet), new DispatchEscort(new("sh-a1"), new("st-a2"))));
            ends.Add((At(campaign, 9 * Day).Save(archive), [1, 2, day]));
        }
        Assert.All(ends, x => Assert.Equal(x.Days, DaysOf(archive.Whole(Load(x.Save), Leader))));
    }

    [Fact]
    public void A8_without_an_archive_the_campaign_goes_on_and_says_what_is_missing()
    {
        var campaign = Load(Week().Save(new MemoryArchive()));
        var page = Assert.Single(new MemoryArchive().Pages(campaign, Leader));
        Assert.Equal((6L, 0), (page.LostBefore, page.Reports.Count));
        Assert.Equal(At(Week(), 9 * Day).Checksum(), At(campaign, 9 * Day).Checksum());

        // Where nothing was cut nothing can be missing.
        page = Assert.Single(new MemoryArchive().Pages(HistoryTests.Traffic(3650, 1, 2), Leader));
        Assert.Equal((null, 0), (page.LostBefore, page.Reports.Count));
    }

    [Fact]
    public void One_call_reads_a_limited_number_of_parts()
    {
        var (campaign, archive) = (At(HistoryTests.Traffic(1, [.. Enumerable.Range(1, 90)]), 95 * Day), new MemoryArchive());
        campaign.Save(archive);
        // Nobody of this name was ever told anything, so the whole way back would be read for nothing.
        var page = campaign.Earlier(archive, "leader:gov-b");
        Assert.Empty(page.Reports);
        Assert.InRange(archive.Asked.Count, 60, 62);
        Assert.Equal((null, null), (campaign.Earlier(archive, "leader:gov-b", Assert.IsType<ReportPlace>(page.Next)).Next, page.LostBefore));
    }

    [Fact]
    public void Nothing_waits_unless_somebody_saves()
    {
        var campaign = Campaign.Start(Two(1), 7);
        campaign.Submit(new(Fleet, 1, new DispatchEscort(new("sh-a1"), new("st-a2"))));
        At(campaign, 5 * Day);
        Assert.Empty(campaign.Closed);
        Assert.Equal(5, campaign.Earlier(new MemoryArchive(), Leader).LostBefore);
    }

    /// <summary>Only somebody who wrote both the save and the part can get here.</summary>
    [Theory]
    [InlineData("""{"day":1,"events":[null]}""")]
    [InlineData("""{"day":1,"learned":[null]}""")]
    [InlineData("""{"day":1,"learned":[{"id":"leader:gov-a","events":[1]}]}""")]
    [InlineData("null")]
    [InlineData("[]")]
    public void A_part_with_gaps_is_a_damaged_one(string content) => Assert.Null(StateCodec.ReadDay(Encoding.UTF8.GetBytes(content)));

    // On disk

    [Fact]
    public async Task Campaigns_that_save_the_same_days_at_once_do_not_disturb_each_other()
    {
        var archive = new FileHistoryArchive(Path.Combine(folder, "history"));
        for (var round = 0; round < 10; round++)
        {
            var campaigns = Enumerable.Range(0, 4).Select(_ => Week()).ToList();
            foreach (var file in Directory.Exists(Path.Combine(folder, "history")) ? Directory.GetFiles(Path.Combine(folder, "history")) : []) File.Delete(file);
            var saves = await Task.WhenAll(campaigns.Select(x => Task.Run(() => x.Save(archive))));
            Assert.Null(Load(saves[0]).Earlier(archive, Leader).LostBefore);
            Assert.Equal(5, Directory.GetFiles(Path.Combine(folder, "history")).Length);
        }
    }

    [Fact]
    public void A_write_that_fails_leaves_no_file_behind()
    {
        var (campaign, history) = (Week(), Path.Combine(folder, "history"));
        // Something else is in the way of the third part.
        Directory.CreateDirectory(Path.Combine(history, campaign.Closed[2].Name + ".json"));
        Assert.ThrowsAny<SystemException>(() => campaign.Save(new FileHistoryArchive(history)));
        Assert.Equal((5, 2), (campaign.Closed.Count, Directory.GetFiles(history).Length));
    }

    /// <summary>A program that is killed while it writes cannot tidy up. Another one may still be writing, so what is new stays.</summary>
    [Fact]
    public void What_a_killed_save_left_is_deleted_by_a_later_one()
    {
        var (campaign, history) = (Week(), Path.Combine(folder, "history"));
        Directory.CreateDirectory(history);
        string Put(string name, int hours)
        {
            var path = Path.Combine(history, name);
            File.WriteAllText(path, "{");
            File.SetLastWriteTimeUtc(path, DateTime.UtcNow.AddHours(-hours));
            return path;
        }
        var part = campaign.Closed[0].Name + ".json";
        var (left, busy, foreign) = (Put($"{part}.{Guid.NewGuid():N}.tmp", 2), Put($"{part}.{Guid.NewGuid():N}.tmp", 0), Put("notes.tmp", 2));
        campaign.Save(new FileHistoryArchive(history));
        Assert.Equal((false, true, true), (File.Exists(left), File.Exists(busy), File.Exists(foreign)));
        Assert.Equal(7, Directory.GetFiles(history).Length);
    }

    [Fact]
    public void A_folder_keeps_each_part_once_and_repairs_a_damaged_one()
    {
        var (campaign, archive) = (Week(), new FileHistoryArchive(Path.Combine(folder, "history")));
        var third = campaign.Closed[2];
        var save = campaign.Save(archive);
        var path = Path.Combine(folder, "history", third.Name + ".json");
        Assert.Equal(5, Directory.GetFiles(Path.Combine(folder, "history")).Length);
        Assert.Equal(third.Content, File.ReadAllBytes(path));

        File.WriteAllBytes(path, [1, 2, 3]);
        Assert.Equal(4, Load(save).Earlier(archive, Leader).LostBefore);
        var good = File.GetLastWriteTimeUtc(Directory.GetFiles(Path.Combine(folder, "history")).First(x => x != path));
        Week().Save(archive);
        Assert.Equal(third.Content, File.ReadAllBytes(path));
        Assert.Contains(Directory.GetFiles(Path.Combine(folder, "history")), x => x != path && File.GetLastWriteTimeUtc(x) == good);
        Assert.Null(Load(save).Earlier(archive, Leader).LostBefore);
    }

    /// <summary>The name comes out of a save, which anybody can write.</summary>
    [Theory]
    [InlineData("")]
    [InlineData("../secret")]
    [InlineData("ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789ABCDEF0123456789")]
    public void No_other_file_is_read_or_written(string name)
    {
        File.WriteAllText(Path.Combine(folder, "secret.json"), "x");
        var archive = new FileHistoryArchive(Path.Combine(folder, "history"));
        Assert.Null(archive.Read(name));
        Assert.Throws<ArgumentException>(() => archive.Write(name, [1]));
    }
}
