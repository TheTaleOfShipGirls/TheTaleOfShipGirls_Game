namespace Maritime.Simulation.Kernel;

/// <summary>What happened, complete, and stored once. Who was told of it is kept by Intelligence, and an observer only ever gets a Report.</summary>
/// <param name="Order">The order it belongs to, as office and number.</param>
/// <param name="Cause">The number of an earlier event.</param>
internal sealed record EventRecord(long Id, EventKind Kind, SimTime Time, Decider DecidedBy, EventFacts Facts, string? Order = null, long? Cause = null);
