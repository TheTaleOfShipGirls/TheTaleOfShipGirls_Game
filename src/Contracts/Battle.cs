using System.Collections.Immutable;

namespace Maritime;

/// <summary>The campaign's own random streams, as a battle sees them. Immutable: the campaign keeps what comes back.</summary>
public interface IBattleDraws
{
    /// <summary>A uniform value from 0 up to, but excluding, the bound.</summary>
    (int Value, IBattleDraws Next) Draw(string stream, int bound);
}

/// <summary>The figures of the outcome rule. They are data, and no rule names a kind of ship or a layer. Only the spread of one ship's loss is fixed: from nothing to twice the average.</summary>
/// <param name="Minutes">From the start to the result.</param>
/// <param name="AircraftFire">What one aircraft aboard adds to the fire of her ship.</param>
/// <param name="AircraftLayers">The layers aircraft can reach. Aboard a ship they count only if the enemy has something there.</param>
/// <param name="LuckLeast">Permille of a side's strength.</param>
/// <param name="LuckMost">Permille of a side's strength. Just out of reach.</param>
/// <param name="LossMost">Percent of full hull points that the ships of a hopeless side lose on average.</param>
/// <param name="LossEven">The same for both sides of an even fight.</param>
/// <param name="Layers">The layers each kind of ship may be in.</param>
public sealed record BattleRules(int Version, int Minutes, int AircraftFire, ImmutableArray<string> AircraftLayers, int LuckLeast, int LuckMost,
    int LossMost, int LossEven, ImmutableSortedDictionary<string, ImmutableArray<string>> Layers);

/// <summary>What a scenario says about battles. No figure of it is in the code.</summary>
/// <param name="LatestEndMinutes">After the start. A day at most.</param>
/// <param name="Weapons">By name.</param>
/// <param name="Classes">What a ship is in a battle, by the name that <see cref="Ship.Class"/> uses.</param>
/// <param name="Guns">Null if no station has any.</param>
public sealed record BattleBlock(OutcomeFigures Rules, int LatestEndMinutes, BattleArea Area, IReadOnlyDictionary<string, WeaponFigures> Weapons,
    IReadOnlyDictionary<string, ClassFigures> Classes, GunFigures? Guns = null);

/// <summary>As in <see cref="BattleRules"/>. The layers follow from the classes and the guns.</summary>
public sealed record OutcomeFigures(int Version, int Minutes, int AircraftFire, string[] AircraftLayers, int LuckLeast, int LuckMost, int LossMost, int LossEven);

/// <summary>As in <see cref="BattleWeapon"/>.</summary>
public sealed record WeaponFigures(string Type, string TargetLayer, int MostRange, int Reload, int Base, int Falloff, int Damage, int PenetrationNear, int PenetrationFar, int Critical);

/// <param name="Class">What the enemy sees her as.</param>
/// <param name="Weapons">The salvos of each.</param>
public sealed record ClassFigures(string Kind, string Class, string Layer, int HullPoints, IReadOnlyDictionary<string, int> Weapons, int Aircraft = 0);

/// <param name="StationClasses">Every station of these classes has guns ashore, whoever holds it.</param>
public sealed record GunFigures(string[] StationClasses, string Kind, string Class, string Layer, int HullPoints, IReadOnlyDictionary<string, int> Weapons);

/// <summary>
/// Everything a battle is told. The simple battle checks or ignores much of it. A battle that plays out minute by minute needs
/// the rest, and the campaign does not have to change for it. Distances are metres from the south-west corner.
/// </summary>
/// <param name="Id">New for every battle and never used again.</param>
public sealed record BattleRequest(string Id, int RulesVersion, SimTime Start, SimTime LatestEnd, BattleArea Area, ImmutableArray<BattleExit> Exits,
    BattleConditions Conditions, ImmutableArray<BattleSide> Sides, ImmutableArray<BattleUnit> Units, ImmutableArray<EarlierContact> EarlierContacts);

public sealed record BattleArea(int Width, int Height);
/// <param name="LeadsTo">A route or station. Only handed on.</param>
public sealed record BattleExit(string Id, string Side, int X, int Y, string LeadsTo);
/// <param name="SensorPercent">For each kind of sensor. One that is absent counts as 100.</param>
public sealed record BattleConditions(ImmutableSortedDictionary<string, int> SensorPercent);
/// <summary>What a side knew of a ship before the battle.</summary>
public sealed record EarlierContact(string Side, string Unit, int X, int Y, SimTime ObservedAt, string Level);

public sealed record BattleSide(string Id, string Government, BattlePolicy Policy);
/// <param name="Commander">Her ship, never a person.</param>
/// <param name="CommanderTraits">For each ship that may command.</param>
public sealed record BattlePolicy(BattleDoctrine Doctrine, int ObjectiveWithdraw, BattleOrder Order, string? Commander,
    ImmutableSortedDictionary<string, ImmutableSortedDictionary<string, int>> CommanderTraits, ImmutableArray<string> Succession);
public sealed record BattleDoctrine(ImmutableSortedDictionary<string, int> ClassWeights, int Range, int WithdrawDefault, int WithdrawLeast, int WithdrawMost);
public sealed record BattleOrder(string Posture, ImmutableSortedDictionary<string, int> ClassWeights, int Withdraw, ImmutableArray<BattlePoint> Waypoints);
public sealed record BattlePoint(int X, int Y);

/// <summary>One hull, or guns ashore. Capabilities are resolved before: hull, fittings, training and character.</summary>
/// <param name="Class">What the enemy sees her as.</param>
public sealed record BattleUnit(string Id, string Side, string Force, string Kind, string Class, string Layer, int X, int Y,
    BattleCapabilities Capabilities, BattleCondition Condition, BattleCargo? Cargo, BattleBehaviour Behaviour);
/// <param name="HullPoints">Undamaged.</param>
public sealed record BattleCapabilities(long HullPoints, BattleSpeeds Speed, BattleBurn Burn, ImmutableArray<BattleSensor> Sensors,
    ImmutableSortedDictionary<string, int> Signature, ImmutableArray<BattleWeapon> Weapons, BattleArmour Armour, int TorpedoProtection, int Evasion,
    int FireBonus, int ClassifyBonus);
/// <summary>Metres a minute. Both 0 means that it cannot move, such as guns ashore: it is never driven off or sunk, only silenced.</summary>
public sealed record BattleSpeeds(int Cruise, int Flank);
/// <summary>Kilograms of fuel a minute.</summary>
public sealed record BattleBurn(int Stop, int Cruise, int Flank);
public sealed record BattleSensor(string Kind, int Range, string Detects);
public sealed record BattleArmour(int Belt, int Deck, int Ends);
/// <param name="Reload">Minutes.</param>
/// <param name="Base">Permille of a hit at the shortest range.</param>
/// <param name="Group">Weapons of one group share its salvos.</param>
public sealed record BattleWeapon(string Kind, string Type, string TargetLayer, int MostRange, int Reload, int Base, int Falloff, int Damage,
    int PenetrationNear, int PenetrationFar, int Critical, int Group);
/// <summary>What changes in a battle. The same on the way in and on the way out.</summary>
/// <param name="Fuel">Kilograms.</param>
/// <param name="Salvos">For each group of weapons.</param>
/// <param name="Aircraft">For each type.</param>
public sealed record BattleCondition(long HullPoints, long Fuel, ImmutableSortedDictionary<int, int> Salvos, ImmutableSortedDictionary<string, int> Aircraft,
    long AviationFuel, long Ordnance, int TorpedoProtection);
/// <summary>Handed back or lost with the ship, never read.</summary>
public sealed record BattleCargo(ImmutableSortedDictionary<string, long> Goods);
/// <param name="Personality">Null for a ship that has not awakened.</param>
public sealed record BattleBehaviour(string Role, int OffsetX, int OffsetY, ImmutableSortedDictionary<string, int>? Personality);

/// <summary>Something the campaign changes in a running battle.</summary>
/// <param name="Number">From 1 for each battle, without a gap. One already applied is ignored.</param>
public sealed record BattleChange(long Number, string Kind, SimTime Effective);

/// <param name="Codes">Empty if the battle has started. Otherwise nothing has changed.</param>
/// <param name="NextWake">Null if refused.</param>
public sealed record BattleStarted(ImmutableArray<string> Codes, SimTime? NextWake, ImmutableArray<BattleNews> News);

/// <param name="Codes">Empty if the battle went on. Otherwise nothing has changed.</param>
/// <param name="EndReason">Null while it lasts.</param>
/// <param name="Now">The last minute the battle has finished. 0 if there is no such battle.</param>
/// <param name="NextWake">Null if refused or ended.</param>
public sealed record BattleAdvanced(ImmutableArray<string> Codes, string? EndReason, SimTime Now, SimTime? NextWake,
    ImmutableArray<BattleRecord> Records, ImmutableArray<BattleNews> News);

/// <summary>The truth, for the campaign alone. No side may be shown one.</summary>
/// <param name="Seq">From 1 for each battle, without a gap.</param>
public abstract record BattleRecord(string Battle, int Seq, SimTime Time);
/// <param name="Cause">The kind of weapon, or <see cref="BattleWords.Aircraft"/>.</param>
/// <param name="Credited">The enemy ship.</param>
/// <param name="LastWithdrawal">When she could last have left. The simple battle always says its start.</param>
/// <param name="Lost">What went down with her.</param>
public sealed record UnitSunk(string Battle, int Seq, SimTime Time, string Unit, int X, int Y, string Cause, string Credited, SimTime LastWithdrawal,
    BattleCondition Lost, BattleCargo? Cargo) : BattleRecord(Battle, Seq, Time);
/// <param name="Exit">Null for a ship that did not leave the water.</param>
/// <param name="Remaining">Replaces the ship's condition. Nothing is to be subtracted. 0 hull points: it cannot move and was silenced.</param>
public sealed record UnitReleased(string Battle, int Seq, SimTime Time, string Unit, string? Exit, int X, int Y, string Reason,
    BattleCondition Remaining, BattleCargo? Cargo) : BattleRecord(Battle, Seq, Time);
public sealed record BattleEnded(string Battle, int Seq, SimTime Time, string Reason, long Minutes, ImmutableSortedDictionary<string, UnitTotals> Totals)
    : BattleRecord(Battle, Seq, Time);
/// <param name="Hits">0 in the simple battle, like the damage credited.</param>
public sealed record UnitTotals(int SalvosFired, int Hits, long DamageCredited, long DamageTaken);

/// <summary>What one side learns. An enemy appears only by the number of a contact.</summary>
/// <param name="Time">When it happened, not when anyone reads of it.</param>
public abstract record BattleNews(string Side, SimTime Time);
public sealed record BattleBegun(string Side, SimTime Time, ImmutableArray<string> OwnUnits) : BattleNews(Side, Time);
public sealed record ContactNew(string Side, SimTime Time, int Contact, string Layer, int X, int Y, string Class) : BattleNews(Side, Time);
public sealed record OwnUnitSunk(string Side, SimTime Time, string Unit, int X, int Y, string WeaponType) : BattleNews(Side, Time);
public sealed record EnemySunkObserved(string Side, SimTime Time, int Contact) : BattleNews(Side, Time);
public sealed record OwnUnitLeft(string Side, SimTime Time, string Unit, int X, int Y) : BattleNews(Side, Time);
public sealed record OwnUnitReport(string Side, SimTime Time, string Unit, string Occasion, long HullPoints, long Fuel,
    ImmutableSortedDictionary<int, int> Salvos) : BattleNews(Side, Time);
/// <param name="AsKnown">How it ended, as far as this side can tell.</param>
public sealed record BattleOver(string Side, SimTime Time, string AsKnown, ImmutableArray<string> OwnUnits) : BattleNews(Side, Time);

/// <summary>Words in records, news and changes.</summary>
public static class BattleWords
{
    /// <summary>The role of a ship that sails as part of a convoy. She does not fight.</summary>
    public const string Convoy = "convoy";

    // Why a battle ended.
    public const string ForceEnd = "FORCE_END";
    public const string MaxEnd = "MAX_END";
    public const string SideAbsent = "SIDE_ABSENT";
    public const string Quiet = "QUIET";

    // Changes. The first of them is ForceEnd.
    public const string Reinforcement = "REINFORCEMENT";
    public const string OrderChange = "ORDER_CHANGE";
    public const string Recall = "RECALL";

    // Why a ship was released.
    public const string Withdrew = "WITHDREW";
    public const string StillThere = "BATTLE_ENDED";

    // When a ship reports.
    public const string Left = "LEFT";
    public const string Over = "BATTLE_OVER";

    // How a side sees the end, besides Quiet.
    public const string OwnForceGone = "OWN_FORCE_GONE";
    public const string TimeLimit = "TIME_LIMIT";
    public const string NotKnown = "NOT_KNOWN";

    /// <summary>What sinks a ship, if it was no weapon of a ship.</summary>
    public const string Aircraft = "aircraft";
    public const string Bomb = "bomb";
}

/// <summary>Reasons of a refusal.</summary>
public static class BattleCodes
{
    /// <summary>Two sides, exits or ships of one name, or a battle that is still running.</summary>
    public const string DuplicateId = "DUPLICATE_ID";
    public const string UnitOutsideArea = "UNIT_OUTSIDE_AREA";
    public const string ExitOutsideArea = "EXIT_OUTSIDE_AREA";
    public const string HullNotPositive = "HP_NOT_POSITIVE";
    public const string NegativeStock = "NEGATIVE_STOCK";
    public const string LayerNotAllowed = "LAYER_NOT_ALLOWED";
    public const string CommanderNotInSide = "COMMANDER_NOT_IN_SIDE";
    public const string SideWithoutExit = "SIDE_WITHOUT_EXIT";
    public const string EndNotAfterStart = "END_NOT_AFTER_START";
    public const string ContactNotEarlier = "INITIAL_CONTACT_NOT_EARLIER";
    public const string SideCount = "SIDE_COUNT";
    public const string UnknownSide = "UNKNOWN_SIDE";
    /// <summary>An earlier contact with a ship that is not in the battle.</summary>
    public const string UnknownUnit = "UNKNOWN_UNIT";
    /// <summary>A part or a name is missing. Nothing else was checked.</summary>
    public const string Incomplete = "REQUEST_INCOMPLETE";
    /// <summary>A figure the outcome is made of is negative, too large or impossible.</summary>
    public const string FigureRange = "FIGURE_RANGE";
    public const string RulesVersion = "RULES_VERSION";

    /// <summary>Never started, or ended.</summary>
    public const string UnknownBattle = "UNKNOWN_BATTLE";
    public const string ToMinuteRange = "TO_MINUTE_RANGE";
    public const string EffectiveMinuteRange = "EFFECTIVE_MINUTE_RANGE";
    public const string ChangeGap = "CHANGE_GAP";
    /// <summary>Part of the contract, but this battle cannot do it yet.</summary>
    public const string ReservedChangeKind = "RESERVED_CHANGE_KIND";
    public const string UnknownChangeKind = "UNKNOWN_CHANGE_KIND";
}
