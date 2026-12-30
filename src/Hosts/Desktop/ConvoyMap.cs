using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>The map of a run: its ports, routes and the convoy. Where they lie, <see cref="PortMap"/> decides.</summary>
public partial class Convoy
{
    /// <summary>What is opened comes at least so far into the map. The tools end above it.</summary>
    private const int ToEdge = 100;
    /// <summary>What the player looks at on a world. Null for the whole map.</summary>
    private MapLook? look;
    /// <summary>A port or the convoy whose panel was opened just now.</summary>
    private Link? opened;

    internal MapLook? MapLook => look;

    /// <summary>The check puts more ports on the map here, because no scenario that comes with the program has many.</summary>
    internal Func<MapScreen, MapScreen>? MoreOnMap { get; set; }

    /// <summary>From what the shown map was made.</summary>
    private (MapScreen Map, Vector2 Size, MapLook? Look, WorldChart? Chart, bool IsBehind, ChartZone? Zone)? drawn;

    /// <summary>
    /// The names on the world stay until one of these changes. A cargo changes a stock every few minutes, and from afar
    /// no stock is written on the map.
    /// </summary>
    private (string Marks, IReadOnlyList<RouteMark> Routes, Vector2 Size, MapLook? Look, WorldChart? Chart, PortMap Ports, MapNames Names)? named;

    private Control MapView()
    {
        var map = MoreOnMap?.Invoke(Run!.Map) ?? Run!.Map;
        var size = new Vector2(Math.Max(1, Size.X - RailWidth - (view.Panel is null ? 0 : PanelWidth)), Math.Max(1, Size.Y - BarHeight));
        var isBehind = view.Window is not null || view.HasSide;
        var zone = chosen is { } pressed ? ownChart?.ZoneAt(pressed) : null;
        // Names look for room anew each time, and with many ports that would take most of a picture.
        if (opened is null && drawn == (map, size, look, ownChart, isBehind, zone) && Find<Sea>(this, "sea") is not null) return new Sea { OnlyTime = Run.Now }.Keyed("sea");
        var ports = WithOpened(new(map, ownChart, size.X, size.Y, look), map, size);
        look = ports.Look;
        drawn = (map, size, look, ownChart, isBehind, zone);
        var sea = new Sea().Keyed("sea").At(0, 0, 1, 1, RailWidth, toX: view.Panel is null ? 0 : -PanelWidth);
        // What lies under a window or the inbox cannot be reached with Tab.
        if (isBehind) sea.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        var names = ports.IsOnWorld ? NameOnWorld(sea, map, ports, size, zone) : null;
        if (names is null) NameOnSample(sea, map, ports);
        // The newest day stands here, so nobody has to open the list to see that something happens.
        var day = Run.HasCargo && Run.List(ListKind.Cargo) is [var newest, ..] ? Press("map-day", $"{newest.Title}: {newest.Text} {map.Cargo.Count} at sea.", () => Follow(newest.Actions[0].Link!), "Dark").Sized(Small) : null;
        var taken = day is null ? 12 : 12 + (float)Needs(day.Text, Small).Width + 12;
        if (day is not null) sea.AddChild(day.At(0, 1, 0, 1, 12, 6 - Sea.NotesHeight, taken - 12, 38 - Sea.NotesHeight));
        if (Notes(ports, names, size.X - 12 - taken) is { Count: > 0 } notes)
        {
            var note = Say(string.Join("\n", notes), "OnDark").Sized(Small).Keyed("map-note").At(0, 1, 1, 1, taken, -34, -12, -34);
            note.GrowVertical = GrowDirection.Begin;
            sea.AddChild(note);
        }
        var nations = map.Stations.GroupBy(x => x.Government).Select(x => x.First()).ToList();
        string About(StationMark x) => $"{x.Government}{(x.IsYours ? ", yours" : "")}   ";
        // As many as fit into a line, or else only the leader's own.
        var isShort = nations.Count > 4 || nations.Sum(x => Needs(About(x)).Width + 30) + (map.Convoy is null ? 0 : 220) > size.X - 24;
        var key = nations.Where(x => !isShort || x.IsYours).SelectMany(x => new Control[] { new PortSign().Of(x, ports.NationOf(x.Government)), Say(About(x), "OnDark", wraps: false) })
            .Concat(isShort ? [Say($"{nations.Count} nations, {(ports.IsOnWorld ? "see Colours (M)" : "press a port for its own")}   ", "OnDark", wraps: false)] : []);
        sea.AddChild(Row([.. key, map.Convoy is null ? null : new RouteSign(), map.Convoy is null ? null : Say("route with your convoy", "OnDark", wraps: false)])
            .Keyed("legend").At(0, 1, 0, 1, 12, -30, 12, -6));
        return sea;
    }

    /// <summary>What the map does not show. At most two lines, because there is room for no more below the ports.</summary>
    private List<string> Notes(PortMap ports, MapNames? names, float width)
    {
        var notes = new List<string>();
        var (missing, outside) = (ports.Missing, names?.Outside ?? 0);
        if (missing.Count > 0)
        {
            var full = $"Not on this map, because no loaded world names {(missing.Count == 1 ? "it" : "them")}: {string.Join(", ", missing.Take(3))}{(missing.Count > 3 ? $" and {missing.Count - 3} more" : "")}. Stations (T) has all ports.";
            // Beside a panel the names may not fit.
            notes.Add(GetThemeDefaultFont().GetStringSize(full, fontSize: Small).X <= width || names is null ? full
                : $"{missing.Count} {(missing.Count == 1 ? "port is" : "ports are")} not on this map. See Stations (T).");
        }
        if (outside > 0) notes.Add($"{outside} {(outside == 1 ? "port lies" : "ports lie")} outside this view.");
        return notes;
    }

    private Act PortButton(StationMark station, string text) => Press($"station-{station.Id}", text, () => Follow(new(Place.Station, station.Id, station.Name)), "OnMap").Sized(Small);

    private static string AboutPort(StationMark station) =>
        station.Name + (station.IsYours ? $"\n{station.Commander} · {station.Fuel} t fuel\n{station.ShipsInPort} in port" : $"\n{station.Government}");

    private Act ConvoyButton(ConvoyMark convoy) => Press("convoy", $"{convoy.Name} · {convoy.Status}" + (convoy.Escorts > 0 ? $"\n{convoy.Escorts} escort{(convoy.Escorts == 1 ? "" : "s")}" : ""),
        () => Follow(new(Place.Convoy, convoy.Id, convoy.Name)), "Dark").Sized(Small);

    /// <summary>The drawing of the sample has a free side for each name.</summary>
    private void NameOnSample(Sea sea, MapScreen map, PortMap ports)
    {
        sea.Show(new(map, ports, Run!.Now));
        foreach (var station in map.Stations)
        {
            if (!ports.Ports.TryGetValue(station.Id, out var place)) continue;
            var button = PortButton(station, AboutPort(station)).At((float)place.X, (float)place.Y, (float)place.X, (float)place.Y);
            // Beside or above the sign, where no route runs.
            if (station.Id == "st-b1") (button.GrowHorizontal, button.GrowVertical, button.OffsetLeft, button.OffsetRight) = (GrowDirection.Begin, GrowDirection.Both, -14, -14);
            else if (station.Id.StartsWith("st-c", StringComparison.Ordinal)) (button.GrowHorizontal, button.OffsetTop, button.OffsetBottom) = (GrowDirection.Both, 14, 14);
            else (button.GrowHorizontal, button.GrowVertical, button.OffsetTop, button.OffsetBottom) = (GrowDirection.Both, GrowDirection.Begin, -14, -14);
            sea.AddChild(button);
        }
        if (map.Convoy is not { } convoy) return;
        var marker = ConvoyButton(convoy);
        sea.AddChild(marker);
        if (ports.Convoy is not { } at)
        {
            marker.At(0, 0, 0, 0, 12, 48, 12, 48);
            return;
        }
        marker.At((float)at.X, (float)at.Y, (float)at.X, (float)at.Y);
        // At sea it stands at the middle of the route, because nobody has told the leader where it is.
        if (convoy.IsAtSea) (marker.GrowHorizontal, marker.GrowVertical) = (GrowDirection.Both, GrowDirection.Both);
        else
        {
            // Below the station, towards the middle of the drawing.
            var side = at.X < 0.5 ? 22 : -22;
            marker.GrowHorizontal = side > 0 ? GrowDirection.End : GrowDirection.Begin;
            (marker.OffsetLeft, marker.OffsetRight, marker.OffsetTop, marker.OffsetBottom) = (side, side, 14, 14);
        }
    }

    /// <summary>On a world <see cref="MapNames"/> finds the room for each name.</summary>
    private MapNames NameOnWorld(Sea sea, MapScreen map, PortMap ports, Vector2 size, ChartZone? zone)
    {
        var tools = new List<(Act Button, Box Box)>();
        var right = size.X - 12;
        foreach (var button in new[]
            {
                ports.Convoy is { } convoy ? Press("map-convoy", "Show the convoy", () => LookAt(ports.Near(convoy)), "Dark") : null,
                Press("map-all", "Whole map", () => LookAt(null), "Dark"),
                Press("map-out", "−", () => LookAt(ports.Zoomed(1 / 1.5, size.X / 2, size.Y / 2)), "Dark"),
                Press("map-in", "+", () => LookAt(ports.Zoomed(1.5, size.X / 2, size.Y / 2)), "Dark")
            }.OfType<Act>())
        {
            var (width, height) = Needs(button.Text);
            right -= (float)width;
            tools.Insert(0, (button, new(right, NewsHeight + 6, width, height)));
            right -= 8;
        }
        var marker = map.Convoy is null ? null : ConvoyButton(map.Convoy);
        var marks = string.Join('\n', map.Stations.Select(x => $"{x.Id} {(ports.IsNear ? AboutPort(x) : x.Name)} {x.Government} {x.IsYours}").Append($"{map.Convoy}"));
        MapNames names;
        if (named is { } kept && kept.Marks == marks && kept.Size == size && kept.Look == ports.Look && kept.Chart == ownChart && kept.Routes.SequenceEqual(map.Routes)) (ports, names) = (kept.Ports, kept.Names);
        else names = new(map, ports, NewsHeight + 6, size.Y - Sea.NotesHeight, [.. tools.Select(x => x.Box)], AboutPort, marker?.Text ?? "", x => Needs(x, Small), x => Sea.Takes(GetThemeDefaultFont(), x),
            ownChart!.Holders.Names.Select(x => (ownChart.Nations[x.Nation], x.At)));
        named = (marks, map.Routes, size, ports.Look, ownChart, ports, names);
        sea.Show(new(map, ports, Run!.Now, names, globe!.Colours, zone) { Turn = LookAt, Open = Follow, Press = Choose });
        foreach (var (button, box) in tools) sea.AddChild(Put(button, box));
        var now = map.Stations.ToDictionary(x => x.Id);
        foreach (var port in names.Ports)
        {
            // The map itself draws the sign and takes a press on it, because it knows which one lies on top. This button is for the keys.
            var (button, at) = (PortButton(port.Station, ""), ports.Ports[port.Station.Id]);
            (button.AccessibilityName, button.Flat, button.MouseFilter) = (AboutPort(now[port.Station.Id]), true, MouseFilterEnum.Ignore);
            sea.AddChild(Put(button, new(at.X * size.X - MapNames.Reach, at.Y * size.Y - MapNames.Reach, 2 * MapNames.Reach, 2 * MapNames.Reach)));
        }
        // Without a place it stands in a corner.
        if (marker is null) return names;
        if (names.Convoy is { } found) sea.AddChild(Put(marker, found));
        else if (ports.Convoy is null) sea.AddChild(marker.At(0, 0, 0, 0, 12, 48, 12, 48));
        else marker.Free();
        return names;

        static Act Put(Act button, Box box) => button.At(0, 0, 0, 0, (float)box.X, (float)box.Y, (float)(box.X + box.Width), (float)(box.Y + box.Height));
    }

    /// <summary>The room of a button with this text.</summary>
    private (double Width, double Height) Needs(string text, int size = Look.Body)
    {
        // The margins of a button, and a little for the lines' spacing.
        var needed = GetThemeDefaultFont().GetMultilineStringSize(text, fontSize: size) + new Vector2(18, 8 + 2 * text.Count(x => x == '\n'));
        return (Math.Max(Look.Target, Mathf.Ceil(needed.X)), Math.Max(Look.Target, Mathf.Ceil(needed.Y)));
    }

    private void LookAt(MapLook? wanted)
    {
        if (wanted == look) return;
        look = wanted;
        Refresh();
    }

    /// <summary>What the player has just opened comes into sight, if the map does not show it well inside: between a list on the left and the panel.</summary>
    private PortMap WithOpened(PortMap ports, MapScreen map, Vector2 size)
    {
        var link = opened;
        opened = null;
        // It can have been closed again while the world map was shown.
        if (link is null || link != view.Panel) return ports;
        var place = link.Place == Place.Convoy ? ports.Convoy : link.Place == Place.Station && ports.Ports.TryGetValue(link.Id, out var at) ? at : null;
        if (ports.Look is null || place is not { } wanted) return ports;
        var left = view.HasSide ? InboxWidth : 0;
        // As far from the edges as from the tools above.
        var (x, y) = (wanted.X * size.X, wanted.Y * size.Y);
        if (x >= left + ToEdge && x <= size.X - ToEdge && y >= ToEdge && y <= size.Y - Sea.NotesHeight - ToEdge) return ports;
        return new(map, ownChart, size.X, size.Y, ports.To(wanted, left, size.X));
    }
}
