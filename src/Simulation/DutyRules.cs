using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.People;

namespace Maritime.Simulation;

/// <summary>What the commander of a station or a fleet changes there. Nothing in a scenario without <c>effect</c>. See docs/plans/commander-effect.md.</summary>
internal sealed class DutyRules(Scenario scenario, Offices offices)
{
    /// <summary>Null if it does not matter who holds a post.</summary>
    private readonly Fitness? weights = scenario.Details?.Fitness is { Effect: not null } counts ? counts : null;
    private readonly Dictionary<string, Abilities?> officers = (scenario.Details?.Characters ?? []).ToDictionary(x => x.Id, x => x.Abilities, StringComparer.Ordinal);

    /// <summary>Whether it matters at all who holds a post.</summary>
    public bool Counts => weights is not null;

    /// <summary>What an officer with this fitness would change, in hundredths of a percent.</summary>
    public int Change(string kind, int fit) => weights is null ? 0 : Duty.Change(weights.Effect!, kind, fit);

    /// <summary>The tonnes of cargo that may leave a station in a day.</summary>
    /// <param name="posts">Who commands, for whoever asks.</param>
    /// <param name="usual">What the scenario says, or more than anything if the asker does not know it.</param>
    public long Loading(Posts posts, StationId station, long usual) => weights is null || usual > EconomyRules.Most ? usual
        : Duty.Loading(usual, Duty.Change(weights, Post.StationKind, HolderOf(posts, station.Value)));

    /// <summary>The most that anyone could allow. The commander of an earlier day may have left since, so a save is held to no less.</summary>
    public long MostLoading(long usual) => weights is null ? usual : Duty.Loading(usual, 10 * weights.Effect!.Most);

    /// <summary>The fuel that a warship takes for a voyage.</summary>
    public long Fuel(Posts posts, FleetId fleet, long usual) => weights is null ? usual
        : Duty.Fuel(usual, Duty.Change(weights, Post.FleetKind, HolderOf(posts, fleet.Value)));

    private Abilities? HolderOf(Posts posts, string of) => posts.Holders.TryGetValue(offices.PostOf(of), out var holder) ? officers[holder] : null;
}
