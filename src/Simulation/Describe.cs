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
        EscortDeparted { Waters: { } waters } gone => $"{gone.Escort} leaves {gone.From} for the waters of {waters} with {gone.Fuel} t, back {gone.Planned}",
        EscortDeparted gone => $"{gone.Escort} leaves {gone.From} for {gone.To} with {gone.Fuel} t, due {gone.Planned}",
        ConvoyDelayed delayed => $"{delayed.Convoy} is delayed by {delayed.Disruption}, now due {delayed.Arrives}",
        DisruptionIgnored ignored => $"{ignored.Disruption} has no effect",
        LotsDrawn lots => $"Lots decide who takes fuel first: {string.Join(", ", lots.Offices)}",
        EscortArrived arrived => $"{arrived.Escort} arrives at {arrived.Station}",
        _ => throw new NotSupportedException(entry.GetType().Name)
    };

    /// <summary>Which days are kept, or null if nothing was cut.</summary>
    public static string? History(CampaignView view) => view.History is { FromDay: { } from } kept
        ? $"Kept from Day {from}: {Math.Max(0, view.Now.Minutes / SimTime.MinutesPerDay + 1 - from)} of {kept.Period} days before today{(kept.IsShorter ? ", because of the number of records" : "")}." : null;

    private static string Mark(Order order) => order.InstructedBy is not null ? " on instruction" : order.AskedLeader is not null ? " by default" : "";

    internal static string Command(Command command) => command switch
    {
        DispatchEscort dispatch => $"{dispatch.Escort} to {dispatch.Destination}",
        SailConvoy sail => $"{sail.Convoy} with {string.Join(", ", sail.Escorts)}",
        MoveFleet move => $"{move.Fleet} from {move.From} to {move.To}",
        StayAt stay => $"{stay.Fleet} from {stay.From} stays in the waters of {stay.Waters} for {stay.Days} days",
        RecallFleet recall => $"{recall.Fleet} is called back from the waters of {recall.Waters}",
        SetFuelReserve reserve => $"{reserve.Station} keeps {reserve.Tonnes} t",
        SetReserve reserve => $"{reserve.Station} keeps {reserve.Amount} of {reserve.Good}",
        LayDownHull lay => $"{lay.Station} lays down {lay.Hull} for {lay.Fleet}",
        SetShipment { Amount: 0 } set => $"{set.From} ends its shipments of {set.Good} to {set.To}",
        SetShipment set => $"{set.From} sends {set.Amount} {set.Good} to {set.To} every day",
        SendCargo send => $"{send.From} sends {send.Goods} to {send.To}",
        BeginProject begin => $"the project begins, for {begin.Station}",
        SetFleetPriority priority => $"{priority.Fleet} has priority {priority.Priority}",
        SetFleetDelegation delegation => $"{delegation.Fleet} is {(delegation.IsDelegated ? "delegated" : "limited")}",
        SetAccess access => $"{access.Guest} may {(access.IsAllowed ? "use our stations" : "no longer use our stations")}",
        AppointOfficer appoint => $"{appoint.Officer} takes {appoint.Post}",
        AnswerLetter answer => $"{answer.Letter} answered: {PeopleRules.Code(answer.Answer)}",
        _ => throw new NotSupportedException(command.GetType().Name)
    };

    /// <summary>For checks and debugging. It prints every fact the observer has.</summary>
    public static string Report(Report report)
    {
        var facts = report.Facts;
        (string Name, object? Value)[] parts =
        [
            ("subject", facts.Subject), ("against", facts.Against), ("outcome", facts.Outcome), ("person", facts.Person), ("ship", facts.Ship), ("from", facts.From), ("to", facts.To), ("waters", facts.Waters), ("until", facts.Until),
            ("station", facts.Station), ("convoy", facts.Convoy), ("asked", facts.Asked), ("supplied", facts.Supplied), ("planned", facts.Planned),
            ("deadline", facts.Deadline), ("fuel", facts.Fuel), ("left", facts.FuelLeft), ("good", facts.Good), ("goods", facts.Goods), ("leaves", facts.Left), ("missing", facts.Missing), ("days", facts.Days), ("fleet", facts.Fleet), ("battle", facts.Battle), ("zone", facts.Zone), ("enemies", facts.Enemies), ("hull", facts.HullPoints), ("before", facts.HullBefore), ("office", facts.Office), ("given", facts.Given), ("order", report.OrderNumber)
        ];
        return $"{report.Number}. {report.Time}  {PeopleRules.Code(report.Kind)} {report.Reason}"
            + (report.Told == report.Time ? "" : $" | told {report.Told}")
            + string.Concat(parts.Where(part => part.Value is not null).Select(part => $" | {part.Name} {part.Value}"));
    }
}
