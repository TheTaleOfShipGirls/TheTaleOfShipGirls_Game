namespace Maritime;

/// <summary>
/// Everything the economy knows about goods, stations' classes and hulls. It is data: no rule names a good or a class.
/// Amounts are whole units, tonnes for most goods. A good that a list leaves out counts as 0.
/// </summary>
/// <param name="ShipGood">What ships burn.</param>
/// <param name="WorkGood">A station short of this good does no work that day.</param>
/// <param name="Works">Null if no station turns one good into another. The project and the awakening can be absent as well.</param>
public sealed record EconomyPlan(string[] Goods, string ShipGood, string WorkGood, StationClass[] Classes, WorksRecipe? Works,
    HullClass[] Hulls, ProjectTerms? Project, GoodPrice? Awakening);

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
public sealed record EconomyStation(string Id, string Class, IReadOnlyDictionary<string, long>? Makes = null, long? WorksPerDay = null);

/// <summary>What happened in the economy. The module hands it out and keeps none.</summary>
/// <param name="Of">The station, convoy or government concerned.</param>
/// <param name="Hull">The class of a finished hull.</param>
/// <param name="Ship">The cargo ship that was lost, if the rest of her convoy sails on or went before her.</param>
public sealed record EconomyEntry(long Day, string Code, string Of, string? Good = null, long Amount = 0, string? Hull = null, string? Ship = null);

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
