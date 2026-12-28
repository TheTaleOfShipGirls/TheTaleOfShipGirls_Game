using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>Draws routes, station signs and distances. Names and the convoy are buttons on top of it.</summary>
public partial class Sea : MapHand
{
    private static readonly Color[] Fills = [new("8ccbff"), new("f4c76f"), new("f5a3b5")];

    public MapScreen Map { get; private set; } = null!;

    /// <summary>Where the ports lie.</summary>
    public PortMap Ports { get; private set; } = null!;

    /// <summary>On a world, what found room. Null on the sample's drawing.</summary>
    public MapNames? Names { get; private set; }

    /// <summary>Takes what the player wants to look at.</summary>
    public Action<MapLook?>? Turn { get; private set; }

    /// <summary>Opens the port whose sign was pressed.</summary>
    public Action<StationMark>? Open { get; private set; }

    /// <summary>For the notes and the legend, at the lower edge.</summary>
    public const int NotesHeight = 82;

    /// <summary>Between which points the last drawing marked a convoy.</summary>
    public List<(Vector2 From, Vector2 To)> Marked { get; } = [];

    /// <summary>Stands for the map that is shown already, which stays as it is.</summary>
    public bool IsAsShown { get; init; }

    public Sea() => (MouseFilter, ClipContents) = (MouseFilterEnum.Pass, true);

    public void Show(MapScreen map, PortMap ports, MapNames? names, Action<MapLook?>? turn, Action<StationMark>? open)
    {
        (Map, Ports, Names, Turn, Open) = (map, ports, names, turn, open);
        FocusMode = IsStill ? FocusModeEnum.None : FocusModeEnum.All;
        MouseDefaultCursorShape = ports.Look is null ? CursorShape.Arrow : CursorShape.Drag;
        QueueRedraw();
    }

    protected override bool IsStill => Turn is null;

    protected override void Zoom(float factor, Vector2 pointer) => Turn!(Ports.Zoomed(factor, pointer.X, pointer.Y));

    protected override void Pan(Vector2 pixels) => Turn!(Ports.Moved(pixels.X, pixels.Y));

    /// <summary>By what is drawn, because signs can lie on each other.</summary>
    protected override void Pick(Vector2 at)
    {
        if (Names?.SignAt(at.X, at.Y) is { } port) Open!(port);
    }

    public override void _Draw()
    {
        Marked.Clear();
        DrawRect(new(Vector2.Zero, Size), Look.Water);
        foreach (var route in Map.Routes)
        {
            var pieces = Ports.Way(route.From, route.To);
            foreach (var line in pieces) DrawRoute([.. line.Select(Point)], route.HasConvoy);
            if (Ports.IsOnWorld || pieces.Count == 0) continue;
            var (from, to) = (Point(pieces[0][0]), Point(pieces[0][^1]));
            DrawString(GetThemeDefaultFont(), from.Lerp(to, from.X == to.X ? 0.5f : 0.05f) + new Vector2(8, -8), $"{route.Miles} nmi", fontSize: Look.Small, modulate: Look.Light);
        }
        if (Names is not null)
        {
            foreach (var (x, y, text) in Names.Miles) DrawString(GetThemeDefaultFont(), new((float)x, (float)y), text, fontSize: Look.Small, modulate: Look.Light);
            // A sign that cannot be pressed would mislead. Below lie the notes and the legend, and no route may run through them.
            foreach (var port in Names.Signs) Sign(Point(Ports.Ports[port.Station.Id]), port.Station.Mark);
            if (Map.Convoy is { IsAtSea: true } && Names.Convoy is not null) DrawCircle(Point(Ports.Convoy!.Value), 6, Look.Amber, antialiased: true);
            if (Ports.Look is not null) DrawRect(new(0, Size.Y - NotesHeight, Size.X, NotesHeight), Look.Water);
            if (HasFocus()) DrawRect(new(new Vector2(1, 1), Size - new Vector2(2, 2)), Look.Amber, false, 2);
            return;
        }
        // The leader's own signs lie on top.
        foreach (var station in Map.Stations.OrderBy(x => x.IsYours)) if (Ports.Ports.TryGetValue(station.Id, out var at)) Sign(Point(at), station.Mark);
    }

    private void DrawRoute(Vector2[] line, bool hasConvoy)
    {
        if (hasConvoy) Marked.Add((line[0], line[^1]));
        foreach (var (from, to) in line.Zip(line.Skip(1)))
        {
            var side = (to - from).Orthogonal().Normalized() * 3;
            if (hasConvoy)
            {
                // A double line, so that it differs by more than its colour.
                DrawLine(from + side, to + side, Look.Amber, 2, true);
                DrawLine(from - side, to - side, Look.Amber, 2, true);
            }
            else
                DrawLine(from, to, Look.Haze, 2, true);
        }
    }

    /// <summary>Each government has its own letter and colour, and the first three a shape of their own.</summary>
    private void Sign(Vector2 at, char mark)
    {
        const int size = MapNames.Radius;
        var index = mark - 'A';
        var fill = index < Fills.Length ? Fills[index] : Globe.ColorOf(index);
        if (index % 3 == 0) DrawCircle(at, size, fill, antialiased: true);
        else if (index % 3 == 1) DrawRect(new(at - new Vector2(size - 1, size - 1), new(2 * size - 2, 2 * size - 2)), fill);
        else DrawColoredPolygon([at + new Vector2(0, -size - 4), at + new Vector2(size + 4, 0), at + new Vector2(0, size + 4), at + new Vector2(-size - 4, 0)], fill);
        DrawString(GetThemeDefaultFont(), at + new Vector2(-size, 6), mark.ToString(), HorizontalAlignment.Center, 2 * size, Look.Body, Look.Shore);
    }

    private Vector2 Point(ChartPoint share) => new Vector2((float)share.X, (float)share.Y) * Size;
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
