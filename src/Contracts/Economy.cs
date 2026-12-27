namespace Maritime;

/// <summary>
/// Everything the economy knows about goods, stations' classes and hulls. It is data: no rule names a good or a class.
/// Amounts are whole units, tonnes for most goods. A good that a list leaves out counts as 0.
/// </summary>
/// <param name="ShipGood">What ships burn.</param>
/// <param name="WorkGood">A station short of this good does no work that day.</param>
/// <param name="Works">Null if no station turns one good into another. The project and the awakening can be absent as well.</param>
public sealed record EconomyPlan(string[] Goods, string ShipGood, string WorkGood, StationClass[] Classes, HullClass[] Hulls,
    WorksRecipe? Works = null, ProjectTerms? Project = null, GoodPrice? Awakening = null, GoodLabel[]? Labels = null);

/// <summary>How a good is shown. No rule reads it, so it may change under a saved campaign.</summary>
/// <param name="Unit">Null for tonnes.</param>
public sealed record GoodLabel(string Good, string Name, string? Unit = null);

/// <summary>The part of a scenario that makes stocks change each day.</summary>
/// <param name="Stations">One entry for every station of the scenario.</param>
public sealed record EconomyBlock(EconomyPlan Plan, EconomyStation[] Stations);

/// <param name="Makes">A day, up to the full mark.</param>
/// <param name="Uses">A day, down to nothing.</param>
/// <param name="Reserve">What cargo and departing ships must leave, at the start.</param>
/// <param name="WorksPerDay">The most the works put out in a day. The works run in whole batches of the recipe.</param>
public sealed record StationClass(string Id, IReadOnlyDictionary<string, long> Makes, IReadOnlyDictionary<string, long> Uses,
    IReadOnlyDictionary<string, long> Opening, IReadOnlyDictionary<string, long> Reserve, IReadOnlyDictionary<string, long> Full,
    bool HasYard, long WorksPerDay);

/// <summary>One batch.</summary>
public sealed record WorksRecipe(string Input, long InputAmount, string Output, long OutputAmount);

/// <param name="AfterProject">For a hull laid down once the government's project has ended.</param>
public sealed record HullClass(string Id, string Material, BuildTerms Terms, BuildTerms AfterProject);
public sealed record BuildTerms(int Days, long PerDay);

/// <summary>The project takes these days and then gives one station this much of a good.</summary>
public sealed record ProjectTerms(int Days, string Good, long Amount);
public sealed record GoodPrice(string Good, long Amount);

/// <summary>A station and its figures. They stay with the station, whoever holds it later.</summary>
/// <param name="Makes">Its own figure for each good named here. The class's figure holds for the others.</param>
/// <param name="WorksPerDay">Its own figure, or null for the class's.</param>
/// <param name="Opening">Its own stock at the start for each good named here. The class's figure holds for the others.</param>
public sealed record EconomyStation(string Id, string Class, IReadOnlyDictionary<string, long>? Makes = null, long? WorksPerDay = null,
    IReadOnlyDictionary<string, long>? Opening = null);

/// <summary>What happened in the economy. The module hands it out and keeps none.</summary>
/// <param name="Of">The station, convoy or government concerned.</param>
/// <param name="Hull">The class of a finished hull.</param>
/// <param name="Ship">The cargo ship that was lost, if the rest of her convoy sails on or went before her.</param>
public sealed record EconomyEntry(long Day, string Code, string Of, string? Good = null, long Amount = 0, string? Hull = null, string? Ship = null);

/// <summary>What an office may read of a station of its government. News take time, so it can be older than what is there now.</summary>
/// <param name="Day">The day whose close the figures are from, 0 for the start. Null if the scenario has no economy.</param>
/// <param name="IsPresent">The figures are those of this minute. Otherwise the stock of the fuel is what the last ship left that sailed since and was heard of. Her report says it, so it can lack what others took before her.</param>
public sealed record StationReading(StationId Station, long? Day, bool IsPresent, IReadOnlyList<GoodReading> Goods, IReadOnlyList<TroubleReading> Troubles, bool HasYard, HullReading? Hull = null);

/// <summary>What a yard builds, as far as the office has heard.</summary>
/// <param name="Class">The class of the hull.</param>
/// <param name="DaysDone">At the close of the day that the reading is from. 0 for a hull that was laid down since.</param>
public sealed record HullReading(string Class, string Fleet, int DaysDone, int Days);

/// <param name="Station">It receives the yield.</param>
/// <param name="DaysDone">All of them once it has ended.</param>
public sealed record ProjectReading(StationId Station, int DaysDone, int Days, string Good, long Amount);

/// <param name="Name">The identifier, if the scenario gives no name.</param>
/// <param name="Day">The last closed day that the stock contains. Later than that of the reading if a ship was heard to sail since. Null without an economy.</param>
/// <param name="Reserve">What it keeps back from ships and cargo, as far as the office has heard.</param>
/// <param name="Full">Up to here the station makes more. Null without an economy.</param>
/// <param name="Makes">A day, as long as there is room. What the works put out is not in it.</param>
/// <param name="Uses">A day. What the works take is not in it.</param>
/// <param name="WorksTake">A day, if nothing holds the works up.</param>
/// <param name="WorksPut">A day, if nothing holds the works up.</param>
/// <param name="IsShipFuel">Ships burn it.</param>
public sealed record GoodReading(string Good, string Name, string Unit, long Stock, long? Day, long Reserve, long? Full, long Makes, long Uses,
    long WorksTake, long WorksPut, bool IsShipFuel);

/// <summary>A good that a station will lack, or lacks.</summary>
/// <param name="Day">The first day that closes with too little. It can be past already, if no news of that has come.</param>
public sealed record ShortDay(string Good, long Day);

/// <param name="Code">SHORT, WORKS_WAITING or YARD_WAITING.</param>
/// <param name="Good">What is missing.</param>
/// <param name="Since">The first day that closed with it.</param>
public sealed record TroubleReading(string Code, string Good, long Since);

/// <summary>Reasons of a refusal and codes of entries. Those that exist for other orders are in <see cref="OrderCodes"/>.</summary>
public static class EconomyCodes
{
    public const string UnknownGood = "UNKNOWN_GOOD";
    public const string UnknownHullClass = "UNKNOWN_HULL_CLASS";
    public const string CargoReserve = "CARGO_RESERVE";
    /// <summary>The convoy already carries cargo.</summary>
    public const string CargoAboard = "CARGO_ABOARD";
    /// <summary>No cargo ship, one without a name, one named twice, or one that is not in the convoy.</summary>
    public const string CargoShips = "CARGO_SHIPS";
    public const string NoYard = "NO_YARD";
    public const string YardBusy = "YARD_BUSY";
    /// <summary>A hull for a fleet of another government.</summary>
    public const string ForeignFleet = "FOREIGN_FLEET";
    /// <summary>The order names no government.</summary>
    public const string NoGovernment = "NO_GOVERNMENT";
    public const string ProjectTaken = "PROJECT_TAKEN";
    /// <summary>This economy has no project.</summary>
    public const string NoProject = "NO_PROJECT";
    /// <summary>This economy has no price for an awakening.</summary>
    public const string NoAwakening = "NO_AWAKENING";
    public const string MaterialShort = "MATERIAL_SHORT";

    /// <summary>The amount is what was missing that day.</summary>
    public const string Short = "SHORT";
    public const string WorksWaiting = "WORKS_WAITING";
    public const string YardWaiting = "YARD_WAITING";
    public const string CargoReceived = "CARGO_RECEIVED";
    public const string CargoLost = "CARGO_LOST";
    public const string HullComplete = "HULL_COMPLETE";
    public const string ProjectComplete = "PROJECT_COMPLETE";
}
