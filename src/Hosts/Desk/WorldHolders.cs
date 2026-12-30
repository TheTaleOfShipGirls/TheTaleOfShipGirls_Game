namespace Maritime.Desk;

/// <summary>
/// Whose land and whose home waters, by the stations of a world file and who holds them. For looking at only.
/// The leader has had no word that a station changed hands, because in this game none can yet.
/// </summary>
public sealed class WorldHolders
{
    /// <summary>A lone station colours no sea.</summary>
    private const int LeastAtHome = 2;
    private const int Half = WorldChart.Turn / 2;
    private static readonly (int, int)[] Sides = [(0, 1), (0, -1), (1, 0), (-1, 0)], Corners = [(1, 1), (1, -1), (-1, 1), (-1, -1)];
    private readonly Dictionary<(int Latitude, int Longitude), ChartStation> cells = [];
    private readonly Dictionary<string, int> homes = [];
    private readonly WorldChart chart;

    internal WorldHolders(WorldData world, WorldChart chart)
    {
        this.chart = chart;
        var stations = chart.Stations.ToDictionary(x => x.Id);
        foreach (var row in world.Holdings ?? [])
            foreach (var run in row.Runs)
                for (var longitude = run.West; longitude < run.East; longitude++) cells[(row.Latitude, longitude)] = stations[run.Station];
        foreach (var zone in world.Stations.GroupBy(x => x.Zone))
        {
            var holders = zone.Select(x => stations[x.Id].Nation).ToList();
            if (holders.Count >= LeastAtHome && holders.Distinct().Count() == 1) homes[zone.Key] = holders[0];
        }
        Names = [.. cells.GroupBy(x => x.Value.Nation).OrderBy(x => x.Key).Select(x => (x.Key, Land: Middle(Largest([.. x.Select(cell => cell.Key)]))))
            .Where(x => x.Land.At is not null).Select(x => (x.Key, x.Land.At!.Value, x.Land.Width))];
        // A file gives a cell to nobody if little of it is land. So that no coast is left bare, a holder reaches one cell
        // farther, first over the sides and then over the corners. A cell with land in its middle was left out on purpose.
        var given = cells.OrderBy(x => x.Key).ToList();
        foreach (var reach in new[] { Sides, Corners })
            foreach (var (cell, holder) in given)
                foreach (var next in Around(cell, reach).Where(x => !cells.ContainsKey(x)))
                    if (!chart.IsLand(chart.PlaceOf(next.Latitude + 0.5, next.Longitude + 0.5))) cells.Add(next, holder);
    }

    public bool HasLand => cells.Count > 0;

    /// <summary>Where each nation's name stands: in the middle of its largest connected land, which is so many degrees wide.</summary>
    public IReadOnlyList<(int Nation, ChartPoint At, double Width)> Names { get; }

    /// <summary>
    /// The station whose land lies at this place of the map, or null. It does not ask whether there is land. Where a border goes
    /// round the corner of a cell, it is cut through the middle of both sides, so that no stairs are seen. The shader of the
    /// map in the window follows the same rule.
    /// </summary>
    public ChartStation? CellAt(ChartPoint at)
    {
        // Between the middles of four cells.
        var (x, y) = (at.X - 0.5, chart.LatitudeOf(at) - 0.5);
        var (west, south) = ((int)Math.Floor(x), (int)Math.Floor(y));
        var (toEast, toNorth) = (x - west, y - south);
        var (column, row) = (toEast < 0.5 ? west : west + 1, toNorth < 0.5 ? south : south + 1);
        var (own, side, above, across) = (Cell(row, column), Cell(row, 2 * west + 1 - column), Cell(2 * south + 1 - row, column), Cell(2 * south + 1 - row, 2 * west + 1 - column));
        var isBeyondCut = Math.Min(toEast, 1 - toEast) + Math.Min(toNorth, 1 - toNorth) > 0.5;
        return isBeyondCut && side?.Nation == above?.Nation && side?.Nation != own?.Nation && across?.Nation != own?.Nation ? side : own;
    }

    /// <summary>Who holds a whole cell, by its south-western corner.</summary>
    public int? NationOf(int latitude, int longitude) => Cell(latitude, longitude)?.Nation;

    private ChartStation? Cell(int latitude, int longitude) => cells.GetValueOrDefault((latitude, Within(longitude)));

    /// <summary>The station that the land at this place belongs to. Null at sea, and on land that is nobody's.</summary>
    public ChartStation? LandAt(ChartPoint at) => chart.IsLand(at) ? CellAt(at) : null;

    /// <summary>The nation that alone has stations in the zone, and at least two. Else null.</summary>
    public int? HomeOf(string zone) => homes.TryGetValue(zone, out var nation) ? nation : null;

    /// <summary>The nation whose home waters lie at this place, whether or not there is land. Else null.</summary>
    public int? HomeAt(ChartPoint at) => chart.ZoneOver(at) is { } zone ? HomeOf(zone.Id) : null;

    private static int Within(int longitude) => ((longitude + Half) % WorldChart.Turn + WorldChart.Turn) % WorldChart.Turn - Half;

    private static IEnumerable<(int Latitude, int Longitude)> Around((int Latitude, int Longitude) cell, (int, int)[] reach) => reach.Select(x => (cell.Latitude + x.Item1, Within(cell.Longitude + x.Item2)));

    private static List<(int Latitude, int Longitude)> Largest(HashSet<(int Latitude, int Longitude)> left)
    {
        List<(int, int)> largest = [];
        while (left.Count > 0)
        {
            List<(int Latitude, int Longitude)> land = [left.Min()];
            left.Remove(land[0]);
            for (var index = 0; index < land.Count; index++) land.AddRange(Around(land[index], [.. Sides, .. Corners]).Where(left.Remove));
            if (land.Count > largest.Count) largest = land;
        }
        return largest;
    }

    /// <summary>The middle of the cell nearest to the middle of them all, on land if any is, and how wide they are together.</summary>
    private (ChartPoint? At, double Width) Middle(List<(int Latitude, int Longitude)> land)
    {
        var places = land.Select(x => chart.PlaceOf(x.Latitude + 0.5, x.Longitude + 0.5)).ToList();
        // Land on both sides of the date line lies together in the turn of its first cell.
        places = [.. places.Select(x => x with { X = x.X - WorldChart.Turn * Math.Round((x.X - places[0].X) / WorldChart.Turn) })];
        ChartPoint middle = new(places.Average(x => x.X), places.Average(x => x.Y));
        return (places.OrderBy(x => WorldChart.Distance(x, middle)).Cast<ChartPoint?>().FirstOrDefault(x => chart.IsLand(x!.Value)), places.Max(x => x.X) - places.Min(x => x.X) + 1);
    }
}
