namespace Maritime;

/// <summary>The second file shape, as written. See contracts/README.md.</summary>
public sealed record ScenarioV2(
    int SchemaVersion,
    IReadOnlyDictionary<string, string> Names,
    Government[] Governments,
    Faction[] Factions,
    Station[] Stations,
    Route[] Routes,
    FleetEntry[] Fleets,
    Ship[] Escorts,
    Character[] Characters,
    Post[] Posts,
    Fixture? Fixture = null)
{
    public const int Version = 2;
}

/// <summary>The leader is a character who may be a ship or a person at a station.</summary>
public sealed record Government(string Id, string? Leader);
public sealed record Faction(string Id, string Government);

/// <summary>Fuel in whole tonnes. The reserve is what the station keeps back from departing ships.</summary>
public sealed record Station(string Id, string Government, int Fuel, int FuelReserve);
public sealed record FleetEntry(string Id, string Government);

/// <summary>One speed, and the fuel use at that speed in thousandths of a tonne per nautical mile.</summary>
public sealed record Ship(string Id, string Fleet, string Station, int SpeedKnots, int BurnMilliPerNm);

/// <summary>Exactly one of Escort and Station is present. With Escort, the character is that ship.</summary>
public sealed record Character(string Id, string Government, string[] Factions, string? Escort = null, string? Station = null);

/// <summary>Command of one station or one fleet. Only a character who is a ship can hold it.</summary>
public sealed record Post(string Id, string Kind, string Of, string? Holder)
{
    public const string StationKind = "station";
    public const string FleetKind = "fleet";
}

/// <summary>Scripted events for tests. Published data never contains them.</summary>
public sealed record Fixture(Convoy[] Convoys, ConvoyPromise[] Promises, Meeting[] Meetings, Disruption[] Disruptions);
public sealed record Convoy(string Id, string Fleet, string From, string To, string[] Escorts);

/// <summary>One post promises another a number of escorts by a minute.</summary>
public sealed record ConvoyPromise(string Id, string Convoy, string By, string To, int Escorts, int Deadline);

/// <summary>One character's commitment to meet another.</summary>
public sealed record Meeting(string Id, string Station, int Start, string By, string To);

/// <summary>Does nothing until a script activates it.</summary>
public sealed record Disruption(string Id, string Convoy, int Delay);
