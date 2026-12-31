using System.Text.Json.Nodes;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;
using static Maritime.Tests.ZoneEdgeTests;
using static Maritime.Tests.ZoneTests;

namespace Maritime.Tests;

/// <summary>What is left behind by a ship that was sunk, and what a leader reads between a battle and its news.</summary>
public class ZoneNewsTests
{
    /// <summary>The first campaign of these in which west's ship is sunk, or in which it is not.</summary>
    private static Campaign First(Func<ulong, Campaign> play, bool isLost, EscortId ship)
    {
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 300ul);
            if (play(seed) is var campaign && campaign.State.Fleet.Sunk.Contains(ship) == isLost) return campaign;
        }
    }

    /// <summary>East took fuel in west's port before the war, and west in that of a neutral. Both are owed still when the ship is gone.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void Fuel_that_a_sunk_ship_took_abroad_is_still_owed(bool isBeforeTheWar)
    {
        var file = isBeforeTheWar ? World(day: 5) with { Agreements = [new("gov-b", "gov-a")] } : World() with { Agreements = [new("gov-c", "gov-b")] };
        var campaign = First(seed => isBeforeTheWar ? Before(Start(file, seed)) : Guest(Start(file, seed)), true, isBeforeTheWar ? Cruiser : Lone);
        Assert.True(campaign.State.Agreements.Between(isBeforeTheWar ? "gov-b" : "gov-c", isBeforeTheWar ? "gov-a" : "gov-b").Owed > 0);
        SaysTheSame(campaign, file);

        static Campaign Before(Campaign campaign)
        {
            At(Give(campaign, East, new MoveFleet(Ours, A, P)), 2500);
            At(Give(campaign, East, new MoveFleet(Ours, P, A)), 5100);
            Give(Give(campaign, East, new StayAt(Ours, A, P, 5)), "po-be", new StayAt(new("fl-e"), P, P, 9), Host);
            return At(Give(campaign, West, InPort(9)), 9000);
        }

        static Campaign Guest(Campaign campaign)
        {
            At(Give(campaign, West, new MoveFleet(Theirs, P, new("st-c1"))), 2500);
            At(Give(campaign, West, new StayAt(Theirs, new("st-c1"), P, 9)), 2600);
            return At(Give(campaign, East, new StayAt(Ours, A, P, 9)), 7000);
        }
    }

    /// <summary>Two ports with guns lie in one zone. Both sides are level at the end, and all their ships are sunk.</summary>
    [Fact]
    public void Guns_alone_on_both_sides_do_not_stop_the_campaign()
    {
        var plain = InZone(World(), "st-a1", Zone);
        var file = plain with
        {
            Economy = plain.Economy! with { Stations = [.. plain.Economy.Stations.Select(x => x.Id == "st-a1" ? x with { Class = "fort" } : x)] },
            Escorts = [.. plain.Escorts.Select(x => x with { Class = "escort", Fleet = x.Id == "sh-a1" ? "fl-d" : x.Fleet })],
            Posts = [.. plain.Posts.Select(x => x.Id == East ? x with { Holder = null } : x)],
            Battle = plain.Battle! with { Rules = plain.Battle.Rules with { LuckLeast = 1000, LuckMost = 1000, LossEven = 90 } }
        };
        var found = 0;
        for (var seed = 1ul; seed <= 100; seed++)
        {
            var campaign = At(Start(file, seed), 1600);
            At(Give(Give(campaign, East, new StayAt(Ours, A, A, 9), Leader), West, InPort(9)), 4000);
            if (!campaign.State.Fleet.Sunk.Contains(Lone) || !campaign.State.Fleet.Sunk.Contains(ZoneTests.Escort)) continue;
            found++;
            Assert.Empty(campaign.State.Battles!.Running);
            SaysTheSame(campaign, file);
        }
        Assert.True(found > 0);
    }

    /// <summary>A beaten ship is on her way home early, in time for a meeting that her stay would have made her miss.</summary>
    [Fact]
    public void A_forecast_blames_whom_it_blamed_until_the_news_of_a_battle()
    {
        var file = Meeting(World(360, false), "st-b1", 9000, "ch-b0", "ch-b1");
        var alone = Play(1, false);
        var expected = Asks(alone);
        Assert.Contains("me-1", expected);
        var (beaten, sunk) = (First(seed => Play(seed, true), false, Lone), First(seed => Play(seed, true), true, Lone));
        Assert.Equal(expected, Asks(beaten));
        Assert.Equal(expected, Asks(sunk));
        SaysTheSame(beaten, file);
        SaysTheSame(sunk, file);
        // The news change what she can expect.
        Assert.NotEqual(Asks(At(alone, 4000)), Asks(At(beaten, 4000)));

        string Asks(Campaign campaign) => Expected(campaign, new SetFuelReserve(P, 5), Port, Host);

        Campaign Play(ulong seed, bool isMet)
        {
            var campaign = At(Give(At(Start(file, seed), 99), West, new StayAt(Theirs, P, A, 5)), 1500);
            return At(isMet ? Give(campaign, East, new StayAt(Ours, A, A, 9)) : campaign, 2600);
        }
    }

    /// <summary>The hour of a meeting falls between a battle and its news. The leader reads the same of it, whether the officer lives or not.</summary>
    [Fact]
    public void A_meeting_is_judged_before_the_news_of_a_loss()
    {
        var file = Meeting(Moved(World(), "ch-b0", "st-b2"), "st-b2", 2800, "ch-b0", "ch-b1");
        var campaigns = new[] { false, true }.Select(isLost => First(seed => At(Meet(file, seed), Over), isLost, Lone)).ToList();
        var due = campaigns[0].State.Society.Commitments["me-1"].Due.Minutes;
        Assert.InRange(due, Over + 1, Over + 359);
        var read = campaigns.Select(campaign => string.Join('\n', At(campaign, due).Reports("ch-b0").Select(Describe.Report))).ToList();
        Assert.Single(Told(campaigns[1], "ch-b0", EventKind.CommitmentJudged));
        Assert.Equal(read[0], read[1]);
        foreach (var campaign in campaigns) SaysTheSame(At(campaign, due + 1), file);
        Assert.Equal(Outcome.Missed, At(campaigns[1], Over + 361).State.Society.Commitments["me-1"].Outcome);
        SaysTheSame(campaigns[1], file);
    }

    /// <summary>The time to answer a letter ends between a battle and its news, or an answer is given then.</summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_letter_is_open_until_the_news_of_a_loss(bool isAnswered)
    {
        var file = Meeting(World(1440, false), "st-b1", 700, "ch-b0", "ch-b1");
        // By her leader's order she misses the meeting, and writes when she is home again. Then she stays in the waters of the port.
        var probe = Play(7, 99999);
        var letter = Assert.Single(probe.State.Society.Letters.Values);
        var met = letter.ReplyBy.Minutes - 200;
        var campaigns = new[] { false, true }.Select(isLost => First(seed => Play(seed, met), isLost, Lone)).ToList();
        var read = new List<string>();
        foreach (var campaign in campaigns)
        {
            Assert.Null(campaign.State.Society.Letters[letter.Id].Answer);
            if (isAnswered)
            {
                Give(campaign, "ch-b0", new AnswerLetter(letter.Id, LetterAnswer.Promise));
                At(campaign, campaign.Now.Minutes + 1);
                Assert.Null(Refusal(campaign));
            }
            else At(campaign, letter.ReplyBy.Minutes);
            Assert.Equal(isAnswered ? LetterAnswer.Promise : LetterAnswer.NoReply, campaign.State.Society.Letters[letter.Id].Answer);
            SaysTheSame(campaign, file);
            read.Add(string.Join('\n', Told(campaign, "ch-b0", EventKind.LetterClosed).Select(x => Describe.Report(x with { Number = 0 }))));
        }
        Assert.Equal(read[0], read[1]);
        var lost = At(campaigns[1], campaigns[1].Now.Minutes + 1440);
        if (isAnswered) Assert.Equal(Outcome.Lapsed, lost.State.Society.Commitments.Values.Single(x => x.After == "me-1").Outcome);
        SaysTheSame(lost, file);

        Campaign Play(ulong seed, long meets)
        {
            var campaign = At(Give(At(Start(file, seed), 99), West, new MoveFleet(Theirs, P, Q), Host), 1500);
            while (campaign.State.Fleet.Escorts[Lone].Station != Q) At(campaign, campaign.Now.Minutes + 1);
            At(Give(campaign, West, new MoveFleet(Theirs, Q, P), Host), campaign.Now.Minutes + 1);
            while (campaign.State.Fleet.Escorts[Lone].Station != P) At(campaign, campaign.Now.Minutes + 1);
            At(campaign, campaign.Now.Minutes + 5);
            if (meets > 90000) return campaign;
            At(Give(campaign, West, InPort(9)), meets - 2400);
            return At(Give(campaign, East, new StayAt(Ours, A, P, 5)), meets + 46);
        }
    }

    /// <summary>The office of a fleet knows what is left of it and calls that back. Her leader hears of it after the battle, not before.</summary>
    [Fact]
    public void A_recall_after_an_unheard_loss_is_news_too()
    {
        var file = World(1440, false);
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 400ul);
            var campaign = At(Meet(file, seed), Over);
            // A second enemy comes, so that the side that is left does not go home by itself.
            At(Give(campaign, "po-be", new StayAt(new("fl-e"), P, P, 5), Host), Over + 60);
            if (!campaign.State.Battles!.Running.IsEmpty || !campaign.State.Fleet.Sunk.Contains(ZoneTests.Escort)
                || campaign.State.Fleet.Escorts.GetValueOrDefault(Cruiser)?.Voyage is not { } voyage || voyage.Stay!.Leaves <= campaign.Now) continue;
            var byLeader = Campaign.Load(Scenario.From(file), campaign.Save());
            At(Give(campaign, East, new RecallFleet(Ours, P)), Over + 61);
            Assert.Single(Told(campaign, East, EventKind.Recalled));
            Assert.Empty(Told(campaign, Leader, EventKind.Recalled));
            SaysTheSame(campaign, file);
            At(campaign, Over + 61 + 1439);
            Assert.NotEmpty(Told(campaign, Leader, EventKind.ShipSunk));
            Assert.Empty(Told(campaign, Leader, EventKind.Recalled));
            Assert.Single(Told(At(campaign, Over + 61 + 1440), Leader, EventKind.Recalled));
            // Her own order is answered at once, by those who are there to answer.
            Assert.Single(Told(At(Give(byLeader, East, new RecallFleet(Ours, P), Leader), Over + 61), Leader, EventKind.Recalled));
            return;
        }
    }

    /// <summary>By her orders she is in port again. A leader who has not heard counts on her in the next minute, wherever she stands herself.</summary>
    [Theory]
    [InlineData("st-b1")]
    [InlineData("st-b2")]
    public void A_sunk_ship_that_is_due_is_counted_on_from_the_next_minute(string station)
    {
        var file = Moved(World(1440, false), "ch-b0", station);
        var campaign = First(seed => At(Give(At(Give(At(Start(file, seed), 99), West, InPort(1)), 299), East, new StayAt(Ours, A, P, 5)), Over), true, Lone);
        Assert.InRange(2880, Over + 1, Over + 1400);
        // One minute too early for an order, and in time for one.
        Assert.DoesNotContain(Lone, At(campaign, 2878).Moves(Host, Theirs, P)!.Ships);
        Assert.Equal(OrderCodes.UnderWay, Asked(campaign, new DispatchEscort(Lone, Q), West, Host));
        Assert.Contains(Lone, At(campaign, 2890).Moves(Host, Theirs, P)!.Ships);
        Assert.Null(Asked(campaign, new DispatchEscort(Lone, Q), West, Host));
        Assert.Empty(Told(campaign, Host, EventKind.ShipSunk));
    }

    /// <summary>The commander is lost and nobody has her post. The office itself was there, so it knows what is gone.</summary>
    [Fact]
    public void An_office_without_a_holder_knows_of_its_own_battle()
    {
        var file = World(1440, false);
        var campaign = First(seed => At(Meet(file, seed), Over), true, Lone);
        Assert.Null(campaign.State.Posts.Holders.GetValueOrDefault(West));
        Assert.DoesNotContain(campaign.Ships(West), x => x.Id == Lone);
        Assert.Contains(campaign.Ships(Host), x => x.Id == Lone);
    }

    /// <summary>She sails late on day 3, the leader reads of it on day 4, she fights and sails again on day 5, and day 3 is cut at the end of it.</summary>
    [Fact]
    public void A_sailing_that_was_read_on_the_first_kept_day_is_kept_until_the_news_of_a_battle()
    {
        var file = Moved(World(1440, false), "ch-b0", "st-b2") with { HistoryDays = 2 };
        var campaign = First(Play, false, Lone);
        Give(campaign, West, new StayAt(Theirs, P, Q, 3));
        for (var minute = campaign.Now.Minutes + 1; minute < (4 * Day) + 1200 + 45 + 1439; minute += 97)
        {
            Assert.Null(Asked(At(campaign, minute), new RecallFleet(Theirs, P), West, Host));
            SaysTheSame(campaign, file);
        }

        Campaign Play(ulong seed)
        {
            var campaign = At(Start(file, seed), (2 * Day) + 1300);
            At(Give(campaign, West, InPort(9)), (4 * Day) + 1200 - 2401);
            return At(Give(campaign, East, new StayAt(Ours, A, P, 5)), (4 * Day) + 1200 + 46);
        }
    }

    /// <summary>A report on its way is changed in the save, with the checksum that belongs to it.</summary>
    [Theory]
    [InlineData(EventKind.ShipSunk, null, "kind", "SHIP_REPORTED")]
    [InlineData(EventKind.ShipSunk, null, "cause", null)]
    [InlineData(EventKind.ShipSunk, null, "cause", "2")]
    [InlineData(EventKind.ShipReported, null, "cause", null)]
    [InlineData(EventKind.ShipReported, "facts", "ship", null)]
    [InlineData(EventKind.ShipReported, "facts", "ship", "\"sh-x\"")]
    [InlineData(EventKind.ShipReported, "facts", "battle", null)]
    [InlineData(EventKind.BattleBegan, "facts", "battle", null)]
    [InlineData(EventKind.BattleEnded, "facts", "battle", null)]
    public void A_changed_report_of_a_battle_is_refused(EventKind kind, string? part, string field, string? value)
    {
        var file = World(1440, false);
        var campaign = First(seed => At(Meet(file, seed), Over + 5), true, Lone);
        var save = JsonNode.Parse(campaign.Save())!;
        var item = save["state"]!["events"]!.AsArray().First(x => (int)x!["kind"]! == (int)kind)!;
        var place = (part is null ? item : item[part]!).AsObject();
        Assert.True(place.ContainsKey(field));
        if (value is null) place.Remove(field);
        else place[field] = field == "kind" ? (int)EventKind.ShipReported : JsonNode.Parse(value);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(file), Signed(save))).Message);
    }
}
