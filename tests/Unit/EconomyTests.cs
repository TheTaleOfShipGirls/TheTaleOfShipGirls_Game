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
    private static readonly string[] One = ["sh-1"];
    private static Dictionary<string, long> Of(string good, long amount) => new() { [good] = amount };

    [Fact]
    public void A_station_opens_with_the_figures_of_its_class()
    {
        Assert.Equal([("essence", 0L), ("fuel", 2200), ("iron", 2100), ("steel", 900), ("supplies", 1300)], Start.Stations[Yard].Stock.Select(x => (x.Key, x.Value)));
        Assert.Equal((400, 250, 0), (Start.Stations[Yard].Reserve["fuel"], Start.Stations[Yard].Reserve["iron"], Start.Stations[Yard].Reserve["steel"]));
        Assert.Equal((0, null), (Start.Day, Start.Stations[Yard].Job));
    }

    [Fact]
    public void A_stations_own_figures_replace_only_what_they_name()
    {
        var stores = Stores.Open(Plan, [new("st-yard", "yard", Of("iron", 9), 12)]).CloseDay(1).Next;
        // 3 batches of the works, then 9 of its own iron. Supplies as every yard: 22 used, 14 made.
        Assert.Equal((900 + 12, 2100 - 21 + 9, 1300 - 22 + 14), (stores.Stations[Yard].Stock["steel"], stores.Stations[Yard].Stock["iron"], stores.Stations[Yard].Stock["supplies"]));
    }

    [Theory]
    [InlineData("st-x", "st-port", "fuel", 1, 0, "UNKNOWN_STATION")]
    [InlineData("st-yard", "st-x", "fuel", 1, 0, "UNKNOWN_STATION")]
    [InlineData("st-yard", "st-yard", "fuel", 1, 0, "ALREADY_THERE")]
    [InlineData("st-yard", "st-port", "gold", 1, 0, "UNKNOWN_GOOD")]
    [InlineData("st-yard", "st-port", "fuel", 0, 0, "ORDER_AMOUNT")]
    [InlineData("st-yard", "st-port", "fuel", -1, 0, "ORDER_AMOUNT")]
    [InlineData("st-yard", "st-port", "fuel", 1, -1, "ORDER_AMOUNT")]
    [InlineData("st-yard", "st-port", "iron", 1, 1801, "FUEL_RESERVE")]
    [InlineData("st-yard", "st-port", "iron", 1850, 1800, null)]
    [InlineData("st-yard", "st-port", "iron", 1851, 0, "CARGO_RESERVE")]
    [InlineData("st-yard", "st-port", "fuel", 1700, 100, null)]
    [InlineData("st-yard", "st-port", "fuel", 1701, 100, "CARGO_RESERVE")]
    [InlineData("st-yard", "st-port", "fuel", long.MaxValue, 100, "CARGO_RESERVE")]
    public void Cargo_is_refused_with_a_reason(string from, string to, string good, long amount, long escortFuel, string? code)
    {
        Assert.Equal(code, Start.LoadRefusal(Convoy, new(from), new(to), Of(good, amount), One, escortFuel));
        if (code is not null)
            Assert.Equal(code, Assert.Throws<InvalidOperationException>(() => Start.Load(Convoy, new(from), new(to), Of(good, amount), One, escortFuel)).Message);
    }

    [Fact]
    public void A_convoy_carries_one_cargo_of_several_goods_and_delivers_it_once()
    {
        Assert.Equal(OrderCodes.Amount, Start.LoadRefusal(Convoy, Yard, Port, new Dictionary<string, long>(), One, 0));
        // One good too much, and nothing leaves.
        Assert.Equal(EconomyCodes.CargoReserve, Start.LoadRefusal(Convoy, Yard, Port, new Dictionary<string, long> { ["steel"] = 100, ["iron"] = 1851 }, One, 0));
        var loaded = Start.Load(Convoy, Yard, Port, new Dictionary<string, long> { ["steel"] = 100, ["fuel"] = 50 }, One, 10);
        Assert.Equal((800, 2140), (loaded.Stations[Yard].Stock["steel"], loaded.Stations[Yard].Stock["fuel"]));
        Assert.Equal(EconomyCodes.CargoAboard, loaded.LoadRefusal(Convoy, Yard, Port, Of("steel", 1), One, 0));

        var (landed, entries) = loaded.Unload(Convoy, 1);
        Assert.Equal([new(1, "CARGO_RECEIVED", "cv-1", "fuel", 50), new(1, "CARGO_RECEIVED", "cv-1", "steel", 100)], entries);
        // Above the full mark of a port, which is 0 for steel.
        Assert.Equal((100, 550), (landed.Stations[Port].Stock["steel"], landed.Stations[Port].Stock["fuel"]));
        Assert.Equal(OrderCodes.UnknownConvoy, Assert.Throws<InvalidOperationException>(() => landed.Unload(Convoy, 1)).Message);
        Assert.Equal(OrderCodes.UnknownConvoy, Assert.Throws<InvalidOperationException>(() => landed.Lose(Convoy, 1)).Message);
        Assert.Empty(loaded.Lose(Convoy, 1).Next.Cargo);
    }

    [Theory]
    [InlineData(CargoShips.None)]
    [InlineData(CargoShips.Blank)]
    [InlineData(CargoShips.Twice)]
    public void A_cargo_needs_ships_with_names_of_their_own(CargoShips kind)
    {
        string[] ships = kind switch { CargoShips.None => [], CargoShips.Blank => ["sh-1", " "], _ => ["sh-1", "sh-2", "sh-1"] };
        Assert.Equal(EconomyCodes.CargoShips, Start.LoadRefusal(Convoy, Yard, Port, Of("fuel", 9), ships, 0));
    }

    public enum CargoShips { None, Blank, Twice }

    /// <summary>Ordinal order puts "B" before "a", so B has the unit that is left over.</summary>
    [Fact]
    public void Each_ship_carries_an_even_share_and_takes_it_with_her()
    {
        var sailed = Start.Load(Convoy, Yard, Port, new Dictionary<string, long> { ["steel"] = 7, ["iron"] = 1 }, ["a", "c", "B"], 0);
        Assert.Equal("B [iron, 1] [steel, 3] a [steel, 2] c [steel, 2]", Shares(sailed.Cargo[Convoy]));
        Assert.Equal((7, 1, 0), (sailed.Cargo[Convoy].Total("steel"), sailed.Cargo[Convoy].Total("iron"), sailed.Cargo[Convoy].Total("fuel")));

        var (less, entries) = sailed.LoseShip(Convoy, "B", 1);
        Assert.Equal([new(1, "CARGO_LOST", "cv-1", "iron", 1, Ship: "B"), new(1, "CARGO_LOST", "cv-1", "steel", 3, Ship: "B")], entries);
        Assert.Equal(EconomyCodes.CargoShips, Assert.Throws<InvalidOperationException>(() => less.LoseShip(Convoy, "B", 1)).Message);
        Assert.Equal(OrderCodes.UnknownConvoy, Assert.Throws<InvalidOperationException>(() => Start.LoseShip(Convoy, "a", 1)).Message);
        // What is left arrives, or is lost with the whole convoy.
        Assert.Equal([new(1, "CARGO_RECEIVED", "cv-1", "steel", 4)], less.Unload(Convoy, 1).Entries);
        Assert.Equal(4, less.Unload(Convoy, 1).Next.Stations[Port].Stock["steel"]);
        Assert.Equal([new(1, "CARGO_LOST", "cv-1", "steel", 4)], less.Lose(Convoy, 1).Entries);
        // The state between can be saved. With the last ship the cargo is gone, and the convoy is free to load again.
        var loose = less.Cargo[Convoy] with { Ships = less.Cargo[Convoy].Ships.ToImmutableSortedDictionary() };
        AssertSame(less, Stores.Restore(Plan, Two, less.Day, less.Stations, [new(Convoy, loose)], less.Projects));
        AssertSame(sailed, Stores.Restore(Plan, Two, 0, sailed.Stations, [new(Convoy, sailed.Cargo[Convoy] with { Ships = sailed.Cargo[Convoy].Ships.ToImmutableSortedDictionary() })], []));
        Assert.Empty(less.LoseShip(Convoy, "a", 1).Next.LoseShip(Convoy, "c", 1).Next.Cargo);
    }

    [Fact]
    public void A_ship_carries_for_one_convoy_at_a_time()
    {
        var sailed = Start.Load(Convoy, Yard, Port, Of("steel", 2), ["sh-1", "sh-2"], 0);
        Assert.Equal(OrderCodes.Committed, sailed.LoadRefusal(new("cv-2"), Yard, Port, Of("steel", 1), ["sh-0", "sh-2"], 0));
        Assert.Null(sailed.LoadRefusal(new("cv-2"), Yard, Port, Of("steel", 1), ["sh-3"], 0));
        Assert.Null(sailed.Unload(Convoy, 1).Next.LoadRefusal(new("cv-2"), Port, Yard, Of("steel", 1), ["sh-2"], 0));
    }

    /// <summary>What arrives or sinks belongs to the day that is open, as the day that is closed next does.</summary>
    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public void Arrivals_and_losses_belong_to_the_open_day(long day)
    {
        var stores = Start.CloseDay(1).Next.CloseDay(2).Next.Load(Convoy, Yard, Port, Of("steel", 1), One, 0);
        Assert.Throws<InvalidOperationException>(() => stores.Unload(Convoy, day));
        Assert.Throws<InvalidOperationException>(() => stores.Lose(Convoy, day));
        Assert.Throws<InvalidOperationException>(() => stores.LoseShip(Convoy, "sh-1", day));
        Assert.Equal((3, 3, 3), (stores.Unload(Convoy, 3).Entries[0].Day, stores.Lose(Convoy, 3).Entries[0].Day, stores.LoseShip(Convoy, "sh-1", 3).Entries[0].Day));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData(" ")]
    public void A_name_that_is_missing_is_refused_like_an_unknown_one(string? name)
    {
        Assert.Equal(OrderCodes.UnknownConvoy, Start.LoadRefusal(new(name!), Yard, Port, Of("fuel", 1), One, 0));
        Assert.Equal(EconomyCodes.CargoShips, Start.LoadRefusal(Convoy, Yard, Port, Of("fuel", 1), [name!], 0));
        Assert.Equal(OrderCodes.UnknownStation, Start.LoadRefusal(Convoy, new(name!), Port, Of("fuel", 1), One, 0));
        Assert.Equal(EconomyCodes.UnknownGood, Start.ReserveRefusal(Yard, name!, 1));
        Assert.Equal(EconomyCodes.UnknownHullClass, Start.LayDownRefusal(Yard, name!));
        Assert.Equal(EconomyCodes.NoGovernment, Start.ResearchRefusal(name!, Yard));
        Assert.Equal(EconomyCodes.NoGovernment, Assert.Throws<InvalidOperationException>(() => Start.LayDown(Yard, "escort", name!)).Message);
        Assert.Equal(EconomyCodes.CargoShips, Assert.Throws<InvalidOperationException>(() => Start.Load(Convoy, Yard, Port, Of("fuel", 1), One, 0).LoseShip(Convoy, name!, 1)).Message);
    }

    /// <summary>One unit on two ships: the second sails empty, and losing her loses nothing.</summary>
    [Fact]
    public void A_ship_can_sail_empty()
    {
        var sailed = Start.Load(Convoy, Yard, Port, Of("steel", 1), ["sh-1", "sh-2"], 0);
        AssertSame(sailed, Stores.Restore(Plan, Two, sailed.Day, sailed.Stations, sailed.Cargo, sailed.Projects));
        Assert.Empty(sailed.LoseShip(Convoy, "sh-2", 1).Entries);
        var empty = sailed.LoseShip(Convoy, "sh-1", 1).Next;
        AssertSame(empty, Stores.Restore(Plan, Two, empty.Day, empty.Stations, empty.Cargo, empty.Projects));
        Assert.Empty(empty.Unload(Convoy, 1).Entries);
    }

    [Fact]
    public void A_store_above_its_full_mark_keeps_what_it_has()
    {
        var stores = Start.WithReserve(Yard, "supplies", 0).Load(Convoy, Yard, Port, Of("supplies", 1290), One, 0);
        for (var day = 1; day <= 200; day++) stores = stores.CloseDay(day).Next;
        Assert.Equal(3700, stores.Stations[Port].Stock["supplies"]);
        stores = stores.Unload(Convoy, 201).Next;
        for (var day = 201; day <= 500; day++) stores = stores.CloseDay(day).Next;
        // 4,990 was above the mark of 3,700. It falls by its use, 6 a day, and is then held at the mark.
        Assert.Equal(3700, stores.Stations[Port].Stock["supplies"]);
    }

    [Fact]
    public void Ships_take_fuel_only_above_the_reserve_which_may_exceed_the_stock()
    {
        Assert.Equal(OrderCodes.UnknownStation, Start.ReleaseRefusal(Nowhere, 1));
        Assert.Equal(OrderCodes.Amount, Start.ReleaseRefusal(Yard, -1));
        Assert.Equal(OrderCodes.FuelReserve, Start.ReleaseRefusal(Yard, 1801));
        Assert.Equal(400, Start.Release(Yard, 1800).Stations[Yard].Stock["fuel"]);

        Assert.Equal(OrderCodes.UnknownStation, Start.ReserveRefusal(Nowhere, "fuel", 1));
        Assert.Equal(EconomyCodes.UnknownGood, Start.ReserveRefusal(Yard, "gold", 1));
        Assert.Equal(OrderCodes.Amount, Start.ReserveRefusal(Yard, "fuel", -1));
        var held = Start.WithReserve(Yard, "fuel", 2201);
        Assert.Equal(OrderCodes.FuelReserve, held.ReleaseRefusal(Yard, 1));
        Assert.Null(held.ReleaseRefusal(Yard, 0));
        // A reserve holds back ships and cargo, not the station itself.
        Assert.Equal(2188, held.CloseDay(1).Next.Stations[Yard].Stock["fuel"]);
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
    }

    [Fact]
    public void An_order_given_in_spite_of_a_refusal_throws()
    {
        var busy = Start.LayDown(Yard, "cruiser", "gov-a").Research("gov-a", Yard);
        Throws(EconomyCodes.YardBusy, () => busy.LayDown(Yard, "escort", "gov-a"));
        Throws(EconomyCodes.ProjectTaken, () => busy.Research("gov-a", Port));
        Throws(EconomyCodes.MaterialShort, () => busy.Awaken(Yard));
        Throws(OrderCodes.FuelReserve, () => busy.Release(Yard, 1801));
        Throws(OrderCodes.Amount, () => busy.WithReserve(Yard, "fuel", -1));

        static void Throws(string code, Func<Stores> order) => Assert.Equal(code, Assert.Throws<InvalidOperationException>(order).Message);
    }

    [Theory]
    [InlineData(2400, 2400, 0)]
    [InlineData(2399, 2399, 0)]
    [InlineData(2397, 2397, 0)]
    [InlineData(2395, 2399, 7)]
    [InlineData(2391, 2399, 14)]
    public void The_works_stop_at_the_full_mark_and_run_only_whole_batches(long steel, long after, long iron)
    {
        var (next, entries) = Load(Both(Holding("steel", steel))).CloseDay(11);
        Assert.Equal((after, 2100 - iron), (next.Stations[Yard].Stock["steel"], next.Stations[Yard].Stock["iron"]));
        // They have iron enough, so they do not wait for any.
        Assert.Empty(entries);
    }

    [Fact]
    public void Exactly_enough_steel_is_enough()
    {
        var job = new YardJob("escort", 3, 40, 12);
        // The works add 8 before the yard takes 12.
        Assert.Equal((4, 0), (Built(4)!.DaysDone, Day(4).Stock["steel"]));
        Assert.Equal((3, 11), (Built(3)!.DaysDone, Day(3).Stock["steel"]));
        YardJob? Built(long steel) => Day(steel).Job;
        StationStores Day(long steel) => Load(Both(Holding("steel", steel) with { Job = job })).CloseDay(11).Next.Stations[Yard];
    }

    [Fact]
    public void A_stations_own_figure_can_be_0()
    {
        var stock = Stores.Open(Plan, [new("st-yard", "yard", Of("supplies", 0), 0)]).CloseDay(1).Next.Stations[Yard].Stock;
        Assert.Equal((900, 2100, 1300 - 22), (stock["steel"], stock["iron"], stock["supplies"]));
    }

    /// <summary>Most languages sort "a" before "B". Ordinal order does not, and is the same on every machine.</summary>
    [Fact]
    public void Everything_is_in_ordinal_order()
    {
        var plan = Plan with { Goods = [.. Plan.Goods, "a", "B"], Classes = [Plan.Classes[0] with { Uses = new Dictionary<string, long> { ["a"] = 1, ["B"] = 1 } }] };
        EconomyStation[] stations = [new("st-yard", "yard")];
        var stores = Stores.Open(plan, stations).Research("a", Yard).Research("B", Yard);
        var loose = stores.Stations[Yard] with { Stock = stores.Stations[Yard].Stock.ToImmutableSortedDictionary(), Reserve = stores.Stations[Yard].Reserve.ToImmutableSortedDictionary() };
        foreach (var each in new[] { stores, Stores.Restore(plan, stations, 0, [new(Yard, loose)], [], stores.Projects.ToImmutableSortedDictionary()) })
        {
            Assert.Equal(["B", "a", "essence"], each.Stations[Yard].Stock.Keys.Take(3));
            Assert.Equal(["B", "a", "essence"], each.Stations[Yard].Reserve.Keys.Take(3));
            Assert.Equal(["B", "a"], each.Projects.Keys);
            Assert.Equal(["B", "a"], each.CloseDay(1).Entries.Select(x => x.Good));
        }
    }

    [Fact]
    public void Only_the_government_that_ended_its_project_builds_faster()
    {
        // The port sorts first, so a yield that went to the first station would show.
        var stores = Start.Research("gov-a", Yard);
        for (var day = 1; day <= 69; day++) stores = stores.CloseDay(day).Next;
        Assert.Equal(40, stores.LayDown(Yard, "escort", "gov-a").Stations[Yard].Job!.Days);
        (stores, var entries) = stores.CloseDay(70);
        Assert.Contains(new(70, "PROJECT_COMPLETE", "gov-a"), entries);
        Assert.Equal((15, 0), (stores.Stations[Yard].Stock["essence"], stores.Stations[Port].Stock["essence"]));
        Assert.Equal(30, stores.LayDown(Yard, "escort", "gov-a").Stations[Yard].Job!.Days);
        Assert.Equal(40, stores.LayDown(Yard, "escort", "gov-b").Stations[Yard].Job!.Days);
        // It ends once and cannot be begun again.
        Assert.Equal(15, stores.CloseDay(71).Next.Stations[Yard].Stock["essence"]);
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
        Assert.Equal([140400, 21600, 98940, 69600, 0], year.Totals[0]);
        Assert.Equal([64583, 6760, 80860, 59891, 105], year.Totals[180]);
        Assert.Equal([57290, 6600, 88800, 60086, 105], year.Totals[365]);
        Assert.Equal((234, 162, 699, 1), (year.Sailed, year.Refused["CARGO_RESERVE"], year.Refused["FUEL_RESERVE"], year.Stores.Cargo.Count));
        Assert.Equal([("CARGO_RECEIVED", 233), ("HULL_COMPLETE", 84), ("PROJECT_COMPLETE", 7), ("SHORT", 36780), ("WORKS_WAITING", 431), ("YARD_WAITING", 202)],
            year.Entries.CountBy(x => x.Code).Select(x => (x.Key, x.Value)).Order());
        var shorts = year.Entries.Where(x => x.Code == EconomyCodes.Short).ToList();
        Assert.Equal((378422, 51), (shorts.Sum(x => x.Amount), shorts[0].Day));
    }

    [Fact]
    public void The_order_of_the_data_changes_nothing()
    {
        var mirrored = Plan with { Goods = [.. Plan.Goods.Reverse()], Classes = [.. Plan.Classes.Reverse()], Hulls = [.. Plan.Hulls.Reverse()] };
        var (one, other) = (EconomyYear.Play(Plan, days: 100), EconomyYear.Play(mirrored, reverse: true, days: 100));
        Assert.Equal(one.Entries, other.Entries);
        AssertSame(one.Stores, other.Stores);
    }

    /// <summary>Day 100 has cargo at sea, yards at work on both kinds of terms, ended projects and one that runs.</summary>
    [Fact]
    public void A_state_taken_apart_and_restored_goes_on_the_same()
    {
        var before = EconomyYear.Play(Plan, days: 100).Stores.Research("gov-late", new("st-09"));
        Assert.NotEmpty(before.Cargo);
        Assert.Equal([12, 16], before.Stations.Values.Select(x => x.Job?.PerDay).OfType<long>().Distinct().Order());
        var after = Stores.Restore(Plan, EconomyYear.Stations(), before.Day, before.Stations, before.Cargo, before.Projects);
        AssertSame(before, after);
        for (var day = before.Day + 1; day <= 180; day++)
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
        Assert.Equal(one.Cargo.Select(x => (x.Key, x.Value.To, Shares(x.Value))), other.Cargo.Select(x => (x.Key, x.Value.To, Shares(x.Value))));
        Assert.Equal(one.Projects, other.Projects);
    }

    private static string Shares(Cargo cargo) => string.Join(' ', cargo.Ships.Select(x => $"{x.Key} {string.Join(' ', x.Value)}"));

    public static TheoryData<string> Contradictions() => [.. Broken.Keys];

    private static ImmutableSortedDictionary<string, ImmutableSortedDictionary<string, long>> Aboard(params ImmutableSortedDictionary<string, long>[] shares) =>
        shares.Select((share, i) => KeyValuePair.Create($"sh-{i}", share)).ToImmutableSortedDictionary();
    private static ImmutableSortedDictionary<string, long> Tonnes(long fuel) => Start.Stations[Yard].Stock.Clear().Add("fuel", fuel);
    private const long Half = 500_000_000_000_000_000;
    private static StationStores Holding(string good, long amount) => YardWith(x => x with { Stock = x.Stock.SetItem(good, amount) });
    private static StationStores YardWith(Func<StationStores, StationStores> change) => change(Start.Stations[Yard]);
    private static KeyValuePair<StationId, StationStores>[] Both(StationStores yard) => [new(Yard, yard), new(Port, Start.Stations[Port])];

    private static readonly Dictionary<string, Func<Stores>> Broken = new()
    {
        ["a day before the start"] = () => Load(day: -1),
        ["a day past every campaign"] = () => Load(day: long.MaxValue),
        ["a stock past every campaign"] = () => Load(Both(YardWith(x => x with { Stock = x.Stock.SetItem("fuel", long.MaxValue) }))),
        ["stocks that together are too much"] = () => Load([new(Yard, Holding("fuel", Half)), new(Port, Start.Stations[Port] with { Stock = Holding("fuel", Half + 1).Stock })]),
        ["cargo past every campaign"] = () => Load(cargo: [new(Convoy, new(Port, Aboard(Start.Stations[Yard].Stock.Clear().Add("fuel", long.MaxValue))))]),
        ["a stock and cargo that together are too much"] = () => Load(Both(Holding("fuel", Half)), cargo: [new(Convoy, new(Port, Aboard(Start.Stations[Yard].Stock.Clear().Add("fuel", Half + 1))))]),
        ["a station is missing"] = () => Load([new(Yard, Start.Stations[Yard])]),
        ["another station"] = () => Load([.. Both(Start.Stations[Yard]), new(Nowhere, Start.Stations[Port])]),
        ["a station twice"] = () => Load([.. Both(Start.Stations[Yard]), new(Port, Start.Stations[Yard])]),
        ["a stock below 0"] = () => Load(Both(YardWith(x => x with { Stock = x.Stock.SetItem("fuel", -1) }))),
        ["a good without a stock"] = () => Load(Both(YardWith(x => x with { Stock = x.Stock.Remove("fuel") }))),
        ["an unknown good"] = () => Load(Both(YardWith(x => x with { Stock = x.Stock.Add("gold", 1) }))),
        ["a reserve below 0"] = () => Load(Both(YardWith(x => x with { Reserve = x.Reserve.SetItem("fuel", -1) }))),
        ["no station value"] = () => Load(Both(null!)),
        ["no stock"] = () => Load(Both(YardWith(x => x with { Stock = null! }))),
        ["no cargo value"] = () => Load(cargo: [new(Convoy, null!)]),
        ["no goods in a cargo"] = () => Load(cargo: [new(Convoy, new(Port, Aboard([null!])))]),
        ["no project value"] = () => Load(projects: [new("gov-a", null!)]),
        ["work of less than no days"] = () => Load(Both(YardWith(x => x with { Job = new("escort", -1, 40, 12) }))),
        ["a project of less than no days"] = () => Load(projects: [new("gov-a", new(Port, -1))]),
        ["more work on better terms than days since the project"] = () => Load(Both(YardWith(x => x with { Job = new("escort", 6, 30, 16) })), day: 75, projects: [new("gov-a", new(Port, 70))]),
        ["a hull without a yard"] = () => Load([new(Yard, Start.Stations[Yard]), new(Port, Start.Stations[Port] with { Job = new("escort", 1, 40, 12) })]),
        ["an unknown hull"] = () => Load(Both(YardWith(x => x with { Job = new("raft", 1, 40, 12) }))),
        ["terms of no class"] = () => Load(Both(YardWith(x => x with { Job = new("escort", 1, 39, 12) }))),
        ["better terms before any project ended"] = () => Load(Both(YardWith(x => x with { Job = new("escort", 1, 30, 16) })), day: 100),
        ["a finished hull in the yard"] = () => Load(Both(YardWith(x => x with { Job = new("escort", 40, 40, 12) })), day: 50),
        ["more work than days"] = () => Load(Both(YardWith(x => x with { Job = new("escort", 11, 40, 12) }))),
        ["cargo to nowhere"] = () => Load(cargo: [new(Convoy, new(Nowhere, Aboard(Start.Stations[Yard].Stock.Clear().Add("fuel", 1))))]),
        ["a convoy without a ship"] = () => Load(cargo: [new(Convoy, new(Port, Aboard()))]),
        ["no ships of a cargo"] = () => Load(cargo: [new(Convoy, new(Port, null!))]),
        ["a ship without a name"] = () => Load(cargo: [new(Convoy, new(Port, Aboard().Add(" ", Tonnes(1))))]),
        ["shares that are not even"] = () => Load(cargo: [new(Convoy, new(Port, Aboard(Tonnes(7), Tonnes(5))))]),
        ["what is left over with the last ship"] = () => Load(cargo: [new(Convoy, new(Port, Aboard(Tonnes(5), Tonnes(6))))]),
        ["cargo of an unknown good"] = () => Load(cargo: [new(Convoy, new(Port, Aboard(Start.Stations[Yard].Stock.Clear().Add("gold", 1))))]),
        ["cargo of 0"] = () => Load(cargo: [new(Convoy, new(Port, Aboard(Start.Stations[Yard].Stock.Clear().Add("fuel", 0))))]),
        ["a ship with two cargoes"] = () => Load(cargo: [new(Convoy, new(Port, Aboard(Tonnes(1)))), new(new("cv-2"), new(Yard, Aboard(Tonnes(1))))]),
        ["a convoy without a name"] = () => Load(cargo: [new(new(" "), new(Port, Aboard(Tonnes(1))))]),
        ["a project of nobody"] = () => Load(projects: [new("", new(Port, 1))]),
        ["a project for nowhere"] = () => Load(projects: [new("gov-a", new(Nowhere, 1))]),
        ["a project older than the campaign"] = () => Load(projects: [new("gov-a", new(Port, 11))]),
        ["a project past its end"] = () => Load(day: 200, projects: [new("gov-a", new(Port, 71))])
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

    /// <summary>The checks of a save must stop at what play can reach, and not one day before it.</summary>
    [Fact]
    public void A_state_at_the_edge_of_what_can_happen_loads()
    {
        var stores = Start.Research("gov-a", Port);
        for (var day = 1; day <= 70; day++) stores = stores.CloseDay(day).Next;
        stores = stores.LayDown(Yard, "escort", "gov-a").CloseDay(71).Next;
        Assert.Equal(new YardJob("escort", 1, 30, 16), stores.Stations[Yard].Job);
        AssertSame(stores, Stores.Restore(Plan, Two, 71, stores.Stations, stores.Cargo, stores.Projects));

        var last = SimTime.Limit.Minutes / SimTime.MinutesPerDay;
        Assert.Equal(last, Load(day: last).Day);
        Assert.Throws<InvalidDataException>(() => Load(day: last + 1));
    }

    [Fact]
    public void Works_of_exactly_one_batch_a_day_are_allowed()
    {
        var plan = WithYard(x => x with { Opening = Of("iron", 7), Full = new Dictionary<string, long> { ["supplies"] = 9, ["steel"] = 4 }, Uses = Of("fuel", 0) });
        Assert.Equal(4, Stores.Open(plan, [new("st-yard", "yard", WorksPerDay: 4)]).CloseDay(1).Next.Stations[Yard].Stock["steel"]);
    }

    /// <summary>A station may hold back any amount, so a save with one has to load. The most a save may hold still leaves room for what comes.</summary>
    [Fact]
    public void The_largest_state_that_loads_goes_on()
    {
        var stores = Load([new(Yard, Holding("fuel", Half - 500) with { Reserve = Start.Stations[Yard].Reserve.SetItem("fuel", long.MaxValue) }), new(Port, Start.Stations[Port])],
            cargo: [new(Convoy, new(Yard, Aboard(Start.Stations[Yard].Stock.Clear().Add("fuel", Half))))]);
        Assert.Equal(OrderCodes.FuelReserve, stores.ReleaseRefusal(Yard, 1));
        Assert.Equal(2 * Half - 500 - 12, stores.Unload(Convoy, 11).Next.CloseDay(11).Next.Stations[Yard].Stock["fuel"]);
    }

    /// <summary>The least there can be: what a world without an economy gets.</summary>
    [Fact]
    public void An_economy_of_fuel_alone_changes_only_by_what_is_taken()
    {
        var none = new Dictionary<string, long>();
        var plan = new EconomyPlan(["fuel"], "fuel", "fuel", [new("port", none, none, new Dictionary<string, long> { ["fuel"] = 200 }, new Dictionary<string, long> { ["fuel"] = 60 }, none, false, 0)], []);
        EconomyStation[] stations = [new("st-a1", "port")];
        var port = new StationId("st-a1");
        var stores = Stores.Open(plan, stations);
        foreach (var day in new[] { 1, 2, 3 })
        {
            (stores, var entries) = stores.CloseDay(day);
            Assert.Empty(entries);
        }
        Assert.Equal(200, stores.Stations[port].Stock["fuel"]);
        Assert.Equal(OrderCodes.FuelReserve, stores.ReleaseRefusal(port, 141));
        stores = stores.Release(port, 140);
        Assert.Equal(60, stores.Stations[port].Stock["fuel"]);
        Assert.Equal(EconomyCodes.NoProject, stores.ResearchRefusal("gov-a", port));
        Assert.Equal(EconomyCodes.NoAwakening, stores.AwakenRefusal(port));
        Assert.Equal(EconomyCodes.UnknownHullClass, stores.LayDownRefusal(port, "escort"));
        AssertSame(stores, Stores.Restore(plan, stations, stores.Day, stores.Stations, [], []));
        // A project cannot have come from here.
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Stores.Restore(plan, stations, 3, stores.Stations, [], [new("gov-a", new(port, 1))])).Message);
    }

    public static TheoryData<string, string> Faults() => [.. BadPlans.Select(x => (x.Key, x.Value.Message))];

    private static EconomyPlan WithYard(Func<StationClass, StationClass> change) => Plan with { Classes = [change(Plan.Classes[0]), .. Plan.Classes[1..]] };
    private static EconomyPlan WithEscort(Func<HullClass, HullClass> change) => Plan with { Hulls = [change(Plan.Hulls[0]), Plan.Hulls[1]] };

    private static readonly Dictionary<string, (Func<Stores> Open, string Message)> BadPlans = new()
    {
        ["no goods"] = (() => Stores.Open(Plan with { Goods = null! }, Two), "ECONOMY_MISSING The plan has no goods."),
        ["no classes"] = (() => Stores.Open(Plan with { Classes = null! }, Two), "ECONOMY_MISSING The plan has no classes."),
        ["no hulls"] = (() => Stores.Open(Plan with { Hulls = null! }, Two), "ECONOMY_MISSING The plan has no hull classes."),
        ["no opening"] = (() => Stores.Open(WithYard(x => x with { Opening = null! }), Two), "ECONOMY_MISSING Class 'yard' has no opening stock."),
        ["no makes"] = (() => Stores.Open(WithYard(x => x with { Makes = null! }), Two), "ECONOMY_MISSING Class 'yard' has no list of what it makes."),
        ["no uses"] = (() => Stores.Open(WithYard(x => x with { Uses = null! }), Two), "ECONOMY_MISSING Class 'yard' has no list of what it uses."),
        ["no reserve"] = (() => Stores.Open(WithYard(x => x with { Reserve = null! }), Two), "ECONOMY_MISSING Class 'yard' has no reserve."),
        ["no marks"] = (() => Stores.Open(WithYard(x => x with { Full = null! }), Two), "ECONOMY_MISSING Class 'yard' has no full marks."),
        ["no terms"] = (() => Stores.Open(WithEscort(x => x with { Terms = null! }), Two), "ECONOMY_MISSING Hull class 'escort' has no terms."),
        ["no later terms"] = (() => Stores.Open(WithEscort(x => x with { AfterProject = null! }), Two), "ECONOMY_MISSING Hull class 'escort' has no terms after the project."),
        ["no stations"] = (() => Stores.Open(Plan, null!), "ECONOMY_MISSING The plan has no stations."),
        ["no class of a station"] = (() => Stores.Open(Plan, [new("st-yard", null!)]), "ECONOMY_CLASS Station 'st-yard' has the unknown class ''."),
        ["no ship good"] = (() => Stores.Open(Plan with { ShipGood = null! }, Two), "ECONOMY_GOOD Ships burn the unknown good ''."),
        ["good twice"] = (() => Stores.Open(Plan with { Goods = [.. Plan.Goods, "fuel"] }, Two), "ECONOMY_GOOD The good 'fuel' is there twice."),
        ["blank good"] = (() => Stores.Open(Plan with { Goods = [.. Plan.Goods, " "] }, Two), "ECONOMY_GOOD A good has a blank, padded or unreadable identifier."),
        ["split good"] = (() => Stores.Open(Plan with { Goods = [.. Plan.Goods, "go\u2028ld"] }, Two), "ECONOMY_GOOD A good has a blank, padded or unreadable identifier."),
        ["ships burn"] = (() => Stores.Open(Plan with { ShipGood = "gold" }, Two), "ECONOMY_GOOD Ships burn the unknown good 'gold'."),
        ["work needs"] = (() => Stores.Open(Plan with { WorkGood = "gold" }, Two), "ECONOMY_GOOD Work needs the unknown good 'gold'."),
        ["class twice"] = (() => Stores.Open(Plan with { Classes = [.. Plan.Classes, Plan.Classes[0]] }, Two), "ECONOMY_CLASS The class 'yard' is there twice."),
        ["class good"] = (() => Stores.Open(WithYard(x => x with { Uses = Of("gold", 1) }), Two), "ECONOMY_GOOD Class 'yard' names the unknown good 'gold'."),
        ["class amount"] = (() => Stores.Open(WithYard(x => x with { Opening = Of("fuel", -1) }), Two), "ECONOMY_AMOUNT Class 'yard' has -1 of 'fuel'. An amount lies between 0 and 1000000."),
        ["class too much"] = (() => Stores.Open(WithYard(x => x with { Opening = Of("fuel", 1_000_001) }), Two), "ECONOMY_AMOUNT Class 'yard' has 1000001 of 'fuel'. An amount lies between 0 and 1000000."),
        ["class works"] = (() => Stores.Open(WithYard(x => x with { WorksPerDay = -1 }), Two), "ECONOMY_AMOUNT The works of 'yard' put out -1. An amount lies between 0 and 1000000."),
        ["makes without a mark"] = (() => Stores.Open(WithYard(x => x with { Makes = Of("essence", 1) }), Two), "ECONOMY_AMOUNT Station 'st-yard' makes 'essence' but has no full mark for it."),
        ["works without a mark"] = (() => Stores.Open(Plan, [new("st-port", "port", WorksPerDay: 2)]), "ECONOMY_AMOUNT Station 'st-port' makes 'steel' but has no full mark for it."),
        ["works below a batch"] = (() => Stores.Open(Plan, [new("st-yard", "yard", WorksPerDay: 1)]), "ECONOMY_AMOUNT The works of 'st-yard' can never put out a whole batch of 4."),
        ["mark below a batch"] = (() => Stores.Open(WithYard(x => x with { Full = new Dictionary<string, long> { ["supplies"] = 9, ["steel"] = 1 } }), Two), "ECONOMY_AMOUNT The works of 'st-yard' can never put out a whole batch of 4."),
        ["recipe output"] = (() => Stores.Open(Plan with { Works = Plan.Works! with { Output = "gold" } }, Two), "ECONOMY_GOOD The works make the unknown good 'gold'."),
        ["project amount"] = (() => Stores.Open(Plan with { Project = new(70, "essence", 0) }, Two), "ECONOMY_AMOUNT The yield of the project is 0. It must be between 1 and 1000000."),
        ["recipe good"] = (() => Stores.Open(Plan with { Works = Plan.Works! with { Input = "gold" } }, Two), "ECONOMY_GOOD The works use the unknown good 'gold'."),
        ["no recipe"] = (() => Stores.Open(Plan with { Works = null }, Two), "ECONOMY_WORKS The works of 'st-yard' have no recipe."),
        ["recipe itself"] = (() => Stores.Open(Plan with { Works = Plan.Works! with { Input = "steel" } }, Two), "ECONOMY_WORKS The works turn 'steel' into itself."),
        ["recipe amount"] = (() => Stores.Open(Plan with { Works = Plan.Works! with { InputAmount = 0 } }, Two), "ECONOMY_AMOUNT A batch of the works is 0. It must be between 1 and 1000000."),
        ["hull twice"] = (() => Stores.Open(Plan with { Hulls = [.. Plan.Hulls, Plan.Hulls[0]] }, Two), "ECONOMY_HULL The hull class 'escort' is there twice."),
        ["hull speed alone"] = (() => Stores.Open(WithEscort(x => x with { SpeedKnots = 12 }), Two), "ECONOMY_HULL Hull class 'escort' has only one of a speed and a use of fuel."),
        ["hull fuel alone"] = (() => Stores.Open(WithEscort(x => x with { BurnMilliPerNm = 50 }), Two), "ECONOMY_HULL Hull class 'escort' has only one of a speed and a use of fuel."),
        ["hull speed"] = (() => Stores.Open(WithEscort(x => x with { SpeedKnots = 0, BurnMilliPerNm = 50 }), Two), "ECONOMY_AMOUNT The speed of hull class 'escort' is 0. It must be between 1 and 1000000."),
        ["hull fuel"] = (() => Stores.Open(WithEscort(x => x with { SpeedKnots = 12, BurnMilliPerNm = 0 }), Two), "ECONOMY_AMOUNT What hull class 'escort' burns is 0. It must be between 1 and 1000000."),
        ["hull good"] = (() => Stores.Open(WithEscort(x => x with { Material = "gold" }), Two), "ECONOMY_GOOD Hull class 'escort' is built of the unknown good 'gold'."),
        ["hull days"] = (() => Stores.Open(WithEscort(x => x with { Terms = new(0, 12) }), Two), "ECONOMY_AMOUNT The days of hull class 'escort' is 0. It must be between 1 and 1000000."),
        ["hull a day"] = (() => Stores.Open(WithEscort(x => x with { AfterProject = new(30, 0) }), Two), "ECONOMY_AMOUNT The material a day of hull class 'escort' is 0. It must be between 1 and 1000000."),
        ["project good"] = (() => Stores.Open(Plan with { Project = new(70, "gold", 1) }, Two), "ECONOMY_GOOD The project gives the unknown good 'gold'."),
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
