using Maritime.Simulation.Economy;

namespace Maritime.Simulation;

/// <summary>The rules that only scenario v2 has. Stations, routes and escort positions are checked as in v1.</summary>
internal static class ScenarioV2Check
{
    /// <summary>Runs first, so that later rules can look entries up.</summary>
    public static void Identifiers(ScenarioV2 file)
    {
        Require(file.Governments.Length > 0 && file.Fleets.Length > 0, "INCOMPLETE");
        var ids = new HashSet<string>(StringComparer.Ordinal);
        foreach (var id in file.Governments.Select(x => x?.Id)
            .Concat(file.Factions.Select(x => x?.Id)).Concat(file.Stations.Select(x => x?.Id))
            .Concat(file.Fleets.Select(x => x?.Id)).Concat(file.Escorts.Select(x => x?.Id))
            .Concat(file.Characters.Select(x => x?.Id)).Concat(file.Posts.Select(x => x?.Id)).Concat((file.Orders ?? []).Select(x => x?.Id))
            .Concat(file.Fixture is not { } script ? [] : script.Convoys.Select(x => x?.Id)
                .Concat(script.Promises.Select(x => x?.Id)).Concat(script.Meetings.Select(x => x?.Id))
                .Concat(script.Disruptions.Select(x => x?.Id))))
            Require(id is not null && IsIdentifier(id) && ids.Add(id), "ID");
        Require(file.Names.All(name => ids.Contains(name.Key) && PlainText.IsName(name.Value)), "NAME");
    }

    public static string Inspect(ScenarioV2 file)
    {
        var governments = Index(file.Governments, x => x.Id);
        var factions = Index(file.Factions, x => x.Id);
        var stations = Index(file.Stations, x => x.Id);
        var fleets = Index(file.Fleets, x => x.Id);
        var ships = Index(file.Escorts, x => x.Id);
        var characters = Index(file.Characters, x => x.Id);
        var posts = Index(file.Posts, x => x.Id);
        var map = new World.WorldMap(Scenario.From(file));

        Require(file.Factions.Select(x => x.Government).Concat(file.Stations.Select(x => x.Government))
            .Concat(file.Fleets.Select(x => x.Government)).Concat(file.Characters.Select(x => x.Government))
            .All(governments.ContainsKey), "GOVERNMENT");
        Require(file.Governments.All(x => x.Leader is null
            || characters.TryGetValue(x.Leader, out var leader) && leader.Government == x.Id), "LEADER");
        // Before the economy, whose check of the orders counts with it.
        Require(file.Fitness?.Effect is not { } effect || effect is { Reference: >= 10 and <= 200, Station: >= 0 and <= 1000, Fleet: >= 0 and <= 1000, Most: >= 0 and <= 500, Vacant: null or (>= 10 and <= 200) }, "FITNESS");
        // Before the economy too, whose check of the orders asks who is at war.
        var isThird = file.SchemaVersion == ScenarioV2.WithAbilities;
        Require(file.Governments.All(x => x.ShipNames is not { } names || isThird && names.All(PlainText.IsName) && AreDistinct(names)), "SHIP_NAMES");
        Require(file.Stations.All(x => x.Zone is not { } zone || isThird && PlainText.IsName(zone)), "ZONE");
        Require(file.Escorts.All(x => x.Class is not { } kind || isThird && PlainText.IsName(kind)), "CLASS");
        if (file.Wars is { Length: > 0 } wars)
        {
            Require(isThird && file.Economy is not null && wars.All(x => x is { Sides: [{ } one, { } other], Day: >= 2 } && one != other && governments.ContainsKey(one) && governments.ContainsKey(other)), "WAR");
            Require(Government.Wars.Of(file).DistinctBy(x => (x.One, x.Other)).Count() == wars.Length, "WAR");
            // She could be lost with her ship, and no rule says who follows her.
            Require(file.Governments.All(x => x.Leader is null || characters[x.Leader].Escort is null), "LEADER_ABOARD");
            Require(file.Stations.All(x => x.Zone is not null), "ZONE");
            Require(file.Escorts.All(x => x.Class is not null), "CLASS");
        }
        if (file.Battle is { } battle)
        {
            Require(isThird && file.Economy is not null, "BATTLE");
            // Every class that a ship can have is one of the block's.
            Require(file.Escorts.All(x => x.Class is not { } kind || battle.Classes.ContainsKey(kind)) && file.Economy!.Plan.Hulls.All(x => x.Battle is not { } kind || battle.Classes.ContainsKey(kind)), "CLASS");
            Require(battle.Guns is not { } guns || AreDistinct(guns.StationClasses) && guns.StationClasses.All(x => file.Economy!.Plan.Classes.Any(y => y.Id == x)), "BATTLE");
            Require(Battle.Muster.IsValid(battle, file.Escorts.Where(x => x.Class is not null).Select(x => (x.Class!, x.SpeedKnots, x.BurnMilliPerNm))
                .Concat(file.Economy!.Plan.Hulls.Where(x => x is { Battle: not null, SpeedKnots: not null, BurnMilliPerNm: not null }).Select(x => (x.Battle!, x.SpeedKnots!.Value, x.BurnMilliPerNm!.Value)))), "BATTLE");
        }
        Require(file.Wars is null || isThird, "WAR");
        Require(file.Orders is null || file.Economy is not null, "ORDERS");
        Require(file.Economy is null || file.SchemaVersion == ScenarioV2.WithAbilities, "ECONOMY");
        // With an economy the class of a station says what it has.
        Require(file.Stations.All(x => file.Economy is null ? x.FuelReserve >= 0 && x.Fuel >= x.FuelReserve : x is { Fuel: null, FuelReserve: null }), "FUEL");
        if (file.Economy is { } economy)
        {
            var supply = Stores.Open(economy.Plan, economy.Stations);
            // Only a hull that becomes a ship can fight.
            Require(economy.Plan.Hulls.All(x => x.Battle is { } kind ? x.SpeedKnots is not null && PlainText.IsName(kind) : x.SpeedKnots is null || file.Wars is not { Length: > 0 }), "CLASS");
            Require(economy.Stations.Select(x => x.Id).ToHashSet().SetEquals(stations.Keys), "ECONOMY_STATIONS");
            var shipments = economy.Shipments ?? [];
            Require(shipments.All(x => x is { From: not null, To: not null, Good: not null, Amount: > 0 and <= EconomyRules.Most } && supply.Rules.ShippingFrom(new(x.From)) > 0
                && supply.Rules.Goods.Contains(x.Good) && map.Distance(new(x.From), new(x.To)) is not null)
                && shipments.DistinctBy(x => (x.From, x.To, x.Good)).Count() == shipments.Length, "SHIPMENT");
            Require(WrittenOrders.AreValid(file, map, supply.Rules), "ORDERS");
        }
        Require(file.Agreements is not { } agreements || file.SchemaVersion == ScenarioV2.WithAbilities && agreements.All(x => x is { Host: not null, Guest: not null }
            && x.Host != x.Guest && governments.ContainsKey(x.Host) && governments.ContainsKey(x.Guest)) && agreements.Distinct().Count() == agreements.Length, "AGREEMENT");
        Require(file.Escorts.All(x => fleets.ContainsKey(x.Fleet)), "FLEET");
        Require(file.Escorts.All(x => x.BurnMilliPerNm > 0), "BURN");
        // Every ship starts at home, also where an agreement would let her in.
        Require(file.Escorts.All(x => stations[x.Station].Government == fleets[x.Fleet].Government), "FOREIGN");

        var bound = new HashSet<string>(StringComparer.Ordinal);
        foreach (var person in file.Characters)
        {
            Require(person.Escort is null ? person.Station is not null && stations.ContainsKey(person.Station)
                : person.Station is null && ships.ContainsKey(person.Escort), "PRESENCE");
            Require(person.Escort is null || bound.Add(person.Escort)
                && fleets[ships[person.Escort].Fleet].Government == person.Government, "SHIP");
            // An officer comes from a hull. No rule gives anyone else without a ship a meaning yet.
            Require(person.Escort is not null || governments[person.Government].Leader == person.Id, "SHIPLESS");
            Require(AreDistinct(person.Factions) && person.Factions.All(id => id is not null
                && factions.TryGetValue(id, out var faction) && faction.Government == person.Government), "FACTION");
        }

        // Version 2 has none of these.
        var hasAbilities = file.SchemaVersion == ScenarioV2.WithAbilities;
        Require(hasAbilities == (file.Fitness is not null), "FITNESS");
        Require(file.Fitness is not { } weights || AreTenths(weights.Fleet.Tactics, weights.Fleet.Logistics)
            && AreTenths(weights.Station.Logistics, weights.Station.Administration), "FITNESS");
        // HistoryRules.Early counts on a day at most.
        Require(hasAbilities ? file.NewsDelay is >= 0 and <= 1440 : file.NewsDelay is null, "NEWS");
        Require(file.HistoryDays is null || hasAbilities && file.HistoryDays is >= 1 and <= 3650, "HISTORY");
        Require(file.StayKnots is null || hasAbilities && file.StayKnots is >= 1 and <= 100, "STAY");
        // Whoever has no ship can hold no post.
        Require(file.Characters.All(x => (x.Abilities is not null) == (hasAbilities && x.Escort is not null)
            && (x.Abilities is not { } can || new[] { can.Tactics, can.Logistics, can.Administration }.All(value => value is >= 1 and <= 20))), "ABILITY");
        Require(file.Characters.All(x => x.Picture is null || hasAbilities && IsPictureName(x.Picture)), "PICTURE");

        // One post for every station and fleet, and none for anything else.
        Require(file.Posts.Select(x => (x.Kind, x.Of)).ToHashSet().SetEquals(
                file.Stations.Select(x => (Post.StationKind, x.Id)).Concat(file.Fleets.Select(x => (Post.FleetKind, x.Id))))
            && file.Posts.Length == stations.Count + fleets.Count, "POST");
        Require(file.Posts.All(post => post.Holder is null
            || characters.TryGetValue(post.Holder, out var holder) && holder.Escort is not null && holder.Government == GovernmentOf(post)), "HOLDER");
        Require(AreDistinct([.. file.Posts.Select(post => post.Holder).OfType<string>()]), "HOLDER");

        if (file.Fixture is { } script)
        {
            var convoys = Index(script.Convoys, x => x.Id);
            Require(script.Convoys.All(x => x.Escorts.Length > 0 && AreDistinct(x.Escorts)
                && map.Distance(new(x.From), new(x.To)) is not null
                && stations[x.From].Government == stations[x.To].Government
                && x.Escorts.All(id => id is not null && ships.TryGetValue(id, out var ship)
                    && ship.Fleet == x.Fleet && ship.Station == x.From)), "CONVOY");
            // No rule says yet what a promise between governments would mean.
            Require(script.Promises.All(x => convoys.TryGetValue(x.Convoy, out var convoy) && x.By != x.To && x.Escorts > 0 && x.Deadline > 0
                && new[] { x.By, x.To }.All(id => posts.TryGetValue(id, out var post) && GovernmentOf(post) == fleets[convoy.Fleet].Government)), "PROMISE");
            // A leader made the commitment to an officer of the same government. Without a ship she cannot go elsewhere.
            Require(script.Meetings.All(x => stations.TryGetValue(x.Station, out var station) && x.Start > 0 && x.By != x.To
                && governments[station.Government].Leader == x.By && characters[x.By] is var leader && (leader.Escort is not null || leader.Station == x.Station)
                && characters.TryGetValue(x.To, out var officer)
                && officer.Escort is not null && officer.Government == station.Government), "MEETING");
            Require(script.Disruptions.All(x => convoys.ContainsKey(x.Convoy) && x.Delay > 0), "DISRUPTION");
        }
        return $"Governments={governments.Count} Stations={stations.Count} Routes={file.Routes.Length} "
            + $"Fleets={fleets.Count} Escorts={ships.Count} Characters={characters.Count}{(file.Economy is { } goods ? $" Goods={goods.Plan.Goods.Length}" : "")}";

        string GovernmentOf(Post post) => post.Kind == Post.StationKind ? stations[post.Of].Government : fleets[post.Of].Government;
    }

    private static Dictionary<string, T> Index<T>(T[] entries, Func<T, string> id) =>
        entries.ToDictionary(id, StringComparer.Ordinal);

    private static bool AreDistinct(string[] ids) => ids.Distinct(StringComparer.Ordinal).Count() == ids.Length;

    /// <summary>A world file may number its stations with a dot, like station.001. Dots only join parts, so no identifier is a folder or hidden.</summary>
    private static bool IsIdentifier(string id) => id.Length <= 64 && id.Split('.').All(IsPlain);
    /// <summary>It becomes the name of a file.</summary>
    private static bool IsPictureName(string name) => name.Length <= 64 && IsPlain(name);
    private static bool IsPlain(string part) => part.Length > 0 && part.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-');
    private static bool AreTenths(int one, int other) => one >= 0 && other >= 0 && one <= 10 && one + other == 10;

    private static void Require(bool holds, string code)
    {
        if (!holds) throw new InvalidDataException(code);
    }
}
