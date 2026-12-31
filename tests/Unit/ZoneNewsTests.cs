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
        Assert.NotNull(beaten.State.Society.Commitments["me-1"].Cause);
        Assert.NotEqual(Asks(At(alone, 4000)), Asks(At(beaten, 4000)));
        Assert.Null(beaten.State.Society.Commitments["me-1"].Cause);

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
        // The recall brings her home in time for a meeting that she would have missed.
        var file = Meeting(World(1440, false), "st-a1", 7000, "ch-a0", "ch-a1");
        string Asks(Campaign campaign) => Expected(campaign, new SetFuelReserve(A, 5), "po-a1", Leader);
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 400ul);
            var campaign = At(Meet(file, seed), Over);
            // A second enemy comes, so that the side that is left does not go home by itself.
            At(Give(campaign, "po-be", new StayAt(new("fl-e"), P, P, 5), Host), Over + 60);
            if (!campaign.State.Battles!.Running.IsEmpty || !campaign.State.Fleet.Sunk.Contains(ZoneTests.Escort)
                || campaign.State.Fleet.Escorts.GetValueOrDefault(Cruiser)?.Voyage is not { } voyage || voyage.Stay!.Leaves <= campaign.Now) continue;
            var byLeader = Campaign.Load(Scenario.From(file), campaign.Save());
            var expected = Asks(campaign);
            Assert.Contains("me-1", expected);
            At(Give(campaign, East, new RecallFleet(Ours, P)), Over + 61);
            Assert.Equal(expected, Asks(campaign));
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

    /// <summary>
    /// East's fleet fights in its own port's waters and goes to others, or its other ship stayed in others all the time. The recall from there tells
    /// that something happened too, so it is news, and until then the leader counts on the stay.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void A_recall_from_other_waters_is_news_after_an_unheard_battle(bool isOther)
    {
        var file = Moved(InZone(World(1440, false), "st-a1", Zone), "ch-a0", "st-a2");
        var two = new StationId("st-a2");
        file = file with { Escorts = [.. file.Escorts.Select(x => x with { Class = x.Id == Lone.Value ? "cruiser" : "escort" })] };
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 400ul);
            var campaign = At(Start(file, seed), 99);
            if (isOther)
            {
                // She goes to the other port, and her stay from there is on the leader's order.
                Give(campaign, East, new DispatchEscort(Cruiser, two), Leader);
                while (campaign.State.Fleet.Escorts[Cruiser].Station != two) At(campaign, campaign.Now.Minutes + 1);
                Give(campaign, East, new StayAt(Ours, two, Q, 9), Leader);
            }
            At(campaign, campaign.Now.Minutes + 1);
            Give(campaign, West, InPort(9));
            var start = Math.Max(2999, campaign.Now.Minutes + 5);
            At(Give(At(campaign, start), East, new StayAt(Ours, A, A, 5)), start + 47);
            var ships = campaign.State.Fleet.Escorts;
            if (!campaign.State.Fleet.Sunk.Contains(ZoneTests.Escort) || !ships.ContainsKey(Cruiser) || !isOther && ships[Cruiser].Station != A) continue;
            if (!isOther) At(Give(campaign, East, new StayAt(Ours, A, two, 3)), start + 60);
            var expected = Asks();
            var waters = isOther ? Q : two;
            At(Give(campaign, East, new RecallFleet(Ours, waters)), campaign.Now.Minutes + 1);
            Assert.Single(Told(campaign, East, EventKind.Recalled));
            Assert.Empty(Told(campaign, Leader, EventKind.Recalled));
            Assert.Equal(expected, Asks());
            SaysTheSame(campaign, file);
            At(campaign, campaign.Now.Minutes + 1440);
            Assert.Single(Told(campaign, Leader, EventKind.Recalled));
            Assert.Equal(OrderCodes.NotStaying, Asked(campaign, new RecallFleet(Ours, waters), East, Leader));
            return;

            string Asks() => string.Join('\n', new[] { A, two, Q }.Select(x => Asked(campaign, new RecallFleet(Ours, x), East, Leader) ?? "possible"));
        }
    }

    /// <summary>
    /// Both officers of a fleet are in port early, after a battle that is still news. The leader appoints them back and forth, and the check of
    /// the next appointment says what it says in a world where they are still out.
    /// </summary>
    [Theory]
    [InlineData("ch-a2 po-af", "ch-a1 po-af")]
    [InlineData("ch-a2 po-af", "ch-a1 po-af", "ch-a1 po-a2")]
    [InlineData("ch-a2 po-af", "ch-a2 po-a1", "ch-a1 po-a1", "ch-a1 po-af")]
    public void Several_appointments_do_not_tell_that_a_ship_docked(params string[] given)
    {
        var file = Moved(InZone(World(1440, false), "st-a1", Zone), "ch-a0", "st-a2");
        file = file with { Escorts = [.. file.Escorts.Select(x => x with { Class = x.Id == Lone.Value ? "cruiser" : "escort" })] };
        var alone = Play(1, false);
        for (var seed = 1ul; ; seed++)
        {
            Assert.InRange(seed, 1ul, 400ul);
            var met = Play(seed, true);
            if (!new[] { Cruiser, ZoneTests.Escort }.All(x => met.State.Fleet.Escorts.GetValueOrDefault(x)?.Station == A)) continue;
            var taken = met.State.Events.All.Count(x => x.Kind == EventKind.TookPost);
            foreach (var step in given)
            {
                foreach (var campaign in new[] { alone, met }) At(Give(campaign, Leader, Appoint(step)), campaign.Now.Minutes + 10);
                Assert.Equal(Asks(alone), Asks(met));
                SaysTheSame(met, file);
            }
            Assert.True(met.State.Events.All.Count(x => x.Kind == EventKind.TookPost) > taken);
            return;
        }

        static AppointOfficer Appoint(string text) => new(text.Split(' ')[0], text.Split(' ')[1]);
        static string Asks(Campaign campaign) => string.Join('\n', new[] { "ch-a1", "ch-a2" }.SelectMany(officer => new[] { East, "po-a1", "po-a2" }
            .Select(post => $"{officer} {post} {Asked(campaign, new AppointOfficer(officer, post), Leader)}")));

        Campaign Play(ulong seed, bool isMet)
        {
            var campaign = At(Start(file, seed), 99);
            if (isMet) Give(campaign, West, InPort(9));
            return At(Give(At(campaign, 2999), East, new StayAt(Ours, A, A, 5), Leader), 3056);
        }
    }

    /// <summary>She waits for a post for longer than the days that are kept, and takes it when she docks. Until the news of that she is still appointed to it.</summary>
    [Fact]
    public void An_appointment_whose_day_was_cut_counts_until_the_news_that_she_took_the_post()
    {
        var file = Moved(World(1440, false), "ch-a0", "st-a2") with { HistoryDays = 1 };
        var campaign = At(Give(At(Start(file, 1), 99), East, new StayAt(Ours, A, A, 4), Leader), 200);
        At(Give(campaign, Leader, new AppointOfficer("ch-a1", "po-a1")), 201);
        var appointment = campaign.State.Posts.Appointed["po-a1"].Event;
        while (!campaign.State.Events.All.Any(x => x.Kind == EventKind.TookPost)) At(campaign, campaign.Now.Minutes + 1);
        var taken = campaign.Now.Minutes;
        // Once she has the post nothing refers to the appointment, and its day is gone.
        At(campaign, taken + 10);
        Assert.Null(campaign.State.Events.Find(appointment));
        Assert.Equal("ch-a1", campaign.State.Posts.Holders["po-a1"]);
        Assert.Equal(OrderCodes.AlreadyAppointed, Asked(campaign, new AppointOfficer("ch-a1", "po-a1"), Leader));
        Assert.Empty(Told(campaign, Leader, EventKind.TookPost));
        Assert.Single(Told(At(campaign, taken + 1440), Leader, EventKind.TookPost));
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

    /// <summary>
    /// She sails on day 4, fights on day 6 and sails again. Day 4 is cut at the end of day 6. The first sailing is held, also if the
    /// leader ordered the second one and has read of it.
    /// </summary>
    [Theory]
    [InlineData(1440, false)]
    [InlineData(360, true)]
    public void The_sailing_of_a_day_that_is_cut_is_held_until_the_news_of_a_battle(int delay, bool isByLeader)
    {
        var file = Moved(World(delay, false), "ch-b0", "st-b2") with { HistoryDays = 2 };
        const long Meets = (5 * Day) + 1200;
        var campaign = First(Play, false, Lone);
        var sailing = campaign.State.Passages.Ships[Lone.Value].Departure;
        Give(campaign, West, new StayAt(Theirs, P, Q, 3), isByLeader ? Host : null);
        for (var minute = campaign.Now.Minutes + 1; minute < Meets + 45 + delay; minute += 97)
        {
            At(campaign, minute);
            if (!isByLeader) Assert.Null(Asked(campaign, new RecallFleet(Theirs, P), West, Host));
            SaysTheSame(campaign, file);
        }
        // Its day is gone and it is held.
        Assert.NotEqual(sailing, campaign.State.Passages.Ships[Lone.Value].Departure);
        Assert.DoesNotContain(campaign.State.Events.Kept, x => x.Id == sailing);
        Assert.NotNull(campaign.State.Events.Find(sailing));

        Campaign Play(ulong seed)
        {
            var campaign = At(Start(file, seed), (3 * Day) + 200);
            At(Give(campaign, West, InPort(9)), Meets - 2401);
            return At(Give(campaign, East, new StayAt(Ours, A, P, 5)), Meets + 46);
        }
    }

    /// <summary>By her orders she is home in time for a meeting, and she is sunk before. Nobody is to blame, and the leader reads only that she did not come.</summary>
    [Fact]
    public void Nobody_is_blamed_for_the_meeting_of_an_officer_who_was_sunk_on_her_last_day()
    {
        var file = Meeting(World(1440, false), "st-b1", 2900, "ch-b0", "ch-b1");
        var campaign = First(seed => At(Give(At(Give(At(Start(file, seed), 99), West, InPort(1)), 299), East, new StayAt(Ours, A, P, 5)), Over), true, Lone);
        var due = campaign.State.Society.Commitments["me-1"].Due.Minutes;
        Assert.InRange(due, 2880, Over + 1439);
        var meeting = At(campaign, due).State.Society.Commitments["me-1"];
        Assert.Equal((Outcome.Missed, false), (meeting.Outcome, meeting.IsMakersFault));
        Assert.Equal(Reasons.NotArrived, Assert.Single(Told(campaign, "ch-b0", EventKind.CommitmentJudged)).Reason);
        SaysTheSame(campaign, file);
    }

    /// <summary>A report on its way, or one that was read, is changed in the save, with the checksum that belongs to it.</summary>
    [Theory]
    [InlineData(EventKind.ShipSunk, null, "kind", "SHIP_REPORTED")]
    [InlineData(EventKind.ShipSunk, null, "cause", null)]
    [InlineData(EventKind.ShipSunk, null, "cause", "2")]
    [InlineData(EventKind.ShipReported, null, "cause", null)]
    [InlineData(EventKind.ShipReported, "facts", "ship", null)]
    [InlineData(EventKind.ShipReported, "facts", "ship", "\"sh-x\"")]
    [InlineData(EventKind.ShipReported, "facts", "ship", "\"sh-x\"", 1500)]
    [InlineData(EventKind.ShipReported, "facts", "battle", null)]
    [InlineData(EventKind.BattleBegan, "facts", "battle", null)]
    [InlineData(EventKind.BattleEnded, "facts", "battle", null)]
    public void A_changed_report_of_a_battle_is_refused(EventKind kind, string? part, string field, string? value, int later = 5)
    {
        var file = World(1440, false);
        var campaign = First(seed => At(Meet(file, seed), Over + later), true, Lone);
        var save = JsonNode.Parse(campaign.Save())!;
        var item = save["state"]!["events"]!.AsArray().First(x => (int)x!["kind"]! == (int)kind)!;
        var place = (part is null ? item : item[part]!).AsObject();
        Assert.True(place.ContainsKey(field));
        if (value is null) place.Remove(field);
        else place[field] = field == "kind" ? (int)EventKind.ShipReported : JsonNode.Parse(value);
        Assert.Equal(SaveCodes.Invalid, Assert.Throws<InvalidDataException>(() => Campaign.Load(Scenario.From(file), Signed(save))).Message);
    }
}
