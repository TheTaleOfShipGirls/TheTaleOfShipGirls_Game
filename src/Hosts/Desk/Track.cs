namespace Maritime.Desk;

/// <summary>A way on the flat world, looked up once so that a mark can be placed on it at every picture.</summary>
public sealed class Track
{
    private readonly IReadOnlyList<ChartPoint> points;
    /// <summary>How much of the miles lies behind each point, from 0 to 1.</summary>
    private readonly double[] behind;

    /// <param name="miles">Of each leg, in any unit.</param>
    internal Track(IReadOnlyList<ChartPoint> points, IReadOnlyList<double> miles)
    {
        (this.points, behind) = (points, new double[points.Count]);
        var whole = miles.Sum();
        for (var index = 0; index < miles.Count; index++) behind[index + 1] = whole > 0 ? behind[index] + miles[index] / whole : 1;
    }

    /// <summary>The place after a share of the miles, and a place farther on in the direction that it goes.</summary>
    public (ChartPoint At, ChartPoint Ahead) After(double share)
    {
        var wanted = Math.Clamp(share, 0, 1);
        var leg = 0;
        while (leg < points.Count - 2 && behind[leg + 1] < wanted) leg++;
        var (a, b, length) = (points[leg], points[leg + 1], behind[leg + 1] - behind[leg]);
        var part = length > 0 ? Math.Clamp((wanted - behind[leg]) / length, 0, 1) : 1;
        ChartPoint at = new(a.X + (b.X - a.X) * part, a.Y + (b.Y - a.Y) * part);
        return (at, new(at.X + b.X - a.X, at.Y + b.Y - a.Y));
    }
}
