namespace Maritime;

public sealed record Route(string From, string To, int DistanceNm);
public sealed record Escort(string Id, string Station, int SpeedKnots);

/// <summary>Stations, routes and escorts, which every version has, and the rest of a v2 file.</summary>
public sealed record Scenario(int SchemaVersion, string[] Stations, Route[] Routes, Escort[] Escorts)
{
    public const int SupportedVersion = 1;

    /// <summary>Null for v1.</summary>
    public ScenarioV2? Details { get; private init; }

    /// <summary>Unchecked, like everything a reader returns. An empty entry stays empty.</summary>
    public static Scenario From(ScenarioV2 file) => new(file.SchemaVersion,
        [.. file.Stations.Select(station => station?.Id!)],
        file.Routes,
        [.. file.Escorts.Select(ship => ship is null ? null! : new Escort(ship.Id, ship.Station, ship.SpeedKnots))])
    {
        Details = file
    };
}

public interface IScenarioSource
{
    Scenario Load(Stream input);
}
