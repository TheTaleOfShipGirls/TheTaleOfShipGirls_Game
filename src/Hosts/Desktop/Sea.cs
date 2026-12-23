using Godot;
using Maritime.Desk;

namespace Maritime.Desktop;

/// <summary>Draws routes, station signs and distances. Names and the convoy are buttons on top of it.</summary>
public partial class Sea : Control
{
    /// <summary>Where the sample's stations lie, as a share of the drawing. Scenarios hold no positions.</summary>
    private static readonly Dictionary<string, Vector2> Places = new()
    {
        ["st-a1"] = new(0.27f, 0.22f),
        ["st-a2"] = new(0.8f, 0.22f),
        ["st-b1"] = new(0.27f, 0.52f),
        ["st-b2"] = new(0.8f, 0.52f),
        ["st-c1"] = new(0.27f, 0.8f),
        ["st-c2"] = new(0.8f, 0.8f)
    };
    private static readonly Color[] Fills = [new("8ccbff"), new("f4c76f"), new("f5a3b5")];

    public MapScreen Map { get; private set; } = null!;

    /// <summary>Between which points the last drawing marked a convoy.</summary>
    public List<(Vector2 From, Vector2 To)> Marked { get; } = [];

    public Sea() => MouseFilter = MouseFilterEnum.Pass;

    public void Show(MapScreen map)
    {
        Map = map;
        QueueRedraw();
    }

    public static Vector2 PlaceOf(string station) => Places[station];

    public override void _Draw()
    {
        Marked.Clear();
        DrawRect(new(Vector2.Zero, Size), Look.Water);
        foreach (var route in Map.Routes)
        {
            var (from, to) = (Point(route.From), Point(route.To));
            var side = (to - from).Orthogonal().Normalized() * 3;
            if (route.HasConvoy)
            {
                // A double line, so that it differs by more than its colour.
                Marked.Add((from, to));
                DrawLine(from + side, to + side, Look.Amber, 2, true);
                DrawLine(from - side, to - side, Look.Amber, 2, true);
            }
            else
                DrawLine(from, to, Look.Haze, 2, true);
            DrawString(GetThemeDefaultFont(), from.Lerp(to, from.X == to.X ? 0.5f : 0.05f) + new Vector2(8, -8), $"{route.Miles} nmi", fontSize: Look.Small, modulate: Look.Light);
        }
        foreach (var station in Map.Stations) Sign(Point(station.Id), station.Mark);
    }

    /// <summary>Each government has its own shape, letter and colour.</summary>
    private void Sign(Vector2 at, char mark)
    {
        const int size = 15;
        var fill = Fills[mark - 'A'];
        if (mark == 'A') DrawCircle(at, size, fill, antialiased: true);
        else if (mark == 'B') DrawRect(new(at - new Vector2(size - 1, size - 1), new(2 * size - 2, 2 * size - 2)), fill);
        else DrawColoredPolygon([at + new Vector2(0, -size - 4), at + new Vector2(size + 4, 0), at + new Vector2(0, size + 4), at + new Vector2(-size - 4, 0)], fill);
        DrawString(GetThemeDefaultFont(), at + new Vector2(-size, 6), mark.ToString(), HorizontalAlignment.Center, 2 * size, Look.Body, Look.Shore);
    }

    private Vector2 Point(string station) => Places[station] * Size;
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
