using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>The last row of the reports: what lies before the first day of the list. See docs/plans/first-order.md.</summary>
/// <param name="CanShow">There is more to read.</param>
public sealed record OlderRow(string Title, string Text, bool CanShow);

/// <summary>
/// The reports of days that were cut, read from the archive when somebody asks for them. The game gives them in pages that can end in the
/// middle of a day. Only whole days count here. After a midnight begin with a new one, because more days may have been cut.
/// </summary>
/// <param name="kept">The first day that the campaign still has.</param>
/// <param name="read">One page. The Next of the page before, or null for the newest.</param>
internal sealed class OlderDays(long kept, Func<ReportPlace?, EarlierReports> read)
{
    /// <summary>Days that one press brings at least, if there are as many.</summary>
    public const int Week = 7;
    private readonly List<Report> reports = [];
    private ReportPlace? next;
    private long? lostBefore;
    private bool hasBegun;

    /// <summary>The first day that is whole.</summary>
    public long From { get; private set; } = kept;

    /// <summary>In no order. Some can be of a day before <see cref="From"/>, of which others are still missing.</summary>
    public IReadOnlyList<Report> Reports => reports;

    public bool HasMore => !hasBegun || next is not null;

    /// <summary>Read until a week more is whole. That can be many pages for busy days, and one page for many quiet ones.</summary>
    public void ReadMore()
    {
        var before = From;
        while (HasMore && From > before - Week)
        {
            var page = read(next);
            reports.AddRange(page.Reports);
            (hasBegun, next, lostBefore) = (true, page.Next, page.LostBefore);
            // The next page goes on in the day before this one, so all from here on has been read.
            From = Math.Min(From, page.Next?.Before ?? page.LostBefore ?? 1);
        }
    }

    /// <summary>It promises nothing before somebody has looked: a part can be missing, and before a save the days are not in the archive yet.</summary>
    /// <param name="hasNews">What was read last has something to show.</param>
    public OlderRow Row(bool hasNews) => lostBefore is not null
        ? new($"Before Day {From}", $"Nothing before Day {From} can be shown. A part of the archive is missing or damaged.", false)
        : !HasMore ? new("The first day", "Nothing is older.", false)
        : new($"Before Day {From}", hasNews ? "Older days are not in this list. Show older looks for them." : "No cargo on the days that were read last. Show older looks further back.", true);
}
