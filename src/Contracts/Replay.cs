namespace Maritime;

/// <summary>Orders to give at stated minutes, then a minute to stop at.</summary>
public sealed record ReplayScript(ulong Seed, ReplayOrder[] Orders, long UntilMinute);
public sealed record ReplayOrder(long AtMinute, string Issuer, string Escort, string Destination);
