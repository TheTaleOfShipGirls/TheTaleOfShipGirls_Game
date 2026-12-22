using System.Collections.Immutable;
using Maritime.Simulation.Authority;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.Supply;
using Maritime.Simulation.World;

namespace Maritime.Simulation;

/// <summary>
/// One running campaign and its only writer. Hosts give orders, advance time and read views.
/// Not safe for concurrent use.
/// </summary>
public sealed class Campaign
{
    private readonly Offices offices;
    private readonly OrderRules rules;
    private readonly ImmutableSortedDictionary<string, Disruption> disruptions;
    private readonly string fingerprint;
    private CampaignState state;

    private Campaign(Scenario scenario, WorldMap map, string fingerprint, CampaignState state)
    {
        offices = new(scenario.Details);
        rules = new(map, offices);
        disruptions = (scenario.Details?.Fixture?.Disruptions ?? []).ToImmutableSortedDictionary(x => x.Id, x => x, StringComparer.Ordinal);
        (this.fingerprint, this.state) = (fingerprint, state);
    }

    /// <exception cref="InvalidDataException">The scenario is invalid. The message is its code.</exception>
    public static Campaign Start(Scenario scenario, ulong seed)
    {
        ScenarioCheck.Inspect(scenario);
        return new(scenario, new(scenario), StateCodec.Fingerprint(scenario), new(
            Schedule<CampaignEvent>.Empty,
            new RandomStreams(seed),
            Fleet.From(scenario),
            ImmutableSortedDictionary.Create<string, Order>(StringComparer.Ordinal),
            [],
            [],
            Convoys.From(scenario),
            FuelStores.From(scenario),
            ImmutableSortedDictionary.Create<string, int>(StringComparer.Ordinal),
            ImmutableSortedSet.Create<string>(StringComparer.Ordinal)));
    }

    /// <exception cref="InvalidDataException">
    /// The scenario is invalid, or the save cannot be used with it. The message is the code. Nothing is changed.
    /// </exception>
    public static Campaign Load(Scenario scenario, ReadOnlyMemory<byte> save)
    {
        ScenarioCheck.Inspect(scenario);
        var map = new WorldMap(scenario);
        var fingerprint = StateCodec.Fingerprint(scenario);
        return new(scenario, map, fingerprint, StateCodec.Read(save, scenario, fingerprint, map));
    }

    /// <summary>The complete campaign at the last finished minute, including orders still pending.</summary>
    public byte[] Save() => StateCodec.Write(StateCodec.Encode(fingerprint, state));

    internal CampaignState State => state;

    public SimTime Now => state.Schedule.Now;

    /// <summary>Queue an order for the next minute. The same order twice is reported and applied once.</summary>
    public Submission Submit(Order order)
    {
        if (string.IsNullOrWhiteSpace(order.Issuer) || !PlainText.CanBeSaved(order.Issuer)) return new(OrderCodes.Issuer);
        // Refuse now what could never be handled later.
        if (offices.Exist && offices.Find(order.Issuer) is null) return new(OrderCodes.Issuer);
        if (!IsKnown(order.Command)) return new(OrderCodes.Command);
        if (!Texts(order.Command).All(PlainText.CanBeSaved)) return new(OrderCodes.Text);
        // Only a station or fleet can be instructed.
        if (order.IsInstruction && offices.Find(order.Issuer) is not { Kind: not OfficeKind.Leader })
            return new(OrderCodes.Instruction);
        var last = state.LastOrders.GetValueOrDefault(order.Issuer);
        var expected = (last?.Number ?? 0) + 1;
        if (order.Number > expected) return new(OrderCodes.Gap);
        if (order == last) return new(OrderCodes.Duplicate);
        if (order.Number == last?.Number) return new(OrderCodes.Conflict);
        if (order.Number < expected) return new(OrderCodes.Stale);
        state = state with
        {
            Schedule = state.Waiting.IsEmpty ? state.Schedule.Add(Now.Plus(1), Phase.Command, "", new OrdersDue()) : state.Schedule,
            Waiting = state.Waiting.Add(order),
            LastOrders = state.LastOrders.SetItem(order.Issuer, order)
        };
        return default;
    }

    /// <summary>Start a scripted disruption. It strikes in the next minute, once.</summary>
    public Submission Disrupt(string disruption)
    {
        if (disruption is null || !disruptions.ContainsKey(disruption)) return new(OrderCodes.UnknownDisruption);
        if (state.Disruptions.Contains(disruption)) return new(OrderCodes.DisruptionUsed);
        state = state with
        {
            Schedule = state.Schedule.Add(Now.Plus(1), Phase.Loss, disruption, new DisruptionDue(disruption)),
            Disruptions = state.Disruptions.Add(disruption)
        };
        return default;
    }

    /// <summary>The next number this issuer must use.</summary>
    public long NextNumber(string issuer) => (state.LastOrders.GetValueOrDefault(issuer)?.Number ?? 0) + 1;

    /// <summary>
    /// The code that would refuse this command if it were given now, or null. An order acts in the next
    /// minute, after its escorts may have arrived. Orders still waiting are ignored. Name an office to
    /// check its authority too.
    /// </summary>
    public string? Preview(Command command, string? office = null)
    {
        if (!IsKnown(command)) return OrderCodes.Command;
        if (Texts(command).Contains(null)) return OrderCodes.Text;
        var next = Now.Plus(1);
        var ships = command switch { DispatchEscort one => [one.Escort], SailConvoy sail => sail.Escorts, _ => ImmutableArray<EscortId>.Empty };
        var fleet = ships.Distinct().Where(ship => state.Fleet.Escorts.TryGetValue(ship, out var found) && found.Voyage?.Arrives == next)
            .Aggregate(state.Fleet, (moved, ship) => moved.Arrive(ship, next));
        return rules.Refusal(state with { Fleet = fleet }, office, command);
    }

    /// <summary>A v1 world has no fuel, convoys or offices to command.</summary>
    private bool IsKnown(Command command) =>
        command is DispatchEscort || (offices.Exist && command is SailConvoy or SetFuelReserve or SetFleetPriority);

    private static IEnumerable<string?> Texts(Command command) => command switch
    {
        DispatchEscort dispatch => [dispatch.Escort.Value, dispatch.Destination.Value],
        SailConvoy sail => [sail.Convoy.Value, .. sail.Escorts.Select(ship => ship.Value)],
        SetFuelReserve reserve => [reserve.Station.Value],
        SetFleetPriority priority => [priority.Fleet.Value],
        _ => throw new NotSupportedException(command.GetType().Name)
    };

    /// <summary>Finish every minute up to the target. On an unexpected error nothing changes.</summary>
    public void AdvanceTo(SimTime target)
    {
        if (target < Now || target > SimTime.Limit) throw new ArgumentOutOfRangeException(nameof(target));
        var next = state;
        while (next.Schedule.Take(target) is { } due)
        {
            next = Handle(next with { Schedule = due.Remaining }, due.Key.Time, due.Item);
        }
        state = next with { Schedule = next.Schedule.FinishAt(target) };
    }

    public CampaignView View() => new(
        Now,
        [.. state.Fleet.Escorts.Select(pair => new EscortView(pair.Key, pair.Value.Station,
            pair.Value.Voyage is { } v ? new(v.From, v.To, v.Departed, v.Arrives) : null))],
        state.Waiting,
        state.Log,
        [.. state.Fuel.Stations.Select(pair => new StationView(pair.Key, pair.Value.Tonnes, pair.Value.Reserve))],
        [.. state.Convoys.Plans.Select(pair => View(pair.Key, pair.Value, state.Convoys.Voyages.GetValueOrDefault(pair.Key)))]);

    private static ConvoyView View(ConvoyId id, Convoy plan, ConvoyVoyage? voyage) => new(
        id, new(plan.From), new(plan.To), voyage is null ? [.. plan.Escorts.Select(ship => new EscortId(ship)).Order()] : voyage.Escorts,
        voyage?.Departed, voyage?.Arrives.Plus(-voyage.Delay), voyage?.Arrives);

    /// <summary>Identifies the complete state. Equal campaigns have equal checksums on every platform.</summary>
    public string Checksum() => StateCodec.Checksum(StateCodec.Encode(fingerprint, state));

    private CampaignState Handle(CampaignState before, SimTime now, CampaignEvent item)
    {
        switch (item)
        {
            case OrdersDue:
                return rules.CarryOut(before, now);
            case EscortDue { Escort: var escort }:
                var docked = before.Fleet.Arrive(escort, now);
                return before with
                {
                    Fleet = docked,
                    Log = before.Log.Add(new EscortArrived(now, escort, docked.Escorts[escort].Station!.Value))
                };
            case ConvoyDue { Convoy: var convoy }:
                var ships = before.Convoys.Voyages[convoy].Escorts;
                return before with
                {
                    Fleet = ships.Aggregate(before.Fleet, (fleet, ship) => fleet.Arrive(ship, now)),
                    Log = before.Log.AddRange(ships.Select(ship =>
                        new EscortArrived(now, ship, new(before.Convoys.Plans[convoy].To))))
                };
            case DisruptionDue { Disruption: var id }:
                var struck = new ConvoyId(disruptions[id].Convoy);
                if (!before.Convoys.IsAtSea(struck, now))
                    return before with { Log = before.Log.Add(new DisruptionIgnored(now, id)) };
                var (convoys, slowed, arrives) = before.Convoys.Postpone(before.Fleet, struck, disruptions[id].Delay, now);
                return before with
                {
                    Convoys = convoys,
                    Fleet = slowed,
                    Schedule = before.Schedule.Move(new ConvoyDue(struck), arrives),
                    Log = before.Log.Add(new ConvoyDelayed(now, struck, id, arrives))
                };
            default:
                throw new NotSupportedException(item.GetType().Name);
        }
    }
}
