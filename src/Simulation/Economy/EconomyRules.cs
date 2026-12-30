using System.Collections.Immutable;

namespace Maritime.Simulation.Economy;

/// <summary>What one station does in a day. Uses and Makes hold only amounts above 0, the others every good.</summary>
internal sealed record StationFigures(ImmutableSortedDictionary<string, long> Makes, ImmutableSortedDictionary<string, long> Uses,
    ImmutableSortedDictionary<string, long> Opening, ImmutableSortedDictionary<string, long> Reserve, ImmutableSortedDictionary<string, long> Full,
    bool HasYard, long WorksPerDay, long ShippingPerDay, long FuelForOwnFleets);

/// <summary>
/// A plan that has been checked, sorted for use. It never changes during a campaign. Each message of a refusal starts with
/// a code and names the fault.
/// </summary>
internal sealed record EconomyRules(ImmutableSortedSet<string> Goods, string ShipGood, string WorkGood, ImmutableSortedDictionary<StationId, StationFigures> Stations,
    WorksRecipe? Works, ImmutableSortedDictionary<string, HullClass> Hulls, ProjectTerms? Project, GoodPrice? Awakening, ShippingTerms? Shipping)
{
    /// <summary>Keeps every sum of a long campaign far from overflow.</summary>
    internal const long Most = 1_000_000;

    /// <summary>Stocks of one good that nothing refills, as large as a scenario likes. No day ever closes.</summary>
    public static EconomyRules FuelOnly(IEnumerable<Station> stations)
    {
        const string fuel = "fuel";
        var none = ImmutableSortedDictionary.Create<string, long>(StringComparer.Ordinal);
        return new([fuel], fuel, fuel, stations.ToImmutableSortedDictionary(x => new StationId(x.Id), x => new StationFigures(none, none,
            none.Add(fuel, x.Fuel ?? 0), none.Add(fuel, x.FuelReserve ?? 0), none, false, 0, 0, 0)), null, ImmutableSortedDictionary.Create<string, HullClass>(StringComparer.Ordinal), null, null, null)
        { ClosesDays = false };
    }

    public bool ClosesDays { get; init; } = true;

    /// <summary>What each station does in a day.</summary>
    internal ImmutableSortedDictionary<StationId, DayWork> Work { get; } = Stations.ToImmutableSortedDictionary(x => x.Key, x => new DayWork(Goods, WorkGood, x.Value, Works, Hulls));

    private ImmutableSortedDictionary<string, GoodLabel> Labels { get; init; } = ImmutableSortedDictionary.Create<string, GoodLabel>(StringComparer.Ordinal);

    public string NameOf(string good) => Labels.GetValueOrDefault(good)?.Name ?? good;
    public string UnitOf(string good) => Labels.GetValueOrDefault(good)?.Unit ?? "t";

    /// <summary>What may leave a station as cargo in a day. 0 for one that is unknown.</summary>
    public long ShippingFrom(StationId station) => Stations.GetValueOrDefault(station)?.ShippingPerDay ?? 0;

    /// <summary>The same rules, but this station can load more in a day than all its shipments can ask for.</summary>
    public EconomyRules WithUnbounded(StationId station) => this with { Stations = Stations.SetItem(station, Stations[station] with { ShippingPerDay = Most * Most }) };

    /// <summary>What the works of a station take and put out in a day if nothing holds them up.</summary>
    public (long Take, long Put) WorksOn(StationId station, string good)
    {
        if (Works is not { } works || Stations[station] is not { WorksPerDay: > 0 } figures) return (0, 0);
        var batches = Math.Min(figures.WorksPerDay, figures.Full[works.Output]) / works.OutputAmount;
        return (good == works.Input ? batches * works.InputAmount : 0, good == works.Output ? batches * works.OutputAmount : 0);
    }

    public static EconomyRules From(EconomyPlan plan, IEnumerable<EconomyStation> stations)
    {
        Present(plan, "The economy", "plan");
        foreach (var (part, what) in new (object?, string)[] { (plan.Goods, "goods"), (plan.Classes, "classes"), (plan.Hulls, "hull classes"), (stations, "stations") }) Present(part, "The plan", what);
        var goods = Named("GOOD", "good", plan.Goods, x => x).Keys.ToImmutableSortedSet(StringComparer.Ordinal);
        Known(plan.ShipGood, "Ships burn");
        Known(plan.WorkGood, "Work needs");

        var classes = Named("CLASS", "class", plan.Classes, x => x.Id);
        foreach (var (id, kind) in classes)
        {
            foreach (var (list, what) in new[] { (kind.Makes, "list of what it makes"), (kind.Uses, "list of what it uses"), (kind.Opening, "opening stock"), (kind.Reserve, "reserve"), (kind.Full, "full marks") })
            {
                Present(list, $"Class '{id}'", what);
                Amounts($"Class '{id}'", list);
            }
            WorksOf(id, kind.WorksPerDay);
            ShippingOf(id, kind.ShippingPerDay);
            FuelOf(id, kind.FuelForOwnFleets);
        }

        var works = plan.Works;
        if (works is not null)
        {
            Known(works.Input, "The works use");
            Known(works.Output, "The works make");
            if (works.Input == works.Output) throw Fault("WORKS", $"The works turn '{works.Input}' into itself.");
            Positive(Math.Min(works.InputAmount, works.OutputAmount), "A batch of the works");
            Positive(Math.Max(works.InputAmount, works.OutputAmount), "A batch of the works");
        }

        var hulls = Named("HULL", "hull class", plan.Hulls, x => x.Id);
        foreach (var (id, hull) in hulls)
        {
            Known(hull.Material, $"Hull class '{id}' is built of");
            foreach (var (terms, what) in new[] { (hull.Terms, "terms"), (hull.AfterProject, "terms after the project") })
            {
                Present(terms, $"Hull class '{id}'", what);
                Positive(terms.Days, $"The days of hull class '{id}'");
                Positive(terms.PerDay, $"The material a day of hull class '{id}'");
            }
            if (hull.SpeedKnots is null != hull.BurnMilliPerNm is null) throw Fault("HULL", $"Hull class '{id}' has only one of a speed and a use of fuel.");
            Positive(hull.SpeedKnots ?? 1, $"The speed of hull class '{id}'");
            Positive(hull.BurnMilliPerNm ?? 1, $"What hull class '{id}' burns");
        }
        if (plan.Project is { } project)
        {
            Known(project.Good, "The project gives");
            Positive(project.Days, "The days of the project");
            Positive(project.Amount, "The yield of the project");
        }
        if (plan.Awakening is { } awakening)
        {
            Known(awakening.Good, "An awakening costs");
            Positive(awakening.Amount, "The price of an awakening");
        }

        if (plan.Shipping is { } shipping)
        {
            Positive(shipping.SpeedKnots, "The speed of the shipping");
            Positive(shipping.BurnMilliPerNm, "What the shipping burns");
        }

        var labels = Named("LABEL", "label", plan.Labels ?? [], x => x.Good);
        foreach (var (good, label) in labels)
        {
            Known(good, "A label names");
            if (!PlainText.IsName(label.Name) || label.Unit is { } unit && !PlainText.IsName(unit)) throw Fault("LABEL", $"The label of '{good}' has a blank, padded or unreadable name or unit.");
        }

        var figures = Named("STATION", "station", stations, x => x.Id).ToImmutableSortedDictionary(pair => new StationId(pair.Key), pair => Figures(pair.Value));
        return new(goods, plan.ShipGood, plan.WorkGood, figures, works, hulls, plan.Project, plan.Awakening, plan.Shipping) { Labels = labels };

        StationFigures Figures(EconomyStation station)
        {
            if (!classes.TryGetValue(station.Class ?? "", out var kind)) throw Fault("CLASS", $"Station '{station.Id}' has the unknown class '{station.Class}'.");
            foreach (var own in new[] { station.Makes, station.Opening }) if (own is not null) Amounts($"Station '{station.Id}'", own);
            var worksPerDay = station.WorksPerDay ?? kind.WorksPerDay;
            WorksOf(station.Id, worksPerDay);
            ShippingOf(station.Id, station.ShippingPerDay);
            FuelOf(station.Id, station.FuelForOwnFleets);
            var makes = Every(kind.Makes).SetItems(station.Makes ?? new Dictionary<string, long>()).Where(x => x.Value > 0).ToImmutableSortedDictionary(StringComparer.Ordinal);
            var full = Every(kind.Full);
            // Such a station would make nothing for ever, and nobody would be told.
            if (worksPerDay > 0 && works is null) throw Fault("WORKS", $"The works of '{station.Id}' have no recipe.");
            foreach (var good in worksPerDay > 0 ? makes.Keys.Append(works!.Output) : makes.Keys)
                if (full[good] == 0) throw Fault("AMOUNT", $"Station '{station.Id}' makes '{good}' but has no full mark for it.");
            if (worksPerDay > 0 && Math.Min(worksPerDay, full[works!.Output]) < works.OutputAmount)
                throw Fault("AMOUNT", $"The works of '{station.Id}' can never put out a whole batch of {works.OutputAmount}.");
            return new(makes, kind.Uses.Where(x => x.Value > 0).ToImmutableSortedDictionary(StringComparer.Ordinal), Every(kind.Opening).SetItems(station.Opening ?? new Dictionary<string, long>()), Every(kind.Reserve), full, kind.HasYard, worksPerDay, station.ShippingPerDay ?? kind.ShippingPerDay ?? 0,
                station.FuelForOwnFleets ?? kind.FuelForOwnFleets ?? 0);
        }

        ImmutableSortedDictionary<string, long> Every(IReadOnlyDictionary<string, long> amounts) =>
            goods.ToImmutableSortedDictionary(good => good, good => amounts.GetValueOrDefault(good), StringComparer.Ordinal);

        void ShippingOf(string id, long? perDay)
        {
            if (perDay is < 0 or > Most) throw Fault("AMOUNT", $"From '{id}' {perDay} of cargo leave a day. An amount lies between 0 and {Most}.");
            if (perDay > 0 && plan.Shipping is null) throw Fault("SHIPPING", $"Cargo leaves '{id}', but the plan has no shipping.");
        }

        void FuelOf(string id, long? kept)
        {
            if (kept is < 0 or > Most) throw Fault("AMOUNT", $"'{id}' keeps {kept} of its fuel for its own fleets. An amount lies between 0 and {Most}.");
        }

        void Known(string good, string what)
        {
            if (good is null || !goods.Contains(good)) throw Fault("GOOD", $"{what} the unknown good '{good}'.");
        }

        void Amounts(string what, IReadOnlyDictionary<string, long> amounts)
        {
            foreach (var (good, amount) in amounts)
            {
                Known(good, $"{what} names");
                if (amount is < 0 or > Most) throw Fault("AMOUNT", $"{what} has {amount} of '{good}'. An amount lies between 0 and {Most}.");
            }
        }
    }

    private static void Present(object? part, string owner, string what)
    {
        if (part is null) throw Fault("MISSING", $"{owner} has no {what}.");
    }

    private static void WorksOf(string id, long perDay)
    {
        if (perDay is < 0 or > Most) throw Fault("AMOUNT", $"The works of '{id}' put out {perDay}. An amount lies between 0 and {Most}.");
    }

    private static void Positive(long amount, string what)
    {
        if (amount is < 1 or > Most) throw Fault("AMOUNT", $"{what} is {amount}. It must be between 1 and {Most}.");
    }

    private static ImmutableSortedDictionary<string, T> Named<T>(string code, string what, IEnumerable<T> items, Func<T, string> read)
    {
        var named = ImmutableSortedDictionary.CreateBuilder<string, T>(StringComparer.Ordinal);
        foreach (var item in items)
        {
            if (item is null) throw Fault(code, $"A {what} is empty.");
            var id = read(item);
            if (!PlainText.IsName(id)) throw Fault(code, $"A {what} has a blank, padded or unreadable identifier.");
            if (named.ContainsKey(id)) throw Fault(code, $"The {what} '{id}' is there twice.");
            named.Add(id, item);
        }
        return named.ToImmutable();
    }

    private static InvalidDataException Fault(string code, string text) => new($"ECONOMY_{code} {text}");
}
