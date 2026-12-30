using System.Collections.Immutable;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.Kernel;

namespace Maritime.Simulation;

/// <summary>
/// Finds the reports of days that were cut, for whoever shows them. No rule reads this. Each part names the one before it, so
/// the way back ends at the first one that is missing or damaged. See docs/plans/bounded-history.md.
/// </summary>
/// <param name="waiting">Parts that no save has written yet.</param>
/// <param name="delay">Of news, in minutes.</param>
/// <param name="show">A report as its reader reads it.</param>
internal sealed class HistoryPages(CampaignState state, ImmutableList<ClosedDay> waiting, IHistoryArchive archive, long delay, Func<Known, EventRecord, Report> show)
{
    /// <summary>In one call. A reader who hears little would else wait while years are read.</summary>
    public const int MostParts = 60;

    /// <param name="most">Reports in one page.</param>
    public EarlierReports Of(string observer, ReportPlace? from, int most)
    {
        // Something still refers to these, so they are among the reports of the campaign.
        var present = state.Knowledge.Of(observer).Select(x => x.Number).ToHashSet();
        var newestFirst = new List<Report>();
        var place = from ?? (state.Events.Part is { } newest ? new(newest, long.MaxValue, state.Events.Since + 1) : null);
        var part = place is null ? null : Read(place.Part);
        for (var count = 0; place is not null && count < MostParts; count++)
        {
            if (part is null) return new(Oldest(), null, place.Before);
            var before = part.Day.Previous is { } name ? Read(name) : null;
            if (part.Day.Learned?.FirstOrDefault(x => x.Id == observer) is { } learned)
            {
                for (var i = learned.Events.Length - 1; i >= 0; i--)
                {
                    var number = learned.Numbers![i];
                    if (number >= place.Below || present.Contains(number)) continue;
                    // News take a day at most. If the day before is lost, so is what happened on it.
                    if ((part.Find(learned.Events[i]) ?? before?.Find(learned.Events[i]) ?? state.Events.Find(learned.Events[i])) is not { } item) continue;
                    if (newestFirst.Count == most) return new(Oldest(), place, null);
                    newestFirst.Add(show(Known.From(number, item.Id, item.Time, learned.Reasons[i], learned.As[i], delay), item));
                    place = place with { Below = number };
                }
            }
            place = part.Day.Previous is { } previous ? new(previous, place.Below, part.Day.Day + 1) : null;
            part = before;
        }
        return new(Oldest(), place, null);

        List<Report> Oldest()
        {
            newestFirst.Reverse();
            return newestFirst;
        }
    }

    private Part? Read(string name)
    {
        var bytes = waiting.Find(x => x.Name == name)?.Content ?? archive.Read(name);
        return bytes is not null && StateCodec.Checksum(bytes) == name && StateCodec.ReadDay(bytes) is { } day ? new(day) : null;
    }

    private sealed class Part(SavedDay day)
    {
        private readonly Dictionary<long, EventRecord> events = (day.Events ?? []).ToDictionary(x => x.Id);
        public SavedDay Day => day;
        public EventRecord? Find(long number) => events.GetValueOrDefault(number);
    }
}
