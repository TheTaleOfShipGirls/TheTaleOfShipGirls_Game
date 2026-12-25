using System.Collections.Immutable;
using System.Text.Json;
using System.Text.Json.Nodes;
using Maritime.Simulation.Economy;
using Xunit;

namespace Maritime.Tests;

/// <summary>Plays tests/fixtures/economy-examples.json, whose values a calculator written apart from this code worked out.</summary>
public class EconomyExampleTests
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);

    /// <summary>The words of the second world. Sorted, its goods stand in another sequence.</summary>
    private static readonly Dictionary<string, string> Renamed = new()
    {
        ["fuel"] = "wind",
        ["steel"] = "planks",
        ["supplies"] = "bread",
        ["iron"] = "timber",
        ["essence"] = "amber",
        ["yard"] = "slip",
        ["port"] = "haven",
        ["oil port"] = "bellows",
        ["ore port"] = "forest",
        ["base"] = "camp",
        ["outpost"] = "rock",
        ["escort"] = "sloop",
        ["cruiser"] = "galleon"
    };

    public static TheoryData<int, bool> Examples() => [.. from index in Enumerable.Range(0, 9) from renamed in new[] { false, true } select (index, renamed)];

    public static EconomyPlan Plan(bool renamed = false) => File(renamed)["plan"].Deserialize<EconomyPlan>(Web)!;

    private static JsonNode File(bool renamed)
    {
        var file = JsonNode.Parse(System.IO.File.ReadAllText(Repo.PathTo("tests/fixtures/economy-examples.json")))!;
        if (!renamed) return file;
        file = Rename(file)!;
        // One good more and one class more than the first world has.
        file["plan"]!["goods"]!.AsArray().Add("glass");
        file["plan"]!["classes"]!.AsArray().Add(JsonNode.Parse("""{"id":"kiln","makes":{"glass":7},"uses":{},"opening":{},"reserve":{},"full":{"glass":9},"hasYard":false,"worksPerDay":0}"""));
        return file;
    }

    /// <summary>Only whole values and the names of goods change, so the fields of the file keep theirs.</summary>
    private static JsonNode? Rename(JsonNode? node) => node switch
    {
        JsonObject item => new JsonObject(item.Select(pair => KeyValuePair.Create(Renamed.GetValueOrDefault(pair.Key, pair.Key), Rename(pair.Value)))),
        JsonArray list => new JsonArray([.. list.Select(Rename)]),
        JsonValue value when value.TryGetValue(out string? text) => Renamed.GetValueOrDefault(text, text),
        _ => node?.DeepClone()
    };

    [Fact]
    public void Every_example_of_the_file_is_played() => Assert.Equal(9, File(false)["examples"]!.AsArray().Count);

    [Theory]
    [MemberData(nameof(Examples))]
    public void A_worked_example_gives_its_values(int index, bool renamed)
    {
        var example = File(renamed)["examples"]![index]!;
        var plan = Plan(renamed);
        var stations = example["stations"]!.AsObject().Select(pair => new EconomyStation(pair.Key, (string)pair.Value!["class"]!)).ToArray();
        // An example can begin with a hull half built. Its days then count from the day it was laid down.
        var first = example["stations"]!.AsObject().Max(pair => (long?)pair.Value!["job"]?["done"] ?? 0);
        var stores = Stores.Restore(plan, stations, first, example["stations"]!.AsObject().Select(pair => KeyValuePair.Create(new StationId(pair.Key), Start(plan, pair.Value!))), [], []);
        var arrivals = new SortedDictionary<long, List<ConvoyId>>();
        var number = 0;
        foreach (var step in example["steps"]!.AsArray())
        {
            var where = $"step {++number}";
            List<EconomyEntry> entries = [];
            string? refusal = null;
            var convoy = new ConvoyId((string?)step!["convoy"] ?? "");
            var at = new StationId((string?)step["at"] ?? "");
            switch ((string)step["do"]!)
            {
                case "close":
                    for (var i = 0; i < (int)step["days"]!; i++)
                    {
                        var day = stores.Day + 1;
                        foreach (var arrived in arrivals.GetValueOrDefault(day) ?? [])
                        {
                            if (!stores.Cargo.ContainsKey(arrived)) continue;
                            (stores, var received) = stores.Unload(arrived, day);
                            entries.AddRange(received);
                        }
                        (stores, var closed) = stores.CloseDay(day);
                        entries.AddRange(closed);
                    }
                    break;
                case "sail":
                    var (from, to) = (new StationId((string)step["from"]!), new StationId((string)step["to"]!));
                    var (cargo, escortFuel) = (Amounts(step["load"]!), (long?)step["escortFuel"] ?? 0);
                    string[] ships = step["cargoShips"]?.Deserialize<string[]>() ?? [$"{convoy}.ship"];
                    refusal = stores.LoadRefusal(convoy, from, to, cargo, ships, escortFuel);
                    if (refusal is not null) break;
                    stores = stores.Load(convoy, from, to, cargo, ships, escortFuel);
                    var arrives = (long)step["arrives"]! + first;
                    if (!arrivals.TryGetValue(arrives, out var due)) arrivals.Add(arrives, due = []);
                    due.Add(convoy);
                    break;
                case "lose":
                    (stores, var lost) = step["ship"] is { } ship ? stores.LoseShip(convoy, (string)ship!, stores.Day + 1) : stores.Lose(convoy, stores.Day + 1);
                    entries.AddRange(lost);
                    break;
                case "build":
                    refusal = stores.LayDownRefusal(at, (string)step["hull"]!);
                    if (refusal is null) stores = stores.LayDown(at, (string)step["hull"]!, Government(example));
                    break;
                case "research":
                    var (government, station) = ((string)step["government"]!, new StationId((string)step["station"]!));
                    refusal = stores.ResearchRefusal(government, station);
                    if (refusal is null) stores = stores.Research(government, station);
                    break;
                case "awaken":
                    refusal = stores.AwakenRefusal(at);
                    if (refusal is null) stores = stores.Awaken(at);
                    break;
                default: throw new InvalidDataException(where);
            }

            var expect = step["expect"]!;
            var log = expect["log"]!.AsArray();
            if ((string)step["do"]! is "close" or "lose")
            {
                var only = step["only"]?.AsArray().Select(x => (string)x!).ToHashSet();
                // The calculator dates a loss by the last closed day, the game by the day it falls in.
                var late = (string)step["do"]! is "lose" ? 1 : 0;
                // One cargo has an entry for each good, in the order of their names, which another world changes.
                var expected = log.Select(x => Entry(x!, first + late)).GroupBy(x => (x.Day, x.Code, x.Of, x.Ship)).SelectMany(x => x.OrderBy(entry => entry.Good, StringComparer.Ordinal));
                Assert.Equal(expected, entries.Where(x => only is null || only.Contains(x.Of)));
            }
            else
            {
                // An accepted order leaves its record with the campaign, not here.
                var code = (string?)log.SingleOrDefault()?["code"];
                Assert.Equal(code is "SAILED" or "LAID_DOWN" or "MATERIAL_SPENT" ? null : code, refusal);
            }
            foreach (var (id, goods) in expect["stock"]!.AsObject())
                foreach (var (good, amount) in Amounts(goods!))
                    Assert.Equal($"{where} {id} {good} {amount}", $"{where} {id} {good} {stores.Stations[new(id)].Stock[good]}");
            foreach (var (id, done) in expect["done"]?.AsObject() ?? [])
                Assert.Equal((int?)done, stores.Stations[new(id)].Job?.DaysDone);
        }
    }

    private static string Government(JsonNode example) => (string)example["stations"]!.AsObject().First().Value!["government"]!;
    private static Dictionary<string, long> Amounts(JsonNode node) => node.Deserialize<Dictionary<string, long>>()!;
    private static EconomyEntry Entry(JsonNode node, long first) => new((long)node["day"]! + first, (string)node["code"]!, (string)node["of"]!,
        (string?)node["good"], (long?)node["amount"] ?? 0, (string?)node["hull"], (string?)node["ship"]);

    private static StationStores Start(EconomyPlan plan, JsonNode station)
    {
        var given = Amounts(station["stock"]!);
        var kind = plan.Classes.Single(x => x.Id == (string)station["class"]!);
        YardJob? job = null;
        if (station["job"] is { } old)
        {
            var terms = plan.Hulls.Single(x => x.Id == (string)old["hull"]!).Terms;
            job = new((string)old["hull"]!, (int)old["done"]!, terms.Days, terms.PerDay);
        }
        return new(plan.Goods.ToImmutableSortedDictionary(x => x, x => given.GetValueOrDefault(x)),
            plan.Goods.ToImmutableSortedDictionary(x => x, x => kind.Reserve.GetValueOrDefault(x)), job);
    }
}
