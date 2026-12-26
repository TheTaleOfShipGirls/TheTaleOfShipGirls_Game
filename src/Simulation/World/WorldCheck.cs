namespace Maritime.Simulation.World;

/// <summary>Refuses a world whose parts do not fit together. Each message starts with a code and names the fault.</summary>
public static class WorldCheck
{
    private const int Turn = 360_000, Pole = 85;

    public static string Inspect(WorldData world)
    {
        if (world.SchemaVersion != WorldData.Version) throw Fault("VERSION", $"The file has version {world.SchemaVersion}. This game reads version {WorldData.Version}.");
        var view = world.View;
        if (view.South < -Pole || view.North > Pole || view.South >= view.North || view.West is < -180 or > 180)
            throw Fault("VIEW", $"The view must lie between {Pole} south and {Pole} north, with its left edge between -180 and 180.");
        for (var index = 0; index < world.Land.Length; index++)
        {
            var layer = world.Land[index] ?? throw Fault("LAND", $"Land {index + 1} is empty.");
            if (layer.Kind is not (LandLayer.Land or LandLayer.Sea)) throw Fault("LAND", $"Land {index + 1} has the unknown kind '{layer.Kind}'.");
            Outline("LAND", $"Land {index + 1}", layer.Outline);
        }
        var zones = Named("ZONE", "zone", world.Zones, x => (x.Id, x.Name));
        foreach (var zone in world.Zones) Outline("ZONE", $"Zone '{zone.Id}'", zone.Outline);
        var nations = Named("NATION", "nation", world.Nations, x => (x.Id, x.Name));
        var stations = Named("STATION", "station", world.Stations, x => (x.Id, x.Name));
        if (stations.Count == 0) throw Fault("STATION", "The world has no station.");
        foreach (var station in world.Stations)
        {
            if (!nations.Contains(station.Nation)) throw Fault("NATION", $"Station '{station.Id}' is held by the unknown nation '{station.Nation}'.");
            if (!zones.Contains(station.Zone)) throw Fault("ZONE", $"Station '{station.Id}' lies in the unknown zone '{station.Zone}'.");
            if (station.Position.Latitude < view.South * 1000 || station.Position.Latitude > view.North * 1000)
                throw Fault("STATION", $"Station '{station.Id}' lies outside the view.");
        }
        var pairs = new HashSet<(string, string)>();
        foreach (var route in world.Routes)
        {
            if (route is null) throw Fault("ROUTE", "A route is empty.");
            foreach (var end in new[] { route.From, route.To })
                if (!stations.Contains(end)) throw Fault("STATION", $"A route names the missing station '{end}'.");
            // One line serves both directions.
            var pair = string.CompareOrdinal(route.From, route.To) < 0 ? (route.From, route.To) : (route.To, route.From);
            if (route.From == route.To || !pairs.Add(pair)) throw Fault("ROUTE", $"The route between '{route.From}' and '{route.To}' leads nowhere or is there twice.");
        }
        var rows = new HashSet<int>();
        foreach (var row in world.Holdings ?? [])
        {
            if (row is null) throw Fault("HOLDING", "A row of holdings is empty.");
            var what = $"The row of holdings at latitude {row.Latitude}";
            if (row.Latitude is < -90 or > 89) throw Fault("HOLDING", $"{what} lies outside the Earth.");
            if (!rows.Add(row.Latitude)) throw Fault("HOLDING", $"{what} is there twice.");
            var end = -180;
            foreach (var run in row.Runs.OrderBy(x => x?.West))
            {
                if (run is null) throw Fault("HOLDING", $"{what} has an empty run.");
                if (run.West < -180 || run.East > 180 || run.West >= run.East)
                    throw Fault("HOLDING", $"{what} has a run from {run.West} to {run.East}. A run goes from west to east, between -180 and 180.");
                if (run.West < end) throw Fault("HOLDING", $"{what} has two runs over the degree that begins at {run.West}.");
                if (!stations.Contains(run.Station)) throw Fault("STATION", $"{what} names the missing station '{run.Station}'.");
                end = run.East;
            }
        }
        return $"Zones={zones.Count} Nations={nations.Count} Stations={stations.Count} Routes={pairs.Count}";
    }

    private static HashSet<string> Named<T>(string code, string what, T[] items, Func<T, (string Id, string Name)> read)
    {
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item is null) throw Fault(code, $"A {what} is empty.");
            var (id, name) = read(item);
            if (!IsText(id)) throw Fault(code, $"A {what} has a blank, padded or unreadable identifier.");
            if (!ids.Add(id)) throw Fault(code, $"The {what} '{id}' is there twice.");
            if (!IsText(name)) throw Fault(code, $"The {what} '{id}' has a blank, padded or unreadable name.");
        }
        return ids;
    }

    private static bool IsText(string text) => PlainText.IsName(text);

    private static void Outline(string code, string what, GeoPoint[] points)
    {
        if (points.Distinct().Count() < 3) throw Fault(code, $"{what} needs an outline of at least three points.");
        if (points.Max(x => x.Longitude) - points.Min(x => x.Longitude) > Turn) throw Fault(code, $"{what} is wider than the whole world.");
        // Without a point between them, nobody can tell which way round such an edge should go.
        if (points.Zip(points.Skip(1).Append(points[0])).Any(x => Math.Abs(x.First.Longitude - x.Second.Longitude) > Turn / 2))
            throw Fault(code, $"{what} has an edge of more than 180 degrees. Put a point in between, or let it run past 180.");
        var (start, other) = (points[0], points.First(x => x != points[0]));
        if (points.All(x => (long)(other.Latitude - start.Latitude) * (x.Longitude - start.Longitude) == (long)(other.Longitude - start.Longitude) * (x.Latitude - start.Latitude)))
            throw Fault(code, $"{what} lies on one line and holds no area.");
    }

    private static InvalidDataException Fault(string code, string text) => new($"WORLD_{code} {text}");
}
