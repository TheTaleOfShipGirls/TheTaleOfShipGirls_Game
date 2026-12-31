using System.Collections.Immutable;
using System.Globalization;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.People;
using Maritime.Simulation.World;

namespace Maritime.Simulation;

/// <summary>
/// Orders that somebody wrote beforehand, as plain words in a file. Here they become commands, and here they are carried out. See
/// docs/plans/dated-orders.md.
/// </summary>
internal sealed class WrittenOrders(Scenario scenario, Offices offices, OrderRules rules, SupplyRules supply)
{
    // The place in a file means nothing.
    private readonly ImmutableArray<DatedOrder> dated = [.. (scenario.Details?.Orders ?? []).OrderBy(x => x.Id, StringComparer.Ordinal)];

    /// <summary>
    /// A day has closed in this minute. Each order whose days have come and that was not carried out yet is tried. One that is not
    /// possible leaves no trace, or a year of waiting would fill the record.
    /// </summary>
    public CampaignState Try(CampaignState state, SimTime now)
    {
        var day = History.DayOf(now);
        foreach (var order in dated)
            if (order.FromDay <= day && !(order.UntilDay < day) && !state.Written.Contains(order.Id) && TryAll(state, now, order.Office, [order.Effect.AsWritten()]) is (var next, null))
            {
                state = next with { Written = next.Written.Add(order.Id) };
                // The close looks for standing shipments before this. One that was set just now sails with the others.
                if (!state.Stores.Shipments.IsEmpty) state = supply.SailToday(state, now);
            }
        return state;
    }

    /// <summary>Whether a save can say that these were carried out.</summary>
    public bool Fits(CampaignState state, SimTime now) => state.Written.All(id => dated.Any(x => x.Id == id && x.FromDay <= History.DayOf(now)));

    /// <summary>
    /// Carry out all of these in turn, each on what the ones before it left, or none. With the code of the first that is refused comes
    /// the state as it was.
    /// </summary>
    /// <param name="office">A leader's. She tells the post that a command belongs to, so it may be vacant.</param>
    public (CampaignState State, string? Refusal) TryAll(CampaignState state, SimTime now, string office, IEnumerable<EventEffect> effects)
    {
        var next = state;
        foreach (var effect in effects)
        {
            if (CommandOf(effect) is not { } command) return (state, OrderCodes.Command);
            var issuer = IssuerOf(office, command);
            var order = new Order(issuer, (next.LastOrders.GetValueOrDefault(issuer)?.Number ?? 0) + 1, command) { InstructedBy = issuer == office ? null : office, DecidedBy = Decider.Ai };
            (next, var refusal) = rules.TryOne(next with { LastOrders = next.LastOrders.SetItem(issuer, order) }, now, order);
            if (refusal is not null) return (state, refusal);
        }
        return (next, null);
    }

    private string IssuerOf(string office, Command command) => command switch
    {
        MoveFleet move => offices.PostOf(move.Fleet.Value),
        StayAt stay => offices.PostOf(stay.Fleet.Value),
        SendCargo send => offices.PostOf(send.From.Value),
        SetShipment set => offices.PostOf(set.From.Value),
        LayDownHull lay => offices.PostOf(lay.Station.Value),
        _ => office
    };

    /// <summary>The command that these words mean, or null. This is the whole list of what can be written.</summary>
    public static Command? CommandOf(EventEffect effect)
    {
        var values = effect.Values.ToDictionary(x => x.Name, x => x.Value, StringComparer.Ordinal);
        return (effect.Module, effect.Command) switch
        {
            ("Operations", "move-fleet") when Has("fleet", "from", "to") => new MoveFleet(new(values["fleet"]), new(values["from"]), new(values["to"])),
            ("Operations", "stay") when Has("fleet", "from", "waters", "days") && Days() is { } days => new StayAt(new(values["fleet"]), new(values["from"]), new(values["waters"]), days),
            ("Government", "admit") when Has("guest") => new SetAccess(values["guest"], true),
            ("Economy", "send-cargo") when Has("from", "to", "good", "amount") && Amount() is { } sent => new SendCargo(new(values["from"]), new(values["to"]), new(new Dictionary<string, long> { [values["good"]] = sent })),
            ("Economy", "set-shipment") when Has("from", "to", "good", "amount") && Amount() is { } daily => new SetShipment(new(values["from"]), new(values["to"]), values["good"], daily),
            ("Economy", "lay-down") when Has("station", "hull", "fleet") => new LayDownHull(new(values["station"]), values["hull"], new(values["fleet"])),
            _ => null
        };

        bool Has(params string[] names) => values.Count == names.Length && Array.TrueForAll(names, values.ContainsKey);
        int? Days() => int.TryParse(values["days"], NumberStyles.None, CultureInfo.InvariantCulture, out var days) && days is > 0 and <= Operations.Stay.MostDays ? days : null;
        long? Amount() => long.TryParse(values["amount"], NumberStyles.None, CultureInfo.InvariantCulture, out var amount) && amount is > 0 and <= EconomyRules.Most ? amount : null;
    }

    /// <summary>Whether each order of a scenario could be carried out on some day. One that never can is a mistake in the file.</summary>
    public static bool AreValid(ScenarioV2 file, WorldMap map, EconomyRules economy)
    {
        var wars = Wars.At(file, SimTime.Limit);
        return (file.Orders ?? []).All(x => x is { FromDay: >= 1, Office: not null, Effect: { Module: not null, Command: not null, Values: { } values } } && !(x.UntilDay < x.FromDay)
            && values.Values.All(value => value is not null) && file.Governments.FirstOrDefault(y => y.Leader is not null && Offices.LeaderOf(y.Id) == x.Office)?.Id is { } own
            && CommandOf(x.Effect.AsWritten()) is { } command && IsPossible(command, own)
            // The war has begun before the first try.
            && !Others(command).Any(other => other is not null && wars.AreEnemies(own, other, new(Math.Min(x.FromDay * (long)SimTime.MinutesPerDay, SimTime.Limit.Minutes)))));

        string?[] Others(Command command) => command switch
        {
            SetAccess access => [access.Guest],
            MoveFleet move => [GovernmentOf(move.From), GovernmentOf(move.To)],
            // Nobody is asked for the waters. The port is where she comes back to.
            StayAt stay => [GovernmentOf(stay.From)],
            SendCargo { To: var to } => [GovernmentOf(to)],
            SetShipment { To: var to } => [GovernmentOf(to)],
            _ => []
        };
        string? GovernmentOf(StationId station) => file.Stations.FirstOrDefault(x => x.Id == station.Value)?.Government;

        bool IsPossible(Command command, string own) => command switch
        {
            MoveFleet move => IsFleet(move.Fleet, own) && IsWay(move.From, move.To),
            StayAt stay => IsFleet(stay.Fleet, own) && map.Contains(stay.From) && map.Contains(stay.Waters) && Operations.Fleet.StayDistance(map, stay.From, stay.Waters) is not null,
            SetAccess access => access.Guest != own && file.Governments.Any(x => x.Id == access.Guest),
            // All of it sails at once. A shipment can send a part.
            SendCargo send => send.Goods.Amounts.Single() is var cargo && IsCargo(send.From, send.To, cargo.Key, own) && cargo.Value <= Duty.MostLoading(file.Fitness, economy.ShippingFrom(send.From)),
            SetShipment set => IsCargo(set.From, set.To, set.Good, own),
            LayDownHull lay => IsPort(lay.Station, own) && economy.Stations[lay.Station].HasYard && economy.Hulls.ContainsKey(lay.Hull) && IsFleet(lay.Fleet, own),
            _ => false
        };
        bool IsFleet(FleetId fleet, string own) => file.Fleets.Any(x => x.Id == fleet.Value && x.Government == own);
        bool IsPort(StationId station, string own) => file.Stations.Any(x => x.Id == station.Value && x.Government == own);
        bool IsWay(StationId from, StationId to) => from != to && map.Contains(from) && map.Contains(to) && map.Distance(from, to) is not null;
        bool IsCargo(StationId from, StationId to, string good, string own) => IsPort(from, own) && IsWay(from, to) && economy.Goods.Contains(good) && economy.ShippingFrom(from) > 0;
    }
}
