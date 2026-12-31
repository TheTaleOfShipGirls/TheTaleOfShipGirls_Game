using System.Text;
using System.Text.Json.Nodes;
using Maritime.Desk;
using Maritime.Simulation;
using Maritime.Simulation.Battle;
using Maritime.Simulation.Kernel;
using Xunit;
using static Maritime.Tests.ZoneTests;

namespace Maritime.Tests;

/// <summary>
/// Battles that come close together, or beside something else that happens to the same ships: orders between a battle and its news, a second
/// battle, convoys, three governments in one zone, and guns of either side.
/// </summary>
public class ZoneEdgeTests
{
    private static readonly StationId Second = new("st-a2");
    private static readonly FleetId Third = new("fl-e");
    private static readonly StationId C = new("st-c1");

    private static ScenarioV2 InZone(ScenarioV2 file, string station, string zone) => file with { Stations = [.. file.Stations.Select(x => x.Id == station ? x with { Zone = zone } : x)] };
    private static ScenarioV2 Moved(ScenarioV2 file, string leader, string station) => file with { Characters = [.. file.Characters.Select(x => x.Id == leader ? x with { Station = station } : x)] };
    private static ScenarioV2 Meeting(ScenarioV2 file, string station, int start, string by, string to) => file with { Fixture = (file.Fixture ?? new([], [], [], [])) with { Meetings = [new("me-1", station, start, by, to)] } };
    private static string Expected(Campaign campaign, Command command, string office, string leader) =>
        string.Join(' ', campaign.Forecast(new Order(office, campaign.NextNumber(office), command) { InstructedBy = leader }));

    // Guns

    /// <summary>East's fleet watches guns from the waters of its own port, and docks in the minute in which it leaves them.</summary>
    [Fact]
    public void Guns_are_whole_once_the_enemy_docks_beside_them()
    {
        var file = InZone(World(), "st-a1", Zone);
        var silent = 0;
        for (var seed = 1ul; seed <= 8; seed++)
        {
            var campaign = At(Give(At(Start(file, seed), 1500), East, new StayAt(Ours, A, A, 2)), 1501);
            Assert.Equal(["guns:st-b1", "sh-a1", "sh-a2"], Assert.Single(campaign.State.Battles!.Running).Value.Request.Units.Select(x => x.Id));
            At(campaign, 1546);
            if (campaign.State.Fleet.Escorts.Values.Select(x => x.Voyage?.Stay?.Leaves.Minutes).Max() is not { } leaves) continue;
            silent++;
            Assert.Equal(0, At(campaign, leaves - 1).State.Guns[P]);
            Assert.Empty(At(campaign, leaves).State.Guns);
            SaysTheSame(campaign, file);
        }
        Assert.InRange(silent, 1, 8);
    }

    /// <summary>The government that comes first by its name has guns too, and the other one attacks them.</summary>
    [Fact]
    public void Guns_of_either_side_fight()
    {
        var file = World();
        file = file with { Economy = file.Economy! with { Stations = [.. file.Economy.Stations.Select(x => x with { Class = x.Id == "st-a1" ? "fort" : "yard" })] } };
        var campaign = At(Give(At(Start(file), 299), West, new StayAt(Theirs, P, A, 5)), Met);
        Assert.Equal(["guns:st-a1", "sh-b1"], Assert.Single(campaign.State.Battles!.Running).Value.Request.Units.Select(x => x.Id));
        At(campaign, Over);
        Assert.Single(Told(campaign, "po-a1", EventKind.GunsReported));
        SaysTheSame(campaign, file);
    }

    /// <summary>
    /// East lay there before the war, and west's escort came out later, below guns without a salvo. Guns were always there, so it is east that goes home.
    /// </summary>
    [Fact]
    public void A_side_with_guns_was_there_first()
    {
        var file = World(0, day: 3);
        file = file with
        {
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a1" ? x with { Fleet = "fl-d", Class = "escort" } : x)],
            Posts = [.. file.Posts.Select(x => x.Id == East ? x with { Holder = null } : x)],
            Battle = file.Battle! with { Guns = file.Battle.Guns! with { Weapons = new Dictionary<string, int> { ["coast_gun"] = 0 } } }
        };
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 200ul);
            var campaign = At(Give(At(Start(file, seed), 299), East, new StayAt(Ours, A, P, 9), Leader), 2800);
            At(Give(campaign, West, InPort()), (2 * Day) + 44);
            var (name, _) = Assert.Single(campaign.State.Battles!.Running);
            var records = campaign.State.Battles.Advance(name, new((2 * Day) + 45), [], new StreamDraws(campaign.State.Random)).Result.Records;
            // Only a battle in which nobody is sunk or driven off asks who came first.
            if (records.OfType<UnitSunk>().Any() || records.OfType<UnitReleased>().Any(x => x.Exit is not null)) continue;
            At(campaign, (2 * Day) + 45);
            Assert.Equal(campaign.Now, campaign.State.Fleet.Escorts[ZoneTests.Escort].Voyage!.Stay!.Leaves);
            Assert.True(campaign.State.Fleet.Escorts[Lone].Voyage!.Stay!.Leaves > campaign.Now);
            return;
        }
    }

    /// <summary>Two equal sides come in the same minute and hold out. The one whose name comes last goes home.</summary>
    [Fact]
    public void Of_two_who_came_together_the_last_by_name_goes_home()
    {
        var file = World(0, false);
        file = file with
        {
            Escorts = [.. file.Escorts.Select(x => x.Id == "sh-a1" ? x with { Fleet = "fl-d", Class = "escort" } : x)],
            Posts = [.. file.Posts.Select(x => x.Id == East ? x with { Holder = null } : x)],
            Battle = file.Battle! with { Rules = file.Battle.Rules with { LuckLeast = 1000, LuckMost = 1000 } }
        };
        var campaign = At(Give(At(Start(file), 299), East, new StayAt(Ours, A, P, 5), Leader), Met - 1);
        At(Give(campaign, West, InPort()), Met);
        Assert.All([ZoneTests.Escort, Lone], x => Assert.Equal(Met, campaign.State.Fleet.Escorts[x].Voyage!.Stay!.There.Minutes));
        At(campaign, Over);
        Assert.Equal(P, campaign.State.Fleet.Escorts[Lone].Station);
        Assert.True(campaign.State.Fleet.Escorts[ZoneTests.Escort].Voyage!.Stay!.Leaves.Minutes > Over);
    }

    /// <summary>Without the battle on her last day she would have been in time for the meeting, so it is nobody's fault.</summary>
    [Fact]
    public void Nobody_is_blamed_for_what_a_battle_makes_her_miss()
    {
        var file = World(0, false);
        var leaves = At(Give(Start(file), West, new StayAt(Theirs, P, P, 2)), 1).State.Fleet.Escorts[Lone].Voyage!.Stay!.Leaves.Minutes;
        file = Meeting(file, "st-b1", (int)leaves + 5, "ch-b0", "ch-b1");
        var campaign = At(Give(Start(file), West, new StayAt(Theirs, P, P, 2), Host), 1);
        At(Give(At(campaign, leaves - 30 - 2400 - 1), East, new StayAt(Ours, A, P, 5)), leaves + 10);
        Assert.Single(campaign.State.Battles!.Running);
        var meeting = campaign.View().People.Commitments.Single(x => x.Id == "me-1");
        Assert.Equal((Outcome.Missed, false), (meeting.Outcome, meeting.IsMakersFault));
    }

    /// <summary>The order in which a file lists the layers changes nothing, so its saves are the same.</summary>
    [Fact]
    public void The_order_of_layers_is_no_part_of_a_scenario()
    {
        static string Print(params string[] layers) => World() is var file ? StateCodec.Fingerprint(Scenario.From(file with { Battle = file.Battle! with { Rules = file.Battle.Rules with { AircraftLayers = [.. layers] } } })) : "";
        Assert.Equal(Print("submerged", "surface"), Print("surface", "submerged"));
        Assert.NotEqual(Print("surface"), Print("surface", "submerged"));
    }

    /// <summary>West comes out against the ships that silenced its guns, and their days end while they fight.</summary>
    [Fact]
    public void Guns_stay_silent_while_a_battle_holds_the_enemy_past_her_days()
    {
        var file = World();
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 200ul);
            var campaign = At(Give(At(Start(file, seed), 299), East, new StayAt(Ours, A, P, 3)), Over);
            var stays = campaign.State.Fleet.Escorts.Values.Select(x => x.Voyage?.Stay?.Leaves.Minutes).Max() ?? 0;
            if (campaign.State.Guns.GetValueOrDefault(P, 200) != 0 || stays <= Over + 100) continue;
            At(Give(At(campaign, stays - 31), West, InPort()), stays);
            Assert.Single(campaign.State.Battles!.Running);
            Assert.Equal(0, campaign.State.Guns[P]);
            SaysTheSame(campaign, file);
            SaysTheSame(At(campaign, stays + 60), file);
            return;
        }
    }

    // Who takes part

    [Fact]
    public void A_neutral_beside_enemies_takes_no_part()
    {
        // The third government's port is in the same zone, and its fleet lies there.
        var file = InZone(World(hasGuns: false), "st-c1", Zone);
        var fleet = file.Fleets.First(x => x.Government == "gov-c").Id;
        var neutral = file.Escorts.First(x => x.Fleet == fleet);
        var post = file.Posts.First(x => x.Of == fleet);
        StationId home = new(neutral.Station);
        file = InZone(file, neutral.Station, Zone);
        var campaign = At(Give(At(Start(file), 99), post.Id, new StayAt(new(fleet), home, home, 9), "leader:gov-c"), 299);
        Assert.NotNull(campaign.State.Fleet.Escorts[new(neutral.Id)].Voyage?.Stay);
        At(Give(Give(campaign, West, InPort()), East, new StayAt(Ours, A, P, 5)), Met);
        Assert.Equal(["sh-a1", "sh-a2", "sh-b1"], Assert.Single(campaign.State.Battles!.Running).Value.Request.Units.Select(x => x.Id));
        SaysTheSame(campaign, file);

        // At war with both, the third waits for its turn. The next battle begins in the minute in which the first ends.
        file = file with { Wars = [new(["gov-a", "gov-b"], 2), new(["gov-a", "gov-c"], 2), new(["gov-b", "gov-c"], 2)] };
        campaign = At(Give(At(Start(file), 99), post.Id, new StayAt(new(fleet), home, home, 9), "leader:gov-c"), 299);
        At(Give(campaign, East, new StayAt(Ours, A, P, 5)), Over);
        for (var minute = Over; minute < 9 * Day; minute += 45) SaysTheSame(At(campaign, minute), file);
        Assert.Contains(campaign.State.Events.All, x => x.Kind == EventKind.BattleBegan && x.Facts.Subject == "gov-c");
    }

    // Answers during a battle

    /// <summary>A forecast looks many days ahead. It leaves out whoever is in a battle now, because nobody knows when she comes home.</summary>
    [Fact]
    public void No_forecast_tells_how_a_battle_will_end()
    {
        var file = Meeting(World(0), "st-b1", 4500, "ch-b0", "ch-b1");
        var (answers, sunk) = (new HashSet<string>(), new HashSet<bool>());
        for (var seed = 1ul; seed <= 40; seed++)
        {
            var campaign = At(Meet(file, seed), 2720);
            answers.Add(Expected(campaign, new SetFuelReserve(P, 5), Port, Host));
            sunk.Add(At(campaign, Over).State.Fleet.Sunk.Contains(Lone));
        }
        Assert.Equal(2, sunk.Count);
        Assert.Equal("", Assert.Single(answers));
    }

    /// <summary>Her days end in the next minute, but a battle holds her: no order finds her in port.</summary>
    [Fact]
    public void A_ship_in_a_battle_does_not_land_in_the_next_minute()
    {
        var file = World(0, false);
        var campaign = At(Give(Start(file), West, new StayAt(Theirs, P, P, 2)), 1);
        var leaves = campaign.State.Fleet.Escorts[Lone].Voyage!.Stay!.Leaves.Minutes;
        At(Give(At(campaign, leaves - 30 - 2400 - 1), East, new StayAt(Ours, A, P, 5)), leaves - 1);
        Assert.Single(campaign.State.Battles!.Running);
        Assert.Empty(campaign.Moves(West, Theirs, P)!.Ships);
    }

    /// <summary>By her orders she is home in time for a meeting. A battle on her last day makes her late, and nobody is blamed.</summary>
    [Fact]
    public void Nobody_is_blamed_for_a_meeting_missed_after_a_battle()
    {
        var plain = InZone(Moved(World(0, false), "ch-b0", "st-b1"), "st-b2", Zone);
        var voyage = Off(plain).State.Fleet.Escorts[Lone].Voyage!;
        var (leaves, home) = (voyage.Stay!.Leaves.Minutes, voyage.Arrives.Minutes);
        var file = Meeting(plain, "st-b1", (int)home + 5, "ch-b0", "ch-b1");
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 100ul);
            var campaign = At(Give(At(Off(file, seed), leaves - 30 - 2400 - 1), East, new StayAt(Ours, A, P, 5)), leaves + 15);
            if (campaign.State.Fleet.Sunk.Contains(Lone)) continue;
            Assert.Equal(home + 15, campaign.State.Fleet.Escorts[Lone].Voyage!.Arrives.Minutes);
            var meeting = Assert.Single(At(campaign, home + 5).State.Society.Commitments.Values, x => x.Id == "me-1");
            Assert.Equal((Outcome.Missed, false), (meeting.Outcome, meeting.IsMakersFault));
            return;
        }

        static Campaign Off(ScenarioV2 file, ulong seed = 7) => At(Give(Start(file, seed), West, new StayAt(Theirs, P, Q, 5), Host), 1);
    }

    // Before the news

    /// <summary>
    /// East's cruiser stays for five days, fights twice, and her leader has heard of neither battle. Whatever the end, the leader's
    /// answers are those of a world in which nobody came.
    /// </summary>
    [Fact]
    public void An_officer_lost_in_a_second_battle_is_there_until_the_news()
    {
        var file = Meeting(Moved(World(360, false), "ch-a0", "st-a2"), "st-a2", 20000, "ch-a0", "ch-a1");
        file = file with { Escorts = [.. file.Escorts.Select(x => x.Fleet == "fl-e" ? x with { Class = "cruiser" } : x)] };
        string Asks(Campaign campaign) => $"{Expected(campaign, new RecallFleet(Ours, P), East, Leader)} {Asked(campaign, new AppointOfficer("ch-a1", "po-a2"), Leader)} {campaign.HolderAsTold(Leader, East)}";
        Campaign Play(ulong seed, bool comes)
        {
            var campaign = At(Start(file, seed), 99);
            if (comes) Give(campaign, West, InPort());
            At(Give(At(campaign, 299), East, new StayAt(Ours, A, P, 5)), 400);
            // She is at sea, so she waits for the post.
            At(Give(campaign, Leader, new AppointOfficer("ch-a1", "po-a2")), 2750);
            return At(comes ? Give(campaign, "po-be", new StayAt(Third, P, P, 5), Host) : campaign, 2850);
        }
        var alone = Asks(Play(1, false));
        Assert.Contains("me-1", alone, StringComparison.Ordinal);
        Assert.Contains(OrderCodes.AlreadyAppointed, alone, StringComparison.Ordinal);
        var ends = new HashSet<string>();
        for (var seed = 1ul; seed <= 40; seed++)
        {
            var campaign = Play(seed, true);
            Assert.Equal(alone, Asks(campaign));
            var sunk = campaign.State.Events.All.FirstOrDefault(x => x.Kind == EventKind.ShipSunk && x.Facts.Ship == Cruiser.Value);
            ends.Add(sunk is null ? "afloat" : sunk.Time.Minutes == Over ? "first" : "second");
        }
        Assert.Contains("second", ends);
        Assert.Contains("afloat", ends);
    }

    /// <summary>A leader hears of a recall at once and of a battle later. For her the ships are on their way home, as the recall says.</summary>
    [Theory]
    [InlineData(360)]
    [InlineData(1440)]
    public void A_recall_that_she_has_read_counts_before_the_battle_does(int delay)
    {
        var file = Moved(World(delay, false), "ch-a0", "st-a2");
        string Asks(Campaign campaign)
        {
            var text = new StringBuilder();
            foreach (var command in new Command[] { new RecallFleet(Ours, P), new StayAt(Ours, A, P, 3), new MoveFleet(Ours, A, Second) }) text.AppendLine(Asked(campaign, command, East, Leader));
            return text.AppendLine(string.Join(' ', campaign.Moves(Leader, Ours, A)!.Ships)).AppendLine(string.Join(' ', campaign.Ships(Leader))).ToString();
        }
        Campaign Play(ulong seed, bool comes)
        {
            var campaign = At(Start(file, seed), 99);
            if (comes) Give(campaign, West, InPort());
            return At(Give(At(Give(At(campaign, 299), East, new StayAt(Ours, A, P, 5)), 2800), East, new RecallFleet(Ours, P)), 2801);
        }
        var alone = Asks(Play(1, false));
        Assert.StartsWith(OrderCodes.NotStaying, alone, StringComparison.Ordinal);
        var seen = 0;
        for (var seed = 1ul; seed <= 20; seed++)
        {
            var campaign = Play(seed, true);
            // Who was driven off is on her way home already, and the order is refused.
            if (campaign.State.Fleet.Sunk.Any(x => x.Value.StartsWith("sh-a", StringComparison.Ordinal)) || Told(campaign, Leader, EventKind.Recalled).Count != 2) continue;
            seen++;
            Assert.Equal(alone, Asks(campaign));
        }
        Assert.InRange(seen, 1, 20);
    }

    /// <summary>After an unheard battle she sails in a convoy, and that is late too. Her leader counts on neither.</summary>
    [Fact]
    public void A_late_convoy_does_not_tell_of_a_battle()
    {
        var file = Moved(World(), "ch-b0", "st-b2") with { Fixture = new([new("cv-1", "fl-b", "st-b1", "st-b2", ["sh-b1"])], [], [new("me-2", "st-b2", 20000, "ch-b0", "ch-b3")], [new("di-1", "cv-1", 300)]) };
        var seen = 0;
        for (var seed = 1ul; seed <= 10; seed++)
        {
            string? Asks(bool sails, bool isLate)
            {
                var campaign = At(Meet(file, seed), Over);
                if (campaign.State.Fleet.Sunk.Contains(Lone)) return null;
                if (sails) At(Give(campaign, West, new SailConvoy(new("cv-1"), [Lone])), Over + 1);
                if (isLate) campaign.Disrupt("di-1");
                At(campaign, 2760);
                return $"{Expected(campaign, new SetFuelReserve(Q, 5), "po-b2", Host)} {Asked(campaign, new RecallFleet(Theirs, P), West, Host)} {Asked(campaign, new DispatchEscort(Lone, Q), West, Host)}";
            }
            if (Asks(false, false) is not { } stayed) continue;
            seen++;
            Assert.Equal(stayed, Asks(true, false));
            Assert.Equal(stayed, Asks(true, true));
        }
        Assert.InRange(seen, 1, 10);
    }

    /// <summary>Whoever sees her in port knows what she has left, also after she has sailed again before the news.</summary>
    [Fact]
    public void Whoever_saw_her_after_the_battle_knows_her_hull()
    {
        var file = Moved(World(1440), "ch-b0", "st-b1");
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 100ul);
            var campaign = At(Meet(file, seed), Over);
            if (campaign.State.Fleet.Sunk.Contains(Lone)) continue;
            long? Read() => campaign.Ships(Host).Single(x => x.Id == Lone).HullPoints;
            var left = campaign.State.Fleet.Damaged[Lone];
            Assert.Equal(left, Read());
            At(Give(campaign, West, new MoveFleet(Theirs, P, Q)), Over + 1);
            Assert.NotNull(campaign.State.Fleet.Escorts[Lone].Voyage);
            Assert.Equal(left, Read());
            return;
        }
    }

    /// <summary>She survives a battle and sails again by the leader's own order. The leader reads of that at once, and of what the ship has left with the news.</summary>
    [Fact]
    public void An_order_to_sail_again_does_not_tell_of_her_hull()
    {
        var file = Moved(World(hasGuns: false), "ch-b0", "st-b2");
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 100ul);
            var campaign = At(Meet(file, seed), Over);
            if (campaign.State.Fleet.Sunk.Contains(Lone) || campaign.State.Fleet.Escorts[Lone].Station != P) continue;
            var left = campaign.State.Fleet.Damaged[Lone];
            At(Give(campaign, West, new MoveFleet(Theirs, P, Q), Host), Over + 1);
            Assert.Contains(Told(campaign, Host, EventKind.Departed), x => x.Time.Minutes == Over + 1);
            long? Read() => campaign.Ships(Host).Single(x => x.Id == Lone).HullPoints;
            Assert.Equal(150, Read());
            // Her stay is over, for the leader too.
            Assert.Equal(OrderCodes.NotStaying, Asked(campaign, new RecallFleet(Theirs, P), West, Host));
            Assert.Equal(150, At(campaign, Over + 359) is var _ ? Read() : null);
            Assert.Equal(left, At(campaign, Over + 360) is var _ ? Read() : null);
            return;
        }
    }

    /// <summary>The leader has heard that the battle began and not how it ended: for all she knows her ship still fights.</summary>
    [Fact]
    public void A_battle_heard_to_begin_lasts_until_its_end_is_heard()
    {
        var file = Moved(World(hasGuns: false), "ch-b0", "st-b2");
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 100ul);
            var campaign = At(Meet(file, seed), Met + 359);
            if (campaign.State.Fleet.Sunk.Contains(Lone)) continue;
            string? Recall() => Asked(campaign, new RecallFleet(Theirs, P), West, Host);
            Assert.Null(Recall());
            Assert.Equal(OrderCodes.InBattle, At(campaign, Met + 360) is var _ ? Recall() : null);
            Assert.Equal(OrderCodes.InBattle, At(campaign, Over + 359) is var _ ? Recall() : null);
            Assert.Equal(OrderCodes.NotStaying, At(campaign, Over + 360) is var _ ? Recall() : null);
            return;
        }
    }

    /// <summary>The commander of another fleet comes into the port where a beaten ship has lain for a while, before the news of the battle.</summary>
    [Fact]
    public void Whoever_comes_to_her_port_sees_her_hull()
    {
        var file = World(1440, false);
        var (officer, guest) = file.Characters.Where(x => file.Escorts.Any(y => y.Fleet == "fl-e" && y.Id == x.Escort)).Select(x => (x.Id, x.Escort!)).First();
        file = file with
        {
            Posts = [.. file.Posts.Select(x => x.Holder == officer ? x with { Holder = null } : x).Select(x => x.Id == "po-be" ? x with { Holder = officer } : x)],
            Escorts = [.. file.Escorts.Select(x => x.Id == guest ? x with { Station = "st-b2" } : x)]
        };
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 100ul);
            var campaign = At(Meet(file, seed), Over);
            if (campaign.State.Fleet.Sunk.Contains(Lone)) continue;
            long? Read() => campaign.Ships("po-be").Single(x => x.Id == Lone).HullPoints;
            Assert.Equal(150, Read());
            // She sails after the ship has docked, so she never saw her arrive.
            campaign = Give(campaign, "po-be", new DispatchEscort(new(guest), P), Host);
            while (campaign.State.Fleet.Escorts[new(guest)].Station != P) At(campaign, campaign.Now.Minutes + 1);
            Assert.InRange(campaign.Now.Minutes, Over + 2, Over + 1439);
            Assert.Equal(campaign.State.Fleet.Damaged[Lone], Read());
            return;
        }
    }

    /// <summary>A commander at sea is in no port, so she sees nothing of a ship that was sunk before the news of it.</summary>
    [Fact]
    public void A_commander_at_sea_sees_no_loss()
    {
        var file = World(1440, false);
        var (officer, guest) = file.Characters.Where(x => file.Escorts.Any(y => y.Fleet == "fl-e" && y.Id == x.Escort)).Select(x => (x.Id, x.Escort!)).First();
        file = file with
        {
            Posts = [.. file.Posts.Select(x => x.Holder == officer ? x with { Holder = null } : x).Select(x => x.Id == "po-be" ? x with { Holder = officer } : x)],
            Escorts = [.. file.Escorts.Select(x => x.Id == guest ? x with { Station = "st-b2" } : x)]
        };
        var campaign = At(Give(At(Meet(file, Fatal(file)), Over), "po-be", new DispatchEscort(new(guest), P), Host), Over + 2);
        Assert.Null(campaign.State.Fleet.Escorts[new(guest)].Station);
        Assert.Contains(Lone, campaign.State.Fleet.Sunk);
        Assert.Equal(150, campaign.Ships("po-be").Single(x => x.Id == Lone).HullPoints);
    }

    /// <summary>A letter and a promise of an officer who is lost stay open on the leader's pages until the news of the loss.</summary>
    [Fact]
    public void The_desk_keeps_a_letter_open_until_the_news_of_a_loss()
    {
        var file = Saved();
        var campaign = Busy();
        var lost = campaign.State.Events.All.Single(x => x.Kind == EventKind.ShipSunk).Time.Minutes;
        foreach (var (minute, isTold) in new[] { (lost + 359, false), (lost + 360, true) })
        {
            if (campaign.Now.Minutes > minute) continue;
            At(campaign, minute);
            var facts = new LeaderFacts(campaign, new(Scenario.From(file), default, "gov-b", 0, "", 0, 0));
            var letter = Assert.Single(facts.Letters);
            Assert.Equal(isTold ? LetterAnswer.Lapsed : null, letter.Answer);
            Assert.Equal(isTold ? Outcome.Lapsed : Outcome.Open, facts.Commitments.Single(x => x.Id == "me-2").Outcome);
        }
    }

    /// <summary>An officer waits for a post for longer than the days that are kept, and is lost. The line stays until the leader hears of it.</summary>
    [Fact]
    public void What_a_lost_officer_waited_for_is_kept_until_the_news()
    {
        var file = Moved(World(1440, day: 5), "ch-b0", "st-b2") with { HistoryDays = 2 };
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 200ul);
            var campaign = At(Give(Give(At(Start(file, seed), 99), West, InPort(9)), Host, new AppointOfficer("ch-b1", "po-b2")), 100);
            // She waits, because she is at sea.
            At(Give(At(campaign, (4 * Day) - 100), East, new StayAt(Ours, A, P, 5)), (4 * Day) + 2300);
            Assert.Single(Told(campaign, Host, EventKind.Appointed));
            var met = campaign.State.Fleet.Escorts[Cruiser].Voyage!.Stay!.There.Minutes;
            if (!At(campaign, met + 45).State.Fleet.Sunk.Contains(Lone)) continue;
            var midnight = ((met + 45) / Day * Day) + Day;
            for (var minute = met + 45; minute < met + 45 + 1440; minute += 97)
            {
                Assert.Single(Told(At(campaign, minute), Host, EventKind.Appointed));
                Assert.Equal(OrderCodes.AlreadyAppointed, Asked(campaign, new AppointOfficer("ch-b1", "po-b2"), Host));
                SaysTheSame(campaign, file);
            }
            Assert.InRange(midnight, met + 45, met + 45 + 1440);
            Assert.Equal(OrderCodes.UnknownOfficer, Asked(At(campaign, met + 45 + 1440), new AppointOfficer("ch-b1", "po-b2"), Host));
            return;
        }
    }

    /// <summary>The sailing on which she met the enemy is older than the days that are kept, and she has sailed again since.</summary>
    [Fact]
    public void The_sailing_before_an_unheard_battle_is_kept_until_the_news()
    {
        var file = Moved(World(1440, day: 5), "ch-b0", "st-b2") with { HistoryDays = 2 };
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 200ul);
            var campaign = At(Give(At(Start(file, seed), 99), West, InPort(9)), (4 * Day) - 100);
            At(Give(campaign, East, new StayAt(Ours, A, P, 5)), (4 * Day) + 2300);
            var over = campaign.State.Fleet.Escorts[Cruiser].Voyage!.Stay!.There.Minutes + 45;
            if (At(campaign, over).State.Fleet.Sunk.Contains(Lone)) continue;
            Give(campaign, West, new StayAt(Theirs, P, Q, 3));
            for (var minute = over + 1; minute < over + 1440; minute += 97)
            {
                Assert.Null(Asked(At(campaign, minute), new RecallFleet(Theirs, P), West, Host));
                SaysTheSame(campaign, file);
            }
            Assert.Equal(OrderCodes.NotStaying, Asked(At(campaign, over + 1441), new RecallFleet(Theirs, P), West, Host));
            return;
        }
    }

    [Fact]
    public void A_lost_officer_is_a_candidate_until_the_news()
    {
        var file = World();
        var abilities = new Abilities(10, 10, 10);
        file = file with { SchemaVersion = ScenarioV2.WithAbilities, Fitness = new(new(6, 4), new(5, 5)), Characters = [.. file.Characters.Select(x => x.Escort is null ? x : x with { Abilities = abilities })] };
        var campaign = At(Meet(file, Fatal(file)), Over + 359);
        Assert.Contains(campaign.Candidates(Host, Port), x => x.Officer == "ch-b1");
        Assert.DoesNotContain(At(campaign, Over + 360).Candidates(Host, Port), x => x.Officer == "ch-b1");
    }

    // Who holds a zone

    private static string? Holder(Campaign campaign, string zone = Zone) => campaign.State.Holders.GetValueOrDefault(zone);
    private static ZoneReading Read(Campaign campaign, string office) => campaign.Zones(office).Single(x => x.Zone == Zone);

    /// <summary>East wins, holds the zone while its ships stay, and loses it in the minute in which they leave. Each office reads of it in its time.</summary>
    [Fact]
    public void Who_wins_holds_the_zone_until_her_ships_leave()
    {
        var file = World();
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 100ul);
            // Nobody holds it: the guns fire, so west's escort alone does.
            var campaign = At(Meet(file, seed), Over - 1);
            Assert.Equal("gov-b", Holder(campaign));
            At(campaign, Over);
            if (Holder(campaign) != "gov-a") continue;
            foreach (var office in new[] { East, Port }) Assert.Equal(("gov-a", (long?)Over), (Read(campaign, office).Holder, Read(campaign, office).Since?.Minutes));
            foreach (var office in new[] { Leader, Host })
            {
                Assert.Equal("gov-b", office == Host ? Read(campaign, office).Holder : "gov-b");
                Assert.NotEqual(Over, Read(campaign, office).Since?.Minutes);
            }
            Assert.All([Leader, Host], x => Assert.NotEqual("gov-a", Read(At(campaign, Over + 359), x).Holder));
            Assert.All([Leader, Host], x => Assert.Equal("gov-a", Read(At(campaign, Over + 360), x).Holder));
            Assert.Null(Read(campaign, "leader:gov-c").Since);
            Assert.Empty(Told(campaign, "leader:gov-c", EventKind.ZoneHeld));
            SaysTheSame(campaign, file);

            // West's fleet, beaten in the waters of its own port, reads it too, wherever its ships are now.
            Assert.All([West, "po-be"], x => Assert.Equal("gov-a", Read(campaign, x).Holder));

            var leaves = campaign.State.Fleet.Escorts.Values.Max(x => x.Voyage?.Stay?.Leaves.Minutes ?? 0);
            Assert.Equal("gov-a", Holder(At(campaign, leaves - 1)));
            Assert.Null(Holder(At(campaign, leaves)));
            Assert.Equal((null, (long?)leaves), (Read(campaign, Port).Holder, Read(campaign, Port).Since?.Minutes));
            Assert.Equal("gov-a", Read(campaign, Host).Holder);
            return;
        }
    }

    /// <summary>The stations of a zone see an enemy who comes, with her classes, also without guns. The others hear nothing.</summary>
    [Fact]
    public void The_stations_of_a_zone_see_who_comes()
    {
        var campaign = At(Give(At(Start(World(hasGuns: false)), 299), East, new StayAt(Ours, A, P, 5)), Met);
        var seen = Assert.Single(Told(campaign, Port, EventKind.EnemySeen));
        Assert.Equal(("gov-b", "gov-a", Zone, Met), (seen.Facts.Subject, seen.Facts.Against, seen.Facts.Zone, seen.Time.Minutes));
        Assert.Equal([("cruiser", 1L), ("escort", 1L)], seen.Facts.Enemies!.Amounts.Select(x => (x.Key, x.Value)));
        Assert.Single(Told(campaign, "po-b2", EventKind.EnemySeen));
        Assert.All(["po-a1", "po-c1", "leader:gov-c"], x => Assert.Empty(Told(campaign, x, EventKind.EnemySeen)));
        Assert.Empty(Told(At(campaign, Met + 359), Host, EventKind.EnemySeen));
        Assert.Single(Told(At(campaign, Met + 360), Host, EventKind.EnemySeen));
        // Without a fight she holds it from the minute she comes.
        Assert.Equal("gov-a", Holder(campaign));
        // Nobody sees them come a second time.
        Assert.Single(Told(At(campaign, 5 * Day), Port, EventKind.EnemySeen));
    }

    /// <summary>They lay there before, as neighbours. When the war begins, each sees the other once.</summary>
    [Fact]
    public void Whoever_lies_there_is_seen_when_the_war_begins()
    {
        var file = InZone(World(hasGuns: false, day: 4), "st-a1", Zone);
        var campaign = At(Give(Give(At(Start(file), 1500), East, new StayAt(Ours, A, A, 9)), West, InPort(9)), (3 * Day) - 1);
        Assert.Empty(Told(campaign, Port, EventKind.EnemySeen));
        At(campaign, 3 * Day);
        Assert.Equal(3 * Day, Assert.Single(Told(campaign, Port, EventKind.EnemySeen)).Time.Minutes);
        Assert.Equal(3 * Day, Assert.Single(Told(campaign, "po-a1", EventKind.EnemySeen)).Time.Minutes);
        Assert.Single(campaign.State.Battles!.Running);
        SaysTheSame(campaign, file);
    }

    /// <summary>Two who are at peace with each other could hold it. The first to come does, and the other one after her.</summary>
    [Fact]
    public void The_first_to_come_holds_it_and_then_the_next()
    {
        var file = InZone(World(hasGuns: false), "st-c1", Zone);
        var campaign = At(Give(At(Start(file), 1500), "po-cf", new StayAt(new("fl-c"), C, C, 2)), 1501);
        Assert.Equal("gov-c", Holder(campaign));
        Give(campaign, West, InPort(5));
        Assert.Equal("gov-c", Holder(At(campaign, 2 * Day)));
        var leaves = campaign.State.Fleet.Escorts.Where(x => x.Value.Voyage?.Stay?.Waters == C).Max(x => x.Value.Voyage!.Stay!.Leaves.Minutes);
        Assert.Equal("gov-b", Holder(At(campaign, leaves)));
        SaysTheSame(campaign, file);
    }

    /// <summary>What an office last heard of a zone is kept, however few days are.</summary>
    [Fact]
    public void The_last_news_of_a_holder_outlast_the_days_that_are_kept()
    {
        var file = World(hasGuns: false) with { HistoryDays = 1 };
        var campaign = At(Give(At(Start(file), 299), East, new StayAt(Ours, A, P, 20)), 12 * Day);
        Assert.All([East, Port, Host, Leader], x => Assert.Equal(("gov-a", (long?)Met), (Read(campaign, x).Holder, Read(campaign, x).Since?.Minutes)));
        SaysTheSame(campaign, file);
    }

    /// <summary>A save cannot name a holder who could not be it.</summary>
    [Theory]
    [InlineData("gov-b")]
    [InlineData("gov-c")]
    [InlineData("gov-x")]
    public void A_save_with_a_wrong_holder_is_refused(string holder)
    {
        var file = World(hasGuns: false);
        var campaign = At(Give(At(Start(file), 299), East, new StayAt(Ours, A, P, 5)), Met);
        var save = JsonNode.Parse(campaign.Save())!;
        Assert.Equal("gov-a", save["state"]!["holders"]![0]!["government"]!.GetValue<string>());
        save["state"]!["holders"]![0]!["government"] = holder;
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(file), Signed(save))).Message);
    }

    /// <summary>A written order sends a fleet out into the waters of its own port. It meets whoever is there in that minute, as by any other order.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_fleet_that_stays_at_home_by_date_meets_who_is_there(bool isEnemyThere)
    {
        var file = World(hasGuns: false) with { Orders = [new("or-out", Host, 4, new("Operations", "stay", new Dictionary<string, string> { ["fleet"] = "fl-b", ["from"] = "st-b1", ["waters"] = "st-b1", ["days"] = "5" }))] };
        var campaign = At(Start(file), 299);
        if (isEnemyThere) Give(campaign, East, new StayAt(Ours, A, P, 9));
        At(campaign, 4 * Day);
        Assert.NotNull(campaign.State.Fleet.Escorts[Lone].Voyage?.Stay);
        Assert.Equal(isEnemyThere ? 1 : 0, campaign.State.Battles!.Running.Count);
        Assert.Equal(isEnemyThere ? "gov-a" : "gov-b", Holder(campaign));
        SaysTheSame(campaign, file);
    }

    /// <summary>A fleet in the waters of its own port is in port in the minute in which it goes. It reads as everybody else that nobody holds the zone.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void A_fleet_that_comes_home_reads_that_it_lost_the_zone(bool isRecalled)
    {
        var campaign = At(Give(At(Start(World(hasGuns: false)), 1500), West, InPort(1)), 1501);
        Assert.Equal("gov-b", Read(campaign, West).Holder);
        var over = isRecalled ? 1602 : campaign.State.Fleet.Escorts[Lone].Voyage!.Stay!.Leaves.Minutes;
        At(campaign, over - 1);
        if (isRecalled) Give(campaign, West, new RecallFleet(Theirs, P));
        At(campaign, over);
        Assert.Null(Holder(campaign));
        Assert.All([West, Port], x => Assert.Equal((null, (long?)over), (Read(campaign, x).Holder, Read(campaign, x).Since?.Minutes)));
        Assert.Equal("gov-b", Read(At(campaign, over + 359), Host).Holder);
        Assert.Null(Read(At(campaign, over + 360), Host).Holder);
    }

    /// <summary>Whoever goes out before the eyes of an enemy's station is seen once, and so is one who comes in a minute in which someone else goes out.</summary>
    [Fact]
    public void Nobody_is_overlooked_or_seen_twice()
    {
        var file = InZone(World(hasGuns: false), "st-a1", Zone);
        var campaign = At(Give(At(Start(file), 1500), West, InPort(9)), 1501);
        Assert.Equal(1501, Assert.Single(Told(campaign, "po-a1", EventKind.EnemySeen)).Time.Minutes);
        Assert.Single(Told(At(campaign, 3000), "po-a1", EventKind.EnemySeen));

        campaign = At(Give(At(Start(World(hasGuns: false)), 299), East, new StayAt(Ours, A, P, 5)), Met - 1);
        At(Give(campaign, "po-cf", new StayAt(new("fl-c"), C, C, 2), "leader:gov-c"), Met);
        Assert.Single(Told(campaign, Port, EventKind.EnemySeen));
    }

    /// <summary>A government that is at war with nobody there and has no station there holds nothing, however long its ships stay.</summary>
    [Fact]
    public void Whoever_has_no_interest_holds_nothing()
    {
        var campaign = At(Give(At(Start(World(hasGuns: false)), 1500), "po-cf", new StayAt(new("fl-c"), C, P, 9), "leader:gov-c"), 5 * Day);
        Assert.Contains(campaign.State.Fleet.Escorts.Values, x => x.Voyage?.Stay is { } stay && stay.Waters == P && stay.There < campaign.Now);
        Assert.Null(Holder(campaign));
        Assert.Null(Read(campaign, Port).Since);
    }

    /// <summary>When the war begins the zone goes to who came first, also if the other one is before her in the alphabet.</summary>
    [Fact]
    public void The_first_to_come_holds_it_when_the_war_begins()
    {
        var file = InZone(World(hasGuns: false), "st-c1", Zone);
        var campaign = At(Give(At(Start(file), 99), "po-cf", new StayAt(new("fl-c"), C, C, 9), "leader:gov-c"), 299);
        At(Give(campaign, West, InPort(9)), Day - 1);
        Assert.Null(Holder(campaign));
        Assert.Equal("gov-c", Holder(At(campaign, Day)));
    }

    /// <summary>The holder keeps the zone although the ships that came first are gone and the other one has been there longer than those that are left.</summary>
    [Fact]
    public void The_holder_keeps_it_before_one_who_came_earlier()
    {
        var file = InZone(World(hasGuns: false), "st-c1", Zone);
        var ships = file.Escorts.Where(x => x.Fleet == "fl-c" && x.Station == "st-c1").Select(x => x.Id).ToList();
        file = file with
        {
            Fleets = [.. file.Fleets, new("fl-c2", "gov-c")],
            Posts = [.. file.Posts, new("po-cf2", Post.FleetKind, "fl-c2", null)],
            Escorts = [.. file.Escorts.Select(x => x.Id == ships[0] ? x with { Fleet = "fl-c2" } : x)]
        };
        const string Third = "leader:gov-c";
        var campaign = At(Give(At(Start(file), 1500), "po-cf2", new StayAt(new("fl-c2"), C, C, 2), Third), 1600);
        At(Give(campaign, West, InPort(20)), 1700);
        At(Give(campaign, "po-cf", new StayAt(new("fl-c"), C, C, 20), Third), 6 * Day);
        Assert.Null(campaign.State.Fleet.Escorts[new(ships[0])].Voyage);
        Assert.Equal("gov-c", Holder(campaign));
        SaysTheSame(campaign, file);
    }

    /// <summary>While a battle lasts, only a government that could have held the zone can stand in a save.</summary>
    [Fact]
    public void A_save_with_a_stranger_as_holder_in_a_battle_is_refused()
    {
        var file = World();
        var campaign = Meet(file);
        Assert.Single(campaign.State.Battles!.Running);
        var save = JsonNode.Parse(campaign.Save())!;
        save["state"]!["holders"]![0]!["government"] = "gov-c";
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(file), Signed(save))).Message);
    }

    /// <summary>The news of a zone name the zone, or a question about it could not be answered.</summary>
    [Theory]
    [InlineData(false, "zone")]
    [InlineData(true, "zone")]
    [InlineData(true, "enemies")]
    public void A_save_with_news_of_no_zone_is_refused(bool isSeen, string fact)
    {
        var file = World(hasGuns: false);
        var campaign = At(Give(At(Start(file), 299), East, new StayAt(Ours, A, P, 5)), Met);
        var save = JsonNode.Parse(campaign.Save())!;
        var told = save["state"]!["events"]!.AsArray().Select(x => x!["facts"]!.AsObject()).First(x => x.ContainsKey("zone") && x.ContainsKey("enemies") == isSeen);
        Assert.True(told.Remove(fact));
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(file), Signed(save))).Message);
    }

    // Saves and pages

    /// <summary>All ships of one side are taken out of a saved battle, and each gets her own next event.</summary>
    [Theory]
    [InlineData("sh-b1")]
    [InlineData("sh-a1", "sh-a2")]
    public void A_saved_battle_with_one_side_is_refused(params string[] gone)
    {
        var file = World(hasGuns: false);
        var campaign = At(Meet(file), 2720);
        var save = JsonNode.Parse(campaign.Save())!;
        var state = save["state"]!;
        var battle = state["battles"]![0]!;
        battle["ships"] = new JsonArray([.. battle["ships"]!.AsArray().Select(x => x!.GetValue<string>()).Except(gone).Select(x => (JsonNode)x)]);
        var last = state["lastSequence"]!.GetValue<long>();
        var pending = state["pending"]!.AsArray().Select(x => x!.DeepClone()).ToList();
        foreach (var ship in gone)
            pending.Add(new JsonObject { ["time"] = campaign.State.Fleet.Escorts[new(ship)].Voyage!.Stay!.Leaves.Minutes, ["phase"] = 10, ["source"] = ship, ["sequence"] = ++last, ["escort"] = ship });
        state["lastSequence"] = last;
        state["pending"] = new JsonArray([.. pending.OrderBy(x => x["time"]!.GetValue<long>()).ThenBy(x => x["phase"]!.GetValue<int>()).ThenBy(x => x["source"]!.GetValue<string>(), StringComparer.Ordinal)]);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(file), Signed(save))).Message);
    }

    /// <summary>Enemies are in one zone, and the save says that they do not fight.</summary>
    [Fact]
    public void A_save_without_the_battle_of_enemies_who_met_is_refused()
    {
        var file = World(hasGuns: false);
        var campaign = At(Meet(file), 2720);
        var save = JsonNode.Parse(campaign.Save())!;
        var state = save["state"]!;
        state.AsObject().Remove("battles");
        var last = state["lastSequence"]!.GetValue<long>();
        var pending = state["pending"]!.AsArray().Where(x => x!["battle"] is null).Select(x => x!.DeepClone()).ToList();
        foreach (var ship in new[] { "sh-a1", "sh-a2", "sh-b1" })
            pending.Add(new JsonObject { ["time"] = campaign.State.Fleet.Escorts[new(ship)].Voyage!.Stay!.Leaves.Minutes, ["phase"] = 10, ["source"] = ship, ["sequence"] = ++last, ["escort"] = ship });
        state["lastSequence"] = last;
        state["pending"] = new JsonArray([.. pending.OrderBy(x => x["time"]!.GetValue<long>()).ThenBy(x => x["phase"]!.GetValue<int>()).ThenBy(x => x["source"]!.GetValue<string>(), StringComparer.Ordinal)]);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(file), Signed(save))).Message);
    }

    /// <summary>The desk's pages for a convoy whose escort was lost, before its leader hears of it and after.</summary>
    [Fact]
    public void The_desk_opens_after_the_loss_of_a_ship_of_the_convoy()
    {
        var file = WarTests.With(CargoTests.Sample(), 2) with { Battle = Block("yard") };
        var heard = 0;
        for (var seed = 1ul; seed <= 6; seed++)
        {
            var campaign = At(Give(Give(Start(file, seed), East, new StayAt(Ours, A, P, 3)), West, InPort()), Met);
            var desk = Desk.Desk.Open(new Demonstration(Scenario.From(file), campaign.Save(), "gov-a", 14400, "di-1", 14999, 43200), new DeskStore(), RunKind.Calm);
            for (var n = 0; n < 8; n++)
            {
                Assert.NotNull(desk.Decision);
                _ = (desk.Top, desk.Map, desk.Inbox, desk.Orders, desk.Promises, desk.Journal, desk.Column, desk.Ending);
                foreach (var kind in Enum.GetValues<ListKind>()) _ = desk.List(kind);
                foreach (var person in file.Characters.Where(x => x.Government == "gov-a")) _ = desk.Panel(Place.Person, person.Id);
                _ = desk.Panel(Place.Convoy, "cv-1");
                _ = desk.Panel(Place.Fleet, "fl-a");
                if (desk.Campaign.Reports(Leader).Any(x => x.Kind == EventKind.ShipSunk)) heard++;
                desk.Advance(n < 4 ? 200 : 1400);
            }
        }
        Assert.NotEqual(0, heard);
    }
}
