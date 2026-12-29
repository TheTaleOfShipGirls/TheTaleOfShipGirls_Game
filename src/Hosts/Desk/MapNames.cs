namespace Maritime.Desk;

/// <summary>A part of the drawing, in pixels.</summary>
public readonly record struct Box(double X, double Y, double Width, double Height)
{
    public bool Meets(Box other) => X < other.X + other.Width && other.X < X + Width && Y < other.Y + other.Height && other.Y < Y + Height;
}

/// <summary>What stands at a port in sight.</summary>
/// <param name="Text">Empty if there is no room for its name. Its box is that of the sign then.</param>
public sealed record PortName(StationMark Station, string Text, Box Box);

/// <summary>
/// On a world the ports lie as they lie, so each name looks for room: the leader's own ports first, then the nearest to the
/// middle of the view. A port without room keeps its sign, which can be pressed. One that something covers, or that lies
/// outside the view, has neither.
/// </summary>
public sealed class MapNames
{
    /// <summary>From a sign to its name, and half of a sign.</summary>
    private const double Off = 24, HalfSign = 19;
    /// <summary>Of a sign as it is drawn.</summary>
    public const int Radius = 15;

    private readonly PortMap ports;
    private readonly double top, bottom;
    private readonly IReadOnlyList<Box> covered;
    private readonly Func<string, (double Width, double Height)> needs;
    private NameRoom room;

    /// <param name="top">Above this pixel, and below the bottom, the map is covered at times.</param>
    /// <param name="covered">What lies on the map between them.</param>
    /// <param name="about">All there is to say at a port. If there is no room for it, the name alone is tried.</param>
    /// <param name="convoy">The text of the convoy, if there is one.</param>
    /// <param name="needs">The room of a button with a text.</param>
    /// <param name="line">The width of a small text.</param>
    public MapNames(MapScreen map, PortMap ports, double top, double bottom, IReadOnlyList<Box> covered, Func<StationMark, string> about, string convoy, Func<string, (double Width, double Height)> needs, Func<string, double> line)
    {
        (this.ports, this.top, this.bottom, this.covered, this.needs) = (ports, top, bottom, covered, needs);
        room = new(ports.Width, top, bottom);
        foreach (var box in covered) room.Hold(box);
        var placed = map.Stations.Where(x => ports.Ports.ContainsKey(x.Id)).ToList();
        var seen = placed.Where(x => IsInSight(ports.Ports[x.Id])).ToList();
        Outside = placed.Count - seen.Count;
        foreach (var station in seen) room.Hold(Sign(ports.Ports[station.Id]));
        // In port it stands still and comes first. At sea it comes last, or the names would jump as it passes.
        if (map.Convoy is { IsAtSea: false }) Convoy = PutConvoy(convoy, false);
        var names = new Dictionary<string, PortName>();
        foreach (var station in seen.OrderBy(x => !x.IsYours).ThenBy(x => FromMiddle(ports.Ports[x.Id])))
        {
            var place = ports.Ports[station.Id];
            var full = about(station);
            names[station.Id] = Put(full, place) is { } all ? new(station, full, all)
                : Put(station.Name, place) is { } name ? new(station, station.Name, name)
                : new(station, "", Sign(place));
        }
        // In the order of the list, so that Tab does not jump when a name finds room.
        Ports = [.. seen.Select(x => names[x.Id])];
        // The convoy passes over the miles. They would come and go if they made way for it.
        var free = room.Copy();
        var miles = new List<(double, double, string)>();
        foreach (var route in map.Routes)
        {
            var text = $"{route.Miles} nmi";
            foreach (var way in ports.Way(route.From, route.To))
            {
                var leg = way.Count / 2;
                var (x, y) = ((way[leg - 1].X + way[leg].X) / 2 * ports.Width + 8, (way[leg - 1].Y + way[leg].Y) / 2 * ports.Height - 8);
                if (!room.Take(new(x, y - 14, line(text), 20))) continue;
                miles.Add((x, y, text));
                break;
            }
        }
        Miles = miles;
        room = free;
        if (map.Convoy is { IsAtSea: true }) Convoy = PutConvoy(convoy, true);
    }

    /// <summary>Those in sight, in the order of the list.</summary>
    public IReadOnlyList<PortName> Ports { get; }

    /// <summary>The same in the order in which their signs are drawn: the leader's own lie on top.</summary>
    public IEnumerable<PortName> Signs => Ports.OrderBy(x => x.Station.IsYours);

    /// <summary>The port whose sign is seen at this pixel, or else the nearest one that is just beside it. Null if there is none.</summary>
    public StationMark? SignAt(double x, double y)
    {
        var near = Signs.Select(port => (port.Station, Far: Math.Sqrt(Math.Pow(ports.Ports[port.Station.Id].X * ports.Width - x, 2) + Math.Pow(ports.Ports[port.Station.Id].Y * ports.Height - y, 2)))).Where(port => port.Far <= HalfSign).ToList();
        return near.LastOrDefault(port => port.Far <= Radius).Station ?? near.OrderBy(port => port.Far).FirstOrDefault().Station;
    }

    /// <summary>How many ports have a place that is out of sight.</summary>
    public int Outside { get; }

    /// <summary>Where the miles of a route are written, from the left end of their line.</summary>
    public IReadOnlyList<(double X, double Y, string Text)> Miles { get; }

    /// <summary>Null if the convoy is out of sight, or has no place.</summary>
    public Box? Convoy { get; }

    /// <summary>Whether the convoy found no room, and lies over signs or names.</summary>
    public bool IsConvoyOverOthers { get; private set; }

    /// <summary>Whether a sign at this place would be whole and free.</summary>
    public bool IsInSight(ChartPoint place)
    {
        var sign = Sign(place);
        return sign.X >= 0 && sign.X + sign.Width <= ports.Width && sign.Y >= top && sign.Y + sign.Height <= bottom && !covered.Any(sign.Meets);
    }

    private Box Sign(ChartPoint place) => new(place.X * ports.Width - HalfSign, place.Y * ports.Height - HalfSign, 2 * HalfSign, 2 * HalfSign);

    private double FromMiddle(ChartPoint place) => Math.Pow((place.X - 0.5) * ports.Width, 2) + Math.Pow(place.Y * ports.Height - (top + bottom) / 2, 2);

    private Box? Put(string text, ChartPoint place, bool isOnLine = false)
    {
        var (x, y, (width, height)) = (place.X * ports.Width, place.Y * ports.Height, needs(text));
        (double, double)[] corners = [(-width / 2, -Off - height), (-width / 2, Off), (Off, -height / 2), (-Off - width, -height / 2)];
        foreach (var (toX, toY) in isOnLine ? corners.Prepend((-width / 2, -height / 2)) : corners)
        {
            var box = new Box(x + toX, y + toY, width, height);
            if (room.Take(box)) return box;
        }
        return null;
    }

    private Box? PutConvoy(string text, bool isAtSea)
    {
        if (ports.Convoy is not { } at || !IsInSight(at)) return null;
        if (Put(text, at, isAtSea) is { } free) return free;
        // It has to be somewhere, so it may cover a name.
        var (width, height) = needs(text);
        var box = new Box(Math.Clamp(at.X * ports.Width - width / 2, 0, Math.Max(0, ports.Width - width)), Math.Clamp(at.Y * ports.Height + Off, top, Math.Max(top, bottom - height)), width, height);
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
