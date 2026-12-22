namespace Maritime.Simulation;

/// <summary>Plain English lines shared by both hosts.</summary>
public static class Describe
{
    public static string Entry(CampaignEntry entry) => $"{entry.Time}  " + entry switch
    {
        OrderCarriedOut { Order: { Command: DispatchEscort d } order } => $"{d.Escort} sails for {d.Destination}, ordered by {order.Issuer}",
        OrderRefused { Order: { Command: DispatchEscort d } order } refused => $"{order.Issuer} could not send {d.Escort} to {d.Destination}: {refused.Code}",
        EscortArrived arrived => $"{arrived.Escort} arrives at {arrived.Station}",
        _ => throw new NotSupportedException(entry.GetType().Name)
    };
}
