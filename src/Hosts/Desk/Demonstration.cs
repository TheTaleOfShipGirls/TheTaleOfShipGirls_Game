namespace Maritime.Desk;

/// <summary>The scripted run the desk can play: one stored save, one convoy decision and one disruption.</summary>
/// <param name="Government">The player's.</param>
/// <param name="DecideBefore">The minute the convoy sails by the fleet's plan. The last minute to instruct is the one before.</param>
/// <param name="Interruption">Used only in an interrupted run.</param>
/// <param name="InterruptAfter">The minute after which it strikes.</param>
/// <param name="End">The clock stops here.</param>
public sealed record Demonstration(Scenario Scenario, ReadOnlyMemory<byte> Start, string Government,
    long DecideBefore, string Interruption, long InterruptAfter, long End)
{
    public static Demonstration Convoy(Scenario scenario, ReadOnlyMemory<byte> start) =>
        new(scenario, start, "gov-a", 14400, "di-1", 14999, 43200);
}
