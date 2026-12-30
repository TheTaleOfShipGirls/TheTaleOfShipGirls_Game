namespace Maritime.Desk;

/// <summary>A part of the drawing, in pixels.</summary>
public readonly record struct Box(double X, double Y, double Width, double Height)
{
    public bool Holds(double x, double y) => x >= X && x < X + Width && y >= Y && y < Y + Height;
    public bool Meets(Box other) => X < other.X + other.Width && other.X < X + Width && Y < other.Y + other.Height && other.Y < Y + Height;
}

/// <summary>What stands at a port in sight.</summary>
/// <param name="Text">Empty if there is no room for its name, or if it has none at this step. Its box is that of the sign then.</param>
/// <param name="Size">Of the letters, in points.</param>
public sealed record PortName(StationMark Station, string Text, Box Box, int Size);

/// <summary>A text on the map itself. A nation's name stands in spaced capitals.</summary>
public readonly record struct MapText(string Text, int Size, bool IsNation = false);

/// <param name="Width">Of its largest land, in degrees.</param>
/// <param name="IsHers">The nation of the leader.</param>
public readonly record struct LandName(string Name, ChartPoint At, double Width, bool IsHers = false);

/// <summary>
/// On a world the ports lie as they lie, so each name looks for room: the open port and the one where the leader is, then her nation and her other ports, then the other nations,
/// then the ports of others, those nearest to the middle of the view before the rest. From afar only a few have names: her
/// yards, where she is and what is open. A little nearer all of hers do, and who trades with her. A port without room keeps its sign,
/// which can be pressed. One that a panel covers is drawn under it, and has no name and no button for the keys.
/// </summary>
public sealed class MapNames
{
    /// <summary>Half of the part around a sign that takes a press. It is larger than the sign, which would be hard to hit.</summary>
    public const int Reach = 16;
    /// <summary>From the edge of a sign to a name.</summary>
    private const double Gap = 3;
    /// <summary>Points of a name at each step: hers, another's, and the largest of a nation.</summary>
    private static readonly int[] Hers = [11, 12, 13], Others = [11, 11, 12], Largest = [18, 25, 26];
    private const int Smallest = 11;
    /// <summary>So much of its land a nation's name may take.</summary>
    private const double OfLand = 0.8;

    private readonly PortMap ports;
    private readonly double top, bottom;
    private readonly IReadOnlyList<Box> covered;
    private readonly List<StationMark> drawn;
    private NameRoom room;

    /// <param name="top">Above this pixel, and below the bottom, the map is covered at times.</param>
    /// <param name="covered">What lies on the map between them.</param>
    /// <param name="about">All there is to say at a port. From afar, or if there is no room for it, there is the name alone.</param>
    /// <param name="convoy">The text of the convoy, if there is one.</param>
    /// <param name="needs">The room of a button with a text.</param>
    /// <param name="takes">The room of a text on the map itself.</param>
    /// <param name="lands">The names of the nations and where each stands on its land.</param>
    /// <param name="open">The port whose page is open.</param>
    public MapNames(MapScreen map, PortMap ports, double top, double bottom, IReadOnlyList<Box> covered, Func<StationMark, string> about, string convoy, Func<string, (double Width, double Height)> needs, Func<MapText, (double Width, double Height)> takes, IEnumerable<LandName>? lands = null, string? open = null)
    {
        (this.ports, this.top, this.bottom, this.covered) = (ports, top, bottom, covered);
        room = new(ports.Width, top, bottom);
        foreach (var box in covered) room.Hold(box);
        var placed = map.Stations.Where(x => ports.Ports.ContainsKey(x.Id)).ToList();
        drawn = [.. placed.Where(x => new Box(0, 0, ports.Width, ports.Height).Meets(Sign(x))).OrderBy(x => x.IsYours)];
        var seen = placed.Where(x => IsInSight(ports.Ports[x.Id])).ToList();
        Outside = placed.Count - seen.Count;
        foreach (var station in drawn) room.Hold(Sign(station));
        // In port it stands still and comes first. At sea it comes last, or the names would jump as it passes.
        if (map.Convoy is { IsAtSea: false }) Convoy = PutConvoy(needs(convoy), false);
        var names = new Dictionary<string, PortName>();
        var step = (int)ports.Step;
        // Who has no yard reads the names of all her ports from afar, or there would be hardly any.
        var hasYard = placed.Any(x => x.HasYard);
        var nations = new List<(MapText, Box)>();
        // Her own nation comes before her ports, whose names would fill its land.
        var named = (ports.IsOnWorld ? lands ?? [] : []).ToLookup(x => x.IsHers);
        NamePorts(seen.Where(x => Rank(x) < 2));
        foreach (var land in named[true]) NameLand(land);
        NamePorts(seen.Where(x => x.IsYours && Rank(x) >= 2));
        foreach (var land in named[false]) NameLand(land);
        Nations = nations;
        NamePorts(seen.Where(x => !x.IsYours && Rank(x) >= 2));
        // In the order of the list, so that Tab does not jump when a name finds room.
        Ports = [.. seen.Select(x => names[x.Id])];
        // The convoy passes over the miles. They would come and go if they made way for it.
        var free = room.Copy();
        var miles = new List<(double, double, string)>();
        // Seen from afar there would be more figures than sea.
        foreach (var route in ports.IsNear ? map.Routes : [])
        {
            var text = $"{route.Miles} nmi";
            foreach (var way in ports.Way(route.From, route.To))
            {
                var leg = way.Count / 2;
                var (x, y) = ((way[leg - 1].X + way[leg].X) / 2 * ports.Width + 8, (way[leg - 1].Y + way[leg].Y) / 2 * ports.Height - 8);
                if (!room.Take(new(x, y - 14, takes(new(text, Smallest)).Width, 20))) continue;
                miles.Add((x, y, text));
                break;
            }
        }
        Miles = miles;
        room = free;
        if (map.Convoy is { IsAtSea: true }) Convoy = PutConvoy(needs(convoy), true);

        void NameLand(LandName land)
        {
            // One line in the middle of the land, or a little above or below it.
            var text = new MapText(land.Name.ToUpperInvariant(), Smallest, true);
            text = text with { Size = (int)Math.Clamp(Smallest * OfLand * land.Width * ports.Scale / takes(text).Width, Smallest, Largest[step]) };
            var (x, y) = ports.Pixel(land.At);
            // Her own is looked for longer: a line farther away, and then in smaller letters.
            for (var size = text.Size; size >= Smallest; size--)
            {
                var (width, height) = takes(text with { Size = size });
                foreach (var by in land.IsHers ? new[] { -0.5, 0.5, -1.5, 1.5, -2.5 } : [-0.5, 0.5, -1.5])
                {
                    var box = new Box(x - width / 2, y + by * height, width, height);
                    if (!room.Take(box)) continue;
                    nations.Add((text with { Size = size }, box));
                    return;
                }
                if (!land.IsHers) return;
            }
        }

        void NamePorts(IEnumerable<StationMark> stations)
        {
            foreach (var station in stations.OrderBy(Rank).ThenBy(x => FromMiddle(ports.Ports[x.Id])))
            {
                var place = ports.Ports[station.Id];
                var (full, size, off) = (about(station), (station.IsYours ? Hers : Others)[step], ports.RadiusOf(station) + Gap);
                names[station.Id] = ports.IsNear && Put(takes(new(full, size)), place, off) is { } all ? new(station, full, all, size)
                    : IsNamed(station) && Put(takes(new(station.Name, size)), place, off) is { } name ? new(station, station.Name, name, size)
                    : new(station, "", Sign(station), size);
            }
        }

        int Rank(StationMark station) => station.Id == open ? 0 : station.IsHere ? 1 : station.HasYard ? 2 : 3;

        bool IsNamed(StationMark station) => ports.Step == MapStep.Close || Rank(station) < 3 || (station.IsYours ? step > 0 || !hasYard : step > 0 && station.Trades);
    }

    /// <summary>Those whose sign is whole and free, in the order of the list.</summary>
    public IReadOnlyList<PortName> Ports { get; }

    /// <summary>All of which any part lies in the view, in the order in which their signs are drawn: the leader's own lie on top. A panel can cover some.</summary>
    public IReadOnlyList<StationMark> Signs => drawn;

    /// <summary>The names of nations, on their land.</summary>
    public IReadOnlyList<(MapText Name, Box Box)> Nations { get; }

    /// <summary>
    /// The port whose sign or name is seen at this pixel, with a distance of 0, or else the nearest one that is just beside it.
    /// Null if there is none.
    /// </summary>
    public (StationMark Station, double Far)? PortAt(double x, double y)
    {
        var near = Signs.Select(port => (Station: port, Far: Math.Sqrt(Math.Pow(ports.Ports[port.Id].X * ports.Width - x, 2) + Math.Pow(ports.Ports[port.Id].Y * ports.Height - y, 2)))).Where(port => port.Far <= Reach).ToList();
        if ((near.LastOrDefault(port => port.Far <= ports.RadiusOf(port.Station)).Station ?? Ports.FirstOrDefault(port => port.Text != "" && port.Box.Holds(x, y))?.Station) is { } seen) return (seen, 0);
        return near.Count == 0 ? null : near.MinBy(port => port.Far);
    }

    /// <summary>How many ports have a place that is out of sight or covered.</summary>
    public int Outside { get; }

    /// <summary>Where the miles of a route are written, from the left end of their line.</summary>
    public IReadOnlyList<(double X, double Y, string Text)> Miles { get; }

    /// <summary>Null if the convoy is out of sight, or has no place.</summary>
    public Box? Convoy { get; }

    /// <summary>Whether the convoy found no room, and lies over signs or names.</summary>
    public bool IsConvoyOverOthers { get; private set; }

    /// <summary>Whether a sign at this place, with the part that takes a press, would be whole and free.</summary>
    public bool IsInSight(ChartPoint place)
    {
        var sign = Around(place, Reach);
        return sign.X >= 0 && sign.X + sign.Width <= ports.Width && sign.Y >= top && sign.Y + sign.Height <= bottom && !covered.Any(sign.Meets);
    }

    private Box Sign(StationMark station) => Around(ports.Ports[station.Id], ports.RadiusOf(station) + 1);

    private Box Around(ChartPoint place, double half) => new(place.X * ports.Width - half, place.Y * ports.Height - half, 2 * half, 2 * half);

    private double FromMiddle(ChartPoint place) => Math.Pow((place.X - 0.5) * ports.Width, 2) + Math.Pow(place.Y * ports.Height - (top + bottom) / 2, 2);

    private Box? Put((double, double) needed, ChartPoint place, double off, bool isOnLine = false)
    {
        var (x, y, (width, height)) = (place.X * ports.Width, place.Y * ports.Height, needed);
        // Beside it first, as on a printed map.
        (double, double)[] corners = [(off, -height / 2), (-off - width, -height / 2), (-width / 2, -off - height), (-width / 2, off)];
        foreach (var (toX, toY) in isOnLine ? corners.Prepend((-width / 2, -height / 2)) : corners)
        {
            var box = new Box(x + toX, y + toY, width, height);
            if (room.Take(box)) return box;
        }
        return null;
    }

    /// <summary>From the place of the convoy to its button: past the largest sign.</summary>
    private const double AtConvoy = 12;

    private Box? PutConvoy((double Width, double Height) needed, bool isAtSea)
    {
        if (ports.Convoy is not { } at || !IsInSight(at)) return null;
        if (Put(needed, at, AtConvoy, isAtSea) is { } free) return free;
        // It has to be somewhere, so it may cover a name.
        var (width, height) = needed;
        var (x, y, off) = (at.X * ports.Width, at.Y * ports.Height, AtConvoy);
        Box At(double toX, double toY) => new(Math.Clamp(toX, 0, Math.Max(0, ports.Width - width)), Math.Clamp(toY, top, Math.Max(top, bottom - height)), width, height);
        // Rather over a name than under a panel.
        Box[] places = [At(x - width / 2, y + off), At(x - width / 2, y - off - height), At(x + off, y - height / 2), At(x - off - width, y - height / 2)];
        var box = places.Cast<Box?>().FirstOrDefault(place => !covered.Any(place!.Value.Meets)) ?? places[0];
        room.Hold(box);
        IsConvoyOverOthers = true;
        return box;
    }
}

/// <summary>Finds places for names on a drawing, so that none lies on another or over the edge.</summary>
public sealed class NameRoom(double width, double top, double bottom)
{
    private readonly List<Box> taken = [];

    /// <summary>The same room, to be filled in another way.</summary>
    public NameRoom Copy()
    {
        var copy = new NameRoom(width, top, bottom);
        copy.taken.AddRange(taken);
        return copy;
    }

    /// <summary>Something that is there in any case.</summary>
    public void Hold(Box box) => taken.Add(box);

    /// <returns>Whether there was room. If so, it is taken now.</returns>
    public bool Take(Box box)
    {
        if (box.X < 0 || box.Y < top || box.X + box.Width > width || box.Y + box.Height > bottom || taken.Any(box.Meets)) return false;
        Hold(box);
        return true;
    }
}
