using System.Text;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Battle;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>
/// Enemies who meet in a sea zone. The examples W3 to W6, W12 and W13 are those of docs/plans/war.md. East is gov-a and west is gov-b, whose
/// port st-b1 has guns.
/// </summary>
public class ZoneTests
{
    internal const string Leader = "leader:gov-a", Host = "leader:gov-b", East = "po-af", West = "po-bf", Port = "po-b1", Zone = "zone-b";
    internal const long Day = SimTime.MinutesPerDay, Met = 2700, Over = 2745;
    internal static readonly StationId A = new("st-a1"), P = new("st-b1"), Q = new("st-b2");
    internal static readonly FleetId Ours = new("fl-a"), Theirs = new("fl-b");
    internal static readonly EscortId Cruiser = new("sh-a1"), Escort = new("sh-a2"), Lone = new("sh-b1");

    /// <summary>The invented figures of <see cref="BattleFixture"/>, as a scenario says them.</summary>
    internal static BattleBlock Block(params string[] armed)
    {
        static WeaponFigures Weapon(string type, string layer, int reload, int @base, int damage) => new(type, layer, 14000, reload, @base, 170, damage, 50, 25, 10);
        static Dictionary<string, int> Salvos(params (string Weapon, int Count)[] list) => list.ToDictionary(x => x.Weapon, x => x.Count);
        return new(new(1, 45, 700, ["surface"], 800, 1200, 90, 50), 1440, new(60000, 40000),
            new Dictionary<string, WeaponFigures>
            {
                ["medium_gun"] = Weapon("gun", "surface", 1, 250, 40),
                ["ship_torpedo"] = Weapon("torpedo", "surface", 15, 200, 260),
                ["light_gun"] = Weapon("gun", "surface", 1, 240, 18),
                ["depth_charge"] = Weapon("depth_charge", "submerged", 5, 300, 90),
                ["coast_gun"] = Weapon("gun", "surface", 2, 280, 60)
            },
            new Dictionary<string, ClassFigures>
            {
                ["cruiser"] = new("cruiser", "cruiser", "surface", 420, Salvos(("medium_gun", 140), ("ship_torpedo", 6))),
                ["escort"] = new("escort", "escort", "surface", 150, Salvos(("light_gun", 110), ("depth_charge", 20)))
            }, armed.Length == 0 ? null : new(armed, "battery", "battery", "surface", 200, Salvos(("coast_gun", 150))));
    }

    /// <summary>East's fleet is a cruiser and an escort, west's one escort. All other ships are in fleets that nobody commands.</summary>
    internal static ScenarioV2 World(int delay = 360, bool hasGuns = true, int day = 2)
    {
        var file = WarTests.World(day, delay);
        var plan = file.Economy!.Plan;
        var yard = plan.Classes.Single(x => x.Id == "yard");
        return file with
        {
            Battle = Block(hasGuns ? ["fort"] : []),
            Fleets = [.. file.Fleets, new("fl-d", "gov-a"), new("fl-e", "gov-b")],
            Posts = [.. file.Posts.Select(x => x.Id switch { East => x with { Holder = "ch-a1" }, West => x with { Holder = "ch-b1" }, _ => x }),
                new("po-ad", Post.FleetKind, "fl-d", null), new("po-be", Post.FleetKind, "fl-e", null)],
            Escorts = [.. file.Escorts.Select(x => x.Id switch
            {
                "sh-a1" => x with { Class = "cruiser" },
                "sh-a2" or "sh-b1" => x,
                _ => x.Fleet == "fl-a" ? x with { Fleet = "fl-d" } : x.Fleet == "fl-b" ? x with { Fleet = "fl-e" } : x
            })],
            Economy = file.Economy with
            {
                Plan = plan with
                {
                    Classes = [.. plan.Classes.Append(yard with { Id = "fort" }).Select(x => x with
                {
                    Opening = new Dictionary<string, long>(x.Opening) { ["fuel"] = 3000 }, Full = new Dictionary<string, long>(x.Full) { ["fuel"] = 6000 }
                })]
                },
                Stations = [.. file.Economy.Stations.Select(x => x.Id == "st-b1" ? x with { Class = "fort" } : x)]
            }
        };
    }

    /// <summary>The same for another world, where every yard has guns.</summary>
    internal static ScenarioV2 With(ScenarioV2 file) => file with { Battle = Block("yard") };

    /// <summary>For the stored save: the leader of west promised the officer who is lost two meetings, and by her order she misses the first.</summary>
    internal static ScenarioV2 Saved() => World() with { Fixture = new([], [], [new("me-1", "st-b1", 2000, "ch-b0", "ch-b1"), new("me-2", "st-b1", 20000, "ch-b0", "ch-b1")], []) };

    /// <summary>One battle has ended, with a ship sunk, ships damaged and guns silent or damaged, and another lasts.</summary>
    internal static Campaign Busy()
    {
        var file = Saved();
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 500ul);
            // She comes home on day 3, writes about the meeting, and goes out again.
            var campaign = At(Give(At(Start(file, seed), 99), West, InPort(1), Host), 599);
            campaign = At(Give(At(Give(campaign, East, new StayAt(Ours, A, P, 5)), 2899), West, InPort(), Host), 3100);
            if (campaign.State is not { Fleet: { Sunk.Count: 1, Damaged.Count: 2 }, Guns.Count: 1 } || !campaign.State.Fleet.Sunk.Contains(Lone)) continue;
            At(Give(campaign, "po-be", new StayAt(new("fl-e"), P, P, 3), Host), 3110);
            Assert.Single(campaign.State.Battles!.Running);
            return campaign;
        }
    }

    internal static Campaign Start(ScenarioV2 file, ulong seed = 7) => Campaign.Start(Scenario.From(file), seed);

    internal static Campaign At(Campaign campaign, long minute)
    {
        campaign.AdvanceTo(new(minute));
        return campaign;
    }

    internal static Campaign Give(Campaign campaign, string office, Command command, string? instructed = null)
    {
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command) { InstructedBy = instructed, DecidedBy = Decider.Player }).Rejection);
        return campaign;
    }

    internal static string? Refusal(Campaign campaign) => campaign.State.Log.OfType<OrderRefused>().LastOrDefault()?.Code;
    internal static string? Asked(Campaign campaign, Command command, string office, string? instructed = null) => campaign.Preview(new Order(office, campaign.NextNumber(office), command) { InstructedBy = instructed });
    internal static string Error(ScenarioV2 file) => Assert.Throws<InvalidDataException>(() => Start(file)).Message;
    internal static List<Report> Told(Campaign campaign, string reader, EventKind kind) => [.. campaign.Reports(reader).Where(x => x.Kind == kind)];
    internal static StayAt InPort(int days = 5) => new(Theirs, P, P, days);

    /// <summary>West's escort stays at home from minute 100, and east's two ships come in minute 2,700.</summary>
    internal static Campaign Meet(ScenarioV2 file, ulong seed = 7, int days = 5) => At(Give(At(Give(At(Start(file, seed), 99), West, InPort()), 299), East, new StayAt(Ours, A, P, days)), Met);

    internal static void SaysTheSame(Campaign campaign, ScenarioV2 file) => Assert.Equal(campaign.Checksum(), Campaign.Load(Scenario.From(file), campaign.Save()).Checksum());

    /// <summary>Nothing depends on luck: each side has the middle of it, and a hit costs what it costs.</summary>
    internal static ScenarioV2 Even(ScenarioV2 file) => file with { Battle = file.Battle! with { Rules = file.Battle.Rules with { LuckLeast = 1000, LuckMost = 1000 } } };

    // The worked examples

    /// <summary>The campaign's own battle, with the draws of the example.</summary>
    [Fact]
    public void W3_the_battle_is_the_one_of_the_example()
    {
        var campaign = Meet(World());
        var (name, battle) = Assert.Single(campaign.State.Battles!.Running);
        Assert.Equal("zone-b:2700", name);
        Assert.Equal(["guns:st-b1", "sh-a1", "sh-a2", "sh-b1"], battle.Request.Units.Select(x => x.Id));
        var result = campaign.State.Battles.Advance(name, new(Over), [], new ListedDraws([480, 530, 400, 620, 350, 560], "battle.zone-b:2700.hit")).Result;
        Assert.Equal([("guns:st-b1", 0L, null), ("sh-a1", 310L, null), ("sh-a2", 89L, null), ("sh-b1", 43L, "exit:gov-b")],
            result.Records.OfType<UnitReleased>().Select(x => (x.Unit, x.Remaining.HullPoints, x.Exit)).OrderBy(x => x.Unit, StringComparer.Ordinal));
        Assert.Empty(result.Records.OfType<UnitSunk>());
    }

    /// <summary>What the battle hands back is what the campaign holds afterwards, for many seeds.</summary>
    [Fact]
    public void The_result_of_a_battle_is_carried_out_and_nothing_else()
    {
        var sunk = 0;
        for (var seed = 1ul; seed <= 40; seed++)
        {
            var campaign = Meet(World(), seed);
            var name = Assert.Single(campaign.State.Battles!.Running).Key;
            var records = campaign.State.Battles.Advance(name, new(Over), [], new StreamDraws(campaign.State.Random)).Result.Records;
            At(campaign, Over);
            Assert.Empty(campaign.State.Battles!.Running);
            var gone = records.OfType<UnitSunk>().Select(x => x.Unit).ToList();
            Assert.Equal(gone.Order(StringComparer.Ordinal), campaign.State.Fleet.Sunk.Select(x => x.Value));
            foreach (var x in records.OfType<UnitReleased>())
                Assert.Equal(x.Remaining.HullPoints, x.Unit == "guns:st-b1" ? campaign.State.Guns.GetValueOrDefault(P, 200) : campaign.State.Fleet.Damaged.GetValueOrDefault(new(x.Unit), x.Unit == "sh-a1" ? 420 : 150));
            // Its stream is never used again.
            Assert.DoesNotContain(campaign.State.Random.Positions.Keys, x => x.StartsWith("battle.", StringComparison.Ordinal));
            SaysTheSame(campaign, World());
            sunk += gone.Count;
        }
        Assert.InRange(sunk, 1, 40);
    }

    [Theory]
    [InlineData(2700)]
    [InlineData(2720)]
    [InlineData(2744)]
    [InlineData(2745)]
    public void W4_saved_in_the_middle_it_ends_the_same(long minute)
    {
        var file = World();
        var campaign = Meet(file);
        var loaded = Campaign.Load(Scenario.From(file), At(campaign, minute).Save());
        Assert.Equal(minute < Over ? 1 : 0, loaded.State.Battles!.Running.Count);
        for (var day = 3; day < 12; day++) Assert.Equal(At(campaign, day * Day).Checksum(), At(loaded, day * Day).Checksum());
    }

    /// <summary>The first seed in which west's only ship is sunk.</summary>
    internal static ulong Fatal(ScenarioV2 file) => Enumerable.Range(1, 400).Select(x => (ulong)x).First(seed => At(Meet(file, seed), Over).State.Fleet.Sunk.Contains(Lone));

    [Fact]
    public void W11_the_other_side_comes()
    {
        var file = World();
        var comes = file with { Orders = [new("or-come", Leader, 3, new("Operations", "stay", new Dictionary<string, string> { ["fleet"] = "fl-a", ["from"] = "st-a1", ["waters"] = "st-b1", ["days"] = "5" }))] };
        string Read(ScenarioV2 world, long minute)
        {
            var campaign = At(Start(world), minute);
            return string.Join('\n', new[] { Host, West, Port }.SelectMany(x => campaign.Reports(x).Select(y => y.ToString()).Concat(campaign.Ships(x).Select(y => y.ToString())).Concat(campaign.Zones(x).Select(y => $"{y.Zone} {y.Holder} {y.Since}")).Concat(campaign.Alerts(x, 30).Select(y => y.ToString()))
                .Concat(campaign.Forecast(new Order(x, campaign.NextNumber(x), x == Port ? new SetFuelReserve(P, 5) : InPort()) { InstructedBy = x == Host ? null : Host }).Select(y => y.ToString()))));
        }
        foreach (var minute in new[] { 1500, 3000, (3 * Day) - 1 }) Assert.Equal(Read(file, minute), Read(comes, minute));

        // Nobody has admitted it, and west has ships in those waters.
        var campaign = At(Give(At(Start(comes), 99), West, InPort(9)), (3 * Day) - 1);
        Assert.Empty(Sailed(campaign));
        Assert.Equal([3 * Day, 3 * Day], Sailed(At(campaign, 3 * Day)));
        var there = campaign.State.Fleet.Escorts[Cruiser].Voyage!.Stay!.There.Minutes;
        // She is on her way, and nobody of west has heard a word of it.
        foreach (var minute in new[] { 3 * Day, (3 * Day) + 400, there - 1 }) Assert.Equal(Read(file, minute), Read(comes, minute));
        Assert.Empty(At(campaign, there - 1).State.Battles!.Running);
        Assert.Single(At(campaign, there).State.Battles!.Running);
        SaysTheSame(campaign, comes);
        Assert.Equal([3 * Day, 3 * Day], Sailed(At(campaign, 20 * Day)));

        // She could never come back to an enemy's port.
        file = file with { Orders = [new("or-come", Leader, 3, new("Operations", "stay", new Dictionary<string, string> { ["fleet"] = "fl-a", ["from"] = "st-b1", ["waters"] = "st-b1", ["days"] = "5" }))] };
        Assert.Equal("ORDERS", Assert.Throws<InvalidDataException>(() => Start(file)).Message);

        static long[] Sailed(Campaign campaign) => [.. campaign.State.Log.OfType<EscortDeparted>().Where(x => x.Escort == Cruiser || x.Escort == Escort).Select(x => x.Time.Minutes)];
    }

    [Fact]
    public void W5_an_officer_is_lost_with_her_ship()
    {
        var file = World();
        var campaign = Meet(file, Fatal(file));
        Assert.Equal("ch-b1", campaign.HolderAsTold(Host, West));
        At(campaign, Over);
        Assert.False(campaign.State.Posts.Holders.ContainsKey(West));
        Assert.Equal(OrderCodes.Vacant, Asked(campaign, InPort(), West));
        Assert.DoesNotContain(campaign.View().Escorts, x => x.Id == Lone);
        // Until the news come the leader still reads her name and her ship.
        At(campaign, Over + 359);
        Assert.Empty(Told(campaign, Host, EventKind.ShipSunk));
        Assert.Equal("ch-b1", campaign.HolderAsTold(Host, West));
        Assert.Contains(campaign.Ships(Host), x => x.Id == Lone && x.HullPoints == 150);
        At(campaign, Over + 360);
        var told = Assert.Single(Told(campaign, Host, EventKind.ShipSunk));
        Assert.Equal(("sh-b1", "ch-b1", Over, Over + 360), (told.Facts.Ship, told.Facts.Person, told.Time.Minutes, told.Told.Minutes));
        Assert.Null(campaign.HolderAsTold(Host, West));
        Assert.DoesNotContain(campaign.Ships(Host), x => x.Id == Lone);
        SaysTheSame(campaign, file);
        // She cannot be sent, appointed or found any more.
        Assert.Equal(OrderCodes.UnknownEscort, Asked(campaign, new DispatchEscort(Lone, Q), West, Host));
        Assert.Equal(OrderCodes.UnknownOfficer, Asked(campaign, new AppointOfficer("ch-b1", West), Host));
        SaysTheSame(At(campaign, 30 * Day), file);
    }

    /// <summary>Every answer that a player gets during a battle is the same, whatever its end will be.</summary>
    [Theory]
    [InlineData(0, 2720)]
    [InlineData(360, 2720)]
    [InlineData(0, 2744)]
    [InlineData(360, 2744)]
    public void W6_no_answer_tells_how_a_battle_will_end(int delay, long minute)
    {
        var file = World(delay);
        var ends = new HashSet<string>();
        string? first = null;
        for (var seed = 1ul; seed <= 12; seed++)
        {
            var campaign = At(Meet(file, seed), minute);
            var answers = Answers(campaign);
            Assert.Equal(first ??= answers, answers);
            At(campaign, Over);
            ends.Add(string.Join(' ', campaign.State.Fleet.Damaged));
        }
        Assert.InRange(ends.Count, 2, 12);
    }

    private static string Answers(Campaign campaign)
    {
        var text = new StringBuilder();
        foreach (var (office, leader, fleet) in new[] { (East, Leader, Ours), (West, Host, Theirs) })
            foreach (var asking in new[] { office, leader })
            {
                foreach (var from in new[] { A, P, Q })
                    foreach (var to in new[] { A, P, Q })
                    {
                        text.AppendLine($"{campaign.Stay(asking, fleet, from, to, 3)} {string.Join(' ', campaign.Stay(asking, fleet, from, to, 3)?.Ships ?? [])}");
                        Command[] commands = [new StayAt(fleet, from, to, 3), new RecallFleet(fleet, to), new MoveFleet(fleet, from, to), new DispatchEscort(fleet == Ours ? Cruiser : Lone, to)];
                        foreach (var command in commands)
                            text.AppendLine(Asked(campaign, command, office, asking == leader ? leader : null)).AppendLine(Asked(campaign, command, office));
                    }
                text.AppendLine(string.Join(' ', campaign.Ships(asking))).AppendLine($"{campaign.Overview(asking)}").AppendLine(string.Join(' ', campaign.Alerts(asking, 15).Select(x => $"{x}")));
                foreach (var report in campaign.Reports(asking)) text.AppendLine(Describe.Report(report));
            }
        return text.ToString();
    }

    [Fact]
    public void W12_in_the_waters_of_her_own_port_she_docks_in_the_minute_the_battle_ends()
    {
        var file = World();
        var seen = 0;
        for (var seed = 1ul; seed <= 40; seed++)
        {
            var campaign = At(Meet(file, seed), Over);
            if (campaign.State.Fleet.Sunk.Contains(Lone)) continue;
            seen++;
            Assert.Equal(P, campaign.State.Fleet.Escorts[Lone].Station);
            Assert.InRange(campaign.State.Fleet.Damaged[Lone], 1, 149);
            var landed = Assert.Single(campaign.State.Events.All, x => x.Kind == EventKind.Arrived && x.Facts.Ship == Lone.Value);
            Assert.Equal((Over, P.Value), (landed.Time.Minutes, landed.Facts.Station));
            // The two who came stay, as long as they were ordered to.
            Assert.All([Cruiser, Escort], x => Assert.Equal(Met, campaign.State.Fleet.Escorts[x].Voyage!.Stay!.There.Minutes));
        }
        Assert.InRange(seen, 1, 40);
    }

    [Fact]
    public void W13_she_goes_out_again_with_what_she_has_left_and_without_guns()
    {
        var file = World();
        var seed = Enumerable.Range(1, 400).Select(x => (ulong)x).First(x => At(Meet(file, x), Over).State is var state && !state.Fleet.Sunk.Contains(Lone) && state.Guns.GetValueOrDefault(P, 200) == 0);
        var campaign = At(Meet(file, seed), 2800);
        var (left, fuel) = (campaign.State.Fleet.Damaged[Lone], campaign.State.Stores.Stations[P].Stock["fuel"]);
        At(Give(campaign, West, InPort(3)), 2801);
        // 8 knots for 4 days at 50 kilograms a mile, and no way to go. Rounded up.
        Assert.Equal(fuel - 39, campaign.State.Stores.Stations[P].Stock["fuel"]);
        var battle = Assert.Single(campaign.State.Battles!.Running).Value.Request;
        Assert.Equal((2801, left), (battle.Start.Minutes, battle.Units.Single(x => x.Id == Lone.Value).Condition.HullPoints));
        Assert.DoesNotContain(battle.Units, x => x.Id.StartsWith("guns:", StringComparison.Ordinal));
        SaysTheSame(campaign, file);
        At(campaign, 2846);
        Assert.True(campaign.State.Fleet.Sunk.Contains(Lone) || campaign.State.Fleet.Damaged[Lone] <= left);
        SaysTheSame(campaign, file);
    }

    // Who meets

    [Fact]
    public void Friends_and_neutrals_do_not_meet()
    {
        var file = World();
        foreach (var world in new[] { file with { Wars = null }, file with { Battle = null }, file with { Wars = null, Stations = [.. file.Stations.Select(x => x with { Zone = null })] } })
        {
            var campaign = Meet(world);
            SaysTheSame(campaign, world);
            At(campaign, 6 * Day);
            Assert.DoesNotContain(campaign.State.Events.All, x => x.Kind == EventKind.BattleBegan);
            Assert.Equal((0, 0), (campaign.State.Fleet.Damaged.Count, campaign.State.Fleet.Sunk.Count));
            SaysTheSame(campaign, world);
        }
    }

    /// <summary>Both stay there already when the war begins, and the day begins with a battle.</summary>
    [Fact]
    public void A_war_that_begins_finds_them_side_by_side()
    {
        var campaign = At(Meet(World(day: 3), days: 9), 2 * Day - 1);
        Assert.Empty(campaign.State.Battles!.Running);
        Assert.Equal("zone-b:2880", Assert.Single(At(campaign, 2 * Day).State.Battles!.Running).Key);
        SaysTheSame(campaign, World(day: 3));
    }

    /// <summary>Guns alone fight whoever comes. They are whole again when nobody watches them.</summary>
    [Fact]
    public void Guns_fight_alone_and_are_whole_once_the_enemy_has_left()
    {
        var file = World();
        var campaign = At(Give(At(Start(file), 299), East, new StayAt(Ours, A, P, 3)), Met);
        Assert.Equal(["guns:st-b1", "sh-a1", "sh-a2"], Assert.Single(campaign.State.Battles!.Running).Value.Request.Units.Select(x => x.Id));
        At(campaign, Over);
        Assert.InRange(campaign.State.Guns[P], 0, 199);
        SaysTheSame(campaign, file);
        var leaves = campaign.State.Fleet.Escorts.Values.Select(x => x.Voyage?.Stay?.Leaves.Minutes).Max()!.Value;
        if (leaves > Over) Assert.True(At(campaign, leaves - 1).State.Guns.ContainsKey(P));
        Assert.Empty(At(campaign, leaves).State.Guns);
        SaysTheSame(campaign, file);
    }

    [Fact]
    public void Without_guns_an_empty_zone_has_no_battle()
    {
        var campaign = At(Give(At(Start(World(hasGuns: false)), 299), East, new StayAt(Ours, A, P, 3)), 20 * Day);
        Assert.DoesNotContain(campaign.State.Events.All, x => x.Kind == EventKind.BattleBegan);
    }

    // During and after

    [Fact]
    public void Nobody_is_called_back_from_a_battle()
    {
        var campaign = Meet(World());
        foreach (var (office, fleet) in new[] { (East, Ours), (West, Theirs) }) Assert.Equal(OrderCodes.InBattle, Asked(campaign, new RecallFleet(fleet, P), office));
        At(Give(campaign, East, new RecallFleet(Ours, P)), Met + 1);
        Assert.Equal(OrderCodes.InBattle, Refusal(campaign));
        Assert.Null(Asked(At(campaign, 2800), new RecallFleet(Ours, P), East));
    }

    /// <summary>Those who are driven off, or whose days ended during the battle, sail home, and every page says when they are there.</summary>
    [Fact]
    public void A_stay_that_ends_during_a_battle_ends_with_it()
    {
        // She stays for a day from minute 1261 on, and the enemy comes in the 30th minute before its end.
        var file = Even(World(0, false));
        var campaign = At(Give(Start(file), West, new StayAt(Theirs, P, P, 2)), 1);
        var leaves = campaign.State.Fleet.Escorts[Lone].Voyage!.Stay!.Leaves.Minutes;
        At(Give(At(campaign, leaves - 30 - 2400 - 1), East, new StayAt(Ours, A, P, 5)), leaves);
        Assert.Single(campaign.State.Battles!.Running);
        Assert.NotNull(campaign.State.Fleet.Escorts[Lone].Voyage);
        SaysTheSame(campaign, file);
        At(campaign, leaves + 15);
        Assert.True(campaign.State.Fleet.Sunk.Contains(Lone) || campaign.State.Fleet.Escorts[Lone].Station == P);
        SaysTheSame(campaign, file);
    }

    /// <summary>Two equal sides: neither is driven off, and the one that came last goes home.</summary>
    [Fact]
    public void Of_two_who_hold_out_the_last_to_come_goes_home()
    {
        var file = Even(World(0, false));
        file = file with { Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a1" ? x with { Fleet = "fl-d", Class = "escort" } : x)], Posts = [.. file.Posts.Select(x => x.Id == East ? x with { Holder = null } : x)] };
        var campaign = At(Start(file), 99);
        At(Give(At(Give(campaign, West, InPort()), 299), East, new StayAt(Ours, A, P, 5), Leader), Over);
        Assert.NotNull(campaign.State.Fleet.Escorts[Lone].Voyage);
        var home = campaign.State.Fleet.Escorts[Escort].Voyage!;
        Assert.Equal((Over, Over + 2400), (home.Stay!.Leaves.Minutes, home.Arrives.Minutes));
        SaysTheSame(campaign, file);
        Assert.Equal(A, At(campaign, Over + 2400).State.Fleet.Escorts[Escort].Station);
        Assert.True(campaign.State.Fleet.Damaged.ContainsKey(Escort));
        SaysTheSame(campaign, file);
    }

    // Who hears what

    [Fact]
    public void Offices_hear_at_once_and_leaders_after_the_delay()
    {
        var campaign = At(Meet(World()), 4000);
        foreach (var (offices, leader, enemies) in new[] { (new[] { East }, Leader, "battery=1 escort=1"), ([West, Port], Host, "cruiser=1 escort=1") })
        {
            foreach (var office in offices)
            {
                var (began, ended) = (Assert.Single(Told(campaign, office, EventKind.BattleBegan)), Assert.Single(Told(campaign, office, EventKind.BattleEnded)));
                Assert.Equal((Met, Met, Over, Over), (began.Time.Minutes, began.Told.Minutes, ended.Time.Minutes, ended.Told.Minutes));
                Assert.Equal(enemies, string.Join(' ', began.Facts.Enemies!.Amounts.Select(x => $"{x.Key}={x.Value}")));
            }
            Assert.Equal((Met + 360, Over + 360), (Assert.Single(Told(campaign, leader, EventKind.BattleBegan)).Told.Minutes, Assert.Single(Told(campaign, leader, EventKind.BattleEnded)).Told.Minutes));
        }
        // Nobody else hears of it, and no side reads what the other has left.
        Assert.Empty(Told(campaign, "leader:gov-c", EventKind.BattleBegan));
        Assert.DoesNotContain(campaign.Reports(Host).Concat(campaign.Reports(West)).Concat(campaign.Reports(Port)), x => x.Facts.HullPoints is not null && x.Facts.Ship is "sh-a1" or "sh-a2");
        Assert.DoesNotContain(campaign.Reports(Leader).Concat(campaign.Reports(East)), x => x.Kind == EventKind.GunsReported || x.Facts.HullPoints is not null && x.Facts.Ship == "sh-b1");
    }

    /// <summary>For a leader who has not heard, a world with the battle answers as one in which the enemy never came.</summary>
    [Fact]
    public void A_leader_who_has_not_heard_reads_nothing_of_a_battle()
    {
        // In the port itself she would see who docks there.
        var file = World() is var world ? world with { Characters = [.. world.Characters.Select(x => x.Id == "ch-b0" ? x with { Station = Q.Value } : x)] } : null!;
        for (var seed = 1ul; seed <= 12; seed++)
        {
            Campaign Play(bool comes)
            {
                var campaign = At(Give(At(Start(file, seed), 99), West, InPort()), 299);
                return At(comes ? Give(campaign, East, new StayAt(Ours, A, P, 5)) : campaign, Met);
            }
            var (met, alone) = (Play(true), Play(false));
            foreach (var minute in new[] { Met, 2720, Over, 2900, Met + 359 })
                Assert.Equal(Seen(At(alone, minute)), Seen(At(met, minute)));
            Assert.NotEqual(Seen(At(alone, Over + 360)), Seen(At(met, Over + 360)));
        }

        static string Seen(Campaign campaign)
        {
            var text = new StringBuilder();
            foreach (var from in new[] { P, Q })
                foreach (var to in new[] { P, Q })
                {
                    text.AppendLine($"{campaign.Stay(Host, Theirs, from, to, 3)} {string.Join(' ', campaign.Stay(Host, Theirs, from, to, 3)!.Ships)}");
                    foreach (var command in new Command[] { new StayAt(Theirs, from, to, 3), new RecallFleet(Theirs, to), new MoveFleet(Theirs, from, to), new DispatchEscort(Lone, to) })
                        text.AppendLine($"{command} {Asked(campaign, command, West, Host)}");
                }
            text.AppendLine(string.Join(' ', campaign.Ships(Host))).AppendLine($"{campaign.Overview(Host)} {campaign.HolderAsTold(Host, West)}");
            text.AppendLine(string.Join(' ', campaign.Alerts(Host, 15).Select(x => $"{x}")));
            text.AppendLine(Asked(campaign, new AppointOfficer("ch-b1", Port), Host));
            foreach (var report in campaign.Reports(Host)) text.AppendLine(Describe.Report(report));
            return text.ToString();
        }
    }

    // Loading

    public static TheoryData<string, string> Faults => new()
    {
        { "no economy", "BATTLE" }, { "class", "CLASS" }, { "hull", "CLASS" }, { "guns", "BATTLE" }, { "twice", "BATTLE" }, { "weapon", "BATTLE" }, { "salvos", "BATTLE" }, { "points", "BATTLE" },
        { "end", "BATTLE" }, { "long", "BATTLE" }, { "area", "BATTLE" }, { "luck", "BATTLE" }, { "layer", "BATTLE" }, { "gun points", "BATTLE" }, { "kind", "BATTLE" }, { "reload", "BATTLE" }
    };

    [Theory]
    [MemberData(nameof(Faults))]
    public void A_battle_that_could_not_be_fought_is_refused_at_loading(string fault, string code)
    {
        var file = World();
        var block = file.Battle!;
        BattleBlock Escorts(Func<ClassFigures, ClassFigures> change) => block with { Classes = new Dictionary<string, ClassFigures>(block.Classes) { ["escort"] = change(block.Classes["escort"]) } };
        BattleBlock Gun(Func<WeaponFigures, WeaponFigures> change) => block with { Weapons = new Dictionary<string, WeaponFigures>(block.Weapons) { ["light_gun"] = change(block.Weapons["light_gun"]) } };
        Start(file);
        Assert.StartsWith(code, Error(fault switch
        {
            "no economy" => file with { Wars = null, Economy = null, Stations = [.. file.Stations.Select(x => x with { Fuel = 100, FuelReserve = 0 })] },
            "class" => file with { Escorts = [.. file.Escorts.Select(x => x with { Class = "raft" })] },
            "hull" => file with { Economy = file.Economy! with { Plan = NewShipTests.Sailing(file).Economy!.Plan with { Hulls = [.. NewShipTests.Sailing(file).Economy!.Plan.Hulls.Select(x => x with { Battle = "raft" })] } } },
            "guns" => file with { Battle = block with { Guns = block.Guns! with { StationClasses = ["tower"] } } },
            "twice" => file with { Battle = block with { Guns = block.Guns! with { StationClasses = ["fort", "fort"] } } },
            "weapon" => file with { Battle = Escorts(x => x with { Weapons = new Dictionary<string, int> { ["sling"] = 1 } }) },
            "salvos" => file with { Battle = Escorts(x => x with { Weapons = new Dictionary<string, int> { ["light_gun"] = -1 } }) },
            "points" => file with { Battle = Escorts(x => x with { HullPoints = 0 }) },
            "gun points" => file with { Battle = block with { Guns = block.Guns! with { HullPoints = 0 } } },
            "kind" => file with { Battle = Escorts(x => x with { Kind = " " }) },
            "end" => file with { Battle = block with { LatestEndMinutes = 0 } },
            "long" => file with { Battle = block with { LatestEndMinutes = 1441 } },
            "area" => file with { Battle = block with { Area = new(0, 40000) } },
            "luck" => file with { Battle = block with { Rules = block.Rules with { LuckLeast = 1300 } } },
            "layer" => file with { Battle = Escorts(x => x with { Layer = "" }) },
            "reload" => file with { Battle = Gun(x => x with { Reload = 0 }) },
            _ => throw new InvalidOperationException(fault)
        }), StringComparison.Ordinal);
    }

    /// <summary>A save with a battle that nobody could fight, or damage that no battle left.</summary>
    [Theory]
    [InlineData(2720, "battles/0", "zone", "\"zone-a\"")]
    [InlineData(2720, "battles/0", "since", "2701")]
    [InlineData(2720, "battles/0", "one", "\"gov-c\"")]
    [InlineData(2720, "battles/0", "ships", "[\"sh-a1\",\"sh-b1\"]")]
    [InlineData(2720, "battles/0", "ships", "[\"sh-a1\",\"sh-a2\",\"sh-a3\",\"sh-b1\"]")]
    [InlineData(2720, "", "battles", null)]
    [InlineData(2745, "escorts/0", "hullPoints", "0")]
    [InlineData(2745, "escorts/0", "hullPoints", "420")]
    [InlineData(2745, "guns/0", "hullPoints", "200")]
    [InlineData(2745, "guns/0", "hullPoints", "-1")]
    [InlineData(2745, "guns/0", "station", "\"st-b2\"")]
    [InlineData(2745, "", "sunk", "[\"sh-a1\"]")]
    [InlineData(2745, "", "sunk", "[\"sh-x\"]")]
    public void A_damaged_save_is_refused(long minute, string path, string field, string? value)
    {
        var file = World();
        var save = JsonNode.Parse(At(Meet(file), minute).Save())!;
        var part = path.Split('/', StringSplitOptions.RemoveEmptyEntries).Aggregate(save["state"]!, (node, step) => int.TryParse(step, out var index) ? node[index]! : node[step]!);
        if (value is null) part.AsObject().Remove(field);
        else part[field] = JsonNode.Parse(value);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(file), Signed(save))).Message);
    }

    /// <summary>A changed save with the checksum that belongs to it.</summary>
    internal static byte[] Signed(JsonNode save)
    {
        System.Text.Json.JsonSerializerOptions plain = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
        save["checksum"] = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(Encoding.UTF8.GetBytes(save["state"]!.ToJsonString(plain))));
        return Encoding.UTF8.GetBytes(save.ToJsonString(plain));
    }
}
