using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Maritime.Simulation;
using Xunit;

namespace Maritime.Tests;

public class SaveTests
{
    private static readonly Scenario Harbor = CampaignTests.Harbor();

    /// <summary>Kestrel at sea, one order waiting and one refusal logged.</summary>
    private static Campaign Busy()
    {
        var campaign = Campaign.Start(Harbor, 7);
        campaign.Submit(new("player", 1, new DispatchEscort(new("Kestrel"), new("Lantern Bay"))));
        campaign.AdvanceTo(new(100));
        campaign.Submit(new("rival", 1, new DispatchEscort(new("Kestrel"), new("Driftbank"))));
        campaign.AdvanceTo(new(101));
        campaign.Submit(new("player", 2, new DispatchEscort(new("Heron"), new("Lantern Bay"))));
        return campaign;
    }

    [Fact]
    public void Reloading_mid_voyage_matches_an_uninterrupted_run()
    {
        var plain = Busy();
        var reloaded = Campaign.Load(Harbor, plain.Save());
        Assert.Equal(plain.Checksum(), reloaded.Checksum());
        Assert.Equal(plain.View().Escorts, reloaded.View().Escorts);
        Assert.Equal(plain.View().Pending, reloaded.View().Pending);
        Assert.Equal(plain.View().Log, reloaded.View().Log);
        plain.AdvanceTo(new(2000));
        reloaded.AdvanceTo(new(2000));
        Assert.Equal(plain.Checksum(), reloaded.Checksum());
        Assert.Equal(2, reloaded.View().Log.OfType<EscortArrived>().Count());
    }

    [Fact]
    public void A_reload_still_recognises_an_order_already_given()
    {
        var reloaded = Campaign.Load(Harbor, Busy().Save());
        Assert.Equal(OrderCodes.Duplicate, reloaded.Submit(
            new("player", 2, new DispatchEscort(new("Heron"), new("Lantern Bay")))).Rejection);
    }

    [Fact]
    public void Reloading_every_few_minutes_changes_nothing()
    {
        var random = new Random(5);
        for (var trial = 0; trial < 40; trial++)
        {
            Campaign plain = Campaign.Start(Harbor, 7), reloaded = Campaign.Start(Harbor, 7);
            for (var number = 1; number <= 15; number++)
            {
                var order = new Order("player", number, new DispatchEscort(new(random.Next(2) == 0 ? "Kestrel" : "Heron"),
                    new(random.Next(2) == 0 ? "Lantern Bay" : "Driftbank")));
                plain.Submit(order);
                reloaded.Submit(order);
                reloaded = Campaign.Load(Harbor, reloaded.Save());
                var target = plain.Now.Plus(random.Next(0, 300));
                plain.AdvanceTo(target);
                reloaded.AdvanceTo(target);
            }
            Assert.Equal(plain.Checksum(), reloaded.Checksum());
        }
    }

    [Theory]
    [InlineData("", SaveCodes.Unreadable)]
    [InlineData("not json", SaveCodes.Unreadable)]
    [InlineData("[]", SaveCodes.Unreadable)]
    [InlineData("{}", SaveCodes.Unreadable)]
    [InlineData("""{"format":"1"}""", SaveCodes.Unreadable)]
    [InlineData("""{"format":5}""", SaveCodes.Unreadable)]
    [InlineData("""{"format":6,"anything":true}""", SaveCodes.Format)]
    [InlineData("""{"format":5,"rules":5}""", SaveCodes.Rules)]
    [InlineData("""{"format":5,"rules":6,"checksum":"","state":{}}""", SaveCodes.Corrupt)]
    [InlineData("""{"format":5,"rules":6,"checksum":5,"state":{}}""", SaveCodes.Unreadable)]
    public void A_file_that_is_not_a_usable_save_is_refused(string text, string code) =>
        Assert.Equal(code, Refusal(Encoding.UTF8.GetBytes(text)));

    [Fact]
    public void Every_truncation_is_refused()
    {
        var save = Busy().Save();
        for (var length = 0; length < save.Length; length++)
            Assert.Equal(SaveCodes.Unreadable, Refusal(save[..length]));
    }

    [Fact]
    public void Every_changed_digit_in_the_state_is_noticed()
    {
        var save = Busy().Save();
        var start = Encoding.UTF8.GetString(save).IndexOf("\"state\"", StringComparison.Ordinal);
        var digits = Enumerable.Range(start, save.Length - start).Where(i => save[i] is >= (byte)'1' and <= (byte)'8').ToList();
        Assert.NotEmpty(digits);
        foreach (var index in digits)
        {
            var damaged = save.ToArray();
            damaged[index]++;
            Assert.Equal(SaveCodes.Corrupt, Refusal(damaged));
        }
    }

    [Fact]
    public void A_save_from_another_scenario_is_refused()
    {
        var other = Harbor with { Escorts = [new("Kestrel", "Driftbank", 21), new("Heron", "Driftbank", 17)] };
        Assert.Equal(SaveCodes.Scenario, Assert.Throws<InvalidDataException>(() => Campaign.Load(other, Busy().Save())).Message);
    }

    public static TheoryData<string, Action<JsonNode>> Contradictions => new()
    {
        { "clock before the start", s => s["now"] = -1 },
        { "clock past an arrival", s => s["now"] = 5000 },
        { "arrival missing", s => s["pending"]!.AsArray().RemoveAt(1) },
        { "arrival at the wrong time", s => s["pending"]![1]!["time"] = 362 },
        { "arrival in another phase", s => s["pending"]![1]!["phase"] = 20 },
        { "unknown phase", s => s["pending"]![1]!["phase"] = 9 },
        { "sequence not yet issued", s => s["pending"]![1]!["sequence"] = 99 },
        { "waiting order from a stranger", s => s["pending"]![0]!["source"] = "stranger" },
        { "escort missing", s => s["escorts"]!.AsArray().RemoveAt(0) },
        { "escort in two places", s => s["escorts"]![1]!["station"] = "Driftbank" },
        { "escort nowhere", s => s["escorts"]![0]!.AsObject().Remove("station") },
        { "unknown station", s => s["escorts"]![0]!["station"] = "Nowhere" },
        { "voyage too fast", s => s["escorts"]![1]!["voyage"]!["departed"] = 2 },
        { "escorts out of order", s => s["escorts"] = new JsonArray([.. s["escorts"]!.AsArray().Reverse().Select(e => e!.DeepClone())]) },
        { "null escort", s => s["escorts"]![0] = null },
        { "null list", s => s["log"] = null },
        { "extra field", s => s["bonus"] = 1 },
        { "log from the future", s => s["log"]![0]!["time"] = 999 },
        { "sequence used twice", s => s["pending"]![1]!["sequence"] = 4 },
        { "counter about to overflow", s => s["lastSequence"] = long.MaxValue },
        { "order number about to overflow", s => s["lastOrders"]![1]!["number"] = long.MaxValue },
        { "order number zero", s => s["lastOrders"]![1]!["number"] = 0 },
        { "waiting order not yet numbered", s => s["waiting"]![0]!["number"] = 3 },
        { "waiting order unlike the last order", s => s["waiting"]![0]!["destination"] = "Spindle" },
        { "orders waiting without a time to act", s => s["pending"]!.AsArray().RemoveAt(0) },
        { "a time to act without orders", s => s.AsObject().Remove("waiting") },
        { "waiting order from an unknown issuer", s => s["waiting"]![0]!["issuer"] = "stranger" },
        { "instruction in a world without offices", s => (s["waiting"]![0]!["instruction"], s["lastOrders"]![0]!["instruction"]) = (true, true) },
        { "command of another world", s =>
            {
                foreach (var order in new[] { s["waiting"]![0]!.AsObject(), s["lastOrders"]![0]!.AsObject() })
                {
                    order.Remove("escort");
                    order.Remove("destination");
                    order["fleet"] = "fl-a";
                    order["priority"] = 1;
                }
            }
        },
        { "null waiting order", s => s["waiting"]![0] = null },
        { "waiting order due later", s => s["pending"]![0]!["time"] = 150 },
        { "voyage before the start", s =>
            {
                s["escorts"]![1]!["voyage"]!["departed"] = -1;
                s["escorts"]![1]!["voyage"]!["arrives"] = 359;
                s["pending"]![1]!["time"] = 359;
            }
        },
        { "log out of order", s => s["log"] = new JsonArray([.. s["log"]!.AsArray().Reverse().Select(e => e!.DeepClone())]) },
        { "issuer listed twice", s => s["lastOrders"]!.AsArray().Add(s["lastOrders"]![0]!.DeepClone()) }
    };

    [Theory]
    [MemberData(nameof(Contradictions), DisableDiscoveryEnumeration = true)]
    public void A_state_that_contradicts_itself_is_refused_even_with_a_valid_checksum(string label, Action<JsonNode> edit)
    {
        Assert.True(SaveCodes.Invalid == Refusal(Edited(Busy().Save(), edit)), label);
    }

    /// <summary>A changed save whose checksum is correct.</summary>
    internal static byte[] Edited(byte[] original, Action<JsonNode> edit)
    {
        var save = JsonNode.Parse(original)!;
        edit(save["state"]!);
        save["checksum"] = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(save["state"]!.ToJsonString())));
        return Encoding.UTF8.GetBytes(save.ToJsonString());
    }

    [Fact]
    public void The_edit_used_by_the_contradiction_tests_is_itself_harmless()
    {
        var save = JsonNode.Parse(Busy().Save())!;
        Assert.Null(Refusal(Encoding.UTF8.GetBytes(save.ToJsonString())));
    }

    [Fact]
    public void A_stored_save_still_resumes_to_the_pinned_result()
    {
        using var sample = File.OpenRead(Repo.PathTo("samples/harbor.json"));
        var campaign = Campaign.Load(new JsonScenarioSource().Load(sample),
            File.ReadAllBytes(Repo.PathTo("tests/fixtures/voyage-100.json")));
        campaign.AdvanceTo(new(500));
        Assert.Equal("70b98b6c849da9040826a116005da22b6c1d2a3c0b880a39b447024841e3346c", campaign.Checksum());
    }

    [Fact]
    public void Random_streams_continue_where_they_stopped()
    {
        var state = Busy().State;
        state = state with { Random = state.Random.Draw("dice", 6).Next.Draw("dice", 6).Next.Draw("weather", 6).Next };
        var fingerprint = StateCodec.Fingerprint(Harbor);
        var restored = StateCodec.Read(StateCodec.Write(StateCodec.Encode(fingerprint, state)), Harbor, fingerprint, new(Harbor));
        for (var i = 0; i < 20; i++)
        {
            var (expected, actual) = (state.Random.Draw("dice", 1000), restored.Random.Draw("dice", 1000));
            Assert.Equal(expected.Value, actual.Value);
            (state, restored) = (state with { Random = expected.Next }, restored with { Random = actual.Next });
        }
    }

    [Fact]
    public void An_order_that_could_not_be_saved_faithfully_is_refused()
    {
        // Not inline data: attributes are stored as UTF-8, which would repair the text first.
        (string?, string?)[] cases = [("K\ud800", "Driftbank"), ("Kestrel", "\udc00"), (null, "Driftbank"), ("Kestrel", null)];
        foreach (var (escort, station) in cases)
        {
            var campaign = Campaign.Start(Harbor, 7);
            Assert.Equal(OrderCodes.Text, campaign.Submit(new("player", 1, new DispatchEscort(new(escort!), new(station!)))).Rejection);
            Assert.Null(Refusal(campaign.Save()));
        }
    }

    [Fact]
    public void A_scenario_with_malformed_names_is_refused()
    {
        var harbor = Harbor;
        foreach (var name in new[] { "Dock\ud800", "Dock\nTwo", "Dock\u2028Two", "Dock\u2029Two", "Dock\tTwo", " Dock" })
        {
            var broken = harbor with { Stations = [.. harbor.Stations, name] };
            Assert.Equal("STATION_ID", Assert.Throws<InvalidDataException>(() => ScenarioCheck.Inspect(broken)).Message);
            var renamed = ComparisonTests.Sample().Details!;
            renamed = renamed with { Names = new Dictionary<string, string>(renamed.Names) { ["sh-a1"] = name } };
            Assert.Equal("NAME", Assert.Throws<InvalidDataException>(() => ScenarioCheck.Inspect(Scenario.From(renamed))).Message);
        }
    }

    [Fact]
    public void Unusual_but_valid_text_survives_a_save()
    {
        var campaign = Campaign.Start(Harbor, 7);
        Assert.True(campaign.Submit(new("\ufffd 海 🚢", 1, new DispatchEscort(new("K\ufffd"), new("Driftbank")))).IsQueued);
        campaign.AdvanceTo(new(5));
        Assert.Equal(campaign.View().Log, Campaign.Load(Harbor, campaign.Save()).View().Log);
    }

    [Fact]
    public void A_replay_that_reloads_goes_on_with_what_the_store_returns()
    {
        var replay = new Replay(Campaign.Start(CampaignTests.Harbor(), 7), new(7, [], 10));
        replay.StepTo(5);
        var before = replay.Campaign;
        // The same campaign in other bytes. Only reading them back can return these.
        var store = new DeskStore();
        Assert.Equal(before.Save(), replay.Reload(CampaignTests.Harbor(), store, "slot"));
        Assert.NotSame(before, replay.Campaign);
        Assert.Equal(before.Save(), store.Slots["slot"]);
        Assert.Throws<InvalidOperationException>(() => replay.Reload(CampaignTests.Harbor(), new OldStore(Campaign.Start(CampaignTests.Harbor(), 7).Save()), "slot"));
    }

    private sealed class OldStore(byte[] save) : ICampaignStore
    {
        public void Write(string slot, ReadOnlySpan<byte> save) { }
        public byte[] Read(string slot, bool previous = false) => save;
    }

    [Fact]
    public void A_replay_continues_only_with_the_same_campaign()
    {
        var replay = new Replay(Campaign.Start(Harbor, 7), new(7, [], 10));
        Assert.Throws<InvalidOperationException>(() => replay.ContinueWith(Campaign.Start(Harbor, 8)));
    }

    private static string? Refusal(byte[] save)
    {
        var before = save.ToArray();
        var error = Record.Exception(() => Campaign.Load(Harbor, save));
        Assert.Equal(before, save);
        return error is null ? null : Assert.IsType<InvalidDataException>(error).Message;
    }
}
