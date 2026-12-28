using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>The rows of what a station has, what it lacks and when more will run out. See docs/plans/economy-panel.md.</summary>
internal sealed class Stores(StationReading reading, Func<string, string> nameOf)
{
    /// <param name="shorts">The first day on which each good is short.</param>
    /// <param name="isHere">The leader is in this port herself.</param>
    public IEnumerable<Line> Lines(IReadOnlyList<ShortDay> shorts, bool isHere, SimTime now)
    {
        yield return new("Stores", When(isHere));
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

    private static IEnumerable<string> Of(GoodReading good, IReadOnlyList<TroubleReading> troubles, long? day, SimTime now)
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
        if (good.Makes > 0 || good.Uses > 0) yield return Capital(string.Join(" and ", new[] { good.Makes > 0 ? $"makes {good.Makes}" : null, good.Uses > 0 ? $"uses {good.Uses}" : null }.OfType<string>())) + " a day";
        if (good.WorksTake > 0) yield return $"The works take {good.WorksTake} a day";
        if (good.WorksPut > 0) yield return $"The works put out {good.WorksPut} a day";
        if (day is not { } first || troubles.Any(x => x.Code == EconomyCodes.Short)) yield break;
        // A day closes at its end. If it has passed without news of a shortage, the figures are old.
        yield return first * SimTime.MinutesPerDay <= now.Minutes ? $"By these figures short since Day {first}" : $"Short on Day {first}{(good.IsShipFuel ? ", sooner if ships load here" : "")}";
    }
}
