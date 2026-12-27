using Godot;
using Maritime.Desk;
using static Maritime.Desktop.Look;

namespace Maritime.Desktop;

/// <summary>The map of a run: its ports, routes and the convoy. Where they lie, <see cref="PortMap"/> decides.</summary>
public partial class Convoy
{
    /// <summary>From a sign to its name, and half of a sign.</summary>
    private const int Off = 24, HalfSign = 19;

    private Control MapView()
    {
        var map = Desk!.Map;
        var size = new Vector2(Math.Max(1, Size.X - RailWidth - (view.Panel is null ? 0 : PanelWidth)), Math.Max(1, Size.Y - BarHeight));
        var ports = new PortMap(map, ownChart, size.X, size.Y);
        var sea = new Sea().Keyed("sea").At(0, 0, 1, 1, RailWidth, toX: view.Panel is null ? 0 : -PanelWidth);
        // What lies under a window or the inbox cannot be reached with Tab.
        if (view.Window is not null || view.HasSide) sea.FocusBehaviorRecursive = FocusBehaviorRecursiveEnum.Disabled;
        var unnamed = 0;
        if (ports.IsOnWorld) unnamed = NameOnWorld(sea, map, ports, size);
        else NameOnSample(sea, map, ports);
        var notes = new List<string>();
        if (ports.Missing.Count > 0) notes.Add($"Not on this map, because no loaded world names {(ports.Missing.Count == 1 ? "it" : "them")}: {string.Join(", ", ports.Missing.Take(3))}{(ports.Missing.Count > 3 ? $" and {ports.Missing.Count - 3} more" : "")}. Stations (T) has all ports.");
        if (unnamed > 0) notes.Add($"{unnamed} {(unnamed == 1 ? "port has" : "ports have")} no name here for want of room. Press a sign, or use Stations (T).");
        if (notes.Count > 0)
        {
            var note = Say(string.Join("\n", notes), "OnDark").Sized(Small).Keyed("map-note").At(0, 1, 1, 1, 12, -34, -12, -34);
            note.GrowVertical = GrowDirection.Begin;
            sea.AddChild(note);
        }
        var nations = map.Stations.GroupBy(x => x.Government).Select(x => x.First()).ToList();
        // More would not fit into a line.
        var key = nations.Where(x => nations.Count <= 4 || x.IsYours).Select(x => $"{x.Mark} {x.Government}{(x.IsYours ? ", yours" : "")}").Concat(nations.Count > 4 ? [$"{nations.Count} nations, press a port for its own"] : []);
        sea.AddChild(Row(Say(string.Join("     ", key) + "    ", "OnDark", wraps: false), new RouteSign(), Say("route with your convoy", "OnDark", wraps: false))
            .Keyed("legend").At(0, 1, 0, 1, 12, -30, 12, -6));
        return sea;
    }

    private Act PortButton(StationMark station, string text) => Press($"station-{station.Id}", text, () => Follow(new(Place.Station, station.Id, station.Name)), "OnMap");

    private static string AboutPort(StationMark station) =>
        station.Name + (station.IsYours ? $"\n{station.Commander} · {station.Fuel} t fuel\n{station.ShipsInPort} in port" : $"\n{station.Government}");

    private Act ConvoyButton(ConvoyMark convoy) => Press("convoy", $"{convoy.Name} · {convoy.Status}" + (convoy.Escorts > 0 ? $"\n{convoy.Escorts} escort{(convoy.Escorts == 1 ? "" : "s")}" : ""),
        () => Follow(new(Place.Convoy, convoy.Id, convoy.Name)), "Dark");

    /// <summary>The drawing of the sample has a free side for each name.</summary>
    private void NameOnSample(Sea sea, MapScreen map, PortMap ports)
    {
        sea.Show(map, ports, []);
        foreach (var station in map.Stations)
        {
            if (!ports.Ports.TryGetValue(station.Id, out var place)) continue;
            var button = PortButton(station, AboutPort(station)).At((float)place.X, (float)place.Y, (float)place.X, (float)place.Y);
            // Beside or above the sign, where no route runs.
            if (station.Id == "st-b1") (button.GrowHorizontal, button.GrowVertical, button.OffsetLeft, button.OffsetRight) = (GrowDirection.Begin, GrowDirection.Both, -24, -24);
            else if (station.Id.StartsWith("st-c", StringComparison.Ordinal)) (button.GrowHorizontal, button.OffsetTop, button.OffsetBottom) = (GrowDirection.Both, 24, 24);
            else (button.GrowHorizontal, button.GrowVertical, button.OffsetTop, button.OffsetBottom) = (GrowDirection.Both, GrowDirection.Begin, -24, -24);
            sea.AddChild(button);
        }
        var marker = ConvoyButton(map.Convoy);
        sea.AddChild(marker);
        if (ports.Convoy is not { } at)
        {
            marker.At(0, 0, 0, 0, 12, 48, 12, 48);
            return;
        }
        marker.At((float)at.X, (float)at.Y, (float)at.X, (float)at.Y);
        // At sea it stands at the middle of the route, because nobody has told the leader where it is.
        if (map.Convoy.IsAtSea) (marker.GrowHorizontal, marker.GrowVertical) = (GrowDirection.Both, GrowDirection.Both);
        else
        {
            // Below the station, towards the middle of the drawing.
            var side = at.X < 0.5 ? 22 : -22;
            marker.GrowHorizontal = side > 0 ? GrowDirection.End : GrowDirection.Begin;
            (marker.OffsetLeft, marker.OffsetRight, marker.OffsetTop, marker.OffsetBottom) = (side, side, 14, 14);
        }
    }

    /// <summary>
    /// On a world the ports lie as they lie, so each name looks for room: the leader's own ports first, and the
    /// convoy last, because it moves and the names should not.
    /// A port without room for its name keeps its sign, which can be pressed.
    /// </summary>
    /// <returns>How many ports have no name.</returns>
    private int NameOnWorld(Sea sea, MapScreen map, PortMap ports, Vector2 size)
    {
        // The line of news covers the upper edge, and notes and the legend the lower one.
        var room = new NameRoom(size.X, NewsHeight + 6, size.Y - 82);
        var font = GetThemeDefaultFont();
        foreach (var port in ports.Ports.Values) room.Hold(port.X * size.X - HalfSign, port.Y * size.Y - HalfSign, 2 * HalfSign, 2 * HalfSign);
        var marker = ConvoyButton(map.Convoy);
        // In port it stands still and comes first. At sea it comes last, or the names would jump as it passes.
        if (ports.Convoy is null || !map.Convoy.IsAtSea) PutConvoy();
        var unnamed = 0;
        var buttons = new Dictionary<string, Act>();
        foreach (var station in map.Stations.Where(x => ports.Ports.ContainsKey(x.Id)).OrderBy(x => !x.IsYours))
        {
            var place = ports.Ports[station.Id];
            var button = PortButton(station, AboutPort(station));
            buttons[station.Id] = button;
            if (Put(button, place)) continue;
            button.Text = station.Name;
            if (Put(button, place)) continue;
            unnamed++;
            (button.Text, button.AccessibilityName, button.Flat) = ("", station.Name, true);
            button.At((float)place.X, (float)place.Y, (float)place.X, (float)place.Y, -HalfSign, -HalfSign, HalfSign, HalfSign);
        }
        // The convoy passes over the miles. They would come and go if they made way for it.
        var free = room.Copy();
        var miles = new List<(Vector2, string)>();
        foreach (var route in map.Routes)
        {
            var text = $"{route.Miles} nmi";
            foreach (var way in ports.Way(route.From, route.To))
            {
                var leg = way.Count / 2;
                var middle = new Vector2((float)(way[leg - 1].X + way[leg].X) / 2, (float)(way[leg - 1].Y + way[leg].Y) / 2);
                var (corner, wide) = (middle * size + new Vector2(8, -22), font.GetStringSize(text, fontSize: Small).X);
                if (!room.Take(corner.X, corner.Y, wide, 20)) continue;
                miles.Add((middle + new Vector2(8, -8) / size, text));
                break;
            }
        }
        room = free;
        if (ports.Convoy is not null && map.Convoy.IsAtSea) PutConvoy();
        sea.Show(map, ports, miles);
        // In the order of the list, so that Tab does not jump when a name finds room.
        foreach (var station in map.Stations) if (buttons.TryGetValue(station.Id, out var button)) sea.AddChild(button);
        sea.AddChild(marker);
        return unnamed;

        void PutConvoy()
        {
            var wanted = Wanted(marker.Text);
            var corner = new Vector2(12, 48);
            if (ports.Convoy is { } at)
            {
                if (Put(marker, at, map.Convoy.IsAtSea)) return;
                // It has to be somewhere, so it may cover a name.
                corner = new(Math.Clamp((float)at.X * size.X - wanted.X / 2, 0, Math.Max(0, size.X - wanted.X)), Math.Clamp((float)at.Y * size.Y + Off, NewsHeight + 6, Math.Max(NewsHeight + 6, size.Y - 82 - wanted.Y)));
            }
            room.Hold(corner.X, corner.Y, wanted.X, wanted.Y);
            marker.At(0, 0, 0, 0, corner.X, corner.Y, corner.X + wanted.X, corner.Y + wanted.Y);
        }

        Vector2 Wanted(string text)
        {
            // The margins of a button, and a little for the lines' spacing.
            var needed = font.GetMultilineStringSize(text, fontSize: Look.Body) + new Vector2(18, 8 + 2 * text.Count(x => x == '\n'));
            return new(Math.Max(Look.Target, Mathf.Ceil(needed.X)), Math.Max(Look.Target, Mathf.Ceil(needed.Y)));
        }

        bool Put(Act button, ChartPoint share, bool isOnLine = false)
        {
            var (x, y, wanted) = ((float)share.X * size.X, (float)share.Y * size.Y, Wanted(button.Text));
            var middle = -wanted / 2;
            Vector2[] corners = [new(middle.X, -Off - wanted.Y), new(middle.X, Off), new(Off, middle.Y), new(-Off - wanted.X, middle.Y)];
            foreach (var corner in isOnLine ? corners.Prepend(middle) : corners)
            {
                if (!room.Take(x + corner.X, y + corner.Y, wanted.X, wanted.Y)) continue;
                button.At((float)share.X, (float)share.Y, (float)share.X, (float)share.Y, corner.X, corner.Y, corner.X + wanted.X, corner.Y + wanted.Y);
                return true;
            }
            return false;
        }
    }
}
