using System.Text.Json.Serialization;

namespace Maritime;

/// <summary>A position in thousandths of a degree, north and east positive.</summary>
public readonly record struct GeoPoint(int Latitude, int Longitude);

/// <summary>The map of a world, as its file gives it. See contracts/README.md. It changes no result of a campaign.</summary>
/// <param name="Holdings">Which station the land belongs to. Null if the file does not say.</param>
public sealed record WorldData(int SchemaVersion, WorldView View, LandLayer[] Land, SeaZone[] Zones, Nation[] Nations, MapStation[] Stations, SeaRoute[] Routes,
    HoldingRow[]? Holdings = null)
{
    public const int Version = 1;
}

/// <param name="North">The drawing's upper edge in whole degrees.</param>
/// <param name="West">The meridian at the left edge when the map opens.</param>
public sealed record WorldView(int North, int South, int West);

/// <summary>Layers are painted in order, so the last one over a point says whether it is land or sea.</summary>
public sealed record LandLayer(string Kind, GeoPoint[] Outline)
{
    public const string Land = "land", Sea = "sea";
}

/// <summary>An outline may lie over land. The zone is the water inside it.</summary>
public sealed record SeaZone(string Id, string Name, GeoPoint Anchor, GeoPoint[] Outline);
public sealed record Nation(string Id, string Name);

/// <param name="Nation">Who holds it when the campaign starts.</param>
public sealed record MapStation(string Id, string Name, GeoPoint Position, string Zone, string Nation);
public sealed record SeaRoute(string From, string To, GeoPoint[] Waypoints);

/// <summary>One degree of latitude. Land that no run covers belongs to nobody.</summary>
/// <param name="Latitude">The southern edge in whole degrees.</param>
public sealed record HoldingRow([property: JsonPropertyName("lat")] int Latitude, HoldingRun[] Runs);

/// <summary>From a western to an eastern whole degree. The land follows whoever holds the station.</summary>
public sealed record HoldingRun(int West, int East, string Station);

/// <summary>What other modules may ask the World module about the sea.</summary>
public interface ISeaRoutes
{
    bool Contains(StationId station);

    /// <summary>Nautical miles along the shortest way over the routes, past any stations, or null when none leads there. A world of version 1 has direct routes only.</summary>
    int? Distance(StationId from, StationId to);
}
