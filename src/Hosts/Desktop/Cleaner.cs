using System.Runtime;
using Godot;

namespace Maritime.Desktop;

/// <summary>
/// Lets .NET clear its memory only between two frames. While .NET frees a text, a list or an event of Godot 4.8, the engine can hold a bare
/// pointer into it. If another clearing moves the object in that moment, memory is damaged, and the game crashes or stands still.
/// So the window waits here until everything is freed, and nothing is cleared while a frame runs. See docs/plans/window-crash.md.
/// </summary>
public partial class Cleaner : Node
{
    /// <summary>What a frame can allocate before .NET clears by itself after all. A frame of the checks took 72 MB at most.</summary>
    private const long Room = 128L << 20;
    /// <summary>After this much a frame clears. Less of it makes each pause shorter and the sum of them longer: 8 MB took 10 ms, 64 MB took 54 ms.</summary>
    private const long Enough = 8L << 20;
    /// <summary>A frame can start when almost 8 MB are used, so this leaves it about 8 MB. With less room the node gives up, and .NET clears whenever it wants, as it does without the node.</summary>
    private const long Least = 16L << 20;
    private static long room = Room, since;

    /// <summary>How often .NET cleared by itself while a frame ran. Null if Godot never loaded this node, or if .NET had no room for it.</summary>
    public static int? Unplanned { get; private set; }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Unplanned = 0;
        Clear(isLast: false);
    }

    public override void _Process(double delta)
    {
        if (Unplanned is null) return;
        var isUnplanned = GCSettings.LatencyMode != GCLatencyMode.NoGCRegion;
        if (isUnplanned) Unplanned++;
        if (isUnplanned || GC.GetTotalAllocatedBytes() - since >= Enough) Clear(isLast: false);
    }

    /// <summary>The engine reports an event that is not freed by now as an error.</summary>
    public override void _ExitTree() => Clear(isLast: true);

    /// <param name="isLast">Free old objects as well. Otherwise those that outlived a clearing wait until .NET clears everything.</param>
    private static void Clear(bool isLast)
    {
        GC.WaitForPendingFinalizers();
        try
        {
            if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
        }
        catch (InvalidOperationException)
        {
            // .NET cleared by itself since the line before. That is what was to be ended.
        }
        GC.Collect(isLast ? 2 : 1);
        GC.WaitForPendingFinalizers();
        // Without the clearing before it the game took 3 to 5 GB. Each refusal has cost a long clearing, so it is not asked for again with the same room.
        while (Unplanned is not null && !Holds(room))
        {
            if ((room /= 2) < Least) Unplanned = null;
            // So that the report of a crash shows how weak the protection was.
            GD.PushWarning(Unplanned is null ? "There is too little memory to choose when it is cleared." : $"Only {room >> 20} MB are asked for between two clearings of memory.");
        }
        // To find room .NET may have cleared once more.
        GC.WaitForPendingFinalizers();
        since = GC.GetTotalAllocatedBytes();
    }

    private static bool Holds(long bytes)
    {
        try
        {
            return GC.TryStartNoGCRegion(bytes);
        }
        catch (ArgumentOutOfRangeException)
        {
            return false;
        }
    }
}
