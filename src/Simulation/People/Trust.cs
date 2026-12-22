namespace Maritime.Simulation.People;

internal enum Deed { KeptCommitment, BrokeCommitment, Explained, Promised, LeftConvoyShort, FailedConvoy }

/// <summary>Trust of one person toward another. A pair without a record is at the start value.</summary>
internal sealed record Trust(string From, string To, int Value)
{
    public const int Start = 50, Highest = 100;

    /// <summary>
    /// The only place that decides how much a deed changes. Provisional numbers. The existing trust, the
    /// person's traits and similar factors belong into the weight, which is neutral for now.
    /// </summary>
    public static int Change(Deed deed, Trust existing) => Size(deed) * Weight(existing) / 100;

#pragma warning disable IDE0060 // The place for later factors.
    private static int Weight(Trust existing) => 100;
#pragma warning restore IDE0060

    private static int Size(Deed deed) => deed switch
    {
        Deed.KeptCommitment => 4,
        Deed.BrokeCommitment => -6,
        Deed.Explained => 3,
        Deed.Promised => 1,
        Deed.LeftConvoyShort => -3,
        Deed.FailedConvoy => -6,
        _ => throw new NotSupportedException(deed.ToString())
    };
}
