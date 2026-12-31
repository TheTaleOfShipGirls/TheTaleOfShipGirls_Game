using System.Text;
using System.Text.RegularExpressions;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;
using static Maritime.Tests.ZoneTests;

namespace Maritime.Tests;

/// <summary>
/// The same campaign twice, with an enemy and without. Until the news of the first battle are due, east's leader gets the same answers in
/// both, whatever her fleet does in between and whatever she orders herself.
/// </summary>
public class ZoneSecrecyTests
{
    private const int Seeds = 40;
    private static readonly StationId Other = new("st-a2");
    private static readonly EscortId[] Hers = [Cruiser, ZoneTests.Escort];

    [Theory]
    [InlineData(360, 3650, false)]
    [InlineData(1440, 3650, false)]
    [InlineData(1440, 2, false)]
    [InlineData(360, 3650, true)]
    [InlineData(1440, 3650, true)]
    public void Nothing_tells_a_leader_of_a_battle_before_its_news(int delay, int days, bool isNear)
    {
        var (compared, moved, sunk, twice) = (0, 0, 0, 0);
        for (var seed = 1; seed <= Seeds; seed++)
        {
            var random = new Random(seed);
            var file = World(delay, false) with { HistoryDays = days, Fixture = new([], [], [new("me-1", "st-a2", 5000 + (random.Next(4) * 1000), "ch-a0", "ch-a1")], []) };
            file = file with
            {
                Escorts = [.. file.Escorts.Select(x => x with { Class = x.Id is "sh-b1" || x.Fleet == "fl-e" ? "cruiser" : "escort" })],
                Characters = [.. file.Characters.Select(x => x.Id == "ch-a0" ? x with { Station = "st-a2" } : x)],
                // Near: east's fleet stays in its own port's waters, in the same zone.
                Stations = [.. file.Stations.Select(x => isNear && x.Id == "st-a1" ? x with { Zone = Zone } : x)]
            };
            var waters = isNear ? A : P;
            var (met, alone) = (Start(file, (ulong)seed), Start(file, (ulong)seed));
            At(met, 99);
            Give(met, West, InPort(9));
            var goes = isNear ? 1500 + random.Next(300) : 200 + random.Next(300);
            var byLeader = random.Next(2) == 0;
            foreach (var campaign in new[] { met, alone }) Give(At(campaign, goes), East, new StayAt(Ours, A, waters, 5), byLeader ? Leader : null);
            while (met.State.Battles!.Running.IsEmpty) At(met, met.Now.Minutes + 1);
            var due = At(alone, met.Now.Minutes).Now.Minutes + delay;
            var given = "";
            // A second enemy fleet comes out later.
            Give(met, "po-be", new StayAt(new("fl-e"), P, P, 9), Host);
            while (met.Now.Minutes < due - 1)
            {
                // A forecast leaves out whoever sailed unheard, battle or not. She can do that once the leader knows that she was called back.
                var isLeftOut = Told(met, Leader, EventKind.Recalled).Count > 0;
                var (one, two) = (Seen(alone, isLeftOut), Seen(met, isLeftOut));
                Assert.True(one == two, $"seed {seed}, minute {met.Now.Minutes}\n{Difference(one, two)}\n{given}");
                compared++;
                if (met.State.Battles!.Running.IsEmpty)
                {
                    var (office, command) = Order(random, random.Next(3) == 0 ? Other : waters);
                    string? instructed = office == Leader || random.Next(2) == 0 ? null : Leader;
                    // What reaches her at once she reads in both worlds, or the order is not given.
                    var (heard, same) = (Trial(met, office, command, instructed), Trial(alone, office, command, instructed));
                    // Only the answer to an order of hers may name fewer ships.
                    Assert.True(heard.Length == 0 || heard == same || instructed is not null || office == Leader, $"seed {seed}, minute {met.Now.Minutes}: {command}\n{heard}");
                    if (heard.Length == 0 || heard == same)
                    {
                        // Without the enemy, her fleet has no reason for an order of which she hears nothing.
                        if (heard.Length > 0) Put(alone, office, command, instructed);
                        Put(met, office, command, instructed);
                        given += $"{met.Now.Minutes} {command} by {instructed ?? office}\n";
                    }
                }
                var next = Math.Min(due - 1, met.Now.Minutes + random.Next(1, delay / 4));
                At(met, next);
                At(alone, next);
                // In the port where she is she sees everything.
                if (Hers.Any(x => new[] { met, alone }.Any(y => y.State.Fleet.Escorts.GetValueOrDefault(x)?.Station == Other))) break;
            }
            SaysTheSame(met, file);
            if (met.State.Events.All.Count(x => x.Kind == EventKind.Departed && Hers.Any(ship => ship.Value == x.Facts.Ship)) > 2) moved++;
            if (met.State.Fleet.Sunk.Any(Hers.Contains)) sunk++;
            if (met.State.Events.All.Count(x => x.Kind == EventKind.BattleBegan) > 2) twice++;

            string Trial(Campaign campaign, string office, Command command, string? instructed)
            {
                var copy = Campaign.Load(Scenario.From(file), campaign.Save());
                var before = copy.Reports(Leader).Count;
                Put(copy, office, command, instructed);
                At(copy, copy.Now.Minutes + 1);
                return Text(copy.Reports(Leader).Skip(before));
            }
        }
        // The pairs hold what they are for.
        Assert.True(compared > 100 && sunk > 0 && (!isNear || moved > 0 && twice > 0), $"{compared} {moved} {sunk} {twice}");
    }

    private static void Put(Campaign campaign, string office, Command command, string? instructed) =>
        campaign.Submit(new(office, campaign.NextNumber(office), command) { InstructedBy = instructed, DecidedBy = Decider.Player });

    private static (string Office, Command Command) Order(Random random, StationId waters) => random.Next(6) switch
    {
        0 or 1 => (East, new RecallFleet(Ours, waters)),
        2 or 3 => (East, new StayAt(Ours, A, waters, random.Next(1, 4))),
        4 => (East, new MoveFleet(Ours, A, Other)),
        _ => (Leader, new AppointOfficer(random.Next(2) == 0 ? "ch-a1" : "ch-a2", new[] { East, "po-a1", "po-a2" }[random.Next(3)]))
    };

    /// <summary>The numbers of orders count on in one world only.</summary>
    private static string Text(IEnumerable<Report> reports) => Regex.Replace(string.Join('\n', reports.Select(Describe.Report)), @"order \d+", "order");

    private static string Seen(Campaign campaign, bool isLeftOut)
    {
        var text = new StringBuilder(Text(campaign.Reports(Leader))).AppendLine();
        foreach (var from in new[] { A, Other })
        {
            text.AppendLine($"moves {from} {string.Join(' ', campaign.Moves(Leader, Ours, from)!.Ships)}");
            foreach (var to in new[] { A, Other, P })
                foreach (var command in new Command[] { new StayAt(Ours, from, to, 2), new RecallFleet(Ours, to), new MoveFleet(Ours, from, to) })
                    text.AppendLine($"{command} {Asked(campaign, command, East, Leader)}");
        }
        foreach (var post in new[] { East, "po-a1", "po-a2" }) text.AppendLine($"{post} {campaign.HolderAsTold(Leader, post)} {Asked(campaign, new AppointOfficer("ch-a1", post), Leader)} {Asked(campaign, new AppointOfficer("ch-a2", post), Leader)}");
        text.AppendLine($"ships {string.Join(' ', campaign.Ships(Leader))}").AppendLine($"overview {campaign.Overview(Leader)}");
        if (!isLeftOut) text.AppendLine($"forecast {string.Join(' ', campaign.Forecast(new Order("po-a2", campaign.NextNumber("po-a2"), new SetFuelReserve(Other, 5)) { InstructedBy = Leader }))}");
        return text.ToString();
    }

    private static string Difference(string alone, string met) =>
        string.Join('\n', alone.Split('\n').Zip(met.Split('\n')).Where(x => x.First != x.Second).Take(4).Select(x => $"alone: {x.First}\nmet:   {x.Second}"));
}
