using Maritime.Simulation;
using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>What the leader knows of a station of any run, on its page and on the map.</summary>
internal sealed class StationPage(LeaderFacts facts, Story story)
{
    /// <summary>Everything but what a convoy adds.</summary>
    /// <param name="shorts">The days on which its goods run short. Asked for only if the scenario has an economy, because it plays a year.</param>
    public Panel Of(string id, Func<IReadOnlyList<ShortDay>> shorts)
    {
        var owner = story.NameOf(facts.World.Stations.Single(x => x.Id == id).Government);
        if (!facts.IsOwnStation(id)) return new(story.NameOf(id), [new("Belongs to", owner), new("Not known", "Its commander, its stores and its ships")], []) { Orders = CanGet(id) ? [new(Place.BringCargo, id, "Send cargo here")] : [] };
        var (reading, ships) = (facts.Read(id)!, ShipsIn(id).ToList());
        var lines = new List<Line> { new("Belongs to", owner), new("Commander", story.HolderName(CommandOf(id))) };
        var inPort = new Line("In port", story.NamesOf(ships.Select(x => x.Id)));
        if (id == story.LeadersPort)
            lines.Insert(0, new("You", ships.Select(x => story.PersonOf(x.Id)).OfType<string>().Where(x => x != facts.Leader).ToList() is { Count: > 0 } people
                ? $"You are here, with {story.NamesOf(people)}" : "You are here. No officer is with you"));
        if (reading.Day is null) lines.AddRange([.. reading.Goods.Where(x => x.IsShipFuel).Select(x => new Line("Fuel", $"{x.Stock} t, {x.Reserve} t kept back")), inPort]);
        else lines.AddRange([inPort, .. new Stores(reading, facts.World.Economy!.Plan, story.NameOf).Lines(shorts(), id == story.LeadersPort, story.AsOf), .. Traffic(reading)]);
        return new(story.NameOf(id), lines, [.. ships.Select(x => story.PersonOf(x.Id)).Append(facts.HolderOf(CommandOf(id))).OfType<string>().Distinct().Select(story.PersonLink)])
        {
            Orders = [.. CanGet(id) ? [new Link(Place.BringCargo, id, "Bring cargo here")] : Array.Empty<Link>(), .. CargoDesk.HasShips(facts) && reading.ShippingPerDay > 0 ? [new Link(Place.SendCargo, id, "Send cargo from here")] : Array.Empty<Link>()]
        };
    }

    /// <summary>Some port of hers has merchant ships and a way there.</summary>
    private bool CanGet(string id) => CargoDesk.HasShips(facts) && facts.World.Stations.Any(x => x.Id != id && facts.IsOwnStation(x.Id) && facts.Read(x.Id)!.ShippingPerDay > 0 && facts.Way(x.Id, id) is not null);

    /// <summary>What comes, one line for each sender, and what leaves every day.</summary>
    private IEnumerable<Line> Traffic(StationReading reading)
    {
        foreach (var from in reading.Incoming.GroupBy(x => x.From).OrderBy(x => x.Min(y => y.Due.Minutes)))
        {
            var goods = from.SelectMany(x => x.Goods.Amounts).GroupBy(x => x.Key).Select(x => Load(x.Key, x.Sum(y => y.Value)));
            yield return new("On its way", $"{(from.Count() == 1 ? "One cargo" : $"{from.Count()} cargoes")} from {story.NameOf(from.Key.Value)}: {string.Join(", ", goods)}. {(from.Count() == 1 ? "It" : "The next")} is due {At(from.Min(x => x.Due))}");
        }
        foreach (var to in reading.Shipments.Where(x => x.From == reading.Station.Value).GroupBy(x => x.To))
            yield return new("Every day", $"{string.Join(", ", to.Select(x => Load(x.Good, x.Amount)))} to {story.NameOf(to.Key)}");

        string Load(string good, long amount) => reading.Goods.Single(x => x.Good == good) is var x ? $"{x.Name} {amount} {x.Unit}" : "";
    }

    /// <param name="wayOf">Every stop of a cargo, with both ends.</param>
    public MapScreen Map(Func<string, string, IReadOnlyList<string>> wayOf)
    {
        var governments = facts.World.Governments.Select(x => x.Id).ToList();
        var readings = facts.World.Stations.Where(x => facts.IsOwnStation(x.Id)).ToDictionary(x => x.Id, x => facts.Read(x.Id)!);
        var shipments = readings.Values.SelectMany(x => x.Shipments).Select(x => (x.From, x.To)).ToHashSet();
        var partners = shipments.SelectMany(x => new[] { x.From, x.To }).ToHashSet(StringComparer.Ordinal);
        var sailed = shipments.SelectMany(x => wayOf(x.From, x.To).Zip(wayOf(x.From, x.To).Skip(1))).ToHashSet();
        var stations = facts.World.Stations.Select(x =>
        {
            var reading = readings.GetValueOrDefault(x.Id);
            return new StationMark(x.Id, story.NameOf(x.Id), story.NameOf(x.Government), MarkOf(governments.IndexOf(x.Government)), reading is not null,
                reading is null ? null : story.HolderName(CommandOf(x.Id)), reading?.Goods.Single(y => y.IsShipFuel).Stock, reading is null ? null : ShipsIn(x.Id).Count())
            { HasYard = reading is { HasYard: true }, IsHere = x.Id == story.LeadersPort, Trades = reading is null && partners.Contains(x.Id) };
        });
        var atSea = story.HasConvoy && story.Sailed is not null && story.Arrived is null;
        // Both directions of a route are one line.
        var ways = facts.World.Routes.Select(x => (x.From, x.To)).ToHashSet();
        var routes = facts.World.Routes.Where(x => string.CompareOrdinal(x.From, x.To) < 0 || !ways.Contains((x.To, x.From)))
            .Select(x => new RouteMark(x.From, x.To, x.DistanceNm, atSea && Same(x.From, x.To, story.Plan.From, story.Plan.To))
            { HasShipments = sailed.Contains((x.From, x.To)) || sailed.Contains((x.To, x.From)) });
        return new([.. stations], [.. routes], !story.HasConvoy ? null : new(story.Plan.Id, story.Name, story.Plan.From, story.Plan.To, story.Status, story.Departures.Count,
            atSea ? null : story.Arrived is null ? story.Plan.From : story.Plan.To, story.Share));
    }

    private Post CommandOf(string station) => facts.World.Posts.Single(x => x.Kind == Post.StationKind && x.Of == station);
    private IEnumerable<Ship> ShipsIn(string station) => facts.ShipsOfHers.Where(ship => story.PortOf(ship) == station);

    /// <summary>After the capital letters come the small ones. Any nation beyond those shares a dot, and only its name tells it apart.</summary>
    private static char MarkOf(int government) => government < 26 ? (char)('A' + government) : government < 52 ? (char)('a' + government - 26) : '•';
    private static bool Same(string a, string b, string x, string y) => (a, b) == (x, y) || (a, b) == (y, x);
}
