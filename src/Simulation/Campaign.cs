using System.Collections.Immutable;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.Operations;
using Maritime.Simulation.World;

namespace Maritime.Simulation;

/// <summary>
/// One running campaign and its only writer. Hosts give orders, advance time and read views.
/// Not safe for concurrent use.
/// </summary>
public sealed class Campaign
{
    private readonly WorldMap map;
    private readonly string scenario;
    private CampaignState state;

    private Campaign(WorldMap map, string scenario, CampaignState state) =>
        (this.map, this.scenario, this.state) = (map, scenario, state);

    /// <exception cref="InvalidDataException">The scenario is invalid. The message is its code.</exception>
    public static Campaign Start(Scenario scenario, ulong seed)
    {
        RequirePlayable(scenario);
        return new(new WorldMap(scenario), StateCodec.Fingerprint(scenario), new(
            Schedule<CampaignEvent>.Empty,
            new RandomStreams(seed),
            Fleet.From(scenario),
            ImmutableSortedDictionary.Create<string, Order>(StringComparer.Ordinal),
            []));
    }

    /// <exception cref="InvalidDataException">
    /// The scenario is invalid, or the save cannot be used with it. The message is the code. Nothing is changed.
    /// </exception>
    public static Campaign Load(Scenario scenario, ReadOnlyMemory<byte> save)
    {
        RequirePlayable(scenario);
        var map = new WorldMap(scenario);
        var fingerprint = StateCodec.Fingerprint(scenario);
        return new(map, fingerprint, StateCodec.Read(save, scenario, fingerprint, map));
    }

    /// <remarks>Fuel and offices have no rules yet. Ignoring them would give wrong results that look right.</remarks>
    private static void RequirePlayable(Scenario scenario)
    {
        ScenarioCheck.Inspect(scenario);
        if (scenario.Details is not null) throw new InvalidDataException("RULES");
    }

    /// <summary>The complete campaign at the last finished minute, including orders still pending.</summary>
    public byte[] Save() => StateCodec.Write(StateCodec.Encode(scenario, state));

    internal CampaignState State => state;

    public SimTime Now => state.Schedule.Now;

    /// <summary>Queue an order for the next minute. The same order twice is reported and applied once.</summary>
    public Submission Submit(Order order)
    {
        if (string.IsNullOrWhiteSpace(order.Issuer) || !PlainText.CanBeSaved(order.Issuer)) return new(OrderCodes.Issuer);
        // Refuse now what could never be handled later.
        if (order.Command is not DispatchEscort dispatch) return new(OrderCodes.Command);
        if (!(PlainText.CanBeSaved(dispatch.Escort.Value) && PlainText.CanBeSaved(dispatch.Destination.Value)))
            return new(OrderCodes.Text);
        var last = state.LastOrders.GetValueOrDefault(order.Issuer);
        var expected = (last?.Number ?? 0) + 1;
        if (order.Number > expected) return new(OrderCodes.Gap);
        if (order == last) return new(OrderCodes.Duplicate);
        if (order.Number == last?.Number) return new(OrderCodes.Conflict);
        if (order.Number < expected) return new(OrderCodes.Stale);
        state = state with
        {
            Schedule = state.Schedule.Add(Now.Plus(1), Phase.Command, order.Issuer, new OrderDue(order)),
            LastOrders = state.LastOrders.SetItem(order.Issuer, order)
        };
        return default;
    }

    /// <summary>The next number this issuer must use.</summary>
    public long NextNumber(string issuer) => (state.LastOrders.GetValueOrDefault(issuer)?.Number ?? 0) + 1;

    /// <summary>
    /// The code that would refuse this command if it were given now, or null. An order acts in the next
    /// minute, after its escort may have arrived. Orders still waiting are ignored.
    /// </summary>
    public string? Preview(Command command)
    {
        if (command is not DispatchEscort { Escort: var escort, Destination: var destination })
            return OrderCodes.Command;
        var next = Now.Plus(1);
        var fleet = escort.Value is not null && state.Fleet.Escorts.TryGetValue(escort, out var found) && found.Voyage?.Arrives == next
            ? state.Fleet.Arrive(escort, next)
            : state.Fleet;
        return fleet.Refusal(map, escort, destination);
    }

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
        [.. state.Schedule.Pending.Values.OfType<OrderDue>().Select(due => due.Order)],
        state.Log);

    /// <summary>Identifies the complete state. Equal campaigns have equal checksums on every platform.</summary>
    public string Checksum() => StateCodec.Checksum(StateCodec.Encode(scenario, state));

    private CampaignState Handle(CampaignState before, SimTime now, CampaignEvent item)
    {
        switch (item)
        {
            case OrderDue { Order: { Command: DispatchEscort dispatch } order }:
                if (before.Fleet.Refusal(map, dispatch.Escort, dispatch.Destination) is { } code)
                    return before with { Log = before.Log.Add(new OrderRefused(now, order, code)) };
                var (sailing, voyage) = before.Fleet.Depart(map, dispatch.Escort, dispatch.Destination, now);
                return before with
                {
                    Fleet = sailing,
                    Schedule = before.Schedule.Add(voyage.Arrives, Phase.Completion, dispatch.Escort.Value,
                        new EscortDue(dispatch.Escort)),
                    Log = before.Log.Add(new OrderCarriedOut(now, order))
                };
            case EscortDue { Escort: var escort }:
                var docked = before.Fleet.Arrive(escort, now);
                return before with
                {
                    Fleet = docked,
                    Log = before.Log.Add(new EscortArrived(now, escort, docked.Escorts[escort].Station!.Value))
                };
            default:
                throw new NotSupportedException(item.GetType().Name);
        }
    }
}
