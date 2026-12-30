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
    /// <summary>After this much a frame clears. Less of it makes each pause shorter, and the sum of them stays the same: 8 MB took 10 ms, 64 MB took 54 ms.</summary>
    private const long Enough = 8L << 20;
    private static long since;

    /// <summary>How often .NET cleared by itself while a frame ran. Null if Godot never loaded this node.</summary>
    public static int? Unplanned { get; private set; }

    public override void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        Unplanned = 0;
        Clear();
    }

    public override void _Process(double delta)
    {
        var isUnplanned = GCSettings.LatencyMode != GCLatencyMode.NoGCRegion;
        if (isUnplanned) Unplanned++;
        if (isUnplanned || GC.GetTotalAllocatedBytes() - since >= Enough) Clear();
    }

    /// <summary>The engine reports an event that is not freed by now as an error.</summary>
    public override void _ExitTree() => Clear();

    private static void Clear()
    {
        GC.WaitForPendingFinalizers();
        if (GCSettings.LatencyMode == GCLatencyMode.NoGCRegion) GC.EndNoGCRegion();
        GC.Collect(1);
        GC.WaitForPendingFinalizers();
        // This clears everything once more, and finds little. Without the clearing before it the game took 3 to 5 GB.
        GC.TryStartNoGCRegion(Room);
        since = GC.GetTotalAllocatedBytes();
    }
}
