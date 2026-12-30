using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>
/// The colours of land and sea, made once when a world is loaded. The land is one drawing. A shader looks up whose cell a
/// pixel lies in, so the coast and the borders stay sharp at every scale and a redraw costs the same as without colours.
/// Each shape is there at every turn of the globe that a view can show, so what lies over what is settled here.
/// </summary>
internal sealed class WorldColours
{
    /// <summary>A view shows at most one turn, and its middle lies between 0 and 360 degrees.</summary>
    private const int FromX = -WorldChart.Turn / 2, ToX = WorldChart.Turn * 3 / 2;
    /// <summary>How far home waters fade out, in degrees, and how often they are smoothed.</summary>
    private const int Fades = 3, Passes = 2;
    /// <summary>Half of the shallow band along the coast at each step, in degrees.</summary>
    private static readonly float[] Shallow = [0.45f, 0.25f, 0.12f];
    public static readonly Color Ground = new("ece4cf");
    public static readonly Color ShallowWater = new("b7ced7");
    private static readonly Vector2[] Nothing = [];

    /// <summary>
    /// Points are degrees of the drawing. White is land, black is inland water. The rule for a border is that of
    /// WorldHolders.CellAt, and the check of the window compares the two.
    /// </summary>
    private const string Painting = """
        shader_type canvas_item;
        uniform sampler2D cells : filter_nearest;
        uniform sampler2D waters : filter_linear, repeat_enable;
        uniform float top;
        uniform float height;
        uniform int north;
        uniform vec3 line;
        vec3 cell(int column, int row) {
            ivec2 size = textureSize(cells, 0);
            return texelFetch(cells, ivec2(((column % size.x) + size.x) % size.x, clamp(row, 0, size.y - 1)), 0).rgb;
        }
        // Whose land a place is, in degrees of the drawing.
        vec3 land(vec2 place) {
            float latitude = degrees(2.5 * (atan(exp(0.8 * radians(top - place.y))) - PI / 4.0));
            vec2 at = vec2(place.x, float(north) - latitude) - 0.5;
            ivec2 first = ivec2(floor(at));
            vec2 part = at - floor(at);
            ivec2 near = ivec2(part.x < 0.5 ? 0 : 1, part.y < 0.5 ? 0 : 1);
            ivec2 far = 1 - near;
            vec3 own = cell(first.x + near.x, first.y + near.y);
            vec3 side = cell(first.x + far.x, first.y + near.y);
            vec2 off = min(part, 1.0 - part);
            bool is_cut = off.x + off.y > 0.5 && side == cell(first.x + near.x, first.y + far.y) && side != own && cell(first.x + far.x, first.y + far.y) != own;
            return is_cut ? side : own;
        }
        void fragment() {
            if (COLOR.r < 0.5) {
                COLOR = vec4(texture(waters, vec2(UV.x / 360.0, UV.y / height)).rgb, 1.0);
            } else {
                // Two neighbours share one thin line, a pixel or two wide at every scale.
                vec3 own = land(UV);
                bool is_border = own != land(UV + vec2(1.5 * dFdx(UV.x), 0.0)) || own != land(UV + vec2(0.0, 1.5 * dFdy(UV.y)));
                COLOR = vec4(is_border ? mix(own, line, 0.55) : own, 1.0);
            }
        }
        """;

    private readonly WorldChart chart;
    private readonly Image waters, cells;
    private readonly int north;

    /// <summary>Land and inland water, in the order of the file.</summary>
    public ArrayMesh Land { get; }
    /// <summary>Where land meets water, as thin lines, and the shallow water along it for each step.</summary>
    public ArrayMesh Coast { get; }
    public ArrayMesh[] Shallows { get; }
    /// <summary>The sea, one point for each degree.</summary>
    public Texture2D Waters { get; }
    public ShaderMaterial Paint { get; }
    public float Height => (float)chart.Height;
    /// <summary>How far below the upper edge a latitude lies, in degrees of the drawing.</summary>
    public float RowOf(int latitude) => (float)chart.PlaceOf(latitude, 0).Y;

    public WorldColours(WorldChart chart)
    {
        this.chart = chart;
        waters = PaintWaters();
        Waters = ImageTexture.CreateFromImage(waters);
        north = Mathf.CeilToInt(chart.LatitudeOf(new(0, 0))) + 1;
        cells = PaintCells();
        Paint = new() { Shader = new() { Code = Painting } };
        Paint.SetShaderParameter("cells", ImageTexture.CreateFromImage(cells));
        Paint.SetShaderParameter("waters", Waters);
        Paint.SetShaderParameter("top", (float)chart.Top);
        Paint.SetShaderParameter("height", (float)chart.Height);
        Paint.SetShaderParameter("north", north);
        Paint.SetShaderParameter("line", new Vector3(Look.Coast.R, Look.Coast.G, Look.Coast.B));
        var (land, coast) = (new Shapes(), new Shapes(Godot.Mesh.PrimitiveType.Lines));
        for (var index = 0; index < chart.Land.Count; index++)
        {
            var corners = Triangles(Points(chart.Land[index].Outline));
            if (corners.Count == 0) throw new InvalidDataException($"WORLD_LAND Land {index + 1} cannot be drawn. Its outline holds no area.");
            land.Add(corners, chart.Land[index].IsLand ? Colors.White : Colors.Black);
        }
        var shallows = Shallow.Select(_ => new Shapes()).ToArray();
        foreach (var (from, to) in chart.Coast())
        {
            var line = Points([from, to]);
            coast.Add([.. line], Look.Coast);
            for (var step = 0; step < Shallow.Length; step++) shallows[step].Add(Band(line[0], line[1], Shallow[step]), ShallowWater);
        }
        (Land, Coast, Shallows) = (land.Mesh(), coast.Mesh(), [.. shallows.Select(x => x.Mesh())]);
    }

    /// <summary>
    /// What lies in the background: hue after hue as far apart as their number allows, without the magenta that is the player's own.
    /// </summary>
    public static Color ColorOf(int nation) => Color.FromHsv((0.97f + (0.62f + nation * 0.381966f) % 1 * 0.82f) % 1, nation % 3 == 1 ? 0.75f : 0.55f, nation % 2 == 0 ? 0.8f : 0.6f);
    /// <summary>Light enough for the player's signs and for the names on it.</summary>
    public static Color OfLand(int nation)
    {
        var land = Ground.Lerp(ColorOf(nation), 0.5f);
        while (Look.Ratio(land, Look.Mine) < 3.1) land = land.Lerp(Colors.White, 0.05f);
        return land;
    }

    public static Color OfHomeWaters(int nation) => Look.Water.Lerp(ColorOf(nation), 0.16f);

    /// <summary>The colour of the sea at a place. Home waters go over into the open sea.</summary>
    public Color WaterAt(ChartPoint place)
    {
        var (x, y) = ((float)place.X - 0.5f, (float)(place.Y / chart.Height * waters.GetHeight()) - 0.5f);
        var (left, up) = (Mathf.FloorToInt(x), Mathf.FloorToInt(y));
        return At(left, up).Lerp(At(left + 1, up), x - left).Lerp(At(left, up + 1).Lerp(At(left + 1, up + 1), x - left), y - up);

        Color At(int column, int row) => waters.GetPixel(Mathf.PosMod(column, waters.GetWidth()), Math.Clamp(row, 0, waters.GetHeight() - 1));
    }

    /// <summary>What the shader finds for the cell that this place lies in.</summary>
    public Color CellAt(ChartPoint place) => cells.GetPixel(Mathf.PosMod(Mathf.FloorToInt(place.X), WorldChart.Turn), north - 1 - Mathf.FloorToInt(chart.LatitudeOf(place)));

    private Image PaintCells()
    {
        var south = Mathf.FloorToInt(chart.LatitudeOf(new(0, chart.Height))) - 1;
        var image = Image.CreateEmpty(WorldChart.Turn, north - south, false, Image.Format.Rgb8);
        for (var row = 0; row < north - south; row++)
            for (var longitude = 0; longitude < WorldChart.Turn; longitude++)
                image.SetPixel(longitude, row, chart.Holders.NationOf(north - 1 - row, longitude) is { } nation ? OfLand(nation) : Ground);
        return image;
    }

    private Image PaintWaters()
    {
        var (width, height) = (WorldChart.Turn, Math.Max(1, (int)Math.Ceiling(chart.Height)));
        var colours = new Color[width, height];
        for (var y = 0; y < height; y++)
            for (var x = 0; x < width; x++)
                colours[x, y] = chart.Holders.HomeAt(new(x + 0.5, (y + 0.5) * chart.Height / height)) is { } nation ? OfHomeWaters(nation) : Look.Water;
        for (var pass = 0; pass < Passes; pass++)
        {
            colours = Smooth(colours, (from, x, y, by) => from[Mathf.PosMod(x + by, width), y]);
            colours = Smooth(colours, (from, x, y, by) => from[x, Math.Clamp(y + by, 0, height - 1)]);
        }
        var image = Image.CreateEmpty(width, height, false, Image.Format.Rgb8);
        for (var y = 0; y < height; y++) for (var x = 0; x < width; x++) image.SetPixel(x, y, colours[x, y]);
        return image;

        Color[,] Smooth(Color[,] from, Func<Color[,], int, int, int, Color> next)
        {
            var to = new Color[width, height];
            for (var y = 0; y < height; y++)
                for (var x = 0; x < width; x++)
                {
                    var sum = new Color(0, 0, 0, 0);
                    for (var by = -Fades; by <= Fades; by++) sum += next(from, x, y, by);
                    to[x, y] = sum / (2 * Fades + 1);
                }
            return to;
        }
    }

    /// <summary>As wide on both sides, and a little longer than its line, so that two that meet leave no gap.</summary>
    private static List<Vector2> Band(Vector2 from, Vector2 to, float half)
    {
        if (from == to) return [];
        var (ahead, side) = (from.DirectionTo(to) * half * 0.6f, from.DirectionTo(to).Orthogonal() * half);
        var (a, b, c, d) = (from - ahead + side, to + ahead + side, to + ahead - side, from - ahead - side);
        return [a, b, c, a, c, d];
    }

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

        public void Add(List<Vector2> corners, Color color)
        {
            if (corners.Count == 0) return;
            var (west, east) = (corners.Min(x => x.X), corners.Max(x => x.X));
            for (var turn = Mathf.CeilToInt((FromX - east) / WorldChart.Turn); west + turn * WorldChart.Turn <= ToX; turn++)
            {
                var shift = new Vector2(turn * WorldChart.Turn, 0);
                foreach (var corner in corners)
                {
                    points.Add(corner + shift);
                    places.Add(corner);
                    colors.Add(color);
                }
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

/// <summary>Sea and land under a map. It is a layer of its own, because the land has a shader, and it is drawn again only when the view moves.</summary>
public partial class Ground : Control
{
    /// <summary>Degrees between two thin lines, from afar and from near.</summary>
    private const int Wide = 15, Narrow = 5;
    private readonly MapLayer land;
    private WorldColours? colours;
    private Vector2 origin;
    private float scale, top;
    private MapStep step;

    public Ground()
    {
        (MouseFilter, ShowBehindParent, TextureFilter, TextureRepeat, AnchorRight, AnchorBottom) = (MouseFilterEnum.Ignore, true, TextureFilterEnum.Linear, TextureRepeatEnum.Enabled, 1, 1);
        AddChild(land = new MapLayer { Paint = DrawLand });
    }

    /// <summary>The corners of the triangles of land, so that a check can tell an empty map from a full one.</summary>
    internal int LandCorners => colours is { Land: var shapes } && shapes.GetSurfaceCount() > 0 ? shapes.SurfaceGetArrayLen(0) : 0;

    /// <param name="of">Null for water alone.</param>
    /// <param name="from">The pixel of the upper edge of the world at 0 degrees.</param>
    /// <param name="pixels">For a degree.</param>
    /// <param name="under">What lies above this pixel is covered by a bar. Below it runs the scale of degrees that a chart has at its edge.</param>
    internal void Show(WorldColours? of, Vector2 from, float pixels, MapStep near, float under)
    {
        if ((of, from, pixels, near, under) == (colours, origin, scale, step, top)) return;
        (colours, origin, scale, step, top) = (of, from, pixels, near, under);
        land.Material = colours?.Paint;
        QueueRedraw();
        land.QueueRedraw();
    }

    private (float West, float East) Sides => (-origin.X / scale, (Size.X - origin.X) / scale);

    public override void _Draw()
    {
        DrawRect(new(Vector2.Zero, Size), Look.Water);
        if (colours is null || scale <= 0) return;
        var (west, east) = Sides;
        var picture = colours.Waters.GetSize();
        var height = colours.Height * scale;
        DrawTextureRectRegion(colours.Waters, new(0, origin.Y, Size.X, height), new(west, 0, east - west, picture.Y));
        var every = step == MapStep.Close ? Narrow : Wide;
        for (var at = Mathf.CeilToInt(west / every) * every; at < east; at += every) DrawLine(new(origin.X + at * scale, 0), new(origin.X + at * scale, Size.Y), Look.Degrees);
        for (var at = -90 + every; at < 90; at += every)
            if (origin.Y + colours.RowOf(at) * scale is var y && y > 0 && y < Size.Y) DrawLine(new(0, y), new(Size.X, y), Look.Degrees);
        Lay(this, colours.Shallows[(int)step]);
    }

    private void DrawLand(Control layer)
    {
        if (colours is not null && scale > 0) Lay(layer, colours.Land);
    }

    /// <summary>What lies on the land and has no shader.</summary>
    internal void DrawEdges(Control on)
    {
        if (colours is null || scale <= 0) return;
        Lay(on, colours.Coast);
        // What lies beyond the edges of the view is not part of the map.
        var bottom = origin.Y + colours.Height * scale;
        if (origin.Y > 0) on.DrawRect(new(0, 0, Size.X, origin.Y), Look.Bar);
        if (bottom < Size.Y) on.DrawRect(new(0, bottom, Size.X, Size.Y - bottom), Look.Bar);
        var (west, east) = Sides;
        on.DrawRect(new(0, top, Size.X, 5), Look.Paper);
        for (var at = Mathf.FloorToInt(west / (2 * Narrow)) * 2 * Narrow; at < east; at += 2 * Narrow) on.DrawRect(new(origin.X + at * scale, top + 1, Narrow * scale, 3), Look.Ink);
        on.DrawRect(new(0, top + 5, Size.X, 1), Look.Ink);
    }

    private void Lay(Control on, ArrayMesh shapes)
    {
        if (shapes.GetSurfaceCount() == 0) return;
        // The shapes reach half a turn beyond the one from 0 to 360 degrees. A view that is a little wider needs them twice.
        var (west, east) = Sides;
        var middle = Mathf.FloorToInt((west + east) / 2 / WorldChart.Turn);
        List<int> turns = [middle];
        if (west < (middle - 0.5f) * WorldChart.Turn) turns.Insert(0, middle - 1);
        if (east > (middle + 1.5f) * WorldChart.Turn) turns.Insert(0, middle + 1);
        foreach (var turn in turns)
        {
            on.DrawSetTransform(origin + new Vector2(turn * WorldChart.Turn * scale, 0), 0, new Vector2(scale, scale));
            on.DrawMesh(shapes, null);
        }
        on.DrawSetTransform(Vector2.Zero);
    }
}
