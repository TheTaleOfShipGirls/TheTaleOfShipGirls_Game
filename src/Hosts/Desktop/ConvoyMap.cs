using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>The map of a run: its ports, routes and the convoy. Where they lie, <see cref="PortMap"/> decides.</summary>
public partial class Convoy
{
    /// <summary>What is opened comes at least so far into the free part of the map.</summary>
    private const int ToEdge = 48;
    /// <summary>What the player looks at on a world. Null until it was drawn once, and on the sample.</summary>
    private MapLook? look;
    private PortMap? shownPorts;
    /// <summary>A port or the convoy whose panel was opened just now.</summary>
    private Link? opened;

    internal MapLook? MapLook => look;

    /// <summary>The check puts more ports on the map here, because no scenario that comes with the program has many.</summary>
    internal Func<MapScreen, MapScreen>? MoreOnMap { get; set; }

    /// <summary>From what the shown map was made.</summary>
    private (MapScreen Map, Rect2 FreePart, Vector2 Size, MapLook? Look, WorldChart? Chart, bool IsBehind, bool HasColours, ChartZone? Zone, string? Chosen, Box[] Covers)? drawn;

    /// <summary>
    /// The names on the world stay until one of these changes. A cargo changes a stock every few minutes, and from afar
    /// no stock is written on the map.
    /// </summary>
    private (string Marks, IReadOnlyList<RouteMark> Routes, Vector2 Size, MapLook? Look, WorldChart? Chart, Box[] Covers, PortMap Ports, MapNames Names)? named;

    /// <summary>The port whose page is open, or for which cargo is ordered.</summary>
    private string? ChosenPort => IsOrdering ? view.Panel!.Place == Place.SendCargo ? Draft?.From : Draft?.To : view.Panel is { Place: Place.Station, Id: var id } ? id : null;

    private Control MapView()
    {
        var map = MoreOnMap?.Invoke(Run!.Map) ?? Run!.Map;
        var size = LiesOnWorld ? Size : Region.Size;
        var isBehind = view.Window is not null;
        var chosenPort = ChosenPort;
        var zone = chosen is { } pressed ? ownChart?.ZoneAt(pressed) : null;
        // Names look for room anew each time, and with many ports that would take most of a picture.
        if (opened is null && drawn == (map, FreePart, size, look, ownChart, isBehind, showsColours, zone, chosenPort, covers) && Find<Sea>(this, "sea") is not null) return new Sea { OnlyTime = Run.Now }.Keyed("sea");
        var ports = WithOpened(new(map, ownChart, size.X, size.Y, look, FreePart.GetCenter().X, BarHeight), map, size);
        (look, shownPorts) = (ports.Look, ports);
        drawn = (map, FreePart, size, look, ownChart, isBehind, showsColours, zone, chosenPort, covers);
        var sea = new Sea().Keyed("sea").At(0, 0, 1, 1);
        // What lies under a window cannot be reached with Tab.
        if (isBehind) sea.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        if (ports.IsOnWorld)
        {
            ShowOnWorld(sea, map, ports, size, zone);
            return sea;
        }
        sea.At(0, 0, 0, 0, Region.Position.X, Region.Position.Y, Region.End.X, Region.End.Y);
        NameOnSample(sea, map, ports);
        if (Missing(ports, size.X - 2 * Gap) is { } note)
        {
            var label = Say(note, "OnDark").Keyed("map-note").At(0, 1, 1, 1, Gap, -2 * Gap - Target, -Gap, -2 * Gap - Target);
            label.GrowVertical = GrowDirection.Begin;
            sea.AddChild(label);
        }
        sea.AddChild(Legend(map, size.X - 2 * Gap).Keyed("legend").At(0, 1, 0, 1, Gap, -Gap - Target, Gap, -Gap));
        return sea;
    }

    /// <summary>The signs on the sample's drawing, as many as fit into a line.</summary>
    private HBoxContainer Legend(MapScreen map, float room)
    {
        var world = WorldButton();
        List<Control> shown = [world];
        room -= (float)Needs(world.Text, Body).Width;
        var nations = map.Stations.GroupBy(x => x.Government).Select(x => x.First()).OrderBy(x => !x.IsYours).ToList();
        Add(nations[0].IsYours ? $"{nations[0].Government}, yours" : nations[0].Government, () => new PortSign().Of(nations[0]), 22);
        if (map.Convoy is not null) Add("route with your convoy", () => new RouteSign(), 28);
        // Either all of the others or none, because a part of them would look like all.
        if (nations.Skip(1).Sum(x => Room(x.Government, 22)) <= room) foreach (var nation in nations.Skip(1)) Add(nation.Government, () => new PortSign().Of(nation), 22);
        return Row(shown);

        float Room(string text, int sign) => (float)Needs(text, Body).Width + sign + 2 * Gap;

        void Add(string text, Func<Control> sign, int width)
        {
            if (Room(text, width) > room) return;
            room -= Room(text, width);
            shown.Add(sign());
            shown.Add(Say(text, wraps: false));
        }
    }

    /// <summary>The ports that the map does not show. In few words if there is no room for the names.</summary>
    private string? Missing(PortMap ports, float width)
    {
        var missing = ports.Missing;
        if (missing.Count == 0) return null;
        var full = $"Not on this map, because no loaded world names {(missing.Count == 1 ? "it" : "them")}: {string.Join(", ", missing.Take(3))}{(missing.Count > 3 ? $" and {missing.Count - 3} more" : "")}.";
        return Needs(full, Body).Width <= width ? full : $"{missing.Count} {(missing.Count == 1 ? "port is" : "ports are")} not on this map. The lists name all.";
    }

    private Act PortButton(StationMark station, string text) => Press($"station-{station.Id}", text, () => OpenPort(new(Place.Station, station.Id, station.Name)), "OnMap");

    private static string AboutPort(StationMark station) =>
        station.Name + (station.IsYours ? $"\n{station.Commander} · {station.Fuel} t fuel\n{station.ShipsInPort} in port" : $"\n{station.Government}");

    private Act ConvoyButton(ConvoyMark convoy) => Press("convoy", $"{convoy.Name} · {convoy.Status}" + (convoy.Escorts > 0 ? $"\n{convoy.Escorts} escort{(convoy.Escorts == 1 ? "" : "s")}" : ""),
        () => Follow(new(Place.Convoy, convoy.Id, convoy.Name)), "Tool");

    /// <summary>The drawing of the sample has a free side for each name.</summary>
    private void NameOnSample(Sea sea, MapScreen map, PortMap ports)
    {
        sea.Show(new(map, ports, Run!.Now));
        // Between the name of a port and its sign there is room for the miles of a route.
        const int above = 32;
        foreach (var station in map.Stations)
        {
            if (!ports.Ports.TryGetValue(station.Id, out var place)) continue;
            var button = PortButton(station, AboutPort(station)).At((float)place.X, (float)place.Y, (float)place.X, (float)place.Y);
            // Beside or above the sign, where no route runs.
            if (station.Id == "st-b1") (button.GrowHorizontal, button.GrowVertical, button.OffsetLeft, button.OffsetRight) = (GrowDirection.Begin, GrowDirection.Both, -14, -14);
            else if (station.Id.StartsWith("st-c", StringComparison.Ordinal)) (button.GrowHorizontal, button.OffsetTop, button.OffsetBottom) = (GrowDirection.Both, 14, 14);
            else (button.GrowHorizontal, button.GrowVertical, button.OffsetTop, button.OffsetBottom) = (GrowDirection.Both, GrowDirection.Begin, -above, -above);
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

    /// <summary>On a world <see cref="MapNames"/> finds the room for each name. The tools stand at the lower left of the free part.</summary>
    private void ShowOnWorld(Sea sea, MapScreen map, PortMap ports, Vector2 size, ChartZone? zone)
    {
        var free = FreePart;
        var line = free.End.Y - Target;
        List<(Control Tool, Box Box)> tools = [];
        var left = free.Position.X;
        foreach (var button in new[]
            {
                Hint(Press("map-colours", "Colours (V)", ToggleColours, showsColours ? "ToolChosen" : "Tool"), "Whose land and home waters these are"),
                Hint(Press("map-out", "−", () => LookAt(ports.Zoomed(1 / 1.5, free.GetCenter().X, free.GetCenter().Y)), "Tool"), "Farther (-)"),
                Hint(Press("map-in", "+", () => LookAt(ports.Zoomed(1.5, free.GetCenter().X, free.GetCenter().Y)), "Tool"), "Nearer (+)"),
                Press("map-all", "World (M)", ShowWhole, "Tool"),
                ports.Convoy is { } convoy ? Press("map-convoy", "Show the convoy", () => LookAt(ports.Near(convoy, FreePart.Position.X, FreePart.End.X)), "Tool") : null
            }.OfType<Act>())
        {
            var width = (float)Needs(button.Text, Body).Width;
            tools.Add((button, new(left, line, width, Target)));
            left += width + Gap;
        }
        // The newest day stands here, so nobody has to open a list to see that something happens. A page says more.
        if (view.Panel is null && Run!.HasCargo && Run.List(ListKind.Cargo) is [var newest, ..])
        {
            var day = Press("map-day", $"{newest.Title}: {newest.Text} {map.Cargo.Count} at sea.", () => Follow(newest.Actions[0].Link!), "Tool");
            var width = (float)Needs(day.Text, Body).Width;
            if (free.End.X - width >= left) tools.Add((day, new(free.End.X - width, line, width, Target)));
            else day.Free();
        }
        if (Missing(ports, free.Size.X - (showsColours ? InfoWidth + Gap : 0)) is { } note)
        {
            var (width, height) = Needs(note, Body);
            tools.Add((new PanelContainer { ThemeTypeVariation = "Note" }.Keyed("map-note").With(Say(note, "OnDark", wraps: false)), new(free.Position.X, line - Gap - height, width, height)));
        }
        var chosenPort = ChosenPort;
        Box[] covered = [new(0, 0, RailWidth, size.Y), .. covers, .. tools.Select(x => x.Box)];
        var marker = map.Convoy is null ? null : ConvoyButton(map.Convoy);
        var marks = string.Join('\n', map.Stations.Select(x => $"{x.Id} {(ports.IsNear ? AboutPort(x) : x.Name)} {x.Government} {x.IsYours} {x.HasYard} {x.IsHere} {x.Trades}").Append($"{chosenPort} {map.Convoy}"));
        var hers = map.Stations.FirstOrDefault(x => x.IsYours) is { } own ? ports.NationOf(own.Government) : null;
        MapNames names;
        if (named is { } kept && kept.Marks == marks && kept.Size == size && kept.Look == ports.Look && kept.Chart == ownChart && kept.Covers.SequenceEqual(covered) && kept.Routes.SequenceEqual(map.Routes)) (ports, names) = (kept.Ports, kept.Names);
        else names = new(map, ports, BarHeight, size.Y, covered, AboutPort, marker?.Text ?? "", x => Needs(x, Body), x => Sea.Takes(GetThemeDefaultFont(), x),
            ownChart!.Holders.Names.Select(x => new LandName(ownChart.Nations[x.Nation], x.At, x.Width, x.Nation == hers)), chosenPort);
        named = (marks, map.Routes, size, ports.Look, ownChart, covered, ports, names);
        sea.Show(new(map, ports, Run!.Now, names, globe!.Colours, zone) { Turn = LookAt, Open = OpenPort, Press = Choose, Free = free, Chosen = chosenPort });
        foreach (var (tool, box) in tools) sea.AddChild(Put(tool, box));
        var now = map.Stations.ToDictionary(x => x.Id);
        foreach (var port in names.Ports)
        {
            // The map itself draws the sign and takes a press on it, because it knows which one lies on top. This button is for the keys.
            var (button, at) = (PortButton(port.Station, ""), ports.Ports[port.Station.Id]);
            (button.AccessibilityName, button.Flat, button.MouseFilter) = (AboutPort(now[port.Station.Id]), true, MouseFilterEnum.Ignore);
            sea.AddChild(Put(button, new(at.X * size.X - MapNames.Reach, at.Y * size.Y - MapNames.Reach, 2 * MapNames.Reach, 2 * MapNames.Reach)));
        }
        // Without a place it stands in a corner.
        if (marker is null) return;
        if (names.Convoy is { } found) sea.AddChild(Put(marker, found));
        else if (ports.Convoy is null) sea.AddChild(marker.At(0, 0, 0, 0, free.Position.X, free.Position.Y + NewsHeight + Gap, free.Position.X, free.Position.Y + NewsHeight + Gap));
        else marker.Free();

        static Control Put(Control tool, Box box) => tool.At(0, 0, 0, 0, (float)box.X, (float)box.Y, (float)(box.X + box.Width), (float)(box.Y + box.Height));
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
        var (x, y, free) = (wanted.X * size.X, wanted.Y * size.Y, FreePart);
        // The tools stand at the lower edge.
        if (x >= free.Position.X + ToEdge && x <= free.End.X - ToEdge && y >= free.Position.Y + ToEdge && y <= free.End.Y - Target - ToEdge) return ports;
        Box inside = new(free.Position.X, free.Position.Y + ToEdge, free.Size.X, free.Size.Y - Target - 2 * ToEdge);
        return new(map, ownChart, size.X, size.Y, ports.Into(wanted, inside), null, BarHeight);
    }
}
