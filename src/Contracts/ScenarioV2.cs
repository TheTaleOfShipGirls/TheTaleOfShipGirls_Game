namespace Maritime;

/// <summary>The second file shape, as written, and the third, which adds abilities. See contracts/README.md.</summary>
/// <param name="Fitness">Exactly in version 3. So is NewsDelay.</param>
/// <param name="NewsDelay">Minutes until news reach whoever was not there.</param>
/// <param name="HistoryDays">Whole days of the record that a campaign keeps, 30 if there is none. Only in version 3.</param>
/// <param name="Agreements">Whose warships may use the stations of another government at the start. Only in version 3.</param>
/// <param name="StayKnots">Lying in some waters for a day burns what a day at this speed does, 8 if there is none. Only in version 3.</param>
/// <param name="Orders">What a leader orders by herself from some day on, once. Only with an economy.</param>
/// <param name="Wars">Who is at war from some day on. Only with an economy.</param>
/// <param name="Battle">The figures of battles. Without them enemies who meet do nothing to each other. Only with an economy.</param>
/// <param name="Economy">Null if stations only have fuel, which nothing refills. Only in version 3.</param>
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
    Fixture? Fixture = null,
    Fitness? Fitness = null,
    int? NewsDelay = null,
    int? HistoryDays = null,
    EconomyBlock? Economy = null,
    Agreement[]? Agreements = null,
    int? StayKnots = null,
    DatedOrder[]? Orders = null,
    War[]? Wars = null,
    BattleBlock? Battle = null)
{
    public const int Version = 2, WithAbilities = 3;
}

/// <summary>How much each ability counts in a post, in tenths. Those of one post add up to ten.</summary>
/// <param name="Effect">What the fitness of a commander changes. Without it nothing.</param>
public sealed record Fitness(FleetWeights Fleet, StationWeights Station, FitnessEffect? Effect = null);

/// <summary>A better commander of a station lets more cargo leave in a day, one of a fleet has its warships take less fuel. A worse one the opposite.</summary>
/// <param name="Reference">The fitness in tenths at which nothing changes.</param>
/// <param name="Station">Thousandths for each whole point away from it.</param>
/// <param name="Fleet">The same for fuel.</param>
/// <param name="Most">The greatest change up or down, in thousandths.</param>
/// <param name="Vacant">The fitness that a vacant post counts with. Null for the reference.</param>
public sealed record FitnessEffect(int Reference, int Station, int Fleet, int Most, int? Vacant = null);
public sealed record FleetWeights(int Tactics, int Logistics);
public sealed record StationWeights(int Logistics, int Administration);

/// <summary>Each from 1 to 20.</summary>
public sealed record Abilities(int Tactics, int Logistics, int Administration);

/// <summary>The leader is a character who may be a ship or a person at a station.</summary>
/// <param name="ShipNames">For the ships that its yards finish, in this order. Only in version 3.</param>
public sealed record Government(string Id, string? Leader, string[]? ShipNames = null);

/// <summary>There is no order for war or peace yet, and no end.</summary>
/// <param name="Sides">Two governments.</param>
/// <param name="Day">They are at war from its first minute on. From 2.</param>
public sealed record War(string[] Sides, int Day);

/// <summary>The warships of the guest may use all stations of the host.</summary>
public sealed record Agreement(string Host, string Guest);

/// <summary>Tried after the close of each of these days, until it was carried out once.</summary>
/// <param name="Office">A leader's.</param>
/// <param name="UntilDay">The last day. Null if there is none.</param>
public sealed record DatedOrder(string Id, string Office, int FromDay, WrittenEffect Effect, int? UntilDay = null);

/// <summary>The same words as in an <see cref="EventEffect"/>, as a file has them.</summary>
public sealed record WrittenEffect(string Module, string Command, IReadOnlyDictionary<string, string> Values)
{
    public EventEffect AsWritten() => new(Module, Command, [.. Values.Select(x => new EffectValue(x.Key, x.Value))]);
}

public sealed record Faction(string Id, string Government);

/// <summary>Fuel in whole tonnes. The reserve is what the station keeps back from departing ships. With an economy its class says both.</summary>
/// <param name="Zone">The sea zone of its waters. Needed in a scenario with a war.</param>
public sealed record Station(string Id, string Government, int? Fuel = null, int? FuelReserve = null, string? Zone = null);
public sealed record FleetEntry(string Id, string Government);

/// <summary>One speed, and the fuel use at that speed in thousandths of a tonne per nautical mile.</summary>
/// <param name="Class">What she is in a battle. Needed in a scenario with a war.</param>
public sealed record Ship(string Id, string Fleet, string Station, int SpeedKnots, int BurnMilliPerNm, string? Class = null);

/// <summary>Exactly one of Escort and Station is present. With Escort, the character is that ship.</summary>
/// <param name="Abilities">In version 3 for everyone with a ship.</param>
/// <param name="Picture">The name of a picture that a host may have. It never affects a result.</param>
public sealed record Character(string Id, string Government, string[] Factions, string? Escort = null, string? Station = null,
    Abilities? Abilities = null, string? Picture = null);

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
