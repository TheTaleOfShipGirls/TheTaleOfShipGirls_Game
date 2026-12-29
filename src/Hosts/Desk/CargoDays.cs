using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>What merchant ships carried on each day, for all that the leader was told. A row for each day, and a line for each route in it. See docs/plans/cargo-list.md.</summary>
internal sealed class CargoDays(Story story, IReadOnlyDictionary<string, GoodReading> goods)
{
    private readonly ILookup<long, Report> days = story.Told.Where(x => x.Kind is EventKind.CargoSailed or EventKind.CargoArrived).ToLookup(x => x.Time.Minutes / SimTime.MinutesPerDay + 1);

    public int Count => days.Count;

    /// <summary>The newest day first.</summary>
    public IReadOnlyList<ListRow> Rows() => [.. days.OrderByDescending(x => x.Key).Select(day =>
    {
        var (sailed, ordered) = (day.Count(x => x.Kind == EventKind.CargoSailed), day.Count(IsOrdered));
        var landed = day.Count() - sailed;
        var text = sailed == 0 ? $"{Words.Count(landed, "cargo", "cargoes")} landed." : $"{Words.Count(sailed, "cargo", "cargoes")} sailed{(ordered > 0 ? $" ({ordered} by order)" : "")}{(landed > 0 ? $", {landed} landed" : "")}.";
        return new ListRow($"cargo-{day.Key}", $"Day {day.Key}", text, [new("Open", new(Place.Cargo, $"{day.Key}", ""))]);
    })];

    /// <returns>Null for a day without a report.</returns>
    public Panel? Page(string id) => !long.TryParse(id, out var day) || !days.Contains(day) ? null : new($"Cargo of Day {day}",
    [
        // An order is a decision of somebody's, so it is not lost among the daily ones.
        .. days[day].Where(IsOrdered).OrderBy(x => x.Time).Select(x => new Line("By order", Sailed([x]))),
        .. Routes(day, x => x.Kind == EventKind.CargoSailed && !IsOrdered(x), x => (x.Facts.From!, x.Facts.To!)).Select(x => new Line("Sailed", Sailed(x))),
        .. Routes(day, x => x.Kind == EventKind.CargoArrived, x => (x.Facts.Station!, x.Facts.From!)).Select(x => new Line("Landed", $"{story.NameOf(x[0].Facts.Station!)}, from {story.NameOf(x[0].Facts.From!)}: {Load(x)}"))
    ], []);

    /// <summary>Who ordered it is told only to the government that sends it. Another one hears no more than that it sailed.</summary>
    private static bool IsOrdered(Report report) => report.Kind == EventKind.CargoSailed && report.Reason is not (Reasons.Shipment or Reasons.CargoSailed);

    private IEnumerable<List<Report>> Routes(long day, Func<Report, bool> which, Func<Report, (string First, string Second)> route) => days[day].Where(which)
        .GroupBy(route).OrderBy(x => story.NameOf(x.Key.First), StringComparer.Ordinal).ThenBy(x => story.NameOf(x.Key.Second), StringComparer.Ordinal)
        .Select(x => x.OrderBy(one => one.Time).ToList());

    private string Sailed(List<Report> cargoes) => $"{story.NameOf(cargoes[0].Facts.From!)} to {story.NameOf(cargoes[0].Facts.To!)}: {Load(cargoes)}. Due {At(cargoes[^1].Facts.Planned!.Value)}";

    private string Load(List<Report> cargoes) => (cargoes.Count > 1 ? $"{cargoes.Count} cargoes, " : "") + string.Join(", ", cargoes.SelectMany(x => x.Facts.Goods!.Amounts)
        .GroupBy(x => x.Key).Select(x => (Good: goods[x.Key], Amount: x.Sum(one => one.Value))).OrderBy(x => x.Good.Name, StringComparer.Ordinal).Select(x => $"{x.Good.Name} {x.Amount} {x.Good.Unit}"));
}
