using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>The lists beside the map: what there is, and what the leader can do with it. An action that cannot be done stays and says why.</summary>
internal sealed class Lists(LeaderFacts facts, Story story, bool isOver)
{
    private const string Over = "The run is over. Nothing can be ordered any more.";

    public IReadOnlyList<ListRow> Of(ListKind kind) => kind switch
    {
        ListKind.Nation => [Mine(), .. facts.World.Governments.Where(x => x.Id != facts.Government).Select(Another)],
        ListKind.Fleets => [.. facts.World.Fleets.Where(x => x.Government == facts.Government).Select(FleetRow)],
        ListKind.Ships => [.. facts.ShipsOfHers.Select(ShipRow)],
        ListKind.Cargo => [],
        _ => [.. facts.World.Stations.OrderBy(x => !facts.IsOwnStation(x.Id)).Select(StationRow)]
    };

    public int CountOf(ListKind kind) => kind switch
    {
        ListKind.Nation => facts.World.Governments.Length,
        ListKind.Fleets => facts.World.Fleets.Count(x => x.Government == facts.Government),
        ListKind.Ships => facts.ShipsOfHers.Count(),
        ListKind.Cargo => 0,
        _ => facts.World.Stations.Length
    };

    /// <summary>Where the leader is, in words.</summary>
    public string Here => story.LeadersPort is { } port ? $"You are at {story.NameOf(port)}" : "You are at sea";

    /// <summary>The same for the bar.</summary>
    public string Port => story.LeadersPort is { } port ? $"At {story.NameOf(port)}" : "At sea";

    /// <summary>Her ships, and those of which she heard that they sailed.</summary>
    public BarFigures Ships => new(facts.ShipsOfHers.Count(), facts.ShipsOfHers.Count(x => story.PortOf(x) is null));

    private ListRow Mine()
    {
        var (stations, fleets) = (facts.World.Stations.Count(x => facts.IsOwnStation(x.Id)), facts.World.Fleets.Count(x => x.Government == facts.Government));
        return new(facts.Government, story.NameOf(facts.Government),
            $"You lead it, as {story.NameOf(facts.Leader)}. {Here}. It has {Count(stations, "station")}, {Count(fleets, "fleet")} and {Count(facts.ShipsOfHers.Count(), "ship")}.",
            [
                story.LeadersPort is { } port ? new("Show where you are", new(Place.Station, port, "")) : new("Show where you are", null, "You are at sea."),
                .. story.HasConvoy ? [new("What you promised", new(Place.Promises, "", ""))] : Array.Empty<ListAction>()
            ]);
    }

    private ListRow Another(Government nation)
    {
        var holds = facts.World.Stations.Where(x => x.Government == nation.Id).ToList();
        return new(nation.Id, story.NameOf(nation.Id), $"Another nation. Holds {story.NamesOf(holds.Select(x => x.Id))}. Its ships and plans are not known.",
            [.. holds.Select(x => new ListAction($"Open {story.NameOf(x.Id)}", new(Place.Station, x.Id, "")))]);
    }

    private ListRow FleetRow(FleetEntry fleet)
    {
        var isConvoys = story.HasConvoy && fleet.Id == story.Plan.Fleet;
        var commander = facts.HolderOf(facts.World.Posts.Single(x => x.Kind == Post.FleetKind && x.Of == fleet.Id));
        var ships = facts.ShipsOfHers.Where(x => x.Fleet == fleet.Id).ToList();
        var atSea = ships.Count(x => story.PortOf(x) is null);
        var where = ships.Where(x => story.PortOf(x) is not null).GroupBy(x => story.PortOf(x)!).Select(x => $"{x.Count()} at {story.NameOf(x.Key)}")
            .Concat(atSea > 0 ? [$"{atSea} at sea"] : []);
        // Only the fleet of the convoy has a page and takes instructions in this sample.
        return new(fleet.Id, story.NameOf(fleet.Id), $"{(commander is null ? "Its post is vacant" : $"Commanded by {story.NameOf(commander)}")}. {Count(ships.Count, "ship")}: {List(where)}."
            + (isConvoys ? $" {story.Name}: {story.Status.ToLowerInvariant()}." : ""), !isConvoys ? [.. About(commander)] :
            [
                isOver ? new("Instruct", null, Over) : new("Instruct", new(Place.Decision, "", "")),
                new("Open", new(Place.Fleet, fleet.Id, "")),
                .. About(commander)
            ]);
    }

    private ListRow ShipRow(Ship ship)
    {
        var (name, port, officer) = (story.NameOf(ship.Id), story.PortOf(ship), story.PersonOf(ship.Id));
        var send = "Send her alone";
        var actions = new List<ListAction>();
        if (story.HasConvoy && ship.Fleet == story.Plan.Fleet)
            actions.Add(isOver ? new(send, null, Over) : port is null ? new(send, null, $"{name} cannot be ordered: the ship is {(story.GoneFrom(ship) is { } left ? $"gone from {story.NameOf(left)}" : "at sea")}.")
                : new(send, new(Place.Decision, ship.Id, "")));
        actions.AddRange(About(officer));
        if (port is not null) actions.Add(new($"Open {story.NameOf(port)}", new(Place.Station, port, "")));
        return new(ship.Id, name, $"{story.NameOf(ship.Fleet)}. {(officer is null ? "No officer" : $"Officer: {story.NameOf(officer)}")}. {Capital(story.WhereNow(ship))}.", actions);
    }

    private ListRow StationRow(Station station)
    {
        var nation = story.NameOf(station.Government);
        var here = story.LeadersPort == station.Id ? " You are here." : "";
        var text = facts.Stock(station.Id) is { } stock ? $"Yours. {stock.Fuel} t of fuel, {(facts.ShipsOfHers.Count(x => story.PortOf(x) == station.Id) is > 0 and var ships ? Count(ships, "ship") : "no ships")} in port.{Troubles(station.Id)}"
            : $"{nation}. Commander, stores and ships: not known.";
        var commander = facts.HolderOf(facts.World.Posts.Single(x => x.Kind == Post.StationKind && x.Of == station.Id));
        return new(station.Id, story.NameOf(station.Id), text + here, [new("Open", new(Place.Station, station.Id, "")), .. About(commander)]);
    }

    /// <summary>Many can begin at the close of one day, and this list finds them all.</summary>
    private string Troubles(string station)
    {
        var reading = facts.Read(station)!;
        string? Of(string what, Func<string, bool> has) => reading.Troubles.Where(x => has(x.Code)).Select(x => reading.Goods.Single(y => y.Good == x.Good).Name).Distinct().ToList() is { Count: > 0 } goods
            ? $" ! {what} {story.NamesOf(goods)}." : null;
        return Of("Short of", x => x == EconomyCodes.Short) + Of("Work waits for", x => x != EconomyCodes.Short);
    }

    private IEnumerable<ListAction> About(string? officer) => officer is null ? [] : [new($"About {story.NameOf(officer)}", new(Place.Person, officer, ""))];
}
