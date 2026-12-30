namespace Maritime;

/// <summary>Orders to give at stated minutes, then a minute to stop at.</summary>
public sealed record ReplayScript(ulong Seed, ReplayOrder[] Orders, long UntilMinute);

/// <summary>One command from an issuer, or the start of one disruption. See contracts/README.md.</summary>
public sealed record ReplayOrder(
    long AtMinute, string? Issuer = null,
    string? Escort = null, string? Destination = null,
    string? Convoy = null, string[]? Escorts = null,
    string? Station = null, int? FuelReserve = null, string? Good = null, long? Amount = null, string? Hull = null, string? Project = null, IReadOnlyDictionary<string, long>? Cargo = null,
    string? Fleet = null, int? Priority = null,
    string? Officer = null, string? Post = null,
    string? Letter = null, string? Answer = null,
    string? InstructedBy = null, string? AskedLeader = null, string? DecidedBy = null,
    string? Disruption = null, string? Delegation = null, string? Guest = null, string? Access = null,
    string? Waters = null, int? Days = null);
