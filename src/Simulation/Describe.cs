namespace Maritime.Simulation;

/// <summary>Plain English lines shared by both hosts.</summary>
public static class Describe
{
    public static string Entry(CampaignEntry entry) => $"{entry.Time}  " + entry switch
    {
        OrderCarriedOut { Order: { Command: DispatchEscort d } order } => $"{d.Escort} sails for {d.Destination}, ordered by {order.Issuer}{Mark(order)}",
        OrderCarriedOut { Order: var order } => $"{order.Issuer}{Mark(order)} orders: {Command(order.Command)}",
        OrderRefused { Order: { Command: DispatchEscort d } order } refused => $"{order.Issuer}{Mark(order)} could not send {d.Escort} to {d.Destination}: {refused.Code}",
        OrderRefused { Order: var order } refused => $"{order.Issuer}{Mark(order)} could not order: {Command(order.Command)}: {refused.Code}",
        OrderReplaced replaced => $"{replaced.Order.Issuer} replaced order {replaced.Order.Number} by order {replaced.By}",
        EscortDeparted gone => $"{gone.Escort} leaves {gone.From} for {gone.To} with {gone.Fuel} t, due {gone.Planned}",
        ConvoyDelayed delayed => $"{delayed.Convoy} is delayed by {delayed.Disruption}, now due {delayed.Arrives}",
        DisruptionIgnored ignored => $"{ignored.Disruption} has no effect",
        LotsDrawn lots => $"Lots decide who takes fuel first: {string.Join(", ", lots.Offices)}",
        EscortArrived arrived => $"{arrived.Escort} arrives at {arrived.Station}",
        _ => throw new NotSupportedException(entry.GetType().Name)
    };

    private static string Mark(Order order) => order.IsInstruction ? " on instruction" : "";

    private static string Command(Command command) => command switch
    {
        DispatchEscort dispatch => $"{dispatch.Escort} to {dispatch.Destination}",
        SailConvoy sail => $"{sail.Convoy} with {string.Join(", ", sail.Escorts)}",
        SetFuelReserve reserve => $"{reserve.Station} keeps {reserve.Tonnes} t",
        SetFleetPriority priority => $"{priority.Fleet} has priority {priority.Priority}",
        _ => throw new NotSupportedException(command.GetType().Name)
    };
}
