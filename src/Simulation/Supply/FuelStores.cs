using System.Collections.Immutable;

namespace Maritime.Simulation.Supply;

/// <summary>Whole tonnes. The reserve can exceed the stock, and then nothing is released.</summary>
public sealed record FuelStock(int Tonnes, int Reserve);

/// <summary>Sole owner of station fuel. Empty for a v1 world.</summary>
public sealed record FuelStores
{
    private FuelStores() { }

    public ImmutableSortedDictionary<StationId, FuelStock> Stations { get; private init; } =
        ImmutableSortedDictionary<StationId, FuelStock>.Empty;

    public static FuelStores From(Scenario scenario) => new()
    {
        Stations = (scenario.Details?.Stations ?? []).ToImmutableSortedDictionary(
            station => new StationId(station.Id), station => new FuelStock(station.Fuel, station.FuelReserve))
    };

    /// <exception cref="InvalidDataException">The saved stocks do not fit the scenario.</exception>
    public static FuelStores Restore(Scenario scenario, IEnumerable<KeyValuePair<StationId, FuelStock>> saved)
    {
        var start = From(scenario).Stations;
        var stations = saved.ToImmutableSortedDictionary();
        // Nothing refills a station yet.
        if (!stations.Keys.SequenceEqual(start.Keys)
            || stations.Any(pair => pair.Value is not { Tonnes: >= 0, Reserve: >= 0 } || pair.Value.Tonnes > start[pair.Key].Tonnes))
            throw new InvalidDataException(SaveCodes.Invalid);
        return new() { Stations = stations };
    }

    public bool CanRelease(StationId station, long tonnes) =>
        tonnes <= (long)Stations[station].Tonnes - Stations[station].Reserve;

    public FuelStores Release(StationId station, long tonnes)
    {
        if (tonnes < 0 || !CanRelease(station, tonnes)) throw new InvalidOperationException("Not enough fuel above the reserve.");
        var stock = Stations[station];
        return this with { Stations = Stations.SetItem(station, stock with { Tonnes = (int)(stock.Tonnes - tonnes) }) };
    }

    public FuelStores WithReserve(StationId station, int tonnes) =>
        this with { Stations = Stations.SetItem(station, Stations[station] with { Reserve = tonnes }) };
}
