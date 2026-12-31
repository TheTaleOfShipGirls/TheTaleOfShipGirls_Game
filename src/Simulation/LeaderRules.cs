using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;

namespace Maritime.Simulation;

/// <summary>
/// Gathers what an office may read anyway into what needs it now and a few figures. It decides nothing and finds out nothing new:
/// what an office may know is asked of the rules for supply and news.
/// </summary>
internal sealed class LeaderRules(Scenario scenario, Offices offices, PeopleRules people, NewsRules news, SupplyRules supply)
{
    public IReadOnlyList<Alert> Alerts(CampaignState state, string office, int days)
    {
        var readings = Readings(state, office);
        if (readings.Count == 0) return [];
        List<Alert> shorts = [.. readings.SelectMany(x => x.Troubles.Where(y => y.Code == EconomyCodes.Short).Select(y => new Alert(AlertKind.ShortNow, x.Station, y.Since, y.Good)))];
        var known = shorts.Select(x => (x.Station, x.Good)).ToHashSet();
        return
        [
            .. InOrder(shorts),
            .. InOrder(supply.ShortDays(state, office).SelectMany(x => x.Value.Where(y => y.Day - state.Stores.Day <= days && !known.Contains((x.Key, y.Good)))
                .Select(y => new Alert(AlertKind.ShortSoon, x.Key, y.Day, y.Good)))),
            .. readings.SelectMany(x => x.Unsent.Select(y => new Alert(y.Sent == 0 ? AlertKind.NotSailed : AlertKind.SailedShort, x.Station, y.Day, y.Good, y.To, y.Code, Amount: y.Amount, Sent: y.Sent)))
                .OrderBy(x => x.Kind).ThenBy(x => x.Station).ThenBy(x => x.To).ThenBy(x => x.Good, StringComparer.Ordinal),
            .. Finished(state, office)
        ];
    }

    /// <param name="wayHome">As for <see cref="NewsRules.ShipsAtSea"/>.</param>
    public Overview? Overview(CampaignState state, string office, Func<CampaignState, EscortId, StationId, SimTime, Operations.Voyage?> wayHome)
    {
        if (offices.Find(office) is not { Kind: OfficeKind.Leader } leader) return null;
        var readings = Readings(state, office);
        var unheard = news.UnheardShips(state, people.HolderOf(state, office), office).ToHashSet();
        List<EscortId> ships = [.. NewsRules.Afloat(state, news.UnheardBlows(state, people.HolderOf(state, office), office)).Where(x => offices.GovernmentOf(state.Fleet.FleetOf(x)) == leader.Government && !unheard.Contains(x))];
        var sailed = Sailed(state, readings);
        return new(readings.Count, readings.Count(x => x.Troubles.Any(y => y.Code == EconomyCodes.Short)), sailed + readings.Sum(x => x.Unsent.Count(y => y.Sent == 0)), sailed,
            ships.Count, news.ShipsAtSea(state, office, ships, wayHome),
            [.. readings.SelectMany(x => x.Goods).GroupBy(x => x.Good).Select(x => new GoodTotal(x.Key, x.First().Name, x.First().Unit,
                x.Sum(y => y.Stock), x.Sum(y => y.Makes), x.Sum(y => y.Uses), x.Sum(y => y.WorksTake), x.Sum(y => y.WorksPut), x.Min(y => y.Day)))]);
    }

    private List<StationReading> Readings(CampaignState state, string office) => offices.Find(office) switch
    {
        { Kind: OfficeKind.Leader, Government: var own } when supply.PostsFor(state, office) is var posts => [.. scenario.Details!.Stations.Where(x => x.Government == own).Select(x => supply.Read(state, office, new(x.Id), posts)!)],
        { Kind: OfficeKind.Station, Of: var station } => [supply.Read(state, office, new(station))!],
        _ => []
    };

    private static IEnumerable<Alert> InOrder(IEnumerable<Alert> alerts) => alerts.OrderBy(x => x.Day).ThenBy(x => x.Station).ThenBy(x => x.Good, StringComparer.Ordinal);

    /// <summary>One for each good that a shipment sent at the midnight that the reading of its station is from.</summary>
    private static int Sailed(CampaignState state, List<StationReading> readings)
    {
        var midnights = readings.Where(x => x.Day is > 0).ToDictionary(x => x.Station.Value, x => x.Day!.Value * SimTime.MinutesPerDay);
        if (midnights.Count == 0) return 0;
        var (since, count, kept) = (midnights.Values.Min(), 0, state.Events.Kept);
        for (var index = kept.Count - 1; index >= 0 && kept[index].Time.Minutes >= since; index--)
            if (kept[index] is { Kind: EventKind.CargoSailed, Order: null, Facts: var facts } sailing && midnights.TryGetValue(facts.From!, out var midnight) && sailing.Time.Minutes == midnight)
                count += facts.Goods!.Amounts.Count;
        return count;
    }

    private static IEnumerable<Alert> Finished(CampaignState state, string office)
    {
        var known = state.Knowledge.Of(office);
        for (var index = known.Count - 1; index >= 0 && known[index].Told.Minutes + SimTime.MinutesPerDay > state.Schedule.Now.Minutes; index--)
            if (state.Events[known[index].Event] is { Kind: EventKind.HullFinished, Facts: var facts } finished)
                yield return new(AlertKind.ShipFinished, new(facts.Station!), finished.Time.Minutes / SimTime.MinutesPerDay, Ship: facts.Ship is { } ship ? new(ship) : null, Hull: facts.Subject);
    }
}
