using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>
/// The colours of land and sea, made once when a world is loaded. The land is painted from a small picture of its
/// holders that lies over the whole map, so its coast stays sharp and a redraw costs the same as without colours.
/// Each shape is there at every turn of the globe that a view can show, so what lies over what is settled here.
/// </summary>
internal sealed class WorldColours
{
    /// <summary>Points of the picture for one degree. East and west a border is exact, north and south within an eighth of a degree.</summary>
    private const int Fine = 4;
    private const int MostTurns = 3;
    /// <summary>A view shows at most one turn, and its middle lies between 0 and 360 degrees.</summary>
    private const int FromX = -WorldChart.Turn / 2, ToX = WorldChart.Turn * 3 / 2;
    public static readonly Color Ground = new("5b6b52");
    private static readonly Color CoastLine = new(Look.Haze, 0.45f);
    private static readonly Vector2[] Nothing = [];
    private readonly WorldChart chart;
    private readonly int rows;

    /// <summary>Land and inland water, in the order of the file.</summary>
    public ArrayMesh Land { get; }
    /// <summary>The zones, each in its colour. It lies under the land.</summary>
    public ArrayMesh Sea { get; }
    /// <summary>Every coast as a thin line.</summary>
    public ArrayMesh Coast { get; }
    public Texture2D Holders { get; }

    public WorldColours(WorldChart chart)
    {
        this.chart = chart;
        rows = Math.Max(1, (int)Math.Ceiling(chart.Height * Fine));
        Holders = ImageTexture.CreateFromImage(Paint());
        List<(Vector2[] Outline, Color Color)> zones = [.. chart.Zones.Select(x => (Points(x.Outline), OfZone(x)))];
        // Where two zones overlap the first one counts, so it is painted last.
        zones.Reverse();
        var (sea, land, coast) = (new Shapes(), new Shapes(), new Shapes(Godot.Mesh.PrimitiveType.Lines));
        foreach (var (outline, color) in zones) sea.Add(Triangles(outline), color, White);
        for (var index = 0; index < chart.Land.Count; index++)
        {
            var outline = Points(chart.Land[index].Outline);
            var corners = Triangles(outline);
            coast.Add([.. outline.Zip(outline.Skip(1).Append(outline[0])).SelectMany(x => new[] { x.First, x.Second })], CoastLine, White);
            if (corners.Count == 0) throw new InvalidDataException($"WORLD_LAND Land {index + 1} cannot be drawn. Its outline holds no area.");
            if (chart.Land[index].IsLand)
            {
                land.Add(corners, Colors.White, OnPicture);
                continue;
            }
            land.Add(corners, Look.Water, White);
            // Inland water covers land, so the zones that reach into it are painted once more.
            foreach (var (zone, color) in zones)
                for (var turn = -MostTurns; turn <= MostTurns; turn++)
                    foreach (var part in Geometry2D.IntersectPolygons(outline, zone.Select(x => x + new Vector2(turn * WorldChart.Turn, 0)).ToArray())) land.Add(Triangles(part), color, White);
        }
        (Land, Sea, Coast) = (land.Mesh(), sea.Mesh(), coast.Mesh());
    }

    /// <summary>Draws the world on a control of this size that reads pictures without smoothing and repeats them.</summary>
    /// <param name="origin">The pixel of the upper edge at 0 degrees.</param>
    /// <param name="scale">Pixels for a degree.</param>
    /// <returns>The corners of the triangles of land, so that a check can tell an empty map from a full one.</returns>
    public int Draw(CanvasItem on, Vector2 origin, float scale, Vector2 size)
    {
        // The shapes reach half a turn beyond the one from 0 to 360 degrees. A view that is a little wider needs them twice.
        var (west, east) = (-origin.X / scale, (size.X - origin.X) / scale);
        var middle = Mathf.FloorToInt((west + east) / 2 / WorldChart.Turn);
        List<int> turns = [middle];
        if (west < middle * WorldChart.Turn + FromX) turns.Insert(0, middle - 1);
        if (east > middle * WorldChart.Turn + ToX) turns.Insert(0, middle + 1);
        foreach (var shapes in new[] { Sea, Land, Coast })
            foreach (var turn in turns)
            {
                if (shapes.GetSurfaceCount() == 0) continue;
                on.DrawSetTransform(origin + new Vector2(turn * WorldChart.Turn * scale, 0), 0, new Vector2(scale, scale));
                on.DrawMesh(shapes, Holders);
            }
        on.DrawSetTransform(Vector2.Zero);
        // What lies beyond the edges of the view is not part of the map.
        var bottom = origin.Y + (float)chart.Height * scale;
        if (origin.Y > 0) on.DrawRect(new(0, 0, size.X, origin.Y), Look.Shore);
        if (bottom < size.Y) on.DrawRect(new(0, bottom, size.X, size.Y - bottom), Look.Shore);
        return Land.GetSurfaceCount() > 0 ? Land.SurfaceGetArrayLen(0) : 0;
    }

    public static Color OfLand(int nation) => Ground.Lerp(Globe.ColorOf(nation), 0.55f).Darkened(0.2f);
    public static Color OfHomeWaters(int nation) => Look.Water.Lerp(Globe.ColorOf(nation), 0.22f);
    public Color OfZone(ChartZone zone) => chart.Holders.HomeOf(zone.Id) is { } nation ? OfHomeWaters(nation) : Look.Water;

    private Image Paint()
    {
        // The last row is white, for whatever has a colour of its own.
        var image = Image.CreateEmpty(WorldChart.Turn * Fine, rows + 1, false, Image.Format.Rgb8);
        image.Fill(Colors.White);
        for (var y = 0; y < rows; y++)
            for (var x = 0; x < WorldChart.Turn; x++)
                image.FillRect(new(x * Fine, y, Fine, 1), chart.Holders.CellAt(new(x + 0.5, (y + 0.5) / Fine)) is { } station ? OfLand(station.Nation) : Ground);
        return image;
    }

    /// <summary>Land may run past the edges of the view. There it is out of the picture, and also out of sight.</summary>
    private Vector2 OnPicture(Vector2 place) => new(place.X / WorldChart.Turn, place.Y * Fine / (rows + 1));
    private Vector2 White(Vector2 place) => new(0.5f, (rows + 0.5f) / (rows + 1));

    private static Vector2[] Points(IEnumerable<ChartPoint> outline) => [.. outline.Select(x => new Vector2((float)x.X, (float)x.Y))];

    /// <summary>A coast drawn by hand can cross itself. The engine cuts it into parts that do not.</summary>
    private static List<Vector2> Triangles(Vector2[] outline) => Simple(outline) is { Count: > 0 } corners ? corners : [.. Geometry2D.MergePolygons(outline, Nothing).SelectMany(Simple)];

    /// <summary>Without triangles that have no area.</summary>
    private static List<Vector2> Simple(Vector2[] outline) => [.. Geometry2D.TriangulatePolygon(outline).Select(corner => outline[corner]).Chunk(3)
        .Where(x => Math.Abs((x[1] - x[0]).Cross(x[2] - x[0])) > 1e-6f).SelectMany(x => x)];

    private sealed class Shapes(Godot.Mesh.PrimitiveType kind = Godot.Mesh.PrimitiveType.Triangles)
    {
        private readonly List<Vector2> points = [], places = [];
        private readonly List<Color> colors = [];

        public void Add(List<Vector2> corners, Color color, Func<Vector2, Vector2> place)
        {
            if (corners.Count == 0) return;
            var (west, east) = (corners.Min(x => x.X), corners.Max(x => x.X));
            for (var turn = Mathf.CeilToInt((FromX - east) / WorldChart.Turn); west + turn * WorldChart.Turn <= ToX; turn++)
            {
                var shift = new Vector2(turn * WorldChart.Turn, 0);
                points.AddRange(corners.Select(x => x + shift));
                places.AddRange(corners.Select(place));
                colors.AddRange(corners.Select(_ => color));
            }
        }

        public ArrayMesh Mesh()
        {
            var mesh = new ArrayMesh();
            if (points.Count == 0) return mesh;
            var arrays = new Godot.Collections.Array();
            arrays.Resize((int)Godot.Mesh.ArrayType.Max);
            arrays[(int)Godot.Mesh.ArrayType.Vertex] = points.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.Color] = colors.ToArray();
            arrays[(int)Godot.Mesh.ArrayType.TexUV] = places.ToArray();
            mesh.AddSurfaceFromArrays(kind, arrays, flags: Godot.Mesh.ArrayFormat.FlagUse2DVertices);
            return mesh;
        }
    }
}
