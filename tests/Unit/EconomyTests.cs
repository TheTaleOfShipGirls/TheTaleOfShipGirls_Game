using System.Collections.Immutable;
using Maritime.Simulation.Economy;
using Xunit;

namespace Maritime.Tests;

/// <summary>Refusals, saves and a whole year of the economy. The worked examples are in EconomyExampleTests.</summary>
public class EconomyTests
{
    private static readonly StationId Yard = new("st-yard"), Port = new("st-port"), Nowhere = new("st-x");
    private static readonly ConvoyId Convoy = new("cv-1");
    private static readonly EconomyPlan Plan = EconomyExampleTests.Plan();
    private static readonly EconomyStation[] Two = [new("st-yard", "yard"), new("st-port", "port")];
    private static readonly Stores Start = Stores.Open(Plan, Two);
    private static Dictionary<string, long> Of(string good, long amount) => new() { [good] = amount };

    [Fact]
    public void A_station_opens_with_the_figures_of_its_class()
    {
        Assert.Equal([("essence", 0L), ("fuel", 3000), ("iron", 1800), ("steel", 1500), ("supplies", 1800)], Start.Stations[Yard].Stock.Select(x => (x.Key, x.Value)));
        Assert.Equal((600, 300, 0), (Start.Stations[Yard].Reserve["fuel"], Start.Stations[Yard].Reserve["iron"], Start.Stations[Yard].Reserve["steel"]));
        Assert.Equal((0, null), (Start.Day, Start.Stations[Yard].Job));
    }

    [Fact]
    public void A_stations_own_figures_replace_only_what_they_name()
    {
        var stores = Stores.Open(Plan, [new("st-yard", "yard", Of("iron", 12), 16)]).CloseDay(1).Next;
        // 8 batches of the works, then 12 of its own iron. Supplies as every yard: 30 used, 20 made.
        Assert.Equal((1500 + 16, 1800 - 24 + 12, 1800 - 30 + 20), (stores.Stations[Yard].Stock["steel"], stores.Stations[Yard].Stock["iron"], stores.Stations[Yard].Stock["supplies"]));
    }

    [Theory]
    [InlineData("st-x", "st-port", "fuel", 1, 0, "UNKNOWN_STATION")]
    [InlineData("st-yard", "st-x", "fuel", 1, 0, "UNKNOWN_STATION")]
    [InlineData("st-yard", "st-port", "gold", 1, 0, "UNKNOWN_GOOD")]
    [InlineData("st-yard", "st-port", "fuel", 0, 0, "ORDER_AMOUNT")]
    [InlineData("st-yard", "st-port", "fuel", -1, 0, "ORDER_AMOUNT")]
    [InlineData("st-yard", "st-port", "fuel", 1, -1, "ORDER_AMOUNT")]
    [InlineData("st-yard", "st-port", "iron", 1, 2401, "FUEL_RESERVE")]
    [InlineData("st-yard", "st-port", "iron", 1500, 2400, null)]
    [InlineData("st-yard", "st-port", "iron", 1501, 0, "CARGO_RESERVE")]
    [InlineData("st-yard", "st-port", "fuel", 2300, 100, null)]
    [InlineData("st-yard", "st-port", "fuel", 2301, 100, "CARGO_RESERVE")]
    [InlineData("st-yard", "st-port", "fuel", long.MaxValue, 100, "CARGO_RESERVE")]
    public void Cargo_is_refused_with_a_reason(string from, string to, string good, long amount, long escortFuel, string? code)
    {
        Assert.Equal(code, Start.LoadRefusal(Convoy, new(from), new(to), Of(good, amount), escortFuel));
        if (code is not null)
            Assert.Equal(code, Assert.Throws<InvalidOperationException>(() => Start.Load(Convoy, new(from), new(to), Of(good, amount), escortFuel)).Message);
    }

    [Fact]
    public void A_convoy_carries_one_cargo_of_several_goods_and_delivers_it_once()
    {
        Assert.Equal(OrderCodes.Amount, Start.LoadRefusal(Convoy, Yard, Port, new Dictionary<string, long>(), 0));
        // One good too much, and nothing leaves.
        Assert.Equal(EconomyCodes.CargoReserve, Start.LoadRefusal(Convoy, Yard, Port, new Dictionary<string, long> { ["steel"] = 100, ["iron"] = 1501 }, 0));
        var loaded = Start.Load(Convoy, Yard, Port, new Dictionary<string, long> { ["steel"] = 100, ["fuel"] = 50 }, 10);
        Assert.Equal((1400, 2940), (loaded.Stations[Yard].Stock["steel"], loaded.Stations[Yard].Stock["fuel"]));
        Assert.Equal(EconomyCodes.CargoAboard, loaded.LoadRefusal(Convoy, Yard, Port, Of("steel", 1), 0));

        var (landed, entries) = loaded.Unload(Convoy, 1);
        Assert.Equal([new(1, "CARGO_RECEIVED", "cv-1", "fuel", 50), new(1, "CARGO_RECEIVED", "cv-1", "steel", 100)], entries);
        // Above the full mark of a port, which is 0 for steel.
        Assert.Equal((100, 650), (landed.Stations[Port].Stock["steel"], landed.Stations[Port].Stock["fuel"]));
        Assert.Equal(OrderCodes.UnknownConvoy, Assert.Throws<InvalidOperationException>(() => landed.Unload(Convoy, 1)).Message);
        Assert.Equal(OrderCodes.UnknownConvoy, Assert.Throws<InvalidOperationException>(() => landed.Lose(Convoy, 1)).Message);
        Assert.Empty(loaded.Lose(Convoy, 0).Next.Cargo);
    }

    [Fact]
    public void A_store_above_its_full_mark_keeps_what_it_has()
    {
        var stores = Start.WithReserve(Yard, "supplies", 0).Load(Convoy, Yard, Port, Of("supplies", 1700), 0);
        for (var day = 1; day <= 100; day++) stores = stores.CloseDay(day).Next;
        Assert.Equal(3500, stores.Stations[Port].Stock["supplies"]);
        stores = stores.Unload(Convoy, 101).Next;
        for (var day = 101; day <= 190; day++) stores = stores.CloseDay(day).Next;
        // 5,200 was above the mark of 5,000. It falls by its use, 5 a day, and is then held at the mark.
        Assert.Equal(5000, stores.Stations[Port].Stock["supplies"]);
    }

    [Fact]
    public void Ships_take_fuel_only_above_the_reserve_which_may_exceed_the_stock()
    {
        Assert.Equal(OrderCodes.UnknownStation, Start.ReleaseRefusal(Nowhere, 1));
        Assert.Equal(OrderCodes.Amount, Start.ReleaseRefusal(Yard, -1));
        Assert.Equal(OrderCodes.FuelReserve, Start.ReleaseRefusal(Yard, 2401));
        Assert.Equal(600, Start.Release(Yard, 2400).Stations[Yard].Stock["fuel"]);

        Assert.Equal(OrderCodes.UnknownStation, Start.ReserveRefusal(Nowhere, "fuel", 1));
        Assert.Equal(EconomyCodes.UnknownGood, Start.ReserveRefusal(Yard, "gold", 1));
        Assert.Equal(OrderCodes.Amount, Start.ReserveRefusal(Yard, "fuel", -1));
        var held = Start.WithReserve(Yard, "fuel", 3001);
        Assert.Equal(OrderCodes.FuelReserve, held.ReleaseRefusal(Yard, 1));
        Assert.Null(held.ReleaseRefusal(Yard, 0));
        // A reserve holds back ships and cargo, not the station itself.
        Assert.Equal(2980, held.CloseDay(1).Next.Stations[Yard].Stock["fuel"]);
    }

    [Fact]
    public void The_yard_the_project_and_the_price_are_refused_with_a_reason()
    {
        Assert.Equal(OrderCodes.UnknownStation, Start.LayDownRefusal(Nowhere, "escort"));
        Assert.Equal(EconomyCodes.UnknownHullClass, Start.LayDownRefusal(Yard, "raft"));
        Assert.Equal(EconomyCodes.NoYard, Start.LayDownRefusal(Port, "escort"));
        Assert.Equal(EconomyCodes.YardBusy, Start.LayDown(Yard, "cruiser", "gov-a").LayDownRefusal(Yard, "escort"));
        Assert.Equal(OrderCodes.UnknownStation, Start.ResearchRefusal("gov-a", Nowhere));
        var begun = Start.Research("gov-a", Yard);
        Assert.Equal(EconomyCodes.ProjectTaken, begun.ResearchRefusal("gov-a", Port));
        Assert.Null(begun.ResearchRefusal("gov-b", Port));
        Assert.Equal(OrderCodes.UnknownStation, Start.AwakenRefusal(Nowhere));
        Assert.Equal(EconomyCodes.MaterialShort, Assert.Throws<InvalidOperationException>(() => Start.Awaken(Yard)).Message);
    }

    [Fact]
    public void Only_the_government_that_ended_its_project_builds_faster()
    {
        var stores = Start.Research("gov-a", Port);
        for (var day = 1; day <= 119; day++) stores = stores.CloseDay(day).Next;
        Assert.Equal(75, stores.LayDown(Yard, "escort", "gov-a").Stations[Yard].Job!.Days);
        (stores, var entries) = stores.CloseDay(120);
        Assert.Contains(new(120, "PROJECT_COMPLETE", "gov-a"), entries);
        Assert.Equal((20, 0), (stores.Stations[Port].Stock["essence"], stores.Stations[Yard].Stock["essence"]));
        Assert.Equal(60, stores.LayDown(Yard, "escort", "gov-a").Stations[Yard].Job!.Days);
        Assert.Equal(75, stores.LayDown(Yard, "escort", "gov-b").Stations[Yard].Job!.Days);
        // It ends once and cannot be begun again.
        Assert.Equal(20, stores.CloseDay(121).Next.Stations[Port].Stock["essence"]);
        Assert.Equal(EconomyCodes.ProjectTaken, stores.ResearchRefusal("gov-a", Port));
    }

    [Fact]
    public void Each_day_is_closed_once_and_in_order()
    {
        var one = Start.CloseDay(1).Next;
        Assert.Throws<InvalidOperationException>(() => one.CloseDay(1));
        Assert.Throws<InvalidOperationException>(() => one.CloseDay(3));
        Assert.Equal(2, one.CloseDay(2).Next.Day);
    }

    /// <summary>The numbers come from a separate calculator, not from this code. It is a year with convoys, yards that never rest and seven projects.</summary>
    [Fact]
    public void A_year_of_96_stations_gives_the_figures_of_a_separate_calculation()
    {
        var year = EconomyYear.Play(Plan);
        Assert.Equal([190800, 36000, 129600, 70200, 0], year.Totals[0]);
        Assert.Equal([88485, 13142, 119500, 85967, 140], year.Totals[180]);
        Assert.Equal([80440, 12566, 120000, 85967, 140], year.Totals[365]);
        Assert.Equal((228, 134, 733, 1), (year.Sailed, year.Refused["CARGO_RESERVE"], year.Refused["FUEL_RESERVE"], year.Stores.Cargo.Count));
        Assert.Equal([("CARGO_RECEIVED", 227), ("HULL_COMPLETE", 42), ("PROJECT_COMPLETE", 7), ("SHORT", 36312), ("WORKS_WAITING", 1362), ("YARD_WAITING", 180)],
            year.Entries.CountBy(x => x.Code).Select(x => (x.Key, x.Value)).Order());
        var shorts = year.Entries.Where(x => x.Code == EconomyCodes.Short).ToList();
        Assert.Equal((485875, 77), (shorts.Sum(x => x.Amount), shorts[0].Day));
    }

    [Fact]
    public void The_order_of_the_data_changes_nothing()
    {
        var mirrored = Plan with { Goods = [.. Plan.Goods.Reverse()], Classes = [.. Plan.Classes.Reverse()], Hulls = [.. Plan.Hulls.Reverse()] };
        var (one, other) = (EconomyYear.Play(Plan, days: 160), EconomyYear.Play(mirrored, reverse: true, days: 160));
        Assert.Equal(one.Entries, other.Entries);
        AssertSame(one.Stores, other.Stores);
    }

    /// <summary>Day 160 has cargo at sea, yards at work on both kinds of terms, ended projects and one that runs.</summary>
    [Fact]
    public void A_state_taken_apart_and_restored_goes_on_the_same()
    {
        var before = EconomyYear.Play(Plan, days: 160).Stores.Research("gov-late", new("st-09"));
        Assert.NotEmpty(before.Cargo);
        Assert.Equal([16, 20], before.Stations.Values.Select(x => x.Job?.PerDay).OfType<long>().Distinct().Order());
        var after = Stores.Restore(Plan, EconomyYear.Stations(), before.Day, before.Stations, before.Cargo, before.Projects);
        AssertSame(before, after);
        for (var day = before.Day + 1; day <= 240; day++)
        {
            (before, var wanted) = before.CloseDay(day);
            (after, var got) = after.CloseDay(day);
            Assert.Equal(wanted, got);
        }
        AssertSame(before, after);
    }

    /// <summary>Counted, not timed, so the machine does not matter. It was 15 MiB at first.</summary>
    [Fact]
    public void A_quiet_year_of_96_stations_allocates_little()
    {
        var stores = Stores.Open(Plan, EconomyYear.Stations());
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var day = 1; day <= 365; day++) stores = stores.CloseDay(day).Next;
        Assert.InRange((GC.GetAllocatedBytesForCurrentThread() - before) / 1024 / 1024, 1, 60);
    }

    private static void AssertSame(Stores one, Stores other)
    {
        Assert.Equal(one.Day, other.Day);
        Assert.Equal(one.Stations.Select(x => (x.Key, string.Join(' ', x.Value.Stock), string.Join(' ', x.Value.Reserve), x.Value.Job)),
            other.Stations.Select(x => (x.Key, string.Join(' ', x.Value.Stock), string.Join(' ', x.Value.Reserve), x.Value.Job)));
        Assert.Equal(one.Cargo.Select(x => (x.Key, x.Value.To, string.Join(' ', x.Value.Goods))), other.Cargo.Select(x => (x.Key, x.Value.To, string.Join(' ', x.Value.Goods))));
        Assert.Equal(one.Projects, other.Projects);
    }

    public static TheoryData<string> Contradictions() => [.. Broken.Keys];

    private static StationStores YardWith(Func<StationStores, StationStores> change) => change(Start.Stations[Yard]);
    private static KeyValuePair<StationId, StationStores>[] Both(StationStores yard) => [new(Yard, yard), new(Port, Start.Stations[Port])];

    private static readonly Dictionary<string, Func<Stores>> Broken = new()
    {
        ["a day before the start"] = () => Load(day: -1),
        ["a station is missing"] = () => Load([new(Yard, Start.Stations[Yard])]),
        ["another station"] = () => Load([.. Both(Start.Stations[Yard]), new(Nowhere, Start.Stations[Port])]),
        ["a station twice"] = () => Load([.. Both(Start.Stations[Yard]), new(Port, Start.Stations[Yard])]),
        ["a stock below 0"] = () => Load(Both(YardWith(x => x with { Stock = x.Stock.SetItem("fuel", -1) }))),
        ["a good without a stock"] = () => Load(Both(YardWith(x => x with { Stock = x.Stock.Remove("fuel") }))),
        ["an unknown good"] = () => Load(Both(YardWith(x => x with { Stock = x.Stock.Add("gold", 1) }))),
        ["a reserve below 0"] = () => Load(Both(YardWith(x => x with { Reserve = x.Reserve.SetItem("fuel", -1) }))),
        ["a hull without a yard"] = () => Load([new(Yard, Start.Stations[Yard]), new(Port, Start.Stations[Port] with { Job = new("escort", 1, 75, 16) })]),
        ["an unknown hull"] = () => Load(Both(YardWith(x => x with { Job = new("raft", 1, 75, 16) }))),
        ["terms of no class"] = () => Load(Both(YardWith(x => x with { Job = new("escort", 1, 74, 16) }))),
        ["better terms before any project ended"] = () => Load(Both(YardWith(x => x with { Job = new("escort", 1, 60, 20) }))),
        ["a finished hull in the yard"] = () => Load(Both(YardWith(x => x with { Job = new("escort", 75, 75, 16) }))),
        ["more work than days"] = () => Load(Both(YardWith(x => x with { Job = new("escort", 11, 75, 16) }))),
        ["cargo to nowhere"] = () => Load(cargo: [new(Convoy, new(Nowhere, Start.Stations[Yard].Stock.Clear().Add("fuel", 1)))]),
        ["cargo of nothing"] = () => Load(cargo: [new(Convoy, new(Port, Start.Stations[Yard].Stock.Clear()))]),
        ["cargo of an unknown good"] = () => Load(cargo: [new(Convoy, new(Port, Start.Stations[Yard].Stock.Clear().Add("gold", 1)))]),
        ["cargo of 0"] = () => Load(cargo: [new(Convoy, new(Port, Start.Stations[Yard].Stock.Clear().Add("fuel", 0)))]),
        ["a project for nowhere"] = () => Load(projects: [new("gov-a", new(Nowhere, 1))]),
        ["a project older than the campaign"] = () => Load(projects: [new("gov-a", new(Port, 11))]),
        ["a project past its end"] = () => Load(day: 200, projects: [new("gov-a", new(Port, 121))])
    };

    private static Stores Load(KeyValuePair<StationId, StationStores>[]? stations = null, long day = 10, KeyValuePair<ConvoyId, Cargo>[]? cargo = null,
        KeyValuePair<string, Project>[]? projects = null) => Stores.Restore(Plan, Two, day, stations ?? [.. Start.Stations], cargo ?? [], projects ?? []);

    [Theory]
    [MemberData(nameof(Contradictions))]
    public void A_saved_state_that_contradicts_itself_is_refused(string fault)
    {
        Assert.Equal(10, Load().Day);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Broken[fault]()).Message);
    }

    public static TheoryData<string, string> Faults() => [.. BadPlans.Select(x => (x.Key, x.Value.Message))];

    private static EconomyPlan WithYard(Func<StationClass, StationClass> change) => Plan with { Classes = [change(Plan.Classes[0]), .. Plan.Classes[1..]] };
    private static EconomyPlan WithEscort(Func<HullClass, HullClass> change) => Plan with { Hulls = [change(Plan.Hulls[0]), Plan.Hulls[1]] };

    private static readonly Dictionary<string, (Func<Stores> Open, string Message)> BadPlans = new()
    {
        ["good twice"] = (() => Stores.Open(Plan with { Goods = [.. Plan.Goods, "fuel"] }, Two), "ECONOMY_GOOD The good 'fuel' is there twice."),
        ["blank good"] = (() => Stores.Open(Plan with { Goods = [.. Plan.Goods, " "] }, Two), "ECONOMY_GOOD A good has a blank or padded identifier."),
        ["ships burn"] = (() => Stores.Open(Plan with { ShipGood = "gold" }, Two), "ECONOMY_GOOD Ships burn the unknown good 'gold'."),
        ["work needs"] = (() => Stores.Open(Plan with { WorkGood = "gold" }, Two), "ECONOMY_GOOD Work needs the unknown good 'gold'."),
        ["class twice"] = (() => Stores.Open(Plan with { Classes = [.. Plan.Classes, Plan.Classes[0]] }, Two), "ECONOMY_CLASS The class 'yard' is there twice."),
        ["class good"] = (() => Stores.Open(WithYard(x => x with { Uses = Of("gold", 1) }), Two), "ECONOMY_GOOD Class 'yard' names the unknown good 'gold'."),
        ["class amount"] = (() => Stores.Open(WithYard(x => x with { Opening = Of("fuel", -1) }), Two), "ECONOMY_AMOUNT Class 'yard' has -1 of 'fuel'. An amount lies between 0 and 1000000."),
        ["class too much"] = (() => Stores.Open(WithYard(x => x with { Opening = Of("fuel", 1_000_001) }), Two), "ECONOMY_AMOUNT Class 'yard' has 1000001 of 'fuel'. An amount lies between 0 and 1000000."),
        ["class works"] = (() => Stores.Open(WithYard(x => x with { WorksPerDay = -1 }), Two), "ECONOMY_AMOUNT The works of 'yard' put out -1. An amount lies between 0 and 1000000."),
        ["makes without a mark"] = (() => Stores.Open(WithYard(x => x with { Makes = Of("essence", 1) }), Two), "ECONOMY_AMOUNT Station 'st-yard' makes 'essence' but has no full mark for it."),
        ["works without a mark"] = (() => Stores.Open(Plan, [new("st-port", "port", WorksPerDay: 2)]), "ECONOMY_AMOUNT Station 'st-port' makes 'steel' but has no full mark for it."),
        ["recipe good"] = (() => Stores.Open(Plan with { Works = Plan.Works with { Input = "gold" } }, Two), "ECONOMY_GOOD The works use the unknown good 'gold'."),
        ["recipe itself"] = (() => Stores.Open(Plan with { Works = Plan.Works with { Input = "steel" } }, Two), "ECONOMY_WORKS The works turn 'steel' into itself."),
        ["recipe amount"] = (() => Stores.Open(Plan with { Works = Plan.Works with { InputAmount = 0 } }, Two), "ECONOMY_AMOUNT A batch of the works is 0. It must be between 1 and 1000000."),
        ["hull twice"] = (() => Stores.Open(Plan with { Hulls = [.. Plan.Hulls, Plan.Hulls[0]] }, Two), "ECONOMY_HULL The hull class 'escort' is there twice."),
        ["hull good"] = (() => Stores.Open(WithEscort(x => x with { Material = "gold" }), Two), "ECONOMY_GOOD Hull class 'escort' is built of the unknown good 'gold'."),
        ["hull days"] = (() => Stores.Open(WithEscort(x => x with { Terms = new(0, 16) }), Two), "ECONOMY_AMOUNT The days of hull class 'escort' is 0. It must be between 1 and 1000000."),
        ["hull a day"] = (() => Stores.Open(WithEscort(x => x with { AfterProject = new(60, 0) }), Two), "ECONOMY_AMOUNT The material a day of hull class 'escort' is 0. It must be between 1 and 1000000."),
        ["project good"] = (() => Stores.Open(Plan with { Project = new(120, "gold", 1) }, Two), "ECONOMY_GOOD The project gives the unknown good 'gold'."),
        ["project days"] = (() => Stores.Open(Plan with { Project = new(0, "essence", 1) }, Two), "ECONOMY_AMOUNT The days of the project is 0. It must be between 1 and 1000000."),
        ["price good"] = (() => Stores.Open(Plan with { Awakening = new("gold", 1) }, Two), "ECONOMY_GOOD An awakening costs the unknown good 'gold'."),
        ["price"] = (() => Stores.Open(Plan with { Awakening = new("essence", 0) }, Two), "ECONOMY_AMOUNT The price of an awakening is 0. It must be between 1 and 1000000."),
        ["station twice"] = (() => Stores.Open(Plan, [.. Two, Two[0]]), "ECONOMY_STATION The station 'st-yard' is there twice."),
        ["station class"] = (() => Stores.Open(Plan, [new("st-yard", "cave")]), "ECONOMY_CLASS Station 'st-yard' has the unknown class 'cave'."),
        ["station good"] = (() => Stores.Open(Plan, [new("st-yard", "yard", Of("gold", 1))]), "ECONOMY_GOOD Station 'st-yard' names the unknown good 'gold'."),
        ["station works"] = (() => Stores.Open(Plan, [new("st-yard", "yard", WorksPerDay: -1)]), "ECONOMY_AMOUNT The works of 'st-yard' put out -1. An amount lies between 0 and 1000000.")
    };

    [Theory]
    [MemberData(nameof(Faults))]
    public void Data_that_does_not_fit_together_is_refused(string fault, string message) =>
        Assert.Equal(message, Assert.Throws<InvalidDataException>(() => BadPlans[fault].Open()).Message);
}
