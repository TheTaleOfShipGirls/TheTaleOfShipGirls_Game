namespace Maritime;

/// <summary>A position in thousandths of a degree, north and east positive.</summary>
public readonly record struct GeoPoint(int Latitude, int Longitude);

/// <summary>The map of a world, as its file gives it. See contracts/README.md. It changes no result of a campaign.</summary>
public sealed record WorldData(int SchemaVersion, WorldView View, LandLayer[] Land, SeaZone[] Zones, Nation[] Nations, MapStation[] Stations, SeaRoute[] Routes)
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

/// <summary>What other modules may ask the World module about the sea.</summary>
public interface ISeaRoutes
{
    bool Contains(StationId station);

    /// <summary>Nautical miles along a direct route, or null when there is none.</summary>
    int? Distance(StationId from, StationId to);
}
