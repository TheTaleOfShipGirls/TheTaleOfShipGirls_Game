namespace Maritime.Desk;

/// <summary>
/// Where the ports of a run lie on the campaign map, as shares of the drawing. A world that the player loaded gives the
/// positions if it has any of the ports. Otherwise the convoy sample has a drawing of its own. The two are never mixed,
/// because a port at a made-up place among true ones would mislead. A port without a place is named, not guessed.
/// </summary>
public sealed class PortMap
{
    /// <summary>How much nearer than the whole map, at least, a place is shown that the player asks for.</summary>
    private const double Nearer = 4;
    /// <summary>Room for names and the legend around the ports, in pixels.</summary>
    private const double Side = 48, Above = 96, Below = 104;
    /// <summary>Half of a sign, and the pixels for a degree at which a window shows the whole world.</summary>
    private const int Smallest = 5, Largest = 9;
    private const double WholeWorld = 3.2;
    /// <summary>Pixels for a degree at most, so that ports at one place do not blow the map up.</summary>
    private const double Closest = 200;

    private static readonly Dictionary<string, ChartPoint> Sample = new()
    {
        ["st-a1"] = new(0.27f, 0.22f),
        ["st-a2"] = new(0.8f, 0.22f),
        ["st-b1"] = new(0.27f, 0.52f),
        ["st-b2"] = new(0.8f, 0.52f),
        ["st-c1"] = new(0.27f, 0.8f),
        ["st-c2"] = new(0.8f, 0.8f)
    };

    private readonly WorldChart? world;
    private readonly Dictionary<string, ChartPoint> laid = [], raw = [];
    private readonly Dictionary<string, int> nations = [];
    private readonly double edge, left, top, west, east, scale = 1, whole = 1;

    /// <param name="own">The world that the player loaded. Null for the program's own sample.</param>
    /// <param name="width">Of the drawing, in pixels, like the height.</param>
    /// <param name="look">What the player looks at. Null for the whole map. The sample's drawing is always shown whole.</param>
    public PortMap(MapScreen map, WorldChart? own, double width, double height, MapLook? look = null)
    {
        (Width, Height) = (width, height);
        var here = map.Stations.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        raw = own?.Stations.Where(x => here.Contains(x.Id)).ToDictionary(x => x.Id, x => x.Point) ?? [];
        if (raw.Count > 0)
        {
            world = own;
            // The world is cut in the middle of the widest gap between two ports.
            (var start, edge) = Cut([.. raw.Values.Select(x => Turned(x.X, 0)).Order()]);
            foreach (var (id, point) in raw) laid[id] = point with { X = Turned(point.X, start) };
            var seen = laid.Values.ToList();
            foreach (var ways in map.Routes.Select(x => (x.From, x.To)).Concat(map.Convoy is { } sails ? [(sails.From, sails.To)] : []).Select(x => Ways(x.From, x.To)))
            {
                if (ways is [var whole]) seen.AddRange(whole);
                // Whoever sails over the edge needs the whole turn on the map, or she would leave it.
                else if (ways.Count > 0) seen.AddRange([.. ways[0].Select(x => x with { X = Turned(x.X, edge) }), new(edge, ways[0][0].Y), new(edge + WorldChart.Turn, ways[0][0].Y)]);
            }
            (west, east) = (seen.Min(x => x.X), seen.Max(x => x.X));
            var (north, south) = (seen.Min(x => x.Y), seen.Max(x => x.Y));
            var holders = own!.Stations.ToDictionary(x => x.Id, x => x.Nation);
            foreach (var government in map.Stations.Where(x => raw.ContainsKey(x.Id)).GroupBy(x => x.Government))
                nations[government.Key] = government.GroupBy(x => holders[x.Id]).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).First().Key;
            scale = whole = Math.Min(Closest, Math.Min(Fit(width - 2 * Side, east - west), Fit(height - Above - Below, south - north)));
            left = (west + east) / 2 - width / 2 / scale;
            top = (north + south) / 2 - (Above + (height - Above - Below) / 2) / scale;
            if (look is not null && IsNearer(look.Scale))
            {
                scale = Math.Min(look.Scale, Closest);
                // No farther than the edges of the whole map.
                left = Math.Clamp(look.Middle.X - width / 2 / scale, left, left + width / whole - width / scale);
                top = Math.Clamp(look.Middle.Y - height / 2 / scale, top, top + height / whole - height / scale);
            }
        }
        else
        {
            foreach (var id in here) if (Sample.TryGetValue(id, out var place)) laid[id] = place;
        }
        Missing = [.. map.Stations.Where(x => !laid.ContainsKey(x.Id)).Select(x => x.Name)];
        Ports = laid.ToDictionary(x => x.Key, x => Share(x.Value));
        Convoy = map.Convoy is not { } convoy ? null : convoy.Port is { } port ? Ports.TryGetValue(port, out var at) ? at : null : AtSea(convoy);
    }

    /// <summary>The world whose positions these are. Null on the sample's drawing.</summary>
    public WorldChart? World => world;

    /// <summary>Whether the positions are those of the loaded world.</summary>
    public bool IsOnWorld => world is not null;

    /// <summary>Pixels for a degree. 1 on the sample's drawing.</summary>
    public double Scale => scale;

    /// <summary>
    /// Half the size of a port's sign, in pixels. On a whole world it is small, so that land and coasts are seen, and it
    /// grows until the sign has room for a letter. The sample's drawing has room anyway.
    /// </summary>
    public int Radius => world is null ? Largest : (int)Math.Round(Math.Clamp(Smallest + 2 * Math.Log2(scale / WholeWorld), Smallest, Largest));

    /// <summary>Near enough for all there is to say at a port, and for the miles of a route.</summary>
    public bool IsNear => Radius == Largest;

    /// <summary>The place of the world at a pixel. Only on a world.</summary>
    public ChartPoint At(double x, double y) => new(left + x / scale, top + y / scale);

    /// <summary>The pixel of a place, in the turn of the globe that the map shows. Only on a world.</summary>
    public ChartPoint Pixel(ChartPoint place) => new((Turned(place.X, edge) - left) * scale, (place.Y - top) * scale);

    /// <summary>A closed line around a part of the world, in pixels, once for each turn of the globe in which some of it is in sight. Only on a world.</summary>
    public IEnumerable<IReadOnlyList<ChartPoint>> Outlines(IReadOnlyList<ChartPoint> outline)
    {
        var (west, east) = (outline.Min(x => x.X), outline.Max(x => x.X));
        for (var turn = Math.Ceiling((left - east) / WorldChart.Turn); west + turn * WorldChart.Turn <= left + Width / scale; turn++)
            yield return [.. outline.Append(outline[0]).Select(x => new ChartPoint((x.X + turn * WorldChart.Turn - left) * scale, (x.Y - top) * scale))];
    }

    /// <summary>
    /// The nation of the world file whose colour a government has: the one that holds most of its stations there. So a sign has
    /// the colour of its land. Null if there is none.
    /// </summary>
    public int? NationOf(string government) => nations.TryGetValue(government, out var nation) ? nation : null;

    /// <summary>The pixel after a share of a way, and one farther on in its direction. Null if the way starts at a port without a place.</summary>
    public (ChartPoint At, ChartPoint Ahead)? On(Track track, string from, double share)
    {
        if (!raw.TryGetValue(from, out var start)) return null;
        var (at, ahead) = track.After(share);
        var x = at.X + laid[from].X - start.X;
        // Beyond one edge it is at the other.
        if (x < west - 1e-6 || x > east + 1e-6) x = Turned(x, edge);
        return (new((x - left) * scale, (at.Y - top) * scale), new((x + ahead.X - at.X - left) * scale, (ahead.Y - top) * scale));
    }

    /// <summary>The pixels at which the world is cut. The map goes on beyond them if the ports leave room.</summary>
    public (double Left, double Right) Ends => ((edge - left) * scale, (edge + WorldChart.Turn - left) * scale);

    /// <summary>Of the drawing, in pixels.</summary>
    public double Width { get; }
    public double Height { get; }

    /// <summary>What is shown, within the limits. Null for the whole map.</summary>
    public MapLook? Look => IsNearer(scale) ? new(scale, new(left + Width / 2 / scale, top + Height / 2 / scale)) : null;

    /// <summary>Nearer, or farther with a factor below 1. The place at this pixel stays there.</summary>
    public MapLook? Zoomed(double factor, double x, double y)
    {
        var next = Math.Clamp(scale * factor, whole, Closest);
        return IsNearer(next) ? new(next, new(left + x / scale + (Width / 2 - x) / next, top + y / scale + (Height / 2 - y) / next)) : null;
    }

    /// <summary>The map moves by so many pixels, like a sheet of paper.</summary>
    public MapLook? Moved(double x, double y) => Look is { } look ? look with { Middle = new(look.Middle.X - x / scale, look.Middle.Y - y / scale) } : null;

    /// <summary>This place comes to the middle between two pixels from the left, as near as the player looks now.</summary>
    public MapLook? To(ChartPoint share, double from, double to) => Look is null ? null : Around(share, scale, (from + to) / 2);

    /// <summary>This place comes to the middle, near enough to tell its surroundings apart.</summary>
    public MapLook? Near(ChartPoint share) => IsOnWorld ? Around(share, Math.Min(Closest, Math.Max(scale, whole * Nearer)), Width / 2) : null;

    private MapLook Around(ChartPoint share, double next, double x) =>
        new(next, new(left + share.X * Width / scale + (Width / 2 - x) / next, top + share.Y * Height / scale));

    /// <summary>By identifier. Only the ports that have a place. A place outside of 0 to 1 is out of sight.</summary>
    public IReadOnlyDictionary<string, ChartPoint> Ports { get; }

    /// <summary>The names of the ports without a place.</summary>
    public IReadOnlyList<string> Missing { get; }

    /// <summary>
    /// In port, or on its way. On a world it goes by the plan the leader was told, as on the world map. On the sample's
    /// drawing it stands at the middle. Null if a port that is needed has no place.
    /// </summary>
    public ChartPoint? Convoy { get; }

    /// <summary>The way between two ports, as it is drawn. One that leaves the map at an edge comes back at the other, in two pieces. Empty if a port has no place.</summary>
    public IReadOnlyList<IReadOnlyList<ChartPoint>> Way(string from, string to) => [.. Ways(from, to).Select(way => way.Select(Share).ToList())];

    private List<List<ChartPoint>> Ways(string from, string to)
    {
        if (!laid.TryGetValue(from, out var start) || !laid.TryGetValue(to, out var end)) return [];
        if (world?.Way(from, to) is not { } way) return [[start, end]];
        List<List<ChartPoint>> ways = [Moved(start.X - way[0].X)];
        if (Math.Abs(ways[0][^1].X - end.X) > 0.001) ways.Add(Moved(end.X - way[^1].X));
        return ways;

        List<ChartPoint> Moved(double by) => [.. way.Select(x => x with { X = x.X + by })];
    }

    private ChartPoint? AtSea(ConvoyMark convoy)
    {
        if (!laid.TryGetValue(convoy.From, out var from) || !laid.TryGetValue(convoy.To, out var to)) return null;
        if (world?.Along(convoy.From, convoy.To, convoy.Share) is not { } on) return Share(new((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        var x = on.X + from.X - raw[convoy.From].X;
        // Beyond one edge it is at the other.
        return Share(on with { X = Ways(convoy.From, convoy.To).Count == 1 ? x : Turned(x, edge) });
    }

    private ChartPoint Share(ChartPoint at) => world is null ? at : new((at.X - left) * scale / Width, (at.Y - top) * scale / Height);

    /// <summary>As many steps back as there were nearer end at the whole map, whatever the rounding.</summary>
    private bool IsNearer(double wanted) => wanted > whole * (1 + 1e-6);

    private static double Fit(double room, double size) => size <= 0 ? Closest : Math.Max(room, 1) / size;

    /// <summary>The same place, between a start and one turn after it.</summary>
    private static double Turned(double x, double start)
    {
        var after = ((x - start) % WorldChart.Turn + WorldChart.Turn) % WorldChart.Turn;
        // A place at the start itself may miss it by a rounding error, and must not lie a whole turn away.
        return WorldChart.Turn - after < 1e-6 ? start : start + after;
    }

    /// <summary>The first port after the widest gap, and the middle of that gap.</summary>
    private static (double Start, double Edge) Cut(double[] sorted)
    {
        var (start, widest) = (sorted[0], sorted[0] + WorldChart.Turn - sorted[^1]);
        for (var index = 1; index < sorted.Length; index++)
            if (sorted[index] - sorted[index - 1] > widest) (start, widest) = (sorted[index], sorted[index] - sorted[index - 1]);
        return (start, start - widest / 2);
    }
}

/// <summary>A part of the map that the player looks at.</summary>
/// <param name="Scale">Pixels for a degree.</param>
/// <param name="Middle">In the map's own degrees, so that it stays when the window gets another size.</param>
public sealed record MapLook(double Scale, ChartPoint Middle);
