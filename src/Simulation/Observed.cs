using System.Collections.Immutable;

namespace Maritime.Simulation;

/// <summary>Fuel is what the whole departure of this ship took.</summary>
public sealed record SeenDeparture(string Ship, long Minute, long Fuel);
public sealed record SeenArrival(string Ship, long Minute, string Station);
public sealed record SeenDelay(string Convoy, long Minute, long Minutes);
public sealed record SeenCommitment(string Id, string Kind, string By, string To, long Due, string Outcome, bool IsMakersFault, bool IsSettled);
public sealed record SeenPromise(string Id, long Deadline, string Outcome, int Asked, int Supplied);
public sealed record SeenLetter(string Id, string From, string To, long Sent, long ReplyBy, string? Answer);
public sealed record SeenTrust(string From, string To, int Value, string Shown);
public sealed record SeenEntry(string Person, long Minute, string Kind, string? Outcome, string Reason);

/// <summary>Only with an economy. Reserve is what the station keeps back.</summary>
public sealed record SeenStock(string Station, string Good, long Amount, long Reserve);
public sealed record SeenShortage(string Station, string Code, string Good, long Since);

/// <summary>Result is CARRIED_OUT, REPLACED, WAITING or the code of a refusal. An order that waits has no minute.</summary>
public sealed record SeenOrder(string Office, long Number, string? InstructedBy, string? AskedLeader, string DecidedBy, string Order, long? Minute, string Result);

/// <summary>One that lasts, since that minute.</summary>
public sealed record SeenBattle(string Zone, long Since, string One, string Other);

/// <summary>From is the first day that is kept, or null if nothing was cut. Limit is PERIOD or RECORDS: what cut the days before it.</summary>
public sealed record SeenHistory(long? From, long Period, string? Limit);

/// <summary>
/// Everything a check needs to know about one campaign, in plain values. The command line prints it, and others
/// read that: contracts/README.md says which fields they may rely on. It holds hidden facts such as trust
/// numbers, so it is for tests and the command line and never for a player's screen.
/// </summary>
public sealed record Observed(
    int StateVersion,
    long Minute,
    SeenHistory History,
    IReadOnlyDictionary<string, string> Places,
    IReadOnlyDictionary<string, long> Fuel,
    IReadOnlyList<SeenStock> Stocks,
    IReadOnlyList<SeenShortage> Shortages,
    IReadOnlyList<SeenDeparture> Departures,
    IReadOnlyList<SeenArrival> Arrivals,
    IReadOnlyList<SeenDelay> Delays,
    IReadOnlyList<SeenCommitment> Commitments,
    IReadOnlyList<SeenPromise> Promises,
    IReadOnlyList<SeenLetter> Letters,
    IReadOnlyList<SeenTrust> Trust,
    IReadOnlyList<SeenEntry> Journal,
    IReadOnlyList<SeenOrder> Orders,
    IReadOnlyDictionary<string, long> HullPoints,
    IReadOnlyList<string> Sunk,
    IReadOnlyDictionary<string, long> Guns,
    IReadOnlyList<SeenBattle> Battles,
    IReadOnlyDictionary<string, string> Zones,
    IReadOnlyDictionary<string, IReadOnlyList<string>> Reports)
{
    public static Observed Of(Campaign campaign, Scenario scenario)
    {
        var view = campaign.View();
        // The plan stands in for a departure that was cut.
        var arrivals = view.Convoys.Where(x => x.Planned is not null).ToDictionary(x => x.Id, x => x.Planned!.Value);
        var delays = new List<SeenDelay>();
        foreach (var entry in view.Log)
        {
            if (entry is EscortDeparted { Convoy: { } sailed } gone) arrivals[sailed] = gone.Planned;
            if (entry is not ConvoyDelayed late) continue;
            delays.Add(new(late.Convoy.Value, late.Time.Minutes, late.Arrives.Minutes - arrivals[late.Convoy].Minutes));
            arrivals[late.Convoy] = late.Arrives;
        }
        var people = (scenario.Details?.Characters ?? []).Select(x => x.Id).Order(StringComparer.Ordinal).ToList();
        var observers = people.Concat((scenario.Details?.Posts ?? []).Select(x => x.Id))
            .Concat((scenario.Details?.Governments ?? []).Select(x => Government.Offices.LeaderOf(x.Id)));
        return new(
            2,
            view.Now.Minutes,
            new(view.History.FromDay, view.History.Period, view.History.FromDay is null ? null : view.History.IsShorter ? "RECORDS" : "PERIOD"),
            PlacesIn(view),
            view.Stations.ToImmutableSortedDictionary(x => x.Id.Value, x => x.Fuel, StringComparer.Ordinal),
            scenario.Details?.Economy is null ? [] : [.. campaign.State.Stores.Stations.SelectMany(x => x.Value.Stock.Select(stock => new SeenStock(x.Key.Value, stock.Key, stock.Value, x.Value.Reserve[stock.Key])))],
            [.. campaign.State.Daybook.Troubles.Select(x => new SeenShortage(x.Station, x.Code, x.Good, x.Since))],
            [.. view.Log.OfType<EscortDeparted>().Select(x => new SeenDeparture(x.Escort.Value, x.Time.Minutes, x.Fuel))],
            [.. view.Log.OfType<EscortArrived>().Select(x => new SeenArrival(x.Escort.Value, x.Time.Minutes, x.Station.Value))],
            delays,
            [.. view.People.Commitments.Select(x => new SeenCommitment(x.Id, Code(x.Kind), x.By, x.To, x.Due.Minutes, Code(x.Outcome), x.IsMakersFault, x.IsSettled))],
            [.. view.People.Promises.Select(x => new SeenPromise(x.Id, x.Deadline.Minutes, Code(x.Outcome), x.Asked, x.Supplied))],
            [.. view.People.Letters.Select(x => new SeenLetter(x.Id, x.From, x.To, x.Sent.Minutes, x.ReplyBy.Minutes, x.Answer is { } answer ? Code(answer) : null))],
            [.. campaign.State.Society.Trusts.Values.Select(x => new SeenTrust(x.From, x.To, x.Value,
                Code(view.People.Standings.Single(shown => (shown.From, shown.To) == (x.From, x.To)).Standing)))],
            [.. people.SelectMany(person => campaign.Reports(person)
                .Where(x => x.Facts.Person == person && x.Kind is EventKind.Departed or EventKind.Delayed or EventKind.CommitmentJudged)
                .Select(x => new SeenEntry(person, x.Time.Minutes, Code(x.Kind), x.Facts.Outcome, x.Reason)))],
            [.. view.Log.Select(Order).OfType<SeenOrder>(), .. view.Pending.Select(x => Order(x, null, "WAITING"))],
            campaign.State.Fleet.Damaged.ToImmutableSortedDictionary(x => x.Key.Value, x => x.Value, StringComparer.Ordinal),
            [.. campaign.State.Fleet.Sunk.Select(x => x.Value)],
            campaign.State.Guns.ToImmutableSortedDictionary(x => x.Key.Value, x => x.Value, StringComparer.Ordinal),
            campaign.State.Battles is { } battles ? [.. ZoneRules.Save(battles).Select(x => new SeenBattle(x.Zone, x.Since, x.One, x.Other))] : [],
            campaign.State.Holders,
            observers.Select(id => (id, Lines: (IReadOnlyList<string>)[.. campaign.Reports(id).Select(Describe.Report)])).Where(x => x.Lines.Count > 0)
                .ToImmutableSortedDictionary(x => x.id, x => x.Lines, StringComparer.Ordinal));
    }

    /// <summary>A station, or both ends of the voyage of a ship at sea.</summary>
    internal static IReadOnlyDictionary<string, string> PlacesIn(CampaignView view) => view.Escorts.ToImmutableSortedDictionary(
        x => x.Id.Value, x => x.Station?.Value ?? $"{x.Voyage!.From}>{(x.Voyage.Stay is { } stay ? $"{stay.Waters}>" : "")}{x.Voyage.To}", StringComparer.Ordinal);

    private static SeenOrder? Order(CampaignEntry entry) => entry switch
    {
        OrderCarriedOut x => Order(x.Order, x.Time, "CARRIED_OUT"),
        OrderReplaced x => Order(x.Order, x.Time, "REPLACED"),
        OrderRefused x => Order(x.Order, x.Time, x.Code),
        _ => null
    };

    private static SeenOrder Order(Order order, SimTime? time, string result) =>
        new(order.Issuer, order.Number, order.InstructedBy, order.AskedLeader, Code(order.DecidedBy), Describe.Command(order.Command), time?.Minutes, result);

    private static string Code(Enum value) => PeopleRules.Code(value);
}
