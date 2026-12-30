using Maritime.Simulation.World;

namespace Maritime.Desk;

/// <summary>A place on the flat drawing, in degrees. X grows to the east and Y downwards from the upper edge.</summary>
public readonly record struct ChartPoint(double X, double Y)
{
    public ChartPoint Turned(int turns) => new(X + turns * WorldChart.Turn, Y);
}

public sealed record ChartLand(bool IsLand, IReadOnlyList<ChartPoint> Outline)
{
    private readonly (double West, double East, double Top, double Bottom) box = (Outline.Min(x => x.X), Outline.Max(x => x.X), Outline.Min(x => x.Y), Outline.Max(x => x.Y));

    /// <summary>Whether the place lies in it, at any turn. Most outlines are far away, so their points are not looked at.</summary>
    internal bool Holds(ChartPoint at)
    {
        if (at.Y < box.Top || at.Y > box.Bottom) return false;
        for (var turn = (int)Math.Ceiling((box.West - at.X) / WorldChart.Turn); at.X + turn * WorldChart.Turn <= box.East; turn++)
            if (WorldChart.HoldsHere(Outline, at.Turned(turn))) return true;
        return false;
    }
}

public sealed record ChartZone(string Id, string Name, ChartPoint Anchor, IReadOnlyList<ChartPoint> Outline);

/// <param name="Nation">Its place in the list of nations.</param>
public sealed record ChartStation(string Id, string Name, int Nation, string Zone, ChartPoint Point);

/// <summary>
/// A world file laid out flat, in the Miller projection. East and west join, so everything is there again after each
/// turn of the globe. For drawing only: no distance or order is decided here.
/// </summary>
public sealed class WorldChart
{
    public const int Turn = 360;
    private const int MostTurns = 3;
    private readonly Dictionary<string, GeoPoint> places;
    private readonly WorldData world;

    public WorldChart(WorldData world)
    {
        Summary = WorldCheck.Inspect(world);
        this.world = world;
        Top = Miller(world.View.North);
        Height = Top - Miller(world.View.South);
        West = world.View.West;
        Land = [.. world.Land.Select(x => new ChartLand(x.Kind == LandLayer.Land, Flat(x.Outline)))];
        Zones = [.. world.Zones.Select(x => new ChartZone(x.Id, x.Name, Flat(x.Anchor), Flat(x.Outline)))];
        Nations = [.. world.Nations.Select(x => x.Name)];
        var nations = world.Nations.Select(x => x.Id).ToList();
        Stations = [.. world.Stations.Select(x => new ChartStation(x.Id, x.Name, nations.IndexOf(x.Nation), world.Zones.Single(zone => zone.Id == x.Zone).Name, Flat(x.Position)))];
        places = world.Stations.ToDictionary(x => x.Id, x => x.Position);
        Routes = [.. world.Routes.Select(x => Flat(Line(x.From, x.To)))];
        Holders = new(world, this);
    }

    public string Summary { get; }
    public double West { get; }
    public double Height { get; }
    /// <summary>Of the upper edge above the equator, in degrees of the drawing.</summary>
    public double Top { get; }
    public IReadOnlyList<ChartLand> Land { get; }
    public IReadOnlyList<ChartZone> Zones { get; }
    public IReadOnlyList<string> Nations { get; }
    public IReadOnlyList<ChartStation> Stations { get; }
    public IReadOnlyList<IReadOnlyList<ChartPoint>> Routes { get; }

    public WorldHolders Holders { get; }

    /// <summary>The nearest station within a distance in degrees of the drawing, or null.</summary>
    public ChartStation? StationNear(ChartPoint at, double reach) => Stations.Select(x => (Station: x, Far: Distance(x.Point, at)))
        .Where(x => x.Far <= reach).OrderBy(x => x.Far).Select(x => x.Station).FirstOrDefault();

    /// <summary>The zone whose water this is, or null on land.</summary>
    public ChartZone? ZoneAt(ChartPoint at) =>
        IsLand(at) ? null : ZoneOver(at);

    /// <summary>The same without asking for land.</summary>
    internal ChartZone? ZoneOver(ChartPoint at) => Zones.FirstOrDefault(x => Holds(x.Outline, at));

    public bool IsLand(ChartPoint at) => Land.LastOrDefault(x => x.Holds(at))?.IsLand == true;

    /// <summary>
    /// Every piece of an outline at which land is seen on one side and water on the other. The file lays land and water over
    /// each other, and the outline of what is covered, or lies on its own kind, is no coast.
    /// </summary>
    public IEnumerable<(ChartPoint From, ChartPoint To)> Coast()
    {
        for (var index = 0; index < Land.Count; index++)
        {
            var (isLand, outline) = Land[index];
            for (var corner = 0; corner < outline.Count; corner++)
            {
                var (from, to) = (outline[corner], outline[(corner + 1) % outline.Count]);
                ChartPoint middle = new((from.X + to.X) / 2, (from.Y + to.Y) / 2);
                if (Enumerable.Range(index + 1, Land.Count - index - 1).Any(x => Land[x].Holds(middle))) continue;
                if ((Enumerable.Range(1, index).Select(x => Land[index - x]).FirstOrDefault(x => x.Holds(middle))?.IsLand ?? false) != isLand) yield return (from, to);
            }
        }
    }

    /// <summary>In degrees, north positive.</summary>
    public double LatitudeOf(ChartPoint at) => Degrees(2.5 * (Math.Atan(Math.Exp(0.8 * Radians(Top - at.Y))) - Math.PI / 4));
    public ChartPoint PlaceOf(double latitude, double longitude) => new(longitude, Top - Miller(latitude));

    /// <summary>The way from one station to another by the file's route, or straight if it has none. Null if a station is missing.</summary>
    public IReadOnlyList<ChartPoint>? Way(string from, string to) => places.ContainsKey(from) && places.ContainsKey(to) ? Flat(Line(from, to)) : null;

    /// <summary>The place after a share of the miles between two stations, from 0 to 1. Null if a station is missing.</summary>
    public ChartPoint? Along(string from, string to, double share)
    {
        if (Way(from, to) is not { } way) return null;
        var line = Line(from, to);
        var legs = line.Zip(line.Skip(1), Angle).ToList();
        var left = Math.Clamp(share, 0, 1) * legs.Sum();
        for (var index = 0; index < legs.Count; index++)
        {
            if (left > legs[index] && index < legs.Count - 1)
            {
                left -= legs[index];
                continue;
            }
            var part = legs[index] == 0 ? 0 : Math.Min(1, left / legs[index]);
            var (a, b) = (way[index], way[index + 1]);
            return new(a.X + (b.X - a.X) * part, a.Y + (b.Y - a.Y) * part);
        }
        return way[^1];
    }

    /// <summary>The way past several stations. Null if one of them is missing.</summary>
    public Track? Track(IReadOnlyList<string> stops)
    {
        if (stops.Count < 2 || !stops.All(places.ContainsKey)) return null;
        List<GeoPoint> line = [places[stops[0]], .. stops.Zip(stops.Skip(1)).SelectMany(x => Line(x.First, x.Second).Skip(1))];
        return new(Flat(line), [.. line.Zip(line.Skip(1), Angle)]);
    }

    public bool HasStation(string id) => places.ContainsKey(id);

    /// <summary>How far apart two places are on the drawing, the short way round.</summary>
    public static double Distance(ChartPoint a, ChartPoint b)
    {
        var x = Math.Abs(a.X - b.X) % Turn;
        return Math.Sqrt(Math.Pow(Math.Min(x, Turn - x), 2) + Math.Pow(a.Y - b.Y, 2));
    }

    private List<GeoPoint> Line(string from, string to)
    {
        var route = world.Routes.FirstOrDefault(x => (x.From, x.To) == (from, to) || (x.From, x.To) == (to, from));
        var between = route?.Waypoints ?? [];
        return [places[from], .. route?.From == to ? between.Reverse() : between, places[to]];
    }

    private ChartPoint Flat(GeoPoint point) => new(point.Longitude / 1000.0, Top - Miller(point.Latitude / 1000.0));

    /// <summary>A line never jumps from one edge of the world to the other: it goes the short way.</summary>
    private List<ChartPoint> Flat(IEnumerable<GeoPoint> points)
    {
        var line = new List<ChartPoint>();
        foreach (var point in points.Select(Flat))
            line.Add(line.Count == 0 ? point : point with { X = point.X - Turn * Math.Round((point.X - line[^1].X) / Turn) });
        return line;
    }

    private static double Miller(double latitude) => Degrees(1.25 * Math.Log(Math.Tan(Math.PI / 4 + 0.4 * Radians(latitude))));
    private static double Radians(double degrees) => degrees * Math.PI / 180;
    private static double Degrees(double radians) => radians * 180 / Math.PI;

    /// <summary>The angle between two places at the middle of the Earth.</summary>
    private static double Angle(GeoPoint a, GeoPoint b)
    {
        var (from, to) = (Radians(a.Latitude / 1000.0), Radians(b.Latitude / 1000.0));
        var across = Math.Pow(Math.Sin((to - from) / 2), 2)
            + Math.Cos(from) * Math.Cos(to) * Math.Pow(Math.Sin(Radians((b.Longitude - a.Longitude) / 1000.0) / 2), 2);
        return 2 * Math.Asin(Math.Min(1, Math.Sqrt(across)));
    }

    private static bool Holds(IReadOnlyList<ChartPoint> outline, ChartPoint at) =>
        Enumerable.Range(-MostTurns, 2 * MostTurns + 1).Any(turn => HoldsHere(outline, at.Turned(turn)));

    internal static bool HoldsHere(IReadOnlyList<ChartPoint> outline, ChartPoint at)
    {
        var isInside = false;
        for (var (index, before) = (0, outline.Count - 1); index < outline.Count; before = index++)
        {
            var (a, b) = (outline[index], outline[before]);
            if (a.Y > at.Y != b.Y > at.Y && at.X < (b.X - a.X) * (at.Y - a.Y) / (b.Y - a.Y) + a.X) isInside = !isInside;
        }
        return isInside;
    }
}
