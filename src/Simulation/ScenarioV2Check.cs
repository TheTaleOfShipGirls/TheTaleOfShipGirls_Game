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
            .Concat(file.Characters.Select(x => x?.Id)).Concat(file.Posts.Select(x => x?.Id))
            .Concat(file.Fixture is not { } script ? [] : script.Convoys.Select(x => x?.Id)
                .Concat(script.Promises.Select(x => x?.Id)).Concat(script.Meetings.Select(x => x?.Id))
                .Concat(script.Disruptions.Select(x => x?.Id))))
            Require(id is { Length: > 0 and <= 64 }
                && id.All(c => c is >= 'a' and <= 'z' or >= '0' and <= '9' or '-') && ids.Add(id), "ID");
        Require(file.Names.All(name => ids.Contains(name.Key) && !string.IsNullOrWhiteSpace(name.Value)
            && name.Value == name.Value.Trim() && !name.Value.Any(char.IsControl) && PlainText.CanBeSaved(name.Value)), "NAME");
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

        Require(file.Factions.Select(x => x.Government).Concat(file.Stations.Select(x => x.Government))
            .Concat(file.Fleets.Select(x => x.Government)).Concat(file.Characters.Select(x => x.Government))
            .All(governments.ContainsKey), "GOVERNMENT");
        Require(file.Governments.All(x => x.Leader is null
            || characters.TryGetValue(x.Leader, out var leader) && leader.Government == x.Id), "LEADER");
        Require(file.Stations.All(x => x.FuelReserve >= 0 && x.Fuel >= x.FuelReserve), "FUEL");
        Require(file.Escorts.All(x => fleets.ContainsKey(x.Fleet)), "FLEET");
        Require(file.Escorts.All(x => x.BurnMilliPerNm > 0), "BURN");
        // She could not refuel there and would never leave.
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
                && file.Routes.Any(route => route.From == x.From && route.To == x.To)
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
            + $"Fleets={fleets.Count} Escorts={ships.Count} Characters={characters.Count}";

        string GovernmentOf(Post post) => post.Kind == Post.StationKind ? stations[post.Of].Government : fleets[post.Of].Government;
    }

    private static Dictionary<string, T> Index<T>(T[] entries, Func<T, string> id) =>
        entries.ToDictionary(id, StringComparer.Ordinal);

    private static bool AreDistinct(string[] ids) => ids.Distinct(StringComparer.Ordinal).Count() == ids.Length;

    private static void Require(bool holds, string code)
    {
        if (!holds) throw new InvalidDataException(code);
    }
}
