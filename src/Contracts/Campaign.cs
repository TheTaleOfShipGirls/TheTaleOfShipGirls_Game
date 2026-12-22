namespace Maritime;

/// <summary>Whole minutes since the campaign began. A minute shown by the clock is finished.</summary>
public readonly record struct SimTime(long Minutes) : IComparable<SimTime>
{
    /// <summary>About 1.9 million years. Keeps every sum far from overflow.</summary>
    public static SimTime Limit { get; } = new(1_000_000_000_000);

    public SimTime Plus(long minutes) => new(checked(Minutes + minutes));
    public int CompareTo(SimTime other) => Minutes.CompareTo(other.Minutes);
    public static bool operator <(SimTime left, SimTime right) => left.Minutes < right.Minutes;
    public static bool operator >(SimTime left, SimTime right) => left.Minutes > right.Minutes;
    public static bool operator <=(SimTime left, SimTime right) => left.Minutes <= right.Minutes;
    public static bool operator >=(SimTime left, SimTime right) => left.Minutes >= right.Minutes;
    public override string ToString() => $"Day {Minutes / 1440 + 1} {Minutes / 60 % 24:D2}:{Minutes % 60:D2}";
}

public readonly record struct StationId(string Value) : IComparable<StationId>
{
    public int CompareTo(StationId other) => string.CompareOrdinal(Value, other.Value);
    public override string ToString() => Value;
}

public readonly record struct EscortId(string Value) : IComparable<EscortId>
{
    public int CompareTo(EscortId other) => string.CompareOrdinal(Value, other.Value);
    public override string ToString() => Value;
}

public abstract record Command;
public sealed record DispatchEscort(EscortId Escort, StationId Destination) : Command;

/// <summary>An instruction from one issuer. Each issuer numbers its orders 1, 2, 3 and so on.</summary>
public sealed record Order(string Issuer, long Number, Command Command);

/// <summary>Whether an order was queued. A queued order can still be refused when it takes effect.</summary>
public readonly record struct Submission(string? Rejection)
{
    public bool IsQueued => Rejection is null;
}

public static class OrderCodes
{
    public const string Issuer = "ORDER_ISSUER";
    public const string Command = "ORDER_COMMAND";
    public const string Text = "ORDER_TEXT";
    public const string Duplicate = "ORDER_DUPLICATE";
    public const string Conflict = "ORDER_CONFLICT";
    public const string Stale = "ORDER_STALE";
    public const string Gap = "ORDER_GAP";
    public const string UnknownEscort = "UNKNOWN_ESCORT";
    public const string UnknownStation = "UNKNOWN_STATION";
    public const string UnderWay = "ESCORT_UNDER_WAY";
    public const string AlreadyThere = "ALREADY_THERE";
    public const string NoRoute = "NO_ROUTE";
}

public abstract record CampaignEntry(SimTime Time);
public sealed record OrderCarriedOut(SimTime Time, Order Order) : CampaignEntry(Time);
public sealed record OrderRefused(SimTime Time, Order Order, string Code) : CampaignEntry(Time);
public sealed record EscortArrived(SimTime Time, EscortId Escort, StationId Station) : CampaignEntry(Time);

public sealed record VoyageView(StationId From, StationId To, SimTime Departed, SimTime Arrives);

/// <summary>Exactly one of Station and Voyage is present.</summary>
public sealed record EscortView(EscortId Id, StationId? Station, VoyageView? Voyage);

public sealed record CampaignView(
    SimTime Now,
    IReadOnlyList<EscortView> Escorts,
    IReadOnlyList<Order> Pending,
    IReadOnlyList<CampaignEntry> Log);
