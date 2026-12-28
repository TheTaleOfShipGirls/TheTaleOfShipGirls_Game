using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>The rows of what a station has, what it lacks and when more will run out. See docs/plans/economy-panel.md.</summary>
/// <param name="plan">The rules of the scenario's economy, which everyone knows.</param>
internal sealed class Stores(StationReading reading, EconomyPlan plan, Func<string, string> nameOf)
{
    /// <summary>Without this good nothing is made at a station, and its works and its yard stand. The game reports no other trouble then.</summary>
    private readonly TroubleReading? stop = reading.Troubles.FirstOrDefault(x => x.Code == EconomyCodes.Short && x.Good == plan.WorkGood);

    /// <param name="shorts">The first day on which each good is short.</param>
    /// <param name="isHere">The leader is in this port herself.</param>
    public IEnumerable<Line> Lines(IReadOnlyList<ShortDay> shorts, bool isHere, SimTime now)
    {
        yield return new("Stores", When(isHere));
        if (stop is not null && (reading.HasYard || reading.Goods.Any(x => x.Makes > 0 || x.WorksPut > 0)))
            yield return new("Work", $"! Nothing is made or built here since Day {stop.Since}, for want of {reading.Goods.Single(x => x.Good == stop.Good).Name}");
        var days = shorts.ToDictionary(x => x.Good, x => x.Day, StringComparer.Ordinal);
        var troubles = reading.Troubles.ToLookup(x => x.Good, StringComparer.Ordinal);
        // Those in trouble first, the oldest before the others. Then those that run short, the soonest first.
        foreach (var good in reading.Goods.Where(x => IsUsed(x) || troubles.Contains(x.Good) || days.ContainsKey(x.Good))
            .OrderBy(x => troubles.Contains(x.Good) ? troubles[x.Good].Min(trouble => trouble.Since) : long.MaxValue)
            .ThenBy(x => days.GetValueOrDefault(x.Good, long.MaxValue)).ThenBy(x => x.Name, StringComparer.Ordinal))
            yield return new(good.Name, string.Join(". ", Of(good, [.. troubles[good.Good]], days.TryGetValue(good.Good, out var day) ? day : null, now)));
        yield return new("Yard", !reading.HasYard ? "None" : reading.Hull is { } hull ? $"Builds one of the class {hull.Class} for {nameOf(hull.Fleet)}. {hull.DaysDone} of {Count(hull.Days, "day")} done" : "Builds nothing now");
    }

    private string When(bool isHere)
    {
        if (reading.IsPresent) return isHere ? "Now, you are here" : "Now";
        var from = reading.Day == 0 ? "From the start" : $"From the close of Day {reading.Day}";
        return reading.Goods.Any(x => x.Day > reading.Day) ? $"{from}, less what ships took since" : from;
    }

    /// <summary>A station has a figure for every good of the scenario, also for those it has nothing to do with.</summary>
    private static bool IsUsed(GoodReading good) => good.Stock + good.Makes + good.Uses + good.WorksTake + good.WorksPut + (good.Full ?? 0) > 0;

    /// <summary>What the next day does with each good, in the order of the game: use, then the works, then what the station makes itself.</summary>
    private readonly (long Batches, bool AreWorksFull) works = Works(reading, plan);

    private static (long, bool) Works(StationReading reading, EconomyPlan plan)
    {
        if (plan.Works is not { } recipe || reading.Goods.SingleOrDefault(x => x.Good == recipe.Output) is not { WorksPut: > 0 } output) return (0, false);
        // Whole batches only.
        var wanted = Math.Min(output.WorksPut, Math.Max(0, Room(output))) / recipe.OutputAmount;
        return (Math.Min(wanted, Left(reading.Goods.Single(x => x.Good == recipe.Input)) / recipe.InputAmount), wanted == 0);
    }

    private static long Left(GoodReading good) => Math.Max(0, good.Stock - good.Uses);
    /// <summary>Below 0 if there is more than the full mark, which only holds back what is made.</summary>
    private static long Room(GoodReading good) => (good.Full ?? long.MaxValue / 2) - Left(good);

    /// <summary>What the works take makes room, and what they put out fills it.</summary>
    private long MadeOf(GoodReading good) => Math.Min(good.Makes, Math.Max(0, Room(good)
        + (good.WorksTake > 0 ? works.Batches * plan.Works!.InputAmount : 0) - (good.WorksPut > 0 ? works.Batches * plan.Works!.OutputAmount : 0)));

    private IEnumerable<string> Of(GoodReading good, IReadOnlyList<TroubleReading> troubles, long? day, SimTime now)
    {
        // A sign as well as words, and never a colour alone.
        foreach (var trouble in troubles.OrderBy(x => x.Since))
            yield return "! " + trouble.Code switch
            {
                EconomyCodes.Short => $"Short since Day {trouble.Since}",
                EconomyCodes.WorksWaiting => $"The works wait for it since Day {trouble.Since}",
                _ => $"The yard waits for it since Day {trouble.Since}"
            };
        yield return $"{good.Stock} {good.Unit}{(good.Reserve > 0 ? $", {good.Reserve} kept back" : "")}";
        // As much as there is room for, because no more is made.
        var makes = stop is null ? MadeOf(good) : 0;
        if (makes > 0 || good.Uses > 0) yield return Capital(string.Join(" and ", new[] { makes > 0 ? $"makes {makes}" : null, good.Uses > 0 ? $"uses {good.Uses}" : null }.OfType<string>())) + " a day";
        if (good.Makes > 0 && stop is null && makes <= 0) yield return "Full, so no more is made";
        if (good.WorksTake > 0 && stop is null && works.Batches > 0) yield return $"The works take {works.Batches * plan.Works!.InputAmount} a day";
        if (good.WorksPut > 0 && stop is null)
            yield return works.Batches > 0 ? $"The works put out {works.Batches * plan.Works!.OutputAmount} a day" : works.AreWorksFull ? "Full, so the works stand" : "The works wait";
        if (day is not { } first || troubles.Any(x => x.Code == EconomyCodes.Short)) yield break;
        // A day closes at its end. If it has passed without news of a shortage, the figures are old.
        yield return first * SimTime.MinutesPerDay <= now.Minutes ? $"By these figures short since Day {first}" : $"Short on Day {first}{(good.IsShipFuel ? ", sooner if ships load here" : "")}";
    }
}
