using System.Collections.Immutable;

namespace Maritime.Simulation.Government;

/// <summary>The numbers give the order of work within one minute.</summary>
public enum OfficeKind { Leader = 1, Station = 2, Fleet = 3, Person = 4 }

/// <param name="Of">The government, station or fleet it directs. A person acts only for herself.</param>
public sealed record Office(string Id, OfficeKind Kind, string Of, string Government);

/// <summary>Who may order what. Fixed facts of the scenario. Empty for a v1 world.</summary>
public sealed class Offices
{
    private readonly ImmutableSortedDictionary<string, Office> offices;
    private readonly ImmutableSortedDictionary<string, string> convoys, governments, posts, leaders;

    public Offices(ScenarioV2? file)
    {
        // Stations and fleets have a government. Convoys have a fleet. Ships have one too, but yards add to them.
        governments = Sorted(file is null ? [] : file.Stations.Select(x => (x.Id, x.Government))
            .Concat(file.Fleets.Select(x => (x.Id, x.Government))));
        convoys = Sorted(file?.Fixture?.Convoys.Select(x => (x.Id, x.Fleet)) ?? []);
        offices = Sorted(file is null ? [] : file.Governments
            .Select(x => new Office(LeaderOf(x.Id), OfficeKind.Leader, x.Id, x.Id))
            .Concat(file.Posts.Select(x => new Office(x.Id,
                x.Kind == Post.StationKind ? OfficeKind.Station : OfficeKind.Fleet, x.Of, governments[x.Of])))
            .Concat(file.Characters.Select(x => new Office(x.Id, OfficeKind.Person, x.Id, x.Government)))
            .Select(office => (office.Id, office)));
        posts = Sorted(file is null ? [] : file.Posts.Select(x => (x.Of, x.Id)));
        leaders = Sorted(file is null ? [] : file.Governments.Where(x => x.Leader is not null).Select(x => (x.Id, x.Leader!)));
    }

    public bool Exist => !offices.IsEmpty;

    /// <summary>A colon never appears in an identifier, so this cannot be anything else.</summary>
    public static string LeaderOf(string government) => $"leader:{government}";

    public Office? Find(string id) => offices.GetValueOrDefault(id);
    /// <summary>The post that commands a station or fleet.</summary>
    public string PostOf(string id) => posts[id];
    public string? LeaderIn(string government) => leaders.GetValueOrDefault(government);
    public string GovernmentOf(StationId station) => governments[station.Value];
    public string GovernmentOf(FleetId fleet) => governments[fleet.Value];

    /// <summary>Every office but those of persons.</summary>
    public IEnumerable<string> Posts => offices.Values.Where(x => x.Kind != OfficeKind.Person).Select(x => x.Id);

    public bool IsLeaders(string id) => Find(id) is { Kind: OfficeKind.Leader };

    public bool HasGovernment(string id) => Find(LeaderOf(id)) is not null;

    /// <summary>The offices at a station that see the ships of a fleet come and go. In a port of another government its leader hears of them too.</summary>
    public string[] HostsOf(StationId station, FleetId fleet) => GovernmentOf(station) == GovernmentOf(fleet) ? [PostOf(station.Value)] : [PostOf(station.Value), LeaderOf(GovernmentOf(station))];

    /// <summary>The offices that are told of every movement and delay of a fleet.</summary>
    public string[] MoversOf(FleetId fleet) => [PostOf(fleet.Value), LeaderOf(GovernmentOf(fleet))];

    /// <summary>The record names an order by its office and the number that the office gave it.</summary>
    public static string Reference(Order order) => $"{order.Issuer}/{order.Number}";
    public static string IssuerOf(string reference) => reference[..reference.LastIndexOf('/')];

    /// <summary>What an order is about. Two orders of one office about the same subject exclude each other, unless they keep back different goods, send cargo to different stations, set different shipments send a fleet from different stations or call it back from different waters.</summary>
    public static (string Kind, string Id) Subject(Command command) => command switch
    {
        SailConvoy sail => ("convoy", sail.Convoy.Value),
        DispatchEscort dispatch => ("escort", dispatch.Escort.Value),
        // Both take all ships of the fleet in one port.
        MoveFleet move => ("move", move.Fleet.Value),
        StayAt stay => ("move", stay.Fleet.Value),
        RecallFleet recall => ("recall", recall.Fleet.Value),
        SetFuelReserve reserve => ("station", reserve.Station.Value),
        SetReserve reserve => ("station", reserve.Station.Value),
        LayDownHull lay => ("yard", lay.Station.Value),
        BeginProject begin => ("project", begin.Station.Value),
        SendCargo send => ("cargo", send.From.Value),
        SetShipment set => ("shipment", set.From.Value),
        SetFleetPriority priority => ("fleet", priority.Fleet.Value),
        SetFleetDelegation delegation => ("delegation", delegation.Fleet.Value),
        SetAccess access => ("access", access.Guest),
        AppointOfficer appoint => ("officer", appoint.Officer),
        AnswerLetter answer => ("letter", answer.Letter),
        _ => throw new NotSupportedException(command.GetType().Name)
    };

    /// <summary>The subject must exist.</summary>
    /// <param name="fleetOf">The fleet of a ship.</param>
    public bool MayOrder(string id, Command command, Func<EscortId, FleetId> fleetOf)
    {
        var subject = Subject(command).Id;
        return Find(id) is { } office && command switch
        {
            SailConvoy => office.Kind == OfficeKind.Fleet && office.Of == convoys[subject],
            DispatchEscort dispatch => office.Kind == OfficeKind.Fleet && office.Of == fleetOf(dispatch.Escort).Value,
            MoveFleet or StayAt or RecallFleet => office.Kind == OfficeKind.Fleet && office.Of == subject,
            SetFuelReserve or SetReserve or LayDownHull or SendCargo or SetShipment => office.Kind == OfficeKind.Station && office.Of == subject,
            SetFleetPriority or SetFleetDelegation or BeginProject => office.Kind == OfficeKind.Leader && office.Of == governments[subject],
            AppointOfficer appoint => office.Kind == OfficeKind.Leader && office.Government == Find(appoint.Post)!.Government,
            SetAccess => office.Kind == OfficeKind.Leader,
            // Whose letter it is, the letter says.
            AnswerLetter => true,
            _ => false
        };
    }

    private static ImmutableSortedDictionary<string, T> Sorted<T>(IEnumerable<(string Id, T Value)> items) =>
        items.ToImmutableSortedDictionary(x => x.Id, x => x.Value, StringComparer.Ordinal);
}
