namespace Maritime.Simulation.People;

/// <summary>
/// How well an officer's abilities suit a post, and what that changes. The only place that reads abilities. See docs/plans/commander-effect.md.
/// </summary>
internal static class Duty
{
    /// <summary>A change is counted in parts of this.</summary>
    private const int Whole = 10_000;

    /// <summary>In tenths of a point, from 10 to 200.</summary>
    public static int Fit(Fitness weights, string kind, Abilities officer) => kind == Post.FleetKind
        ? weights.Fleet.Tactics * officer.Tactics + weights.Fleet.Logistics * officer.Logistics
        : weights.Station.Logistics * officer.Logistics + weights.Station.Administration * officer.Administration;

    /// <summary>What a fitness changes, in hundredths of a percent. Above 0 is better.</summary>
    public static int Change(FitnessEffect effect, string kind, int fit) =>
        (int)Math.Clamp((long)(fit - effect.Reference) * (kind == Post.FleetKind ? effect.Fleet : effect.Station), -10L * effect.Most, 10L * effect.Most);

    /// <summary>The same for whoever holds the post.</summary>
    /// <param name="holder">Null if nobody does.</param>
    public static int Change(Fitness weights, string kind, Abilities? holder) => weights.Effect is not { } effect ? 0
        : Change(effect, kind, holder is null ? effect.Vacant ?? effect.Reference : Fit(weights, kind, holder));

    /// <summary>The tonnes that may leave it in a day with the best commander there could be.</summary>
    /// <param name="usual">What the scenario says.</param>
    public static long MostLoading(Fitness? weights, long usual) => weights?.Effect is { } effect ? Loading(usual, 10 * effect.Most) : usual;

    /// <summary>The tonnes of cargo that may leave a station in a day, rounded down. One that can load something always can.</summary>
    /// <param name="usual">What the scenario says.</param>
    public static long Loading(long usual, int change) => usual == 0 ? 0 : Math.Max(1, usual * (Whole + change) / Whole);

    /// <summary>The fuel that a warship takes for a voyage, rounded up.</summary>
    /// <param name="usual">What the scenario says.</param>
    public static long Fuel(long usual, int change) => (usual * (Whole - change) + Whole - 1) / Whole;
}
