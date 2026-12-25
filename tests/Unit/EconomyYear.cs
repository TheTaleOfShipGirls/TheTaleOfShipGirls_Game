using Maritime.Simulation.Economy;

namespace Maritime.Tests;

/// <summary>A year of an invented world: 96 stations of 7 governments, three attempts to sail a convoy each day.</summary>
public static class EconomyYear
{
    private static readonly string[] Kinds = ["yard", "port", "base", "oil port", "yard", "port", "base", "ore port",
        "yard", "port", "base", "outpost", "yard", "port", "base", "outpost"];

    public sealed record Result(Stores Stores, List<long[]> Totals, List<EconomyEntry> Entries, Dictionary<string, int> Refused, int Sailed);

    public static EconomyStation[] Stations() => [.. Enumerable.Range(0, 96).Select(i => i % 8 == 0
        ? new EconomyStation($"st-{i:D2}", Kinds[i % 16], new Dictionary<string, long> { ["iron"] = 9 }, 12) : new($"st-{i:D2}", Kinds[i % 16]))];

    public static Result Play(EconomyPlan plan, bool reverse = false, int days = 365)
    {
        var stations = Stations();
        var ids = stations.Select(x => new StationId(x.Id)).ToArray();
        var yards = Enumerable.Range(0, 96).Where(i => stations[i].Class == "yard").ToArray();
        var stores = Stores.Open(plan, reverse ? [.. stations.Reverse()] : stations);
        for (var g = 0; g < 7; g++) stores = stores.Research($"gov-{g}", ids[g]);
        string[] goods = ["fuel", "supplies", "iron"], shown = ["fuel", "steel", "supplies", "iron", "essence"];
        long[] Total() => [.. shown.Select(good => stores.Stations.Values.Sum(x => x.Stock[good]))];
        var (totals, entries, refused, arrivals, sailed) = (new List<long[]> { Total() }, new List<EconomyEntry>(), new Dictionary<string, int>(), new List<(int Day, ConvoyId Convoy)>(), 0);
        for (var day = 0; day < days; day++)
        {
            foreach (var i in yards)
                if (stores.Stations[ids[i]].Job is null) stores = stores.LayDown(ids[i], i % 32 == 0 ? "cruiser" : "escort", $"gov-{i % 7}");
            for (var k = 0; k < 3; k++)
            {
                var from = (day * 7 + k * 13) % 96;
                var (convoy, to, cargo) = (new ConvoyId($"cv-{day * 3 + k + 1:D4}"), ids[(from * 5 + 11) % 96], new Dictionary<string, long> { [goods[k]] = 200 });
                string[] ships = [$"{convoy}-b", $"{convoy}-a", $"{convoy}-c"];
                if (stores.LoadRefusal(convoy, ids[from], to, cargo, ships, 10) is { } code)
                {
                    refused[code] = refused.GetValueOrDefault(code) + 1;
                    continue;
                }
                stores = stores.Load(convoy, ids[from], to, cargo, ships, 10);
                arrivals.Add((day + 17, convoy));
                sailed++;
            }
            foreach (var (_, convoy) in arrivals.Where(x => x.Day == day + 1))
            {
                (stores, var received) = stores.Unload(convoy, day + 1);
                entries.AddRange(received);
            }
            (stores, var closed) = stores.CloseDay(day + 1);
            entries.AddRange(closed);
            totals.Add(Total());
        }
        return new(stores, totals, entries, refused, sailed);
    }
}
