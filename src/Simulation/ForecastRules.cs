using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;

namespace Maritime.Simulation;

/// <summary>
/// What an order for cargo would do to the stores of both ports, if nothing else changes. See docs/plans/cargo-forecast.md. It
/// decides nothing: whether an order would be refused is asked of the rules for orders, and what an office may count on of those for supply.
/// </summary>
internal sealed class ForecastRules(Offices offices, OrderRules orders, CargoRules cargo, SupplyRules supply)
{
    /// <summary>A forecast looks this far. What fails later is not said.</summary>
    public const int Days = 365;
    /// <summary>A shipment counts as mended when it sails in full on so many days in a row.</summary>
    public const int Stretch = 30;

    /// <param name="found">What the order would find in the minute in which it acts, for all that the office has heard.</param>
    /// <param name="next">That minute.</param>
    public IReadOnlyList<CargoForecast> Of(CampaignState state, CampaignState found, SimTime next, Office asking, IReadOnlyList<CargoPlan> plans)
    {
        var codes = plans.Select(x => Refusal(found, next, asking, x)).ToList();
        if (codes.TrueForAll(x => x is not null)) return [.. codes.Select(Refused)];
        var ahead = supply.LookAhead(state, asking.Id, asking, plans.Where((_, index) => codes[index] is null).Select(x => x.To).Distinct());
        var without = Play(ahead, null, next);
        return [.. plans.Select((plan, index) => codes[index] is { } code ? Refused(code) : Answer(ahead, asking, plan, next, without))];
    }

    internal static CargoForecast Refused(string? code) => new(code, null, [], null, [], [], [], [], false);

    private string? Refusal(CampaignState found, SimTime next, Office asking, CargoPlan plan)
    {
        if (plan is not { Goods: not null }) return OrderCodes.Amount;
        if (!found.Stores.Stations.ContainsKey(plan.From) || !found.Stores.Stations.ContainsKey(plan.To)) return OrderCodes.UnknownStation;
        var isLeader = asking.Kind == OfficeKind.Leader;
        if (isLeader ? asking.Government != offices.GovernmentOf(plan.From) : asking.Id != offices.PostOf(plan.From.Value)) return OrderCodes.NotAuthorized;
        if (plan.Goods.Amounts.IsEmpty) return OrderCodes.Amount;
        IEnumerable<Command> commands = plan.IsDaily ? plan.Goods.Amounts.Select(x => new SetShipment(plan.From, plan.To, x.Key, x.Value)) : [new SendCargo(plan.From, plan.To, plan.Goods)];
        return commands.Select(x => orders.Refusal(found, next, offices.PostOf(plan.From.Value), x, isLeader)).FirstOrDefault(x => x is not null);
    }

    private CargoForecast Answer(SupplyRules.Ahead ahead, Office asking, CargoPlan plan, SimTime next, Run without)
    {
        var with = Play(ahead, plan, next);
        var (from, to, last) = (plan.From, plan.To, ahead.Stores.Day + Days);
        var way = cargo.WayTo(ahead.Stores, from, to);
        var landings = plan.Goods.Amounts.Where(x => x.Value > 0).ToDictionary(x => x.Key, x => Landing(x.Key), StringComparer.Ordinal);
        // Only a leader knows what the receiver has.
        var knowsReceiver = asking.Kind == OfficeKind.Leader && ahead.Own.Contains(to);
        // Those of the order itself are answered apart.
        var others = ahead.Stores.ShipmentsFrom(from).Where(x => !(plan.IsDaily && x.To == to.Value && plan.Goods.Amounts.ContainsKey(x.Good)));
        return new(null, landings.Values.Min(),
            knowsReceiver ? [.. plan.Goods.Amounts.Keys.Select(good => new GoodForecast(good, FirstShort(without, to, good), FirstShortWith(good), landings.GetValueOrDefault(good)))] : [],
            !plan.IsDaily ? null : plan.Goods.Amounts.Where(x => x.Value > 0).SelectMany(x => with.Stops(from, to, x.Key).Where(y => y.Day <= last).Take(1).Select(y => new ShipmentStop(y.Day, x.Key, y.Code)))
                .OrderBy(x => x.Day).ThenBy(x => x.Good, StringComparer.Ordinal).FirstOrDefault(),
            [.. ahead.Stores.Rules.Goods.Select(good => new GoodForecast(good, FirstShort(without, from, good), FirstShort(with, from, good))).Where(x => x is not { Without: null, With: null })],
            [.. others.Select(x => new ShipmentForecast(new(x.To), x.Good, x.Amount, FirstStop(without, x), FirstStop(with, x))).Where(x => x is not { Without: null, With: null })],
            knowsReceiver ? [.. ahead.Stores.ShipmentsFrom(to).Where(x => FirstStop(without, x) is not null || FirstStop(with, x) is not null)
                .Select(x => new ShipmentRecovery(new(x.To), x.Good, x.Amount, InFull(without, x), InFull(with, x)))] : [],
            [.. Unknown()], HasMoreUnknown());

        // A daily shipment may wait for its first sailing until the sender has something to spare.
        long? Landing(string good) => (plan.IsDaily ? with.FirstSailing(from, to, good) * SimTime.MinutesPerDay : next.Minutes) is { } sails
            && (sails + way.Minutes + SimTime.MinutesPerDay - 1) / SimTime.MinutesPerDay is var day && day <= last ? day : null;

        long? FirstShort(Run run, StationId station, string good) => ahead.Short.TryGetValue((station, good), out var since) ? since
            : run.Shorts(station, good).Cast<long?>().FirstOrDefault(x => x <= last);

        // A shortage that ends with the landing is none of the order's. One that the order brings is, even before the landing: several
        // goods share the loading, so one of them can hold back another that sailed every day.
        long? FirstShortWith(string good) => landings.GetValueOrDefault(good) is not { } lands ? FirstShort(with, to, good)
            : without.Shorts(to, good).ToHashSet() is var anyway ? with.Shorts(to, good).Cast<long?>().FirstOrDefault(x => x <= last && (x >= lands || !anyway.Contains(x!.Value))) : null;

        long? FirstStop(Run run, Shipment x) => run.Stops(new(x.From), new(x.To), x.Good).Select(y => (long?)y.Day).FirstOrDefault(day => day <= last);

        InFull InFull(Run run, Shipment x)
        {
            var (since, stops) = (ahead.Stores.Day + 1, run.Stops(new(x.From), new(x.To), x.Good));
            foreach (var (day, _) in stops)
            {
                if (day - since >= Stretch) return since > last ? new(null, null) : new(since, day <= last ? day : null);
                since = day + 1;
            }
            return new(since > last ? null : since, null);
        }

        bool SendsTo(StationId sender, IReadOnlyCollection<StationId> receivers) => ahead.Stores.ShipmentsFrom(sender).Any(x => receivers.Contains(new(x.To)));

        IEnumerable<StationId> Unknown() => ahead.Senders.Append(to).Distinct().Where(x => !ahead.Own.Contains(x) && (x == to || SendsTo(x, [from, to]))).Order();

        bool HasMoreUnknown()
        {
            HashSet<StationId> reached = [from, to];
            while (ahead.Senders.FindAll(x => !reached.Contains(x) && SendsTo(x, reached)) is { Count: > 0 } more) reached.UnionWith(more);
            return reached.Any(x => !ahead.Own.Contains(x) && !Unknown().Contains(x));
        }
    }

    /// <summary>One run of days. The last ones only show whether a stretch that begins late holds.</summary>
    private Run Play(SupplyRules.Ahead ahead, CargoPlan? plan, SimTime next)
    {
        if (plan is { IsDaily: true })
            ahead = ahead with
            {
                Stores = ahead.Stores.WithShipments(plan.From, plan.Goods.Amounts.Aggregate(ahead.Stores.ShipmentsFrom(plan.From), (all, x) => Stores.With(all, new(plan.From.Value, plan.To.Value, x.Key, x.Value))))
            };
        var (outlook, run) = (ahead.Start(cargo, Days + Stretch), new Run());
        if (plan is { IsDaily: false }) outlook.Send(ahead.Stores, plan.From, cargo.WayTo(ahead.Stores, plan.From, plan.To), plan.Goods, next);
        outlook.Play(ahead.Laid, run.Short, run.Stop, run.Sail);
        return run;
    }

    /// <summary>What went wrong in one run, day by day.</summary>
    private sealed class Run
    {
        private readonly Dictionary<(StationId, string), List<long>> shorts = [];
        private readonly Dictionary<(StationId, StationId, string), List<(long Day, string Code)>> stops = [];

        private readonly Dictionary<(StationId, StationId, string), long> sailings = [];

        public void Short(long day, StationId station, string good) => Of(shorts, (station, good)).Add(day);
        public void Stop(long day, StationId from, StationId to, string good, string code) => Of(stops, (from, to, good)).Add((day, code));

        public void Sail(long day, StationId from, StationId to, string good) => sailings.TryAdd((from, to, good), day);

        /// <summary>The first day after whose close some of it sailed.</summary>
        public long? FirstSailing(StationId from, StationId to, string good) => sailings.TryGetValue((from, to, good), out var day) ? day : null;
        public IReadOnlyList<long> Shorts(StationId station, string good) => shorts.GetValueOrDefault((station, good)) ?? [];
        /// <summary>The days after whose close the shipment did not sail in full.</summary>
        public IReadOnlyList<(long Day, string Code)> Stops(StationId from, StationId to, string good) => stops.GetValueOrDefault((from, to, good)) ?? [];

        private static List<TValue> Of<TKey, TValue>(Dictionary<TKey, List<TValue>> all, TKey key) where TKey : notnull
        {
            if (!all.TryGetValue(key, out var list)) all.Add(key, list = []);
            return list;
        }
    }
}
