using System.Collections;
using System.Reflection;
using System.Text;
using System.Text.Json;
using Maritime.Desk;
using Maritime.Simulation;
using Maritime.Simulation.Kernel;
using Xunit;

namespace Maritime.Tests;

/// <summary>
/// Saves stored on 2026-12-26 under rules 7 and format 6. They must keep loading. If a change makes that impossible, raise the
/// number of the rules or the format, say so in the pull request, and store new ones beside a decision about the old.
/// </summary>
public class StoredSaveTests
{
    private const string Fleet = "po-af", Other = "po-ad", Leader = "leader:gov-a";
    private static readonly Scenario World = Scenario.From(VoyageTests.TwoFleets());
    /// <summary>The same, but news take six hours.</summary>
    private static readonly Scenario Slow = Scenario.From(VoyageTests.TwoFleets() with { NewsDelay = 360 });
    /// <summary>The same, and only one day is kept before today.</summary>
    private static readonly Scenario Brief = Scenario.From(VoyageTests.TwoFleets() with { NewsDelay = 360, HistoryDays = 1 });
    /// <summary>With an economy, and news that take six hours.</summary>
    private static readonly Scenario Supplied = Scenario.From(SupplyTests.World(360));
    /// <summary>With steel in the yard and a project.</summary>
    private static readonly Scenario Building = Scenario.From(YardTests.Building(SupplyTests.World(360)));
    /// <summary>With merchant ships.</summary>
    private static readonly Scenario Trading = Scenario.From(CargoTests.Shipping(SupplyTests.World(360)));
    /// <summary>With shipments that stand from the start.</summary>
    private static readonly Scenario Shipping = Scenario.From(ShipmentTests.World);
    /// <summary>With shipments that cannot sail.</summary>
    private static readonly Scenario Waiting = Scenario.From(ShipmentTests.Held);
    private static readonly Scenario Partly = Scenario.From(ShipmentTests.PartlyWorld());
    /// <summary>With hulls that become ships.</summary>
    private static readonly Scenario Launching = Scenario.From(NewShipTests.World());
    private static readonly Scenario Moving = Scenario.From(MoveTests.World());
    /// <summary>With an agreement from the start.</summary>
    private static readonly Scenario Visiting = Scenario.From(AccessTests.World(360, new Agreement("gov-b", "gov-a")));
    /// <summary>With waters to stay in.</summary>
    private static readonly Scenario Staying = Scenario.From(StayTests.Saved());
    /// <summary>With orders by date, one of which was carried out.</summary>
    private static readonly Scenario Dated = Scenario.From(DatedOrderTests.Saved());
    /// <summary>With a war that begins on day 3.</summary>
    private static readonly Scenario Fighting = Scenario.From(WarTests.Saved());
    /// <summary>With figures for battles.</summary>
    private static readonly Scenario Meeting = Scenario.From(ZoneTests.Saved());
    /// <summary>Its ports keep fuel for their own fleets. That is never saved.</summary>
    private static readonly Scenario Marked = Scenario.From(AccessTests.Keeping(AccessTests.World(), 100, null));

    private static Scenario WorldOf(string name) => name switch { "marked" => Marked, "save-unsent" => Waiting, "save-short" => Partly, "save-access" => Visiting, "save-dated" => Dated, "save-war" => Fighting, "save-battle" => Meeting, "save-stays" => Staying, "save-supply" or "save-reserve" => Supplied, "save-yard" => Building, "save-cargo" => Trading, "save-shipments" => Shipping, "save-moves" => Moving, "save-ships" => Launching, "save-news" => Slow, "save-cut" => Brief, _ => World };

    private static byte[] Stored(string name) => File.ReadAllBytes(Repo.PathTo($"tests/fixtures/{name}.json"));

    /// <summary>One play, stored at four moments with orders of several kinds still waiting, and three short ones.</summary>
    private static IEnumerable<(string Name, Campaign Campaign)> Play()
    {
        var campaign = Campaign.Start(World, 7);
        Give(campaign, "po-a1", new SetFuelReserve(new("st-a1"), 188));
        Give(campaign, Fleet, new DispatchEscort(new("sh-a2"), new("st-a2")));
        Give(campaign, Other, new DispatchEscort(new("sh-a3"), new("st-a2")));
        campaign.AdvanceTo(new(14398));
        Give(campaign, "po-a1", new SetFuelReserve(new("st-a1"), 10));
        campaign.AdvanceTo(new(14399));
        Give(campaign, Fleet, new SailConvoy(new("cv-1"), [new("sh-a1"), new("sh-a2")]), Leader);
        Give(campaign, Fleet, new SailConvoy(new("cv-1"), [new("sh-a1")]), Leader);
        campaign.AdvanceTo(new(14998));
        Give(campaign, Other, new DispatchEscort(new("sh-a5"), new("st-a2")), asked: Leader);
        campaign.AdvanceTo(new(14999));
        Assert.Null(campaign.Disrupt("di-1").Rejection);
        // The convoy and a single ship are at sea, and the interruption, the meeting and the promise are to come.
        yield return ("save-sailed", campaign);
        campaign.AdvanceTo(new(15999));
        Give(campaign, Leader, new AppointOfficer("ch-a1", "po-a2"));
        Give(campaign, Leader, new SetFleetPriority(new("fl-d"), 2));
        Give(campaign, Leader, new SetFleetDelegation(new("fl-d"), true));
        campaign.AdvanceTo(new(16000));
        Give(campaign, Leader, new SetFleetPriority(new("fl-a"), -1));
        Give(campaign, Leader, new AppointOfficer("ch-a4", "po-ad"));
        Give(campaign, "po-a1", new SetFuelReserve(new("st-a1"), 20));
        // The convoy is late, the meeting and the promise have failed, and an officer waits for a post.
        yield return ("save-late", campaign);
        campaign.AdvanceTo(new(16001));
        // The officer who waits is overtaken.
        Give(campaign, Leader, new AppointOfficer("ch-a3", "po-a2"));
        campaign.AdvanceTo(new(17000));
        Give(campaign, "ch-a0", new AnswerLetter("letter:me-1", LetterAnswer.Promise));
        yield return ("save-letter", campaign);
        campaign.AdvanceTo(new(17100));
        yield return ("save-answered", campaign);

        // Another play: an interruption with nothing to interrupt, and the officer stays at home.
        campaign = Campaign.Start(World, 7);
        Assert.Null(campaign.Disrupt("di-1").Rejection);
        campaign.AdvanceTo(new(14399));
        Give(campaign, Fleet, new SailConvoy(new("cv-1"), [new("sh-a2")]), Leader);
        campaign.AdvanceTo(new(16559));
        Give(campaign, "ch-a0", new AnswerLetter("letter:me-1", LetterAnswer.Promise));
        campaign.AdvanceTo(new(16600));
        // The meeting is kept, the promise half kept, and the officer has a place in the next convoy.
        yield return ("save-home", campaign);

        // Two more ends of the first play: a letter that is explained by a computer player, and one that nobody answers.
        foreach (var isAnswered in new[] { true, false })
        {
            campaign = Campaign.Start(World, 7);
            campaign.AdvanceTo(new(14399));
            Give(campaign, Fleet, new SailConvoy(new("cv-1"), [new("sh-a1"), new("sh-a2")]), Leader, by: Decider.Ai);
            campaign.AdvanceTo(new(17000));
            if (isAnswered) Give(campaign, "ch-a0", new AnswerLetter("letter:me-1", LetterAnswer.Explain), by: Decider.Ai);
            campaign.AdvanceTo(new(20000));
            yield return (isAnswered ? "save-explained" : "save-silent", campaign);
        }

        // One order by date was carried out, and one waits.
        campaign = Campaign.Start(Dated, 7);
        campaign.AdvanceTo(new(3000));
        yield return ("save-dated", campaign);

        // Where news take time: some have arrived, and others are on the way.
        campaign = Campaign.Start(Slow, 7);
        campaign.AdvanceTo(new(14399));
        Give(campaign, Fleet, new SailConvoy(new("cv-1"), [new("sh-a1"), new("sh-a2")]), Leader);
        campaign.AdvanceTo(new(14999));
        Assert.Null(campaign.Disrupt("di-1").Rejection);
        campaign.AdvanceTo(new(15900));
        yield return ("save-news", campaign);
        yield return ("save-cut", Cut());

        // Days have closed: works that waited and wait again, a port without supplies, and news of the last close on the way.
        campaign = Campaign.Start(Supplied, 7);
        campaign.AdvanceTo(new(7100));
        Give(campaign, Fleet, new DispatchEscort(new("sh-a4"), new("st-a1")));
        campaign.AdvanceTo(new(7300));
        yield return ("save-supply", campaign);

        // A station keeps back more, and the leader has not heard of it.
        campaign = Campaign.Start(Supplied, 7);
        campaign.AdvanceTo(new(1500));
        Give(campaign, "po-a2", new SetFuelReserve(new("st-a2"), 77));
        campaign.AdvanceTo(new(1600));
        yield return ("save-reserve", campaign);

        // The project has ended and a hull was finished. A second one is being built, a third was refused, and orders wait.
        campaign = Campaign.Start(Building, 7);
        Give(campaign, "po-a1", new LayDownHull(new("st-a1"), "escort", new("fl-a")));
        Give(campaign, Leader, new BeginProject(new("st-a2")));
        campaign.AdvanceTo(new(8700));
        Give(campaign, "po-a1", new LayDownHull(new("st-a1"), "escort", new("fl-d")), Leader);
        campaign.AdvanceTo(new(10200));
        Give(campaign, "po-a1", new LayDownHull(new("st-a1"), "escort", new("fl-a")));
        campaign.AdvanceTo(new(10201));
        Give(campaign, "po-a1", new SetReserve(new("st-a1"), "plate", 44));
        yield return ("save-yard", campaign);

        // One cargo has landed, one is at sea since yesterday and one since today, and an order for another waits.
        campaign = CargoTests.Busy(Trading);
        Give(campaign, "po-a2", new SendCargo(new("st-a2"), new("st-a1"), CargoTests.Of(("supplies", 2))));
        yield return ("save-cargo", campaign);

        // Two shipments sail each day. One has ended and another was raised, of which nobody has heard, and an order for a third waits.
        yield return ("save-shipments", ShipmentTests.Busy());

        // Some shipments sent nothing after either of the last two days, and the leader has not heard of the second.
        yield return ("save-unsent", ShipmentTests.Waiting());

        // A shipment sent a part of what was set.
        var part = ShipmentTests.Partly();
        part.AdvanceTo(new(SimTime.MinutesPerDay + 10));
        yield return ("save-short", part);

        // A fleet is under way over two routes, and the order for its other ships waits.
        yield return ("save-moves", MoveTests.Busy());

        // One new ship is under way, one lies in port with an order that waits, and the yard builds a third.
        yield return ("save-ships", NewShipTests.Busy());

        // One ship is on her way home from a port abroad and one lies there. Its leader has ended the agreement, and an order for another waits.
        yield return ("save-access", AccessTests.Busy());

        // Some ships were called back from the waters of a port, others are on their way to some, and orders to stay and to come back wait.
        yield return ("save-stays", StayTests.Busy());

        // A war has begun. One ship lay in the port of a friend who is an enemy now, and left it at once. Another is still on her way there, and a shipment waits.
        yield return ("save-war", WarTests.Busy());

        // A battle has ended, in which an officer was lost with her ship, and another lasts.
        yield return ("save-battle", ZoneTests.Busy());
    }

    /// <summary>Days were cut: a refused order, a convoy's order and its delay among them.</summary>
    private static Campaign Cut()
    {
        var campaign = Campaign.Start(Brief, 7);
        campaign.AdvanceTo(new(14399));
        Give(campaign, Fleet, new SailConvoy(new("cv-1"), [new("sh-a1"), new("sh-a2")]), asked: Leader);
        campaign.AdvanceTo(new(14400));
        Give(campaign, Fleet, new DispatchEscort(new("sh-a1"), new("st-a2")), Leader);
        campaign.AdvanceTo(new(14999));
        Assert.Null(campaign.Disrupt("di-1").Rejection);
        campaign.AdvanceTo(new(17000));
        Give(campaign, Other, new DispatchEscort(new("sh-a3"), new("st-a2")));
        campaign.AdvanceTo(new(20000));
        return campaign;
    }

    private static void Give(Campaign campaign, string office, Command command, string? instructed = null, string? asked = null, Decider by = Decider.Player) =>
        Assert.Null(campaign.Submit(new(office, campaign.NextNumber(office), command) { InstructedBy = instructed, AskedLeader = asked, DecidedBy = by }).Rejection);

    [Theory]
    [InlineData("save-sailed", "9f9afba76005d5bab607bf98c520f945cb706c6a9df45446b43f531b277cfd5a")]
    [InlineData("save-late", "649ef337005079a0f34ab1bf3655fa7f4544c3afb90c3b4393953968d925fc40")]
    [InlineData("save-letter", "668751c051ecd36fdfc5d2c8bc7c2070ce873d53fe36000ad3e9bc15029a1dd6")]
    [InlineData("save-answered", "668751c051ecd36fdfc5d2c8bc7c2070ce873d53fe36000ad3e9bc15029a1dd6")]
    [InlineData("save-home", "1e6ddcec6de614dbf3f61255c523fdfae864d9e1757ca1caafcac199ab5ff2a2")]
    [InlineData("save-explained", "0b54d9d4a057694cc7291bad4749ace074b6823762df8e9271b531dc540eeb71")]
    [InlineData("save-silent", "eef18dd8baccdefaeb1b8358d407dfbc9982e27bf830875673f8179a39c9b562")]
    [InlineData("save-cut", "080f5524afd9e7943298964f10519dd770e1c997d0f9d348375d4d93f8532722")]
    [InlineData("save-supply", "ea06735dcbac939b8f34784dc6d687602c3c623004108fb55bb411297e030b2e")]
    [InlineData("save-reserve", "5dde6dfa86dd05ad0f65aa55d7af81191086d8cf485572fea18f127e79094627")]
    [InlineData("save-yard", "203541a7ca5839a900b1b5247ad9c801c25f59836934db80c03a029dd5ca2770")]
    [InlineData("save-cargo", "8d958ac11d7ab54184477249cfc722dbbd7c5e0e6abe3f71b710303d60f5671c")]
    [InlineData("save-shipments", "8fdc824bf8d6722fbddf64a13084e240115414f76f80f58f7029cade005b16e8")]
    [InlineData("save-unsent", "97fa57c64529f987e732c9858f4e9aa454b2a2a12f117979bb29bf36e26d0ef1")]
    [InlineData("save-short", "77851576e9464912b0621810706e66898a351f10e7f984a9bf8cf8a4ccca7398")]
    [InlineData("save-moves", "e1d0cd2a457149708537296360342b04e43db86e578fd393454d1be84d685922")]
    [InlineData("save-ships", "6ab7d4a30e0654ff3175e050a9868ad8939e92e178aa551d96b88f729f8ee8bc")]
    [InlineData("save-access", "e9714d0f8e4d9affa628bd8b56f0d2dd94c8c77f8296078b8b5f1ada6ca815a0")]
    [InlineData("save-stays", "c86f018fa63c56d73af7784c07dbe3538f55012765fc21b6da0f9886d82240fc")]
    [InlineData("save-dated", "8899d11128ff22a81443006110459eef6175d7296b04042d37c4039add3cf813")]
    [InlineData("save-war", "5caafe2c74d277b47f89d848f3cf4efb218ae126e10f2415dd1bf20566898d8d")]
    [InlineData("save-battle", "e4607e14afc0ddd41b9a74823e2b8fcd0bf90c9cc9043aeef81b6fec58ddf0ed")]
    [InlineData("save-news", "855f0426039c1a0a662dc3ae727b498a61a2e7c9a396bbb04e38ca033d268994")]
    public void A_stored_save_loads_unchanged_and_goes_on_as_before(string name, string end)
    {
        var campaign = Campaign.Load(WorldOf(name), Stored(name));
        Assert.Equal(Stored(name), campaign.Save());
        campaign.AdvanceTo(new(60000));
        Assert.Equal(end, campaign.Checksum());
    }

    /// <summary>Shows how they were made, and that the same play still gives the same bytes. STORE_SAVES names a folder to write new ones to.</summary>
    [Fact]
    public void The_stored_saves_are_what_the_simulation_writes()
    {
        foreach (var (name, campaign) in Play())
        {
            if (Environment.GetEnvironmentVariable("STORE_SAVES") is { } folder) File.WriteAllBytes(Path.Combine(folder, $"{name}.json"), campaign.Save());
            else Assert.Equal(Encoding.UTF8.GetString(Stored(name)), Encoding.UTF8.GetString(campaign.Save()));
        }
    }

    /// <summary>A record that is added later needs a stored example too.</summary>
    [Fact]
    public void Together_they_hold_every_field_that_a_save_can_hold()
    {
        HashSet<string> all = [], seen = [];
        List(typeof(SavedState));
        foreach (var (name, _) in Play())
            Walk(typeof(SavedState), JsonDocument.Parse(Stored(name)).RootElement.GetProperty("state"));
        Assert.Equal([], all.Except(seen).Order(StringComparer.Ordinal));

        static Type Inner(Type type)
        {
            type = Nullable.GetUnderlyingType(type) ?? type;
            if (type != typeof(string) && typeof(IEnumerable).IsAssignableFrom(type)) type = type.IsArray ? type.GetElementType()! : type.GetGenericArguments()[0];
            return type;
        }
        static bool IsRecord(Type type) => type.Namespace?.StartsWith("Maritime", StringComparison.Ordinal) == true && type is { IsEnum: false } && type != typeof(SimTime);
        void List(Type type)
        {
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance).Where(x => x.CanWrite))
                if (all.Add($"{type.Name}.{property.Name}") && IsRecord(Inner(property.PropertyType))) List(Inner(property.PropertyType));
        }
        void Walk(Type type, JsonElement value)
        {
            if (value.ValueKind == JsonValueKind.Array) foreach (var item in value.EnumerateArray()) Walk(type, item);
            if (value.ValueKind != JsonValueKind.Object) return;
            foreach (var property in type.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                if (value.TryGetProperty(JsonNamingPolicy.CamelCase.ConvertName(property.Name), out var item))
                {
                    seen.Add($"{type.Name}.{property.Name}");
                    if (IsRecord(Inner(property.PropertyType))) Walk(Inner(property.PropertyType), item);
                }
        }
    }

    /// <summary>
    /// Compares the state in memory with the state after loading, value by value and private ones too. A checksum cannot:
    /// it is made from the saved form, so it misses whatever that leaves out.
    /// </summary>
    [Fact]
    public void Loading_gives_back_every_value_in_memory()
    {
        // Never changes in play, so it comes from the scenario or the seed.
        string[] still = ["Convoys.Plans", "Fleet.Escorts[].key", "Fleet.Fleets", "Stores.Rules", "Stores.Stations[].key", "Random.Seed"];
        // Used only within a minute, so nothing of it is there between two.
        string[] passing = ["Schedule.Current", "Society.Deeds"];
        const string kind = " is ";
        // What a new value would hold if nothing ever set it.
        string[] unused = ["nothing", "empty", "0", "False"];
        var start = Values(Campaign.Start(World, 7).State);
        // No stored save holds a waiting order that the leader gave or was asked about.
        var waiting = Campaign.Start(World, 7);
        Give(waiting, Fleet, new DispatchEscort(new("sh-a2"), new("st-a2")), instructed: Leader);
        Give(waiting, Other, new DispatchEscort(new("sh-a3"), new("st-a2")), asked: Leader);
        // Nor a convoy that sailed because the leader did not answer, and what that broke.
        var silent = Campaign.Start(World, 7);
        silent.AdvanceTo(new(14399));
        Give(silent, Fleet, new SailConvoy(new("cv-1"), [new("sh-a1"), new("sh-a2")]), asked: Leader);
        silent.AdvanceTo(new(16000));
        // A passage repeats what the departure says, without the fuel. These are not in it. Who holds an office is asked when news arrive.
        // A shortage is held after a cut only if its news arrive a day later. HistoryTests has that, and held facts are saved like kept ones.
        // The same holds for what is told of a yard and of cargo.
        // And for what is told of a battle. Guns that fire drive the enemy off and are whole then, so 0 is what stays unless both sides have some.
        string[] shortage = ["Against", "Battle", "Days", "Enemies", "Fleet", "Good", "Goods", "HullBefore", "HullPoints", "Left", "Missing", "Zone"];
        string[] never = [.. shortage.Select(x => $"Events.Held[].value.Facts.{x}"), "Guns[].value", "Knowledge.OnTheWay[].value.Readers[].Holder",
            .. shortage.Concat(["Fuel", "FuelLeft", "Outcome", "Station", "Subject"]).Order(StringComparer.Ordinal).Select(x => $"Passages.Ships[].value.Facts.{x}")];
        // Nor such an order that was replaced or refused: sh-a4 is at st-a2 already.
        var turned = Campaign.Start(World, 7);
        Give(turned, Fleet, new DispatchEscort(new("sh-a4"), new("st-a1")), asked: Leader);
        Give(turned, Fleet, new DispatchEscort(new("sh-a4"), new("st-a2")), asked: Leader);
        turned.AdvanceTo(new(1));
        Give(turned, Fleet, new DispatchEscort(new("sh-a4"), new("st-a2")), instructed: Leader);
        turned.AdvanceTo(new(2));
        // Nor a convoy that sailed on her instruction and whose day was cut.
        var ordered = Campaign.Start(Brief, 7);
        Give(ordered, Fleet, new SailConvoy(new("cv-1"), [new("sh-a2")]), instructed: Leader);
        ordered.AdvanceTo(new(5000));
        HashSet<string> all = [], changed = [], used = [];
        foreach (var (name, campaign) in Play().Concat([("", waiting), ("", silent), ("", turned), ("save-cut", ordered), ("marked", Campaign.Start(Marked, 7))]))
        {
            var values = Values(campaign.State);
            Assert.Equal(values, Values(Campaign.Load(WorldOf(name), campaign.Save()).State));
            values.RemoveAll(x => x.Contains(kind, StringComparison.Ordinal));
            all.UnionWith(values.Select(Place));
            changed.UnionWith(values.Except(start).Select(Place));
            used.UnionWith(values.Where(x => !unused.Contains(x[(x.IndexOf(" = ", StringComparison.Ordinal) + 3)..])).Select(Place));
        }
        // What no play changes could be left out of a save unnoticed.
        Assert.Equal(string.Join(' ', passing), string.Join(' ', all.Except(changed).Where(x => !still.Any(part => Holds(part, x)) && !changed.Any(part => Holds(x, part))).Order(StringComparer.Ordinal)));
        // Orders and entries come only with play, so each value in them counts as changed. It must have been used too.
        // The request of a battle is made from the scenario and the state again. What the simple battle never reads is always empty in it.
        const string request = "Battles.Running[]";
        Assert.Equal(string.Join(' ', never), string.Join(' ', changed.Where(x => !x.StartsWith(request, StringComparison.Ordinal) && !used.Any(part => Holds(x, part))).Order(StringComparer.Ordinal)));

        static bool Holds(string whole, string part) => part == whole || part.StartsWith(whole + ".", StringComparison.Ordinal) || part.StartsWith(whole + "[", StringComparison.Ordinal);
        static string Place(string value) => System.Text.RegularExpressions.Regex.Replace(value[..value.IndexOf(" = ", StringComparison.Ordinal)], @"\[\d+\]", "[]");
        static List<string> Values(object state)
        {
            var found = new List<string>();
            Walk("", state);
            return found;

            void Walk(string path, object? value)
            {
                switch (value)
                {
                    case null or string or Enum:
                    case not null when value.GetType().IsPrimitive:
                        // The first name of a kind is what a new value would hold.
                        found.Add($"{path} = {(value is Enum && Convert.ToInt64(value, System.Globalization.CultureInfo.InvariantCulture) == 0 ? "nothing" : value ?? "nothing")}");
                        break;
                    case IEnumerable list:
                        var index = 0;
                        foreach (var item in list) Walk($"{path}[{index++}]", item);
                        if (index == 0) found.Add($"{path} = empty");
                        break;
                    default:
                        // Kinds with the same fields differ only here.
                        found.Add($"{path}{kind}{value.GetType().Name}");
                        // One field for each property that holds something, whoever may read it.
                        foreach (var field in value.GetType().GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                        {
                            var name = field.Name.TrimStart('<').Split('>')[0];
                            // Two kinds of entry may both have a Convoy, and an example of one is none of the other.
                            var owner = value.GetType().BaseType is { IsAbstract: true, Namespace: "Maritime" or "Maritime.Simulation" } ? $"({value.GetType().Name})" : "";
                            Walk(path.Length == 0 ? name : $"{path}{owner}.{name}", field.GetValue(value));
                        }
                        break;
                }
            }
        }
    }

    /// <summary>
    /// Saves write these as numbers. If two of one kind changed places, only an example of each would notice.
    /// Decider and the phases of a minute count too, as far as they are ever saved.
    /// </summary>
    [Fact]
    public void Together_they_hold_every_named_value()
    {
        var states = Play().Select(x => Campaign.Load(WorldOf(x.Name), Stored(x.Name)).State).ToList();
        var orders = states.SelectMany(x => x.Log).Select(x => x switch { OrderCarriedOut o => o.Order, OrderRefused o => o.Order, OrderReplaced o => o.Order, _ => null }).OfType<Order>().ToList();
        Assert.Equal(Enum.GetValues<EventKind>(), states.SelectMany(x => x.Events.All).Select(x => x.Kind).Distinct().Order());
        Assert.Equal(Enum.GetValues<LetterAnswer>(), states.SelectMany(x => x.Society.Letters.Values).Select(x => x.Answer).OfType<LetterAnswer>().Distinct().Order());
        Assert.Equal([LetterAnswer.Explain, LetterAnswer.Promise], orders.Select(x => x.Command).OfType<AnswerLetter>().Select(x => x.Answer).Distinct().Order());
        Assert.Equal([Decider.Player, Decider.Ai], orders.Select(x => x.DecidedBy).Distinct().Order());
        Assert.Equal(Enum.GetValues<Decider>(), states.SelectMany(x => x.Events.All).Select(x => x.DecidedBy).Distinct().Order());
        Assert.Equal(Enum.GetValues<Phase>().Except([Phase.Contact, Phase.Planning, Phase.LateContact, Phase.Shipment]), states.SelectMany(x => x.Schedule.Pending.Keys).Select(x => x.Phase).Distinct().Order());
        // A new kind of named value has to be added above or in the next test. Deeds are weighed within their minute and never saved.
        Assert.Equal(["CommitmentKind", "Decider", "Deed", "EventKind", "LetterAnswer", "Outcome", "Phase"], Named(typeof(CampaignState), []).Select(x => x.Name).Distinct().Order(StringComparer.Ordinal));

        static IEnumerable<Type> Named(Type type, HashSet<Type> seen)
        {
            if (!seen.Add(type)) return [];
            if (type.IsEnum) return [type];
            var kinds = type.Assembly == typeof(CampaignState).Assembly || type.Assembly == typeof(Order).Assembly ? type.Assembly.GetTypes().Where(x => x.BaseType == type) : [];
            var parts = kinds.Any() || type.Namespace?.StartsWith("Maritime", StringComparison.Ordinal) == true
                ? type.GetProperties(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Where(x => x.Name != "EqualityContract").Select(x => x.PropertyType) : [];
            return type.GetGenericArguments().Concat(type.IsArray ? [type.GetElementType()!] : []).Concat(kinds).Concat(parts).SelectMany(x => Named(x, seen)).ToList();
        }
    }

    /// <summary>Kinds of one shape share their fields, so the tests above do not tell them apart.</summary>
    [Fact]
    public void Together_they_hold_every_kind_of_entry_and_outcome()
    {
        var states = Play().Select(x => Campaign.Load(WorldOf(x.Name), Stored(x.Name))).Select(x => (Log: x.View().Log.Select(entry => entry.GetType().Name).ToList(), x.View().People)).ToList();
        Assert.Equal(typeof(CampaignEntry).Assembly.GetTypes().Where(x => x.IsSubclassOf(typeof(CampaignEntry))).Select(x => x.Name).Order(StringComparer.Ordinal),
            states.SelectMany(x => x.Log).Distinct().Order(StringComparer.Ordinal));
        var commitments = states.SelectMany(x => x.People.Commitments).ToList();
        Assert.Equal(Enum.GetValues<CommitmentKind>(), commitments.Select(x => x.Kind).Distinct().Order());
        Assert.Equal(Enum.GetValues<Outcome>(), commitments.Select(x => x.Outcome).Concat(states.SelectMany(x => x.People.Promises).Select(x => x.Outcome)).Distinct().Order());
    }

    /// <summary>
    /// The size does not depend on the machine, so this bound cannot fail at random. docs/figures.md says what the size means for a long campaign.
    /// </summary>
    [Fact]
    public void A_save_grows_by_no_more_than_250_bytes_for_each_record()
    {
        var file = VoyageTests.TwoFleets();
        var campaign = Campaign.Start(Scenario.From(file with { HistoryDays = 3650, Stations = [.. file.Stations.Select(x => x with { Fuel = 1_000_000 })] }), 7);
        (int Records, int Bytes) Sail(int voyages)
        {
            for (var i = 0; i < voyages; i++)
            {
                Give(campaign, Fleet, new DispatchEscort(new("sh-a1"), new(i % 2 == 0 ? "st-a2" : "st-a1")));
                campaign.AdvanceTo(campaign.Now.Plus(2000));
            }
            Assert.Equal(voyages, campaign.View().Log.OfType<EscortArrived>().Count(x => x.Time > campaign.Now.Plus(-2000 * voyages)));
            return (campaign.State.Log.Count + campaign.State.Events.Kept.Count, campaign.Save().Length);
        }
        var (first, second) = (Sail(100), Sail(100));
        Assert.InRange((second.Bytes - first.Bytes) / (second.Records - first.Records), 150, 250);
    }

    // What is refused

    /// <summary>Stored before format 2, when each event said who knew of it. A player reads a sentence, and nothing is lost.</summary>
    [Fact]
    public void A_save_of_an_older_form_is_refused_by_name()
    {
        Assert.StartsWith("{\"format\":1,", Encoding.UTF8.GetString(Stored("save-format-1")), StringComparison.Ordinal);
        Assert.Equal(SaveCodes.Format, Refusal(Stored("save-format-1")));
        Assert.StartsWith("This save is from another version of the game", FileProblems.Explain(SaveCodes.Format), StringComparison.Ordinal);
    }

    private static string? Refusal(byte[] save)
    {
        try
        {
            Campaign.Load(World, save);
            return null;
        }
        catch (InvalidDataException error)
        {
            return error.Message;
        }
    }

    /// <summary>Any other exception, or a load, fails here.</summary>
    [Fact]
    public void Every_changed_byte_and_every_cut_is_refused_with_a_code()
    {
        var save = Stored("save-late");
        var state = Encoding.UTF8.GetString(save).IndexOf("\"state\":", StringComparison.Ordinal) + 8;
        for (var index = 0; index < save.Length; index++)
        {
            foreach (var other in new[] { (byte)(save[index] ^ 1), (byte)'"', (byte)0xff })
            {
                if (other == save[index]) continue;
                var damaged = save.ToArray();
                damaged[index] = other;
                var code = Refusal(damaged);
                Assert.True(code is SaveCodes.Corrupt or SaveCodes.Unreadable || (index < state && code is SaveCodes.Format or SaveCodes.Rules), $"byte {index}: {code ?? "loaded"}");
            }
            Assert.Equal(SaveCodes.Unreadable, Refusal(save[..index]));
        }
    }

    [Theory]
    [InlineData("\"format\":6", "\"format\":7", SaveCodes.Format)]
    [InlineData("\"rules\":7", "\"rules\":8", SaveCodes.Rules)]
    [InlineData("\"rules\":7", "\"rules\":6", SaveCodes.Rules)]
    [InlineData("\"format\":6", "\"format\":7,\"added\":[]", SaveCodes.Format)]
    public void A_player_reads_that_a_save_is_from_another_version(string from, string to, string code)
    {
        var demonstration = Demonstration.Convoy(ComparisonTests.Sample(), Stored("convoy-14399"));
        var store = new DeskStore();
        Desk.Desk.Open(demonstration, store, RunKind.Calm).Save();
        var own = store.Slots["convoy"];
        var other = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(Stored("convoy-14399")).Replace(from, to, StringComparison.Ordinal));
        RunFile.Write(store, other, RunKind.Calm, []);
        var newer = store.Slots["convoy"];
        var refused = Assert.Throws<InvalidDataException>(() => Desk.Desk.Resume(demonstration, store)).Message;
        Assert.Equal(code, refused);
        Assert.StartsWith("This save is from another version of the game", FileProblems.Explain(refused), StringComparison.Ordinal);
        // Nothing was changed, and the save before it still opens.
        Assert.Equal((newer, own), (store.Slots["convoy"], store.Slots["convoy.previous"]));
        Desk.Desk.Resume(demonstration, store, previous: true);
    }

    [Fact]
    public void Another_scenario_is_not_called_damage() =>
        Assert.Equal("This save belongs to another scenario. (SAVE_SCENARIO)", FileProblems.Explain(SaveCodes.Scenario));

    [Fact]
    public void Every_code_has_words()
    {
        var codes = typeof(SaveCodes).GetFields(BindingFlags.Public | BindingFlags.Static).Select(x => (string)x.GetRawConstantValue()!).Append(RunCodes.Unreadable);
        foreach (var code in codes.Except([SaveCodes.Missing])) Assert.EndsWith($". ({code})", FileProblems.Explain(code), StringComparison.Ordinal);
    }

    /// <summary>The file that the window writes, with an opened report, and the list of finished runs.</summary>
    [Fact]
    public void A_stored_run_of_the_window_still_resumes()
    {
        var demonstration = Demonstration.Convoy(ComparisonTests.Sample(), Stored("convoy-14399"));
        var store = new DeskStore();
        if (Environment.GetEnvironmentVariable("STORE_SAVES") is { } folder)
        {
            var made = Desk.Desk.Open(demonstration, store, RunKind.Interrupted);
            made.InstructConvoy(["sh-a1", "sh-a2"]);
            made.Advance(17000 - 14399);
            Assert.NotNull(made.Read(made.Inbox[0].Items[0].Key));
            made.Save();
            made.Advance(100_000);
            made.Remember();
            File.WriteAllBytes(Path.Combine(folder, "run-window.json"), store.Slots["convoy"]);
            File.WriteAllBytes(Path.Combine(folder, "run-finished.json"), store.Slots["convoy-finished"]);
        }
        store.Slots["convoy"] = Stored("run-window");
        store.Slots["convoy-finished"] = Stored("run-finished");
        var desk = Desk.Desk.Resume(demonstration, store);
        Assert.Equal(17000, desk.Now.Minutes);
        desk.Save();
        Assert.Equal(Stored("run-window"), store.Slots["convoy"]);
        desk.Advance(100_000);
        Assert.Equal(Assert.Single(FinishedRuns.Read(store)).Rows, desk.Column!.Rows);
    }
}
