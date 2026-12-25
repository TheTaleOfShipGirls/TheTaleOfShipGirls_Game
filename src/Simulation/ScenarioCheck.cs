namespace Maritime;

public static class ScenarioCheck
{
    public static string Inspect(Scenario world)
    {
        if (world.Details is null ? world.SchemaVersion != Scenario.SupportedVersion : world.SchemaVersion is not (ScenarioV2.Version or ScenarioV2.WithAbilities)) throw new InvalidDataException("VERSION");
        if (world.Stations.Length < 2 || world.Routes.Length == 0 || world.Escorts.Length == 0)
            throw new InvalidDataException("INCOMPLETE");
        if (world.Details is { } file) Simulation.ScenarioV2Check.Identifiers(file);
        var stations = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in world.Stations)
        {
            if (!IsIdentifier(id) || !stations.Add(id))
                throw new InvalidDataException("STATION_ID");
        }

        var edges = new HashSet<(string, string)>();
        foreach (var route in world.Routes)
        {
            if (route is null || !stations.Contains(route.From) || !stations.Contains(route.To)
                || route.From == route.To || !edges.Add((route.From, route.To)))
                throw new InvalidDataException("ROUTE");
            if (route.DistanceNm <= 0) throw new InvalidDataException("DISTANCE");
        }

        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var escort in world.Escorts)
        {
            if (escort is null || !IsIdentifier(escort.Id) || !ids.Add(escort.Id))
                throw new InvalidDataException("ESCORT_ID");
            if (!stations.Contains(escort.Station)) throw new InvalidDataException("LOCATION");
            if (escort.SpeedKnots <= 0) throw new InvalidDataException("SPEED");
        }
        if (world.Details is { } details) return Simulation.ScenarioV2Check.Inspect(details);
        return $"Stations={stations.Count} Routes={edges.Count} Escorts={ids.Count}";
    }

    private static bool IsIdentifier(string? id) => !string.IsNullOrWhiteSpace(id) && id == id.Trim() && Simulation.PlainText.CanBeSaved(id);
}
