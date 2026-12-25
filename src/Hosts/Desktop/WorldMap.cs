using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>What the world map keeps while the screen around it is built anew: the drawing, the view and what is selected.</summary>
internal sealed class Globe
{
    private const float Closest = 160;
    private static readonly Color Ground = new("5b6b52");
    public WorldChart Chart { get; }
    /// <summary>All land and inland water in one drawing, in the order of the file. Only its place and size change.</summary>
    public ArrayMesh Land { get; }
    public ChartPoint Center { get; private set; }
    /// <summary>Pixels for a degree. 0 until the size of the map is known.</summary>
    public float Scale { get; private set; }
    public Vector2 Size { get; private set; }
    public ChartStation? Station { get; private set; }
    public ChartZone? Zone { get; private set; }

    public Globe(WorldChart chart)
    {
        Chart = chart;
        Center = new(chart.West + WorldChart.Turn / 2, chart.Height / 2);
        var (points, colors) = (new List<Vector2>(), new List<Color>());
        Vector2[] nothing = [];
        for (var index = 0; index < chart.Land.Count; index++)
        {
            Vector2[] outline = [.. chart.Land[index].Outline.Select(x => new Vector2((float)x.X, (float)x.Y))];
            var corners = Triangles(outline);
            // A coast drawn by hand can cross itself. The engine cuts it into parts that do not.
            if (corners.Count == 0) corners = [.. Geometry2D.MergePolygons(outline, nothing).SelectMany(Triangles)];
            if (corners.Count == 0) throw new InvalidDataException($"WORLD_LAND Land {index + 1} cannot be drawn. Its outline holds no area.");
            points.AddRange(corners);
            colors.AddRange(corners.Select(_ => chart.Land[index].IsLand ? Ground : Look.Water));
        }
        Land = new();
        if (points.Count == 0) return;
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Mesh.ArrayType.Max);
        arrays[(int)Mesh.ArrayType.Vertex] = points.ToArray();
        arrays[(int)Mesh.ArrayType.Color] = colors.ToArray();
        Land.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arrays, flags: Mesh.ArrayFormat.FlagUse2DVertices);
    }

    /// <summary>Without triangles that have no area.</summary>
    private static List<Vector2> Triangles(Vector2[] outline) => [.. Geometry2D.TriangulatePolygon(outline).Select(corner => outline[corner]).Chunk(3)
        .Where(x => Math.Abs((x[1] - x[0]).Cross(x[2] - x[0])) > 1e-6f).SelectMany(x => x)];

    /// <summary>A colour for each nation, as far apart as their number allows.</summary>
    public static Color ColorOf(int nation) => Color.FromHsv((0.55f + nation * 0.381966f) % 1, nation % 3 == 1 ? 0.75f : 0.45f, nation % 2 == 0 ? 1 : 0.85f);

    public static Color ColorOf(ChartStation station) => ColorOf(station.Nation);

    public void Fit(Vector2 size)
    {
        // Who saw the whole world still does. Everyone else keeps the size of things.
        var isWhole = Scale <= Size.X / WorldChart.Turn;
        Size = size;
        Place(Center, isWhole ? 0 : Scale);
    }

    public void ShowAll() => Place(new(Chart.West + WorldChart.Turn / 2, Chart.Height / 2), 0);

    /// <summary>Bring a place to the middle, near enough to tell its surroundings apart.</summary>
    public void GoTo(ChartPoint at, float least = 24) => Place(at, Math.Max(Scale, least));

    public void Pan(Vector2 pixels) => Place(new(Center.X - pixels.X / Scale, Center.Y - pixels.Y / Scale), Scale);

    /// <summary>The place under the pointer stays under it.</summary>
    public void Zoom(float factor, Vector2 pointer)
    {
        var held = At(pointer);
        Scale = Limit(Scale * factor);
        var now = At(pointer);
        Place(new(Center.X + held.X - now.X, Center.Y + held.Y - now.Y), Scale);
    }

    public ChartPoint At(Vector2 pixel) => new(Center.X + (pixel.X - Size.X / 2) / Scale, Center.Y + (pixel.Y - Size.Y / 2) / Scale);

    /// <summary>Where a place is on the screen, at its turn nearest to the middle.</summary>
    public Vector2 On(ChartPoint place)
    {
        var x = place.X - WorldChart.Turn * Math.Round((place.X - Center.X) / WorldChart.Turn);
        return Pixel(place with { X = x });
    }

    public Vector2 Pixel(ChartPoint place) => new((float)((place.X - Center.X) * Scale) + Size.X / 2, (float)((place.Y - Center.Y) * Scale) + Size.Y / 2);

    public void Select(ChartStation? station, ChartZone? zone) => (Station, Zone) = (station, zone);

    /// <summary>The station after the selected one, in the order of the file.</summary>
    public void Next()
    {
        var index = Station is null ? 0 : (Chart.Stations.ToList().IndexOf(Station) + 1) % Chart.Stations.Count;
        Select(Chart.Stations[index], null);
        GoTo(Chart.Stations[index].Point, 8);
    }

    /// <summary>Farther out than one turn of the globe there is nothing new.</summary>
    private float Limit(float scale) => Math.Clamp(scale, Size.X / WorldChart.Turn, Closest);

    private void Place(ChartPoint center, float scale)
    {
        Scale = Limit(scale);
        if (Scale == 0)
        {
            Center = center;
            return;
        }
        // No farther than the upper and lower edge, or in the middle if all of it fits.
        var half = Size.Y / 2 / Scale;
        var y = 2 * half >= Chart.Height ? Chart.Height / 2 : Math.Clamp(center.Y, half, Chart.Height - half);
        Center = new(((center.X % WorldChart.Turn) + WorldChart.Turn) % WorldChart.Turn, y);
    }
}

/// <summary>The convoy on the world map, by what the leader was told.</summary>
internal sealed record ConvoyPin(string Text, IReadOnlyList<ChartPoint> Way, ChartPoint At);

/// <summary>What was drawn last, by kind, so that a check can tell an empty map from a full one. It says nothing about pixels.</summary>
/// <param name="Number">Of the drawing, from 1.</param>
/// <param name="Stations">The colour each was drawn in.</param>
/// <param name="Convoy">Where its mark was drawn.</param>
internal sealed record Drawing(int Number)
{
    public int LandCorners, ChosenZones, Ways;
    /// <summary>Those with a line in sight, each once, whatever the number of turns it is seen in.</summary>
    public HashSet<string> Zones { get; } = [];
    public HashSet<IReadOnlyList<ChartPoint>> Routes { get; } = [];
    public Dictionary<string, Color> Stations { get; } = [];
    public string? ChosenStation;
    public Vector2? Convoy;
    public HashSet<string> Names { get; } = [];
}

/// <summary>Draws the world and turns the pointer and the keys into a view and a selection.</summary>
public partial class WorldMap : Control
{
    private const float Reach = 16, StillClick = 5, Step = 60, Notch = 1.25f;
    private Vector2? pressed;
    private bool isDragging;

    internal Globe Globe { get; set; } = null!;
    internal ConvoyPin? Convoy { get; set; }
    internal Action Changed { get; set; } = null!;
    internal Action? OpenConvoy { get; set; }
    internal Drawing Drawn { get; private set; } = new(0);

    public WorldMap() => (FocusMode, ClipContents, MouseDefaultCursorShape) = (FocusModeEnum.All, true, CursorShape.Drag);

    internal void Take(WorldMap wanted)
    {
        (Globe, Convoy, Changed, OpenConvoy) = (wanted.Globe, wanted.Convoy, wanted.Changed, wanted.OpenConvoy);
        QueueRedraw();
    }

    public override void _Notification(int what)
    {
        if (what is not ((int)NotificationResized or (int)NotificationEnterTree) || Size.X < 1 || Globe is null) return;
        if (Size != Globe.Size) Globe.Fit(Size);
    }

    public override void _GuiInput(InputEvent input)
    {
        switch (input)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } press:
                (pressed, isDragging) = (press.Position, false);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } release:
                if (pressed is not null && !isDragging) Pick(release.Position);
                pressed = null;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelUp, Pressed: true } wheel:
                Globe.Zoom(Notch, wheel.Position);
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.WheelDown, Pressed: true } wheel:
                Globe.Zoom(1 / Notch, wheel.Position);
                break;
            case InputEventMagnifyGesture pinch when pinch.Factor > 0:
                Globe.Zoom(pinch.Factor, pinch.Position);
                break;
            case InputEventPanGesture swipe:
                Globe.Pan(-swipe.Delta * 10);
                break;
            case InputEventMouseMotion move when pressed is { } from && move.ButtonMask.HasFlag(MouseButtonMask.Left):
                if (!isDragging && move.Position.DistanceTo(from) < StillClick) return;
                // The first step makes up for what was held back.
                Globe.Pan(isDragging ? move.Relative : move.Position - from);
                isDragging = true;
                break;
            case InputEventKey { Pressed: true } key when !key.IsCommandOrControlPressed() && !key.AltPressed && Move(key):
                break;
            default:
                return;
        }
        AcceptEvent();
        QueueRedraw();
    }

    private bool Move(InputEventKey key)
    {
        switch (key.Keycode)
        {
            case Key.Left: Globe.Pan(new(Step, 0)); return true;
            case Key.Right: Globe.Pan(new(-Step, 0)); return true;
            case Key.Up: Globe.Pan(new(0, Step)); return true;
            case Key.Down: Globe.Pan(new(0, -Step)); return true;
        }
        // By the sign, because its key lies elsewhere on other keyboards.
        if (key.Unicode is '+' or '=') Globe.Zoom(Notch, Size / 2);
        else if (key.Unicode is '-') Globe.Zoom(1 / Notch, Size / 2);
        else return false;
        return true;
    }

    /// <summary>A station, else the convoy, else the zone whose water it is, else nothing.</summary>
    private void Pick(Vector2 at)
    {
        var place = Globe.At(at);
        var station = Globe.Chart.StationNear(place, Reach / Globe.Scale);
        if (station is null && Convoy is not null && OpenConvoy is not null && Globe.On(Convoy.At).DistanceTo(at) <= Reach)
        {
            OpenConvoy();
            return;
        }
        Globe.Select(station, station is null ? Globe.Chart.ZoneAt(place) : null);
        Changed();
    }

    public override void _Draw()
    {
        if (Globe.Scale == 0) Globe.Fit(Size);
        var chart = Globe.Chart;
        Drawn = new(Drawn.Number + 1);
        DrawRect(new(Vector2.Zero, Size), Look.Water);
        var middle = (int)Math.Floor(Globe.Center.X / WorldChart.Turn);
        // Outlines may lie more than a turn away from where they are seen.
        for (var turn = middle - 2; turn <= middle + 2; turn++)
        {
            DrawSetTransform(Globe.Pixel(new(turn * WorldChart.Turn, 0)), 0, new Vector2(Globe.Scale, Globe.Scale));
            if (Globe.Land.GetSurfaceCount() > 0)
            {
                DrawMesh(Globe.Land, null);
                Drawn.LandCorners = Globe.Land.SurfaceGetArrayLen(0);
            }
            DrawSetTransform(Vector2.Zero);
            foreach (var zone in chart.Zones) if (Line([.. zone.Outline, zone.Outline[0]], turn, new(Look.Haze, 0.3f), 1)) Drawn.Zones.Add(zone.Id);
            foreach (var route in chart.Routes) if (Line(route, turn, new(Look.Haze, 0.6f), 1.5f)) Drawn.Routes.Add(route);
            if (Globe.Zone is { } chosen && Line([.. chosen.Outline, chosen.Outline[0]], turn, Look.Light, 3)) Drawn.ChosenZones++;
            if (Convoy is not null && Line(Convoy.Way, turn, Look.Amber, 2)) Drawn.Ways++;
        }
        // What lies beyond the edges of the view is not part of the map.
        var (top, bottom) = (Globe.Pixel(new(0, 0)).Y, Globe.Pixel(new(0, chart.Height)).Y);
        if (top > 0) DrawRect(new(0, 0, Size.X, top), Look.Shore);
        if (bottom < Size.Y) DrawRect(new(0, bottom, Size.X, Size.Y - bottom), Look.Shore);

        var taken = new List<Rect2>();
        foreach (var station in chart.Stations)
        {
            var at = Globe.On(station.Point);
            taken.Add(new(at - new Vector2(8, 8), new(16, 16)));
            if (station == Globe.Station)
            {
                DrawCircle(at, 11, Look.Light, antialiased: true);
                Drawn.ChosenStation = station.Id;
            }
            DrawCircle(at, 7, Look.Shore, antialiased: true);
            var color = Globe.ColorOf(station);
            DrawCircle(at, 5.5f, color, antialiased: true);
            Drawn.Stations[station.Id] = color;
        }
        if (Convoy is not null)
        {
            var at = Globe.On(Convoy.At);
            foreach (var (size, color) in new[] { (10, Look.Shore), (8, Look.Amber) })
                DrawColoredPolygon([at + new Vector2(0, -size), at + new Vector2(size, 0), at + new Vector2(0, size), at + new Vector2(-size, 0)], color);
            Drawn.Convoy = at;
            Label(Convoy.Text, at, Look.Amber, taken, always: true);
        }
        if (Globe.Station is { } picked) Label(picked.Name, Globe.On(picked.Point), Look.Light, taken, always: true);
        // Names give way when they would lie over something: stations first, then zones.
        foreach (var station in chart.Stations) if (station != Globe.Station) Label(station.Name, Globe.On(station.Point), Look.Light, taken);
        foreach (var zone in chart.Zones) Label(zone.Name, Globe.On(zone.Anchor), Look.Haze, taken, isCentered: true);
        if (HasFocus()) DrawRect(new(new Vector2(1, 1), Size - new Vector2(2, 2)), Look.Amber, false, 2);
    }

    /// <returns>Whether any of it is in sight.</returns>
    private bool Line(IReadOnlyList<ChartPoint> points, int turn, Color color, float width)
    {
        Vector2[] line = [.. points.Select(x => Globe.Pixel(x.Turned(turn)))];
        DrawPolyline(line, color, width, true);
        var area = line.Aggregate(new Rect2(line[0], Vector2.Zero), (all, point) => all.Expand(point));
        return color.A > 0.1f && area.Intersects(new(Vector2.Zero, Size), includeBorders: true);
    }

    private void Label(string text, Vector2 at, Color color, List<Rect2> taken, bool always = false, bool isCentered = false)
    {
        var font = GetThemeDefaultFont();
        var size = font.GetStringSize(text, fontSize: Look.Small);
        // Right of the mark, else left of it, below or above.
        Vector2[] places = isCentered ? [-size / 2] : [new(12, -size.Y / 2), new(-12 - size.X, -size.Y / 2), new(-size.X / 2, 10), new(-size.X / 2, -10 - size.Y)];
        var free = places.Select(x => new Rect2(at + x, size)).Where(area => !taken.Any(x => x.Intersects(area))).ToList();
        if (free.Count == 0 && !always) return;
        var area = free.Count > 0 ? free[0] : new(at + places[0], size);
        taken.Add(area);
        var start = area.Position + new Vector2(0, font.GetAscent(Look.Small));
        DrawStringOutline(font, start, text, fontSize: Look.Small, size: 4, modulate: Look.Shore);
        DrawString(font, start, text, fontSize: Look.Small, modulate: color);
        Drawn.Names.Add(text);
    }
}

/// <summary>A nation's colour in the legend.</summary>
public partial class NationSign : Control
{
    public int Nation { get; set; }
    public NationSign() => (CustomMinimumSize, MouseFilter) = (new(18, 18), MouseFilterEnum.Ignore);
    public override void _Draw() => DrawCircle(Size / 2, 6, Globe.ColorOf(Nation), antialiased: true);
}
