namespace Maritime;

public sealed record Route(string From, string To, int DistanceNm);
public sealed record Escort(string Id, string Station, int SpeedKnots);
public sealed record Scenario(int SchemaVersion, string[] Stations, Route[] Routes, Escort[] Escorts)
{
    public const int SupportedVersion = 1;
}

public interface IScenarioSource
{
    Scenario Load(Stream input);
}
