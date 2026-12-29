using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>All that the map of a run draws.</summary>
/// <param name="Ports">Where the ports lie.</param>
/// <param name="Names">On a world, what found room. Null on the sample's drawing.</param>
/// <param name="Colours">The land and home waters of that world. Null on the sample's drawing.</param>
/// <param name="Now">By the clock, a cargo has its place on its way.</param>
/// <param name="Zone">The sea that was pressed.</param>
internal sealed record SeaView(MapScreen Map, PortMap Ports, SimTime Now, MapNames? Names = null, WorldColours? Colours = null, ChartZone? Zone = null)
{
    /// <summary>Takes what the player wants to look at. Null if the map is always shown whole.</summary>
    public Action<MapLook?>? Turn { get; init; }
    /// <summary>Opens the port whose sign was pressed, and the day of a cargo.</summary>
    public Action<Link>? Open { get; init; }
    /// <summary>Takes a place where there is neither.</summary>
    public Action<ChartPoint>? Press { get; init; }
}

/// <summary>What was drawn last, by kind, so that a check can tell an empty map from a full one. It says nothing about pixels.</summary>
/// <param name="Number">Of the drawing without its cargo, from 1.</param>
/// <param name="Marked">Between which points a convoy was marked.</param>
/// <param name="Cargo">Where each cargo in sight was drawn.</param>
internal sealed record SeaDrawing(int Number, List<(Vector2 From, Vector2 To)> Marked, Dictionary<string, Vector2> Cargo)
{
    public int LandCorners;
}

/// <summary>
/// Draws the world, routes, cargo, signs and names of a run. The convoy and the tools are buttons on top of it. A running
/// clock moves only the cargo, so that has a layer of its own.
/// </summary>
public partial class Sea : MapHand
{
    /// <summary>For the notes and the legend, at the lower edge.</summary>
    public const int NotesHeight = 82;
    private const int CargoReach = 10;
    private readonly MapLayer cargo, signs;
    /// <summary>The ways are the same objects every day.</summary>
    private readonly Dictionary<IReadOnlyList<string>, Track?> tracks = [];

    internal SeaView View { get; private set; } = null!;
    internal MapScreen Map => View.Map;
    internal PortMap Ports => View.Ports;
    internal MapNames? Names => View.Names;
    internal SeaDrawing Drawn { get; private set; } = new(0, [], []);

    /// <summary>Stands for the map that is shown already, which stays as it is but for the cargo at this time.</summary>
    internal SimTime? OnlyTime { get; init; }

    public Sea()
    {
        // The picture of the holders is read as it is. See the world map.
        (MouseFilter, ClipContents, TextureFilter, TextureRepeat) = (MouseFilterEnum.Pass, true, TextureFilterEnum.Nearest, TextureRepeatEnum.Enabled);
        (cargo, signs) = (new MapLayer { Paint = DrawCargo }.Keyed("map-cargo"), new MapLayer { Paint = DrawSigns }.Keyed("map-signs"));
        this.With(cargo, signs);
    }

    internal void Show(SeaView view)
    {
        var old = View;
        if (old?.Ports.World != view.Ports.World) tracks.Clear();
        View = view;
        cargo.QueueRedraw();
        // Of a new day only the cargo may be new. The names are the same object then.
        if (view.Names is not null && old?.Names == view.Names && old.Ports == view.Ports && old.Zone == view.Zone && old.Colours == view.Colours) return;
        FocusMode = IsStill ? FocusModeEnum.None : FocusModeEnum.All;
        MouseDefaultCursorShape = Ports.Look is null ? CursorShape.Arrow : CursorShape.Drag;
        QueueRedraw();
        signs.QueueRedraw();
    }

    /// <summary>The clock went on and nothing else changed.</summary>
    internal void Sail(SimTime now)
    {
        if (View.Now == now || Map.Cargo.Count == 0) return;
        View = View with { Now = now };
        cargo.QueueRedraw();
    }

    protected override bool IsStill => View.Turn is null;

    protected override void Zoom(float factor, Vector2 pointer) => View.Turn!(Ports.Zoomed(factor, pointer.X, pointer.Y));

    protected override void Pan(Vector2 pixels) => View.Turn!(Ports.Moved(pixels.X, pixels.Y));

    /// <summary>By what is drawn, because signs can lie on each other: a port, else a cargo, else the land or the sea.</summary>
    protected override void Pick(Vector2 at)
    {
        var port = Names?.PortAt(at.X, at.Y);
        // Just beside a port, a cargo that lies nearer was meant.
        if (Map.Cargo.Where(x => Drawn.Cargo.ContainsKey(x.Id)).MinBy(x => Drawn.Cargo[x.Id].DistanceTo(at)) is { } near && Drawn.Cargo[near.Id].DistanceTo(at) is var far && far <= CargoReach && far < (port?.Far ?? CargoReach + 1)) View.Open!(near.Link);
        else if (port is { Station: var station }) View.Open!(new(Place.Station, station.Id, station.Name));
        else if (Ports.IsOnWorld && at.Y < Size.Y - NotesHeight) View.Press!(Ports.At(at.X, at.Y));
    }

    public override void _Draw()
    {
        Drawn = new(Drawn.Number + 1, [], Drawn.Cargo);
        DrawRect(new(Vector2.Zero, Size), Look.Water);
        if (View.Colours is { } colours)
        {
            var corner = Ports.At(0, 0);
            Drawn.LandCorners = colours.Draw(this, new((float)(-corner.X * Ports.Scale), (float)(-corner.Y * Ports.Scale)), (float)Ports.Scale, Size);
            if (View.Zone is { } zone) DrawPolyline([.. zone.Outline.Append(zone.Outline[0]).Select(x => OnSea(x, zone.Outline[0]))], Look.Light, 2, true);
            // Beyond the cut it is the same land once more, without its ports.
            var (left, right) = ((float)Ports.Ends.Left, (float)Ports.Ends.Right);
            if (left > 0) DrawRect(new(0, 0, left, Size.Y), new(Look.Shore, 0.6f));
            if (right < Size.X) DrawRect(new(right, 0, Size.X - right, Size.Y), new(Look.Shore, 0.6f));
        }
        foreach (var route in Map.Routes)
        {
            var pieces = Ports.Way(route.From, route.To);
            foreach (var line in pieces) DrawRoute([.. line.Select(Point)], route.HasConvoy);
            if (Ports.IsOnWorld || pieces.Count == 0) continue;
            var (from, to) = (Point(pieces[0][0]), Point(pieces[0][^1]));
            DrawString(GetThemeDefaultFont(), from.Lerp(to, from.X == to.X ? 0.5f : 0.05f) + new Vector2(8, -8), $"{route.Miles} nmi", fontSize: Look.Small, modulate: Look.Light);
        }
    }

    /// <summary>A small ship for each cargo, with its bow where it goes.</summary>
    private void DrawCargo(Control layer)
    {
        Drawn.Cargo.Clear();
        if (Ports.World is not { } world) return;
        var half = Ports.Radius * 0.5f + 2.5f;
        foreach (var item in Map.Cargo)
        {
            if (!tracks.TryGetValue(item.Way, out var track)) tracks[item.Way] = track = world.Track(item.Way);
            if (track is null || Ports.On(track, item.Way[0], item.Share(View.Now)) is not { } on) continue;
            var (at, ahead) = (new Vector2((float)on.At.X, (float)on.At.Y), new Vector2((float)on.Ahead.X, (float)on.Ahead.Y));
            var bow = at == ahead ? Vector2.Right : at.DirectionTo(ahead);
            // Each keeps to its right, so that two that meet on a route are both seen.
            at -= bow.Orthogonal() * half * 0.7f;
            if (at.X < -half || at.Y < -half || at.X > Size.X + half || at.Y > Size.Y - NotesHeight) continue;
            Drawn.Cargo[item.Id] = at;
            foreach (var (long_, color) in new[] { (half + 1.5f, Look.Shore), (half, Look.Paper) })
            {
                var (forward, side) = (bow * long_, bow.Orthogonal() * long_ * 0.55f);
                layer.DrawColoredPolygon([at + forward, at + side - forward, at - side - forward], color);
            }
        }
    }

    private void DrawSigns(Control layer)
    {
        // The leader's own signs lie on top.
        if (Names is null)
        {
            foreach (var station in Map.Stations.OrderBy(x => x.IsYours)) if (Ports.Ports.TryGetValue(station.Id, out var at)) Sign(Point(at), station);
            return;
        }
        foreach (var (x, y, text) in Names.Miles) Write(text, new((float)x, (float)y - 14), Look.Haze);
        foreach (var (name, box) in Names.Nations) Write(name, new((float)box.X, (float)box.Y), Look.Amber);
        // A sign that cannot be pressed would mislead. Below lie the notes and the legend.
        foreach (var port in Names.Signs) Sign(Point(Ports.Ports[port.Station.Id]), port.Station);
        foreach (var port in Names.Ports.Where(x => x.Text != "")) Write(port.Text, new((float)port.Box.X, (float)port.Box.Y), port.Station.IsYours ? Look.Light : Look.Haze);
        if (Map.Convoy is { IsAtSea: true } && Names.Convoy is not null)
        {
            layer.DrawCircle(Point(Ports.Convoy!.Value), 6, Look.Shore, antialiased: true);
            layer.DrawCircle(Point(Ports.Convoy!.Value), 4.5f, Look.Amber, antialiased: true);
        }
        layer.DrawRect(new(0, Size.Y - NotesHeight, Size.X, NotesHeight), Look.Water);
        if (HasFocus()) layer.DrawRect(new(new Vector2(1, 1), Size - new Vector2(2, 2)), Look.Amber, false, 2);

        void Sign(Vector2 at, StationMark station) => PortSign.Mark(layer, at, Ports.Radius, station, Ports.NationOf(station.Government));

        void Write(string text, Vector2 at, Color color)
        {
            var font = GetThemeDefaultFont();
            foreach (var line in text.Split('\n'))
            {
                var start = at + new Vector2(Edge, font.GetAscent(Look.Small));
                layer.DrawStringOutline(font, start, line, fontSize: Look.Small, size: 2 * Edge, modulate: Look.Shore);
                layer.DrawString(font, start, line, fontSize: Look.Small, modulate: color);
                at.Y += font.GetHeight(Look.Small);
            }
        }
    }

    /// <summary>Of the letters of a name, so that it can be read on any land.</summary>
    private const int Edge = 2;

    /// <summary>The room of a text on the map itself.</summary>
    internal static (double Width, double Height) Takes(Font font, string text)
    {
        var lines = text.Split('\n');
        return (Math.Ceiling(lines.Max(x => font.GetStringSize(x, fontSize: Look.Small).X)) + 2 * Edge, lines.Length * font.GetHeight(Look.Small));
    }

    public override void _Notification(int what)
    {
        if (what is (int)NotificationFocusEnter or (int)NotificationFocusExit) signs.QueueRedraw();
    }

    private void DrawRoute(Vector2[] line, bool hasConvoy)
    {
        if (hasConvoy) Drawn.Marked.Add((line[0], line[^1]));
        foreach (var (from, to) in line.Zip(line.Skip(1)))
        {
            var side = (to - from).Orthogonal().Normalized() * 3;
            if (hasConvoy)
            {
                // A double line, so that it differs by more than its colour.
                DrawLine(from + side, to + side, Look.Amber, 2, true);
                DrawLine(from - side, to - side, Look.Amber, 2, true);
            }
            else if (!Ports.IsOnWorld) DrawLine(from, to, Look.Haze, 2, true);
            // Under a world of ports and land the net of routes is only a hint.
            else DrawLine(from, to, new(Look.Haze, Ports.IsNear ? 0.6f : 0.35f), 1, true);
        }
    }

    /// <summary>In the turn of the globe in which the first point is seen, so that no outline jumps over the map.</summary>
    private Vector2 OnSea(ChartPoint place, ChartPoint first)
    {
        var (start, scale) = (Ports.Pixel(first), Ports.Scale);
        return new((float)(start.X + (place.X - first.X) * scale), (float)(start.Y + (place.Y - first.Y) * scale));
    }

    private Vector2 Point(ChartPoint share) => new Vector2((float)share.X, (float)share.Y) * Size;
}

/// <summary>A part of the map that is drawn on its own.</summary>
public partial class MapLayer : Control
{
    internal Action<Control> Paint { get; init; } = null!;

    public MapLayer() => (MouseFilter, AnchorRight, AnchorBottom) = (MouseFilterEnum.Ignore, 1, 1);

    public override void _Draw() => Paint(this);
}

/// <summary>A port's sign beside its nation in the legend. Each government has its own letter and colour, and one of three shapes.</summary>
public partial class PortSign : Control
{
    private static readonly Color[] Fills = [new("8ccbff"), new("f4c76f"), new("f5a3b5")];
    /// <summary>A smaller sign has no room for a letter.</summary>
    private const int LeastForLetter = 9;
    private StationMark station = null!;
    private int? nation;

    public PortSign() => (CustomMinimumSize, MouseFilter) = (new(22, 22), MouseFilterEnum.Ignore);

    internal PortSign Of(StationMark mark, int? ofNation)
    {
        (station, nation) = (mark, ofNation);
        QueueRedraw();
        return this;
    }

    internal void Take(PortSign wanted) => Of(wanted.station, wanted.nation);

    public override void _Draw() => Mark(this, Size / 2, LeastForLetter, station, nation);

    /// <param name="nation">On a world, whose colour it has. Null on the sample's drawing.</param>
    internal static void Mark(Control on, Vector2 at, float size, StationMark station, int? nation)
    {
        var index = nation ?? station.Mark - 'A';
        Shape(on, at, size, index, nation is null && index < Fills.Length ? Fills[index] : Globe.ColorOf(index), station.IsYours ? Look.Light : Look.Shore);
        if (size >= LeastForLetter) on.DrawString(on.GetThemeDefaultFont(), at + new Vector2(-size, 5), station.Mark.ToString(), HorizontalAlignment.Center, 2 * size, Look.Small, Look.Shore);
    }

    /// <summary>A circle, a square or a diamond with an edge.</summary>
    internal static void Shape(Control on, Vector2 at, float size, int index, Color fill, Color edge)
    {
        foreach (var (half, color) in new[] { (size, edge), (size - 1.5f, fill) })
        {
            if (index % 3 == 0) on.DrawCircle(at, half, color, antialiased: true);
            else if (index % 3 == 1) on.DrawRect(new(at - new Vector2(half, half) * 0.9f, new Vector2(half, half) * 1.8f), color);
            else on.DrawColoredPolygon([at + new Vector2(0, -half * 1.25f), at + new Vector2(half * 1.25f, 0), at + new Vector2(0, half * 1.25f), at + new Vector2(-half * 1.25f, 0)], color);
        }
    }
}

/// <summary>A piece of the convoy's route for the legend.</summary>
public partial class RouteSign : Control
{
    public RouteSign() => (CustomMinimumSize, MouseFilter) = (new(28, 0), MouseFilterEnum.Ignore);

    public override void _Draw()
    {
        foreach (var side in new[] { -3, 3 }) DrawLine(new(0, Size.Y / 2 + side), new(Size.X, Size.Y / 2 + side), Look.Amber, 2, true);
    }
}
