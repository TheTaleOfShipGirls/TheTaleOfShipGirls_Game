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
    /// <summary>The part of a world that no column covers.</summary>
    public Rect2 Free { get; init; }
    /// <summary>The port whose page is open.</summary>
    public string? Chosen { get; init; }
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
    private const int CargoReach = 10;
    private readonly Ground ground;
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
        (MouseFilter, ClipContents) = (MouseFilterEnum.Pass, true);
        (ground, cargo, signs) = (new Ground().Keyed("map-ground"), new MapLayer { Paint = DrawCargo }.Keyed("map-cargo"), new MapLayer { Paint = DrawSigns }.Keyed("map-signs"));
        this.With(ground, cargo, signs);
    }

    internal void Show(SeaView view)
    {
        var old = View;
        if (old?.Ports.World != view.Ports.World) tracks.Clear();
        View = view;
        cargo.QueueRedraw();
        // Of a new day only the cargo may be new. The names are the same object then.
        if (view.Names is not null && old?.Names == view.Names && old.Ports == view.Ports && old.Zone == view.Zone && old.Chosen == view.Chosen && old.Colours == view.Colours) return;
        var corner = Ports.IsOnWorld ? Ports.At(0, 0) : default;
        ground.Show(view.Colours, new((float)(-corner.X * Ports.Scale), (float)(-corner.Y * Ports.Scale)), (float)Ports.Scale, Ports.Step, Convoy.BarHeight);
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

    /// <summary>Of land and sea alone. A port and the days of cargo have buttons.</summary>
    protected override void Ask()
    {
        if (Ports.IsOnWorld) View.Press!(Ports.At(Middle.X, Middle.Y));
    }

    /// <summary>Of what is not covered, because the cross would not be seen under a panel.</summary>
    protected override Vector2 Middle => View.Free.GetCenter();

    /// <summary>By what is drawn, because signs can lie on each other: a port, else a cargo, else the land or the sea.</summary>
    protected override void Pick(Vector2 at)
    {
        var port = Names?.PortAt(at.X, at.Y);
        // Just beside a port, a cargo that lies nearer was meant.
        if (Map.Cargo.Where(x => Drawn.Cargo.ContainsKey(x.Id)).MinBy(x => Drawn.Cargo[x.Id].DistanceTo(at)) is { } near && Drawn.Cargo[near.Id].DistanceTo(at) is var far && far <= CargoReach && far < (port?.Far ?? CargoReach + 1)) View.Open!(near.Link);
        else if (port is { Station: var station }) View.Open!(new(Place.Station, station.Id, station.Name));
        else if (Ports.IsOnWorld) View.Press!(Ports.At(at.X, at.Y));
    }

    public override void _Draw()
    {
        Drawn = new(Drawn.Number + 1, [], Drawn.Cargo) { LandCorners = ground.LandCorners };
        ground.DrawEdges(this);
        foreach (var line in View.Zone is { } zone ? Ports.Outlines(zone.Outline) : []) DrawPolyline([.. line.Select(x => new Vector2((float)x.X, (float)x.Y))], Look.Mine, 1.5f, true);
        // From afar the net of all routes would hide the sea.
        var hasOwn = Map.Routes.Any(x => x.HasShipments);
        foreach (var route in Map.Routes)
        {
            var isChosen = View.Chosen is { } chosen && (route.From == chosen || route.To == chosen);
            if (Ports.Step == MapStep.World && hasOwn && !route.HasShipments && !route.HasConvoy && !isChosen) continue;
            var pieces = Ports.Way(route.From, route.To);
            foreach (var line in pieces) DrawRoute([.. line.Select(Point)], route, isChosen);
            if (Ports.IsOnWorld || pieces.Count == 0) continue;
            var (from, to) = (Point(pieces[0][0]), Point(pieces[0][^1]));
            DrawString(GetThemeDefaultFont(), from.Lerp(to, from.X == to.X ? 0.5f : 0.05f) + new Vector2(8, -8), $"{route.Miles} nmi", fontSize: Look.Small, modulate: Look.Ink);
        }
    }

    /// <summary>From afar a dot for each cargo, and from near a small ship with its bow where it goes.</summary>
    private void DrawCargo(Control layer)
    {
        Drawn.Cargo.Clear();
        if (Ports.World is not { } world) return;
        var (half, beam) = Ports.Step switch { MapStep.World => (1.5f, 1.5f), MapStep.Region => (4.5f, 2f), _ => (6.5f, 2.75f) };
        foreach (var item in Map.Cargo)
        {
            if (!tracks.TryGetValue(item.Way, out var track)) tracks[item.Way] = track = world.Track(item.Way);
            if (track is null || Ports.On(track, item.Way[0], item.Share(View.Now)) is not { } on) continue;
            var (at, ahead) = (new Vector2((float)on.At.X, (float)on.At.Y), new Vector2((float)on.Ahead.X, (float)on.Ahead.Y));
            var bow = at == ahead ? Vector2.Right : at.DirectionTo(ahead);
            // Each keeps to its right, so that two that meet on a route are both seen.
            at -= bow.Orthogonal() * (beam + 1);
            if (at.X < -half || at.Y < -half || at.X > Size.X + half || at.Y > Size.Y + half) continue;
            Drawn.Cargo[item.Id] = at;
            if (Ports.Step == MapStep.World)
            {
                layer.DrawCircle(at, half, Look.Coast);
                continue;
            }
            foreach (var (more, color) in new[] { (1f, Look.Paper), (0f, Look.Coast) })
            {
                var (fore, aside) = (bow * (half + more), bow.Orthogonal() * (beam + more));
                layer.DrawColoredPolygon([at + fore, at + fore * 0.4f + aside, at - fore * 0.8f + aside, at - fore, at - fore * 0.8f - aside, at + fore * 0.4f - aside], color);
            }
        }
    }

    /// <summary>How much of its ink a nation's name has. A large one can be fainter and is still read.</summary>
    internal static float Faint(int size) => size >= 20 ? 0.65f : 0.9f;

    private void DrawSigns(Control layer)
    {
        // The leader's own signs lie on top.
        if (Names is null)
        {
            foreach (var station in Map.Stations.OrderBy(x => x.IsYours)) if (Ports.Ports.TryGetValue(station.Id, out var at)) Sign(Point(at), station);
            return;
        }
        foreach (var (x, y, text) in Names.Miles) Write(new(text, Look.OnRail), new((float)x, (float)y - 14), Look.Faded);
        foreach (var (name, box) in Names.Nations) Write(name, new((float)box.X, (float)box.Y), new(Look.Ink, Faint(name.Size)));
        foreach (var station in Names.Signs) Sign(Point(Ports.Ports[station.Id]), station);
        foreach (var port in Names.Ports.Where(x => x.Text != "")) Write(new(port.Text, port.Size), new((float)port.Box.X, (float)port.Box.Y), port.Station.IsYours ? Look.Ink : Look.Faded);
        if (Map.Convoy is { IsAtSea: true } && Names.Convoy is not null)
        {
            layer.DrawCircle(Point(Ports.Convoy!.Value), 6, Look.Paper, antialiased: true);
            layer.DrawCircle(Point(Ports.Convoy!.Value), 4.5f, Look.Mine, antialiased: true);
        }
        if (HasFocus())
        {
            layer.DrawRect(View.Free, Look.Mine, false, 2);
            DrawCross(layer);
        }

        void Sign(Vector2 at, StationMark station)
        {
            var half = (float)Ports.RadiusOf(station);
            if (station.Id == View.Chosen) layer.DrawArc(at, half + 4, 0, Mathf.Tau, 32, Look.Mine, 2, true);
            if (Ports.IsOnWorld) PortSign.Dot(layer, at, half, station.IsYours, station.HasYard);
            else PortSign.Mark(layer, at, half, station);
        }

        void Write(MapText text, Vector2 at, Color color)
        {
            var font = FontOf(GetThemeDefaultFont(), text);
            foreach (var line in text.Text.Split('\n'))
            {
                var start = at + new Vector2(Edge, font.GetAscent(text.Size));
                // A nation's name is large and lies on one colour.
                if (!text.IsNation) layer.DrawStringOutline(font, start, line, fontSize: text.Size, size: 2 * Edge, modulate: Look.Halo);
                layer.DrawString(font, start, line, fontSize: text.Size, modulate: color);
                at.Y += font.GetHeight(text.Size);
            }
        }
    }

    /// <summary>Of the letters of a name, so that it can be read on any land.</summary>
    private const int Edge = 2;

    /// <summary>The room of a text on the map itself.</summary>
    internal static (double Width, double Height) Takes(Font plain, MapText text)
    {
        var (font, lines) = (FontOf(plain, text), text.Text.Split('\n'));
        return (Math.Ceiling(lines.Max(x => font.GetStringSize(x, fontSize: text.Size).X)) + 2 * Edge, lines.Length * font.GetHeight(text.Size));
    }

    private static readonly Dictionary<int, Font> spaced = [];

    /// <summary>A nation's name has room between its letters, as on a chart.</summary>
    private static Font FontOf(Font plain, MapText text)
    {
        if (!text.IsNation) return plain;
        return spaced.TryGetValue(text.Size, out var known) ? known : spaced[text.Size] = new FontVariation { BaseFont = plain, SpacingGlyph = Mathf.RoundToInt(text.Size * 0.2f) };
    }

    public override void _Notification(int what)
    {
        if (what is (int)NotificationFocusEnter or (int)NotificationFocusExit) signs.QueueRedraw();
    }

    private void DrawRoute(Vector2[] line, RouteMark route, bool isChosen)
    {
        if (route.HasConvoy) Drawn.Marked.Add((line[0], line[^1]));
        foreach (var (from, to) in line.Zip(line.Skip(1)))
        {
            var side = (to - from).Orthogonal().Normalized() * 3;
            if (route.HasConvoy)
            {
                // A double line, so that it differs by more than its colour.
                DrawLine(from + side, to + side, Look.Mine, 2, true);
                DrawLine(from - side, to - side, Look.Mine, 2, true);
            }
            else if (!Ports.IsOnWorld) DrawLine(from, to, Look.Haze, 2, true);
            else if (isChosen) DrawLine(from, to, new(Look.Mine, 0.8f), 1.6f, true);
            // The net of the other routes is only a hint.
            else DrawLine(from, to, new(Look.Coast, route.HasShipments ? 0.6f : 0.25f), 1, true);
        }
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

/// <summary>A port's sign. In the sample's legend each government has its own letter and colour, and one of three shapes.</summary>
public partial class PortSign : Control
{
    private static readonly Color[] Fills = [new("8ccbff"), new("f4c76f"), new("f5a3b5")];
    private const float Lettered = 9;
    private StationMark station = null!;

    public PortSign() => (CustomMinimumSize, MouseFilter) = (new(22, 22), MouseFilterEnum.Ignore);

    internal PortSign Of(StationMark mark)
    {
        station = mark;
        QueueRedraw();
        return this;
    }

    internal void Take(PortSign wanted) => Of(wanted.station);

    public override void _Draw() => Mark(this, Size / 2, Lettered, station);

    /// <summary>On a world: hers has a thick ring, hers with a yard is filled, and another's has a thin dark ring. So they differ without their colour.</summary>
    internal static void Dot(Control on, Vector2 at, float half, bool isYours, bool hasYard)
    {
        var (edge, fill, width) = isYours ? hasYard ? (Look.Paper, Look.Mine, 1f) : (Look.Mine, Look.Paper, 2f) : (Look.Coast, Look.Paper, 1f);
        on.DrawCircle(at, half, edge, antialiased: true);
        on.DrawCircle(at, half - width, fill, antialiased: true);
    }

    /// <summary>On the sample's drawing: a circle, a square or a diamond with an edge and a letter.</summary>
    internal static void Mark(Control on, Vector2 at, float size, StationMark station)
    {
        var index = station.Mark - 'A';
        foreach (var (half, color) in new[] { (size, station.IsYours ? Look.Mine : Look.Coast), (size - (station.IsYours ? 2.5f : 1.5f), index < Fills.Length ? Fills[index] : Look.Paper) })
        {
            if (index % 3 == 0) on.DrawCircle(at, half, color, antialiased: true);
            else if (index % 3 == 1) on.DrawRect(new(at - new Vector2(half, half) * 0.9f, new Vector2(half, half) * 1.8f), color);
            else on.DrawColoredPolygon([at + new Vector2(0, -half * 1.25f), at + new Vector2(half * 1.25f, 0), at + new Vector2(0, half * 1.25f), at + new Vector2(-half * 1.25f, 0)], color);
        }
        on.DrawString(on.GetThemeDefaultFont(), at + new Vector2(-size, 5), station.Mark.ToString(), HorizontalAlignment.Center, 2 * size, Look.Small, Look.Ink);
    }
}

/// <summary>A piece of the convoy's route for the legend.</summary>
public partial class RouteSign : Control
{
    public RouteSign() => (CustomMinimumSize, MouseFilter) = (new(28, 0), MouseFilterEnum.Ignore);

    public override void _Draw()
    {
        foreach (var side in new[] { -3, 3 }) DrawLine(new(0, Size.Y / 2 + side), new(Size.X, Size.Y / 2 + side), Look.Mine, 2, true);
    }
}
