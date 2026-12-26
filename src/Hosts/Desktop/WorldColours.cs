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
    private static readonly Vector2[] Nothing = [];
    private readonly WorldChart chart;
    private readonly int rows;

    /// <summary>Land and inland water, in the order of the file.</summary>
    public ArrayMesh Land { get; }
    /// <summary>The zones, each in its colour. It lies under the land.</summary>
    public ArrayMesh Sea { get; }
    public Texture2D Holders { get; }

    public WorldColours(WorldChart chart)
    {
        this.chart = chart;
        rows = Math.Max(1, (int)Math.Ceiling(chart.Height * Fine));
        Holders = ImageTexture.CreateFromImage(Paint());
        List<(Vector2[] Outline, Color Color)> zones = [.. chart.Zones.Select(x => (Points(x.Outline), OfZone(x)))];
        // Where two zones overlap the first one counts, so it is painted last.
        zones.Reverse();
        var (sea, land) = (new Shapes(), new Shapes());
        foreach (var (outline, color) in zones) sea.Add(Triangles(outline), color, White);
        for (var index = 0; index < chart.Land.Count; index++)
        {
            var outline = Points(chart.Land[index].Outline);
            var corners = Triangles(outline);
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
        (Land, Sea) = (land.Mesh(), sea.Mesh());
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

    private sealed class Shapes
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
            mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays, flags: Godot.Mesh.ArrayFormat.FlagUse2DVertices);
            return mesh;
        }
    }
}
