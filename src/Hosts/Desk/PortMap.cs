namespace Maritime.Desk;

/// <summary>
/// Where the ports of a run lie on the campaign map, as shares of the drawing. A world that the player loaded gives the
/// positions if it has any of the ports. Otherwise the convoy sample has a drawing of its own. The two are never mixed,
/// because a port at a made-up place among true ones would mislead. A port without a place is named, not guessed.
/// </summary>
public sealed class PortMap
{
    /// <summary>How much nearer than the whole world, at least, a place is shown that the player asks for.</summary>
    private const double Nearer = 4;
    /// <summary>How many times nearer than the whole world the three steps begin, and where the map ends.</summary>
    private const double Region = 1.6, Close = 4.5, Closest = 13.5;
    /// <summary>Half of a sign on the sample's drawing, which has room for a letter.</summary>
    private const double Lettered = 9;
    /// <summary>Half of a sign at each step: hers, hers with a yard, another nation's.</summary>
    private static readonly double[] Hers = [3.5, 5, 7], Yards = [4.5, 6, 8], Others = [2, 3, 5];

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
    private readonly double left, top, under, scale = 1, whole = 1;

    /// <param name="own">The world that the player loaded. Null for the program's own sample.</param>
    /// <param name="width">Of the drawing, in pixels, like the height. A world fills all of it.</param>
    /// <param name="look">What the player looks at. Null at first. The sample's drawing is always shown whole.</param>
    /// <param name="start">Without a look, the middle of the leader's own ports lies at this pixel from the left. Null for the middle.</param>
    /// <param name="under">So many pixels at the upper edge lie under a bar. The world begins below them.</param>
    public PortMap(MapScreen map, WorldChart? own, double width, double height, MapLook? look = null, double? start = null, double under = 0)
    {
        (Width, Height, this.under) = (width, height, under);
        var here = map.Stations.Select(x => x.Id).ToHashSet(StringComparer.Ordinal);
        raw = own?.Stations.Where(x => here.Contains(x.Id)).ToDictionary(x => x.Id, x => x.Point) ?? [];
        if (raw.Count > 0)
        {
            world = own;
            var holders = own!.Stations.ToDictionary(x => x.Id, x => x.Nation);
            foreach (var government in map.Stations.Where(x => raw.ContainsKey(x.Id)).GroupBy(x => x.Government))
                nations[government.Key] = government.GroupBy(x => holders[x.Id]).OrderByDescending(x => x.Count()).ThenBy(x => x.Key).First().Key;
            // No band without a world is left at any side, and nothing is there twice.
            whole = Math.Max((height - under) / own.Height, width / WorldChart.Turn);
            scale = look is null ? whole : Math.Clamp(look.Scale, whole, whole * Closest);
            var middle = look?.Middle ?? Middle([.. map.Stations.Where(x => x.IsYours && raw.ContainsKey(x.Id)).Select(x => raw[x.Id])]);
            left = middle.X - (look is null ? start ?? width / 2 : width / 2) / scale;
            top = Math.Clamp(middle.Y - height / 2 / scale, -under / scale, Math.Max(-under / scale, own.Height - height / scale));
            foreach (var (id, point) in raw) laid[id] = point with { X = InView(point.X) };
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
    /// How near the player looks, counted from the scale at which this window shows the whole world, so that a large window does
    /// not begin with large signs. The sample's drawing has room for everything.
    /// </summary>
    public MapStep Step => world is null || scale > whole * Close ? MapStep.Close : scale >= whole * Region ? MapStep.Region : MapStep.World;

    /// <summary>Half the size of a port's sign, in pixels. From afar it is small, so that land and coasts are seen.</summary>
    public double RadiusOf(StationMark station) => world is null ? Lettered : (!station.IsYours ? Others : station.HasYard ? Yards : Hers)[(int)Step];

    /// <summary>Near enough for all there is to say at a port, and for the miles of a route.</summary>
    public bool IsNear => Step == MapStep.Close;

    /// <summary>The place of the world at a pixel. Only on a world.</summary>
    public ChartPoint At(double x, double y) => new(left + x / scale, top + y / scale);

    /// <summary>The pixel of a place, in the turn of the globe that the map shows. Only on a world.</summary>
    public ChartPoint Pixel(ChartPoint place) => new((InView(place.X) - left) * scale, (place.Y - top) * scale);

    /// <summary>A closed line around a part of the world, in pixels, once for each turn of the globe in which some of it is in sight. Only on a world.</summary>
    public IEnumerable<IReadOnlyList<ChartPoint>> Outlines(IReadOnlyList<ChartPoint> outline)
    {
        foreach (var by in Turns(outline)) yield return [.. outline.Append(outline[0]).Select(x => new ChartPoint((x.X + by - left) * scale, (x.Y - top) * scale))];
    }

    /// <summary>
    /// The nation of the world file whose colour a government has: the one that holds most of its stations there. So a sign has
    /// the colour of its land. Null if there is none.
    /// </summary>
    public int? NationOf(string government) => nations.TryGetValue(government, out var nation) ? nation : null;

    /// <summary>The pixel after a share of a way, and one farther on in its direction. Null if the way starts at a port without a place.</summary>
    public (ChartPoint At, ChartPoint Ahead)? On(Track track, string from, double share)
    {
        if (!raw.ContainsKey(from)) return null;
        var (at, ahead) = track.After(share);
        var x = InView(at.X);
        return (new((x - left) * scale, (at.Y - top) * scale), new((x + ahead.X - at.X - left) * scale, (ahead.Y - top) * scale));
    }

    /// <summary>Of the drawing, in pixels.</summary>
    public double Width { get; }
    public double Height { get; }

    /// <summary>What is shown, within the limits. Null on the sample's drawing.</summary>
    public MapLook? Look => IsOnWorld ? Seen(scale, new(left + Width / 2 / scale, top + Height / 2 / scale)) : null;

    /// <summary>Whether the map is as far away as it goes.</summary>
    public bool IsWhole => !IsNearer(scale);

    /// <summary>The whole world, with the same place in the middle.</summary>
    public MapLook? Whole => Look is { } look ? look with { Scale = 0 } : null;

    /// <summary>Nearer, or farther with a factor below 1. The place at this pixel stays there.</summary>
    public MapLook? Zoomed(double factor, double x, double y)
    {
        var next = Math.Clamp(scale * factor, whole, whole * Closest);
        // At either end nothing moves, not even by what is lost in rounding.
        if (next == scale) return Look;
        return IsOnWorld ? Seen(next, new(left + x / scale + (Width / 2 - x) / next, top + y / scale + (Height / 2 - y) / next)) : null;
    }

    /// <summary>The map moves by so many pixels, like a sheet of paper. To the left and right it goes round the world.</summary>
    public MapLook? Moved(double x, double y) => Look is { } look ? look with { Middle = new(look.Middle.X - x / scale, look.Middle.Y - y / scale) } : null;

    /// <summary>This place comes to the middle between two pixels from the left, as near as the player looks now.</summary>
    public MapLook? To(ChartPoint share, double from, double to) => IsOnWorld ? Around(share, scale, (from + to) / 2) : null;

    /// <summary>
    /// This place comes into a part of the drawing, in pixels. As near as the player looks now, or nearer if it lies so far
    /// north or south that the whole world cannot bring it there.
    /// </summary>
    public MapLook? Into(ChartPoint share, Box part)
    {
        if (!IsOnWorld) return null;
        var place = new ChartPoint(left + share.X * Width / scale, top + share.Y * Height / scale);
        for (var next = scale; ; next = Math.Min(next * 1.25, whole * Closest))
        {
            var highest = Math.Clamp(place.Y - Height / 2 / next, -under / next, Math.Max(-under / next, world!.Height - Height / next));
            var y = (place.Y - highest) * next;
            if (y >= part.Y && y <= part.Y + part.Height) return Around(share, next, part.X + part.Width / 2);
            // On the very edge of the world no scale brings it there.
            if (next >= whole * Closest) return Around(share, scale, part.X + part.Width / 2);
        }
    }

    /// <summary>This place comes to the middle between two pixels from the left, near enough to tell its surroundings apart.</summary>
    public MapLook? Near(ChartPoint share, double from, double to) => IsOnWorld ? Around(share, Math.Max(scale, whole * Nearer), (from + to) / 2) : null;

    private MapLook Around(ChartPoint share, double next, double x) =>
        Seen(next, new(left + share.X * Width / scale + (Width / 2 - x) / next, top + share.Y * Height / scale));

    private MapLook Seen(double next, ChartPoint middle) => new(IsNearer(next) ? next : 0, middle);

    /// <summary>By identifier. Only the ports that have a place. A place outside of 0 to 1 is out of sight.</summary>
    public IReadOnlyDictionary<string, ChartPoint> Ports { get; }

    /// <summary>The names of the ports without a place.</summary>
    public IReadOnlyList<string> Missing { get; }

    /// <summary>
    /// In port, or on its way. On a world it goes by the plan the leader was told, as on the world map. On the sample's
    /// drawing it stands at the middle. Null if a port that is needed has no place.
    /// </summary>
    public ChartPoint? Convoy { get; }

    /// <summary>The way between two ports, as it is drawn: once for each turn of the globe in which some of it can be in sight. Empty if a port has no place.</summary>
    public IReadOnlyList<IReadOnlyList<ChartPoint>> Way(string from, string to) => [.. Ways(from, to).Select(way => way.Select(Share).ToList())];

    private List<List<ChartPoint>> Ways(string from, string to)
    {
        if (!laid.TryGetValue(from, out var start) || !laid.TryGetValue(to, out var end)) return [];
        return world?.Way(from, to) is { } way ? [.. Turns(way).Select(by => way.Select(x => x with { X = x.X + by }).ToList())] : [[start, end]];
    }

    /// <summary>By how many degrees a line is moved so that some of it can be in sight.</summary>
    private IEnumerable<double> Turns(IReadOnlyList<ChartPoint> line)
    {
        var (west, east) = (line.Min(x => x.X), line.Max(x => x.X));
        for (var turn = Math.Ceiling((left - east) / WorldChart.Turn); west + turn * WorldChart.Turn <= left + Width / scale; turn++) yield return turn * WorldChart.Turn;
    }

    private ChartPoint? AtSea(ConvoyMark convoy)
    {
        if (!laid.TryGetValue(convoy.From, out var from) || !laid.TryGetValue(convoy.To, out var to)) return null;
        if (world?.Along(convoy.From, convoy.To, convoy.Share) is not { } on) return Share(new((from.X + to.X) / 2, (from.Y + to.Y) / 2));
        return Share(on with { X = InView(on.X) });
    }

    private ChartPoint Share(ChartPoint at) => world is null ? at : new((at.X - left) * scale / Width, (at.Y - top) * scale / Height);

    /// <summary>As many steps back as there were nearer end at the whole world, whatever the rounding.</summary>
    private bool IsNearer(double wanted) => wanted > whole * (1 + 1e-6);

    /// <summary>The same place in the turn of the globe that is nearest to the middle of the view.</summary>
    private double InView(double x)
    {
        var middle = left + Width / 2 / scale;
        return x - WorldChart.Turn * Math.Round((x - middle) / WorldChart.Turn);
    }

    /// <summary>The middle of these places, going round the world where the gap between them is widest.</summary>
    private ChartPoint Middle(IReadOnlyList<ChartPoint> places)
    {
        if (places.Count == 0) places = [.. raw.Values];
        var sorted = places.Select(x => (x.X % WorldChart.Turn + WorldChart.Turn) % WorldChart.Turn).Order().ToList();
        var (start, widest) = (sorted[0], sorted[0] + WorldChart.Turn - sorted[^1]);
        for (var index = 1; index < sorted.Count; index++)
            if (sorted[index] - sorted[index - 1] > widest) (start, widest) = (sorted[index], sorted[index] - sorted[index - 1]);
        return new(start + (WorldChart.Turn - widest) / 2, (places.Min(x => x.Y) + places.Max(x => x.Y)) / 2);
    }
}

/// <summary>How near the player looks. Signs and names have one size in each.</summary>
public enum MapStep { World, Region, Close }

/// <summary>A part of the map that the player looks at.</summary>
/// <param name="Scale">Pixels for a degree. 0 for the whole world, which has another scale in a window of another size.</param>
/// <param name="Middle">In the map's own degrees, so that it stays when the window gets another size.</param>
public sealed record MapLook(double Scale, ChartPoint Middle);
