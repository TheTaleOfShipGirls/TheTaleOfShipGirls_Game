using System.Collections.Immutable;

namespace Maritime.Simulation.Battle;

/// <summary>What a save has to hold for one battle.</summary>
/// <param name="Now">The last minute it has finished.</param>
/// <param name="LastChange">The number of the last change applied. Always 0 in the simple battle, where the first change ends it.</param>
public sealed record Engagement(BattleRequest Request, SimTime Now, long LastChange);

/// <summary>
/// Sole owner of battles while they last. An ended battle leaves nothing behind, so the campaign never uses an identifier
/// again. A refused call changes nothing.
/// </summary>
public sealed record Engagements
{
    private Engagements(BattleRules rules) => Rules = rules;

    private BattleRules Rules { get; }
    public ImmutableSortedDictionary<string, Engagement> Running { get; private init; } =
        ImmutableSortedDictionary.Create<string, Engagement>(StringComparer.Ordinal);

    /// <summary>Whether this ship is in a battle.</summary>
    public bool Has(string unit) => Running.Values.Any(battle => battle.Request.Units.Any(x => x.Id == unit));

    /// <summary>For the look-ahead of someone who has not heard that this battle began.</summary>
    public Engagements WithoutUnheard(string battle) => Without(battle);

    /// <summary>Throws if the rules are impossible.</summary>
    public static Engagements Open(BattleRules rules)
    {
        RequestCheck.Rules(rules);
        return new(rules);
    }

    /// <summary>Throws if a battle could not be running under these rules. The message starts with a code.</summary>
    public static Engagements Restore(BattleRules rules, IEnumerable<Engagement> running)
    {
        var battles = Open(rules);
        foreach (var saved in running)
        {
            if (saved is null) throw new ArgumentException($"{BattleCodes.Incomplete} A saved battle is empty.");
            var (next, started) = battles.Start(saved.Request);
            if (started.Codes is [var code, ..]) throw new ArgumentException($"{code} A saved battle could not have started.");
            var id = saved.Request.Id;
            if (saved.Now < saved.Request.Start || saved.Now >= Outcome.Due(rules, saved.Request)) throw new ArgumentException($"BATTLE_NOW Battle '{id}' cannot still run at that minute.");
            if (saved.LastChange != 0) throw new ArgumentException($"BATTLE_CHANGE Battle '{id}' would have ended with its first change.");
            battles = next with { Running = next.Running.SetItem(id, saved) };
        }
        return battles;
    }

    public (Engagements Next, BattleStarted Result) Start(BattleRequest request)
    {
        var codes = RequestCheck.Start(Rules, request, Running.ContainsKey);
        if (codes.Length > 0) return (this, new(codes, null, []));
        return (this with { Running = Running.Add(request.Id, new(request, request.Start, 0)) },
            new([], request.Start.Plus(1), Outcome.Begin(request)));
    }

    /// <summary>
    /// Finishes every minute up to and including the given one, or up to the end. One call or many give the same result. What
    /// is drawn comes from the stream battle.{id}.hit, all of it in the minute of the result.
    /// </summary>
    public (Engagements Next, IBattleDraws Draws, BattleAdvanced Result) Advance(string battle, SimTime to, ImmutableArray<BattleChange> changes, IBattleDraws draws)
    {
        if (!Running.TryGetValue(battle, out var running)) return Refuse(default, [BattleCodes.UnknownBattle]);
        var fresh = changes.Where(change => change.Number > running.LastChange).ToImmutableArray();
        var codes = Refusals(running, to, fresh);
        if (codes.Length > 0) return Refuse(running.Now, codes);

        var due = Outcome.Due(Rules, running.Request);
        // Only a forced end is accepted.
        var forced = fresh.Select(change => (SimTime?)change.Effective).Min();
        if (forced is { } minute && minute <= due) return (Without(battle), draws, Outcome.Force(running.Request, minute));
        if (to < due)
        {
            // No change is left here: each would have ended the battle.
            return (this with { Running = Running.SetItem(battle, running with { Now = to }) }, draws, new([], null, to, to.Plus(1), [], []));
        }
        var (after, result) = Outcome.Resolve(Rules, running.Request, due, draws);
        return (Without(battle), after, result);

        (Engagements, IBattleDraws, BattleAdvanced) Refuse(SimTime now, ImmutableArray<string> reasons) => (this, draws, new(reasons, null, now, null, [], []));
    }

    private Engagements Without(string battle) => this with { Running = Running.Remove(battle) };

    private static ImmutableArray<string> Refusals(Engagement running, SimTime to, ImmutableArray<BattleChange> changes)
    {
        var codes = ImmutableSortedSet.CreateBuilder<string>(StringComparer.Ordinal);
        if (to <= running.Now || to > running.Request.LatestEnd) codes.Add(BattleCodes.ToMinuteRange);
        for (var n = 0; n < changes.Length; n++)
        {
            var change = changes[n];
            if (change.Number != running.LastChange + 1 + n) codes.Add(BattleCodes.ChangeGap);
            if (change.Effective <= running.Now || change.Effective > to) codes.Add(BattleCodes.EffectiveMinuteRange);
            if (change.Kind is BattleWords.Reinforcement or BattleWords.OrderChange or BattleWords.Recall) codes.Add(BattleCodes.ReservedChangeKind);
            else if (change.Kind != BattleWords.ForceEnd) codes.Add(BattleCodes.UnknownChangeKind);
        }
        return [.. codes];
    }
}
