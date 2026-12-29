using System.Collections.Immutable;

namespace Maritime.Simulation.Economy;

/// <summary>What happened at one station in a day, before the station and the day are added.</summary>
internal readonly record struct DayNote(string Code, string? Good = null, long Amount = 0, string? Hull = null);

/// <summary>
/// The work of one station in a day. It is the only place that knows these rules: the close of a day and the count of days ahead
/// both ask it. Stocks are in the order of the plan's goods, because a year of a whole nation is counted while a page opens.
/// </summary>
internal sealed class DayWork
{
    private readonly (int Good, long Amount)[] uses, makes;
    private readonly long[] full;
    private readonly long worksPerDay;
    private readonly int workGood, input, output;
    private readonly WorksRecipe? works;
    private readonly ImmutableSortedSet<string> goods;
    private readonly ImmutableSortedDictionary<string, HullClass> hulls;

    public DayWork(ImmutableSortedSet<string> goods, string workGood, StationFigures figures, WorksRecipe? works, ImmutableSortedDictionary<string, HullClass> hulls)
    {
        (this.goods, this.works, this.hulls, worksPerDay) = (goods, works, hulls, figures.WorksPerDay);
        (this.workGood, input, output) = (goods.IndexOf(workGood), works is null ? -1 : goods.IndexOf(works.Input), works is null ? -1 : goods.IndexOf(works.Output));
        (uses, makes, full) = (ByNumber(figures.Uses), ByNumber(figures.Makes), [.. goods.Select(x => figures.Full.GetValueOrDefault(x))]);

        (int, long)[] ByNumber(ImmutableSortedDictionary<string, long> amounts) => [.. amounts.Select(x => (goods.IndexOf(x.Key), x.Value))];
    }

    public void Do(long[] stock, ref YardJob? job, List<DayNote> notes)
    {
        var canWork = true;
        foreach (var (good, use) in uses)
        {
            var missing = Math.Max(0, use - stock[good]);
            stock[good] -= use - missing;
            if (missing == 0) continue;
            notes.Add(new(EconomyCodes.Short, goods[good], missing));
            if (good == workGood) canWork = false;
        }
        if (!canWork) return;

        // The works come before what the station makes itself, so they run on yesterday's input.
        if (works is not null)
        {
            var wanted = Math.Min(worksPerDay, Room(output)) / works.OutputAmount;
            var batches = Math.Min(wanted, stock[input] / works.InputAmount);
            stock[input] -= batches * works.InputAmount;
            stock[output] += batches * works.OutputAmount;
            if (batches < wanted) notes.Add(new(EconomyCodes.WorksWaiting, works.Input));
        }
        foreach (var (good, amount) in makes) stock[good] += Math.Min(amount, Room(good));

        if (job is null) return;
        var material = hulls[job.Hull].Material;
        var number = goods.IndexOf(material);
        if (stock[number] < job.PerDay)
        {
            notes.Add(new(EconomyCodes.YardWaiting, material));
            return;
        }
        stock[number] -= job.PerDay;
        job = job with { DaysDone = job.DaysDone + 1 };
        if (job.DaysDone < job.Days) return;
        notes.Add(new(EconomyCodes.HullComplete, Hull: job.Hull));
        job = null;

        long Room(int good) => Math.Max(0, full[good] - stock[good]);
    }
}
