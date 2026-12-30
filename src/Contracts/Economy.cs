using System.Collections.Immutable;

namespace Maritime;

/// <summary>An amount of each of some goods. Two of them are equal if they name the same amounts.</summary>
public sealed class GoodAmounts : IEquatable<GoodAmounts>
{
    /// <exception cref="ArgumentException">A good is there twice.</exception>
    public GoodAmounts(IEnumerable<KeyValuePair<string, long>> amounts)
    {
        var sorted = ImmutableSortedDictionary.CreateBuilder<string, long>(StringComparer.Ordinal);
        foreach (var (good, amount) in amounts) sorted.Add(good, amount);
        Amounts = sorted.ToImmutable();
    }

    /// <summary>In the order of their names.</summary>
    public ImmutableSortedDictionary<string, long> Amounts { get; }

    public bool Equals(GoodAmounts? other) => other is not null && Amounts.SequenceEqual(other.Amounts);
    public override bool Equals(object? other) => Equals(other as GoodAmounts);
    public override int GetHashCode() => Amounts.Count;
    public override string ToString() => string.Join(", ", Amounts.Select(x => $"{x.Value} {x.Key}"));
}

/// <summary>
/// Everything the economy knows about goods, stations' classes and hulls. It is data: no rule names a good or a class.
/// Amounts are whole units, tonnes for most goods. A good that a list leaves out counts as 0.
/// </summary>
/// <param name="ShipGood">What ships burn.</param>
/// <param name="WorkGood">A station short of this good does no work that day.</param>
/// <param name="Works">Null if no station turns one good into another. The project, the awakening and the shipping can be absent as well.</param>
public sealed record EconomyPlan(string[] Goods, string ShipGood, string WorkGood, StationClass[] Classes, HullClass[] Hulls,
    WorksRecipe? Works = null, ProjectTerms? Project = null, GoodPrice? Awakening = null, GoodLabel[]? Labels = null, ShippingTerms? Shipping = null);

/// <summary>The merchant ships of all stations. They are figures and have no names.</summary>
/// <param name="BurnMilliPerNm">Thousandths of the fuel for each nautical mile, for a whole sailing.</param>
public sealed record ShippingTerms(int SpeedKnots, int BurnMilliPerNm);

/// <summary>How a good is shown. No rule reads it, so it may change under a saved campaign.</summary>
/// <param name="Unit">Null for tonnes.</param>
public sealed record GoodLabel(string Good, string Name, string? Unit = null);

/// <summary>The part of a scenario that makes stocks change each day.</summary>
/// <param name="Stations">One entry for every station of the scenario.</param>
/// <param name="Shipments">Those that stand at the start. For each station the first one listed has the first turn.</param>
public sealed record EconomyBlock(EconomyPlan Plan, EconomyStation[] Stations, Shipment[]? Shipments = null);

/// <summary>A standing shipment: one station sends another this much of a good every day, as far as its stock and its merchant ships allow.</summary>
public sealed record Shipment(string From, string To, string Good, long Amount);

/// <param name="Makes">A day, up to the full mark.</param>
/// <param name="Uses">A day, down to nothing.</param>
/// <param name="Reserve">What cargo and departing ships must leave, at the start.</param>
/// <param name="WorksPerDay">The most the works put out in a day. The works run in whole batches of the recipe.</param>
/// <param name="ShippingPerDay">The most that may leave as cargo in a day, of all goods together. Null for nothing.</param>
/// <param name="FuelForOwnFleets">Warships of other governments take fuel only above this, and above the reserve. Null for no such mark.</param>
public sealed record StationClass(string Id, IReadOnlyDictionary<string, long> Makes, IReadOnlyDictionary<string, long> Uses,
    IReadOnlyDictionary<string, long> Opening, IReadOnlyDictionary<string, long> Reserve, IReadOnlyDictionary<string, long> Full,
    bool HasYard, long WorksPerDay, long? ShippingPerDay = null, long? FuelForOwnFleets = null);

/// <summary>One batch.</summary>
public sealed record WorksRecipe(string Input, long InputAmount, string Output, long OutputAmount);

/// <param name="AfterProject">For a hull laid down once the government's project has ended.</param>
/// <param name="SpeedKnots">With the use of fuel, or neither. Without them a finished hull is only reported and gives no ship.</param>
/// <param name="BurnMilliPerNm">As for a <see cref="Ship"/>.</param>
/// <param name="Battle">The class of the ship in a battle, as for a <see cref="Ship"/>.</param>
public sealed record HullClass(string Id, string Material, BuildTerms Terms, BuildTerms AfterProject, int? SpeedKnots = null, int? BurnMilliPerNm = null, string? Battle = null);
public sealed record BuildTerms(int Days, long PerDay);

/// <summary>The project takes these days and then gives one station this much of a good.</summary>
public sealed record ProjectTerms(int Days, string Good, long Amount);
public sealed record GoodPrice(string Good, long Amount);

/// <summary>A station and its figures. They stay with the station, whoever holds it later.</summary>
/// <param name="Makes">Its own figure for each good named here. The class's figure holds for the others.</param>
/// <param name="WorksPerDay">Its own figure, or null for the class's.</param>
/// <param name="Opening">Its own stock at the start for each good named here. The class's figure holds for the others.</param>
/// <param name="ShippingPerDay">Its own figure, or null for the class's.</param>
/// <param name="FuelForOwnFleets">Its own figure, or null for the class's.</param>
public sealed record EconomyStation(string Id, string Class, IReadOnlyDictionary<string, long>? Makes = null, long? WorksPerDay = null,
    IReadOnlyDictionary<string, long>? Opening = null, long? ShippingPerDay = null, long? FuelForOwnFleets = null);

/// <summary>What happened in the economy. The module hands it out and keeps none.</summary>
/// <param name="Of">The station, convoy or government concerned.</param>
/// <param name="Hull">The class of a finished hull.</param>
/// <param name="Ship">The cargo ship that was lost, if the rest of her convoy sails on or went before her.</param>
public sealed record EconomyEntry(long Day, string Code, string Of, string? Good = null, long Amount = 0, string? Hull = null, string? Ship = null);

/// <summary>What an office may read of a station of its government. News take time, so it can be older than what is there now.</summary>
/// <param name="Day">The day whose close the figures are from, 0 for the start. Null if the scenario has no economy.</param>
/// <param name="IsPresent">The figures are those of this minute. Otherwise a stock is what the last sailing or landing since then left that was heard of. Its report says it, so it can contain what others did before, also what this office has not heard of.</param>
/// <param name="ShippingPerDay">The most that may leave as cargo in a day. 0 if nothing may.</param>
/// <param name="ShippingUsed">How much of that has left on the day that is open, as far as the office has heard. What it does not know of can still refuse an order.</param>
/// <param name="Incoming">Cargo of which the office has heard that it sailed, and not yet that it arrived. The earliest first.</param>
/// <param name="Shipments">Standing shipments of which the office has heard: first those that leave here in the order of their turns, then those that come here.</param>
/// <param name="Unsent">Those from here that sent less than they were set to, or nothing, after the day of these figures had closed.</param>
public sealed record StationReading(StationId Station, long? Day, bool IsPresent, IReadOnlyList<GoodReading> Goods, IReadOnlyList<TroubleReading> Troubles, bool HasYard, HullReading? Hull, long ShippingPerDay, long ShippingUsed, IReadOnlyList<CargoReading> Incoming, IReadOnlyList<Shipment> Shipments,
    IReadOnlyList<UnsentReading> Unsent);

/// <summary>A standing shipment from this station that sent less than it was set to.</summary>
/// <param name="Day">It was due after the close of this day.</param>
/// <param name="Code"><c>SHIPPING_CAPACITY</c>, <c>SHIPPING_BUSY</c> if an order had sent cargo there in that minute, <c>FUEL_RESERVE</c> for the fuel of the voyage, or <c>CARGO_RESERVE</c> for the good itself. Only the first and the last leave a part behind.</param>
/// <param name="Amount">What it was set to at that time. Null after loading an older save, until the next midnight.</param>
/// <param name="Sent">0 if nothing sailed.</param>
public sealed record UnsentReading(StationId To, string Good, long Day, string Code, long? Amount, long Sent);

/// <summary>Cargo on its way to a station.</summary>
public sealed record CargoReading(StationId From, GoodAmounts Goods, SimTime Due);

/// <summary>What a yard builds, as far as the office has heard.</summary>
/// <param name="Class">The class of the hull.</param>
/// <param name="DaysDone">At the close of the day that the reading is from. 0 for a hull that was laid down since.</param>
public sealed record HullReading(string Class, string Fleet, int DaysDone, int Days);

/// <param name="Station">It receives the yield.</param>
/// <param name="DaysDone">All of them once it has ended.</param>
public sealed record ProjectReading(StationId Station, int DaysDone, int Days, string Good, long Amount);

/// <param name="Name">The identifier, if the scenario gives no name.</param>
/// <param name="Day">The last closed day that the stock contains. Later than that of the reading if a ship or cargo was heard to sail or land since. Null without an economy.</param>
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

/// <summary>An order for cargo that somebody thinks of.</summary>
/// <param name="Goods">For every day an amount takes the place of the shipment of that good that stands now, and 0 ends it.</param>
public sealed record CargoPlan(StationId From, StationId To, GoodAmounts Goods, bool IsDaily);

/// <summary>
/// What such an order would do within a year, if nothing else changes, for all that the office has heard. A day is the one with whose close
/// something happens, and null means not within the year. "Without" is without the order.
/// </summary>
/// <param name="Code">Why the order would be refused. Then nothing else is said. A daily one is refused only for its way and its amounts, because its stock is asked at each midnight.</param>
/// <param name="Lands">The day with whose close the first cargo is there. A daily one may first wait until the sender has something to spare. Null if none lands within the year, as for an order that only ends shipments.</param>
/// <param name="Receiver">For each good of the order. Empty if the office may not know what the receiver has.</param>
/// <param name="Fails">When a daily shipment first does not sail in full. Null for a single cargo.</param>
/// <param name="Sender">For each good that the sender lacks within the year, without the order or with it.</param>
/// <param name="SenderShipments">The other standing shipments from the sender, of those that fail within the year without the order or with it.</param>
/// <param name="ReceiverShipments">The same for those that leave the receiver. Empty where <paramref name="Receiver"/> is.</param>
/// <param name="NotPlayed">Stations whose stocks the office does not know and that count as if they had plenty: the receiver, and those that send to one of the two.</param>
/// <param name="HasMoreUnknown">Whether there are others further up, in the shipments that the office has heard of.</param>
public sealed record CargoForecast(string? Code, long? Lands, IReadOnlyList<GoodForecast> Receiver, ShipmentStop? Fails, IReadOnlyList<GoodForecast> Sender,
    IReadOnlyList<ShipmentForecast> SenderShipments, IReadOnlyList<ShipmentRecovery> ReceiverShipments, IReadOnlyList<StationId> NotPlayed, bool HasMoreUnknown);

/// <summary>The first day on which a station is short of a good.</summary>
/// <param name="Without">It can be past, if the station is short already.</param>
/// <param name="With">For a receiver, days before the first cargo of this good is there count only if it is not short on them without the order. If none comes, all days count.</param>
/// <param name="Lands">For a receiver the day on which the first cargo of this good is there. Another good of the order can land weeks before. If <paramref name="Without"/> is earlier, it can be short until then all the same.</param>
public sealed record GoodForecast(string Good, long? Without, long? With, long? Lands = null);
/// <param name="Code">As in an <see cref="UnsentReading"/>.</param>
public sealed record ShipmentStop(long Day, string Good, string Code);
/// <summary>The first day after whose close a shipment does not sail in full.</summary>
public sealed record ShipmentForecast(StationId To, string Good, long Amount, long? Without, long? With);
public sealed record ShipmentRecovery(StationId To, string Good, long Amount, InFull Without, InFull With);
/// <param name="From">After the close of this day and of each of the next 29 it sails in full. The day that is open now if it does so already.</param>
/// <param name="FailsAgain">The first day after that on which it does not.</param>
public sealed record InFull(long? From, long? FailsAgain);

/// <summary>What a leader or the office of a station can act on now.</summary>
public enum AlertKind { ShortNow = 1, ShortSoon = 2, NotSailed = 3, SailedShort = 4, ShipFinished = 5 }

/// <param name="Station">Where it is: for a shipment the one that sends, for a ship her yard.</param>
/// <param name="Day">Short since this day or from this day on, less or nothing sailed after this day, or the ship was finished on it.</param>
/// <param name="Good">Null for a ship.</param>
/// <param name="To">Who waits for the shipment. Null for any other kind, and so is the next one.</param>
/// <param name="Code">Why no more sailed, as in an <see cref="UnsentReading"/>. So are the amount and what was sent.</param>
/// <param name="Ship">Null for any other kind, and for a hull whose class gives no ship.</param>
/// <param name="Hull">The class of the finished hull. Null for any other kind.</param>
public sealed record Alert(AlertKind Kind, StationId Station, long Day, string? Good = null, StationId? To = null, string? Code = null, EscortId? Ship = null, string? Hull = null, long? Amount = null, long? Sent = null);

/// <summary>How a nation stands, for all that its leader's office has heard.</summary>
/// <param name="InNeed">Stations that are short of something.</param>
/// <param name="Shipments">Standing shipments from her stations that were due at the last midnight of which she has heard. One that did not sail and has ended since is not among them.</param>
/// <param name="Sailed">Those of them that sent something.</param>
/// <param name="AtSea">Ships of which she has heard that they sailed, and not yet that they arrived.</param>
public sealed record Overview(int Stations, int InNeed, int Shipments, int Sailed, int Ships, int AtSea, IReadOnlyList<GoodTotal> Goods);

/// <summary>A good in all stations of a nation. The figures of one station are in a <see cref="GoodReading"/>. What is at sea is not in it.</summary>
/// <param name="OldestDay">The oldest day that one of these stocks is from. Null without an economy.</param>
public sealed record GoodTotal(string Good, string Name, string Unit, long Stock, long Makes, long Uses, long WorksTake, long WorksPut, long? OldestDay);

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
    /// <summary>No merchant ships serve this station.</summary>
    public const string NoShipping = "NO_SHIPPING";
    /// <summary>More than may still leave on this day.</summary>
    public const string ShippingCapacity = "SHIPPING_CAPACITY";
    /// <summary>Cargo has left for that station on this day already.</summary>
    public const string ShippingBusy = "SHIPPING_BUSY";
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
