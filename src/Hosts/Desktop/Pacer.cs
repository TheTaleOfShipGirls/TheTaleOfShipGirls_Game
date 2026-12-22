namespace Maritime.Desktop;

/// <summary>Turns real time into whole campaign minutes. The campaign never learns the speed.</summary>
public sealed class Pacer
{
    /// <summary>Longest real time one frame may count. After a stall the campaign runs late and skips nothing.</summary>
    private const double LongestFrame = 0.25;
    private const long Scale = 1_000_000;
    private long carry;

    /// <summary>Campaign minutes per real second. Zero is paused.</summary>
    public int Rate { get; set; }

    public long Take(double seconds)
    {
        carry += (long)(Math.Clamp(seconds, 0, LongestFrame) * Scale) * Rate;
        var minutes = carry / Scale;
        carry %= Scale;
        return minutes;
    }
}
