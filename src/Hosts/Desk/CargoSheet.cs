using static Maritime.Desk.Words;

namespace Maritime.Desk;

/// <summary>What the player has chosen on the sheet for cargo so far.</summary>
public sealed record CargoDraft(string From, string To, string Good, long Amount, bool IsDaily);

/// <param name="Text">How far it is and what it has, or why nothing can go this way.</param>
/// <param name="Draft">The same sheet with this choice.</param>
public sealed record CargoOption(string Id, string Name, string Text, bool IsChosen, CargoDraft Draft);

/// <summary>The sheet for one order of cargo, with what it would do.</summary>
/// <param name="Standing">What goes that way every day already, or null.</param>
/// <param name="Results">What the game says that it would do. Empty if it would be refused.</param>
/// <param name="Refusal">Why it cannot be given, or null.</param>
public sealed record CargoSheet(CargoDraft Draft, IReadOnlyList<CargoOption> From, IReadOnlyList<CargoOption> To, IReadOnlyList<CargoOption> Goods,
    string Amount, string? Standing, IReadOnlyList<string> Results, string? Refusal);

/// <param name="State">Waiting, Done, Refused or Replaced.</param>
/// <param name="Why">Of a refusal.</param>
public sealed record CargoOrder(string Key, string State, string What, string Given, string? Why);

/// <param name="Waits">What is ordered for it and acts in the next minute, or null.</param>
public sealed record DailyCargo(string Key, string From, string What, string? Waits, CargoDraft Change);

/// <summary>What the leader ordered, and what sails every day until it is ended.</summary>
public sealed record CargoOrders(IReadOnlyList<CargoOrder> Given, IReadOnlyList<DailyCargo> Daily);

/// <summary>
/// Fills in the sheet for cargo and puts into words what the game says of an order. It works out no result: how long a store lasts comes
/// from the game's forecast. See docs/plans/first-order.md.
/// </summary>
internal sealed class CargoDesk(LeaderFacts facts, Story story)
{
    /// <summary>A sender that can keep it up for so long is proposed before a nearer one that cannot.</summary>
    private const int LongEnough = 60;
    /// <summary>A figure in days beyond this is an estimate, and reads like one.</summary>
    private const int Exact = 20;
    /// <summary>So many are listed, because what sails every day stands below them.</summary>
    private const int NewestOrders = 8;
    private readonly long today = CargoDays.DayOf(story.AsOf);

    /// <summary>Cargo goes to any nation's port but an enemy's, so this code says more here than for a ship.</summary>
    public static string Refusal(string code) => code == OrderCodes.ForeignDestination ? "That port belongs to an enemy." : Words.Refusal(code);

    public static bool HasShips(LeaderFacts facts) => facts.World.Economy?.Plan.Shipping is not null;

    /// <summary>A sheet for cargo to this port.</summary>
    /// <returns>Null if none of her ports has merchant ships and a way there.</returns>
    public CargoDraft? Bring(string to)
    {
        var senders = Senders(to);
        if (senders.Count == 0) return null;
        var good = facts.IsOwnStation(to) ? Wanted(to) : ShipFuel;
        return Fill(senders, to, good);
    }

    /// <summary>A sheet for cargo from this port, to the nearest of hers that needs something, or else the nearest one.</summary>
    public CargoDraft? Send(string from)
    {
        var receivers = Receivers(from);
        var to = receivers.Find(x => facts.IsOwnStation(x.Id) && facts.ShortDays(x.Id)!.Count > 0).Id ?? receivers.Find(x => facts.IsOwnStation(x.Id)).Id ?? receivers.FirstOrDefault().Id;
        return to is null ? null : Fill([(from, 0)], to, facts.IsOwnStation(to) ? Wanted(to) : ShipFuel);
    }

    public CargoSheet Sheet(CargoDraft draft)
    {
        var (from, to, good) = (facts.Read(draft.From)!, draft.To, draft.Good);
        var name = Name(good);
        var senders = Senders(to);
        // For the forecast the game plays a year. So it is asked for this one order only, and the others only whether they are allowed.
        var would = facts.ForecastCargo([Plan(draft)])?[0];
        var refusal = facts.RefusalOfCargo(Command(draft)) ?? would?.Code;
        var now = Standing(draft);
        var standing = now == 0 ? null : draft.IsDaily ? $"{now} {name.Unit} go there every day now. This takes their place." : $"{now} {name.Unit} go there every day already.";
        var before = facts.Orders.Where(x => x.Entry is null && x.Order.Command is SendCargo or SetShipment && WayOf(x.Order.Command) == WayOf(Command(draft))).Select(x => x.Order.Command).LastOrDefault();
        var replaces = before is null ? null : $"Still waiting: {What(before)}. This takes its place.";
        return new(draft,
            [.. senders.Select(x => new CargoOption(x.Id, story.NameOf(x.Id), $"{x.Miles} nmi. {Spare(x.Id, good)}{(facts.RefusalOfCargo(Command(draft with { From = x.Id })) is { } code ? $" {Refusal(code)}" : "")}", x.Id == draft.From, draft with { From = x.Id }))],
            [.. Receivers(draft.From).Select(x => new CargoOption(x.Id, story.NameOf(x.Id), $"{x.Miles} nmi. {(facts.IsOwnStation(x.Id) ? "Yours" : story.NameOf(facts.World.Stations.Single(y => y.Id == x.Id).Government))}.", x.Id == to, draft with { To = x.Id }))],
            [.. from.Goods.Where(x => x.Stock > 0 || x.Good == good).OrderBy(x => x.Name, StringComparer.Ordinal).Select(x => new CargoOption(x.Good, x.Name, Spare(draft.From, x.Good), x.Good == good, draft with { Good = x.Good }))],
            $"{draft.Amount} {name.Unit}",
            standing is null || replaces is null ? standing ?? replaces : $"{standing} {replaces}",
            refusal is null && would is not null ? [.. Results(draft, would)] : [],
            refusal is null ? null : Refusal(refusal));
    }

    public CargoOrders Orders()
    {
        var all = facts.Orders.Where(x => x.Order.Command is SendCargo or SetShipment).ToList();
        var waiting = all.Where(x => x.Entry is null).Select(x => x.Order.Command).ToList();
        // The last one for the same way and good counts. Until its minute no entry says so.
        var last = all.Where(x => x.Entry is null).GroupBy(x => WayOf(x.Order.Command)).Select(x => x.Last().Order).ToList();
        bool IsReplaced(Order order) => !last.Contains(order);
        var given = all.AsEnumerable().Reverse().Take(NewestOrders).Select(x => new CargoOrder($"{x.Order.Issuer}-{x.Order.Number}",
            x.Entry switch { null => IsReplaced(x.Order) ? "Replaced" : "Waiting", OrderCarriedOut => "Done", OrderRefused => "Refused", _ => "Replaced" }, What(x.Order.Command),
            x.Entry is null ? IsReplaced(x.Order) ? "A newer order takes its place" : "Acts in the next minute" : At(x.Entry.Time), x.Entry is OrderRefused no ? Refusal(no.Code) : null));
        var daily = facts.World.Stations.Where(x => facts.IsOwnStation(x.Id)).SelectMany(x => facts.Read(x.Id)!.Shipments.Where(y => y.From == x.Id)).Select(x =>
        {
            var next = waiting.OfType<SetShipment>().LastOrDefault(y => (y.From.Value, y.To.Value, y.Good) == (x.From, x.To, x.Good));
            return new DailyCargo($"{x.From}-{x.To}-{x.Good}", story.NameOf(x.From), $"{Goods(x.Good, x.Amount)} to {story.NameOf(x.To)}",
                next is null ? null : next.Amount == 0 ? "Ends in the next minute. What is at sea still lands." : $"Changes to {Goods(x.Good, next.Amount)} in the next minute.",
                new(x.From, x.To, x.Good, x.Amount, true));
        });
        return new([.. given], [.. daily]);
    }

    /// <summary>Two orders with the same one that act in one minute are one order for the core: the newer takes the place of the older.</summary>
    private static (StationId, StationId, string?) WayOf(Command command) => command switch
    {
        SendCargo send => (send.From, send.To, null),
        SetShipment set => (set.From, set.To, set.Good),
        _ => default
    };

    public string What(Command command) => command switch
    {
        SendCargo send => $"{string.Join(", ", send.Goods.Amounts.Select(x => Goods(x.Key, x.Value)))} from {story.NameOf(send.From.Value)} to {story.NameOf(send.To.Value)}, once",
        SetShipment { Amount: 0 } end => $"No more {Name(end.Good).Name} every day from {story.NameOf(end.From.Value)} to {story.NameOf(end.To.Value)}",
        SetShipment set => $"{Goods(set.Good, set.Amount)} every day from {story.NameOf(set.From.Value)} to {story.NameOf(set.To.Value)}",
        _ => "An order"
    };

    public static Command Command(CargoDraft draft) => draft.IsDaily ? new SetShipment(new(draft.From), new(draft.To), draft.Good, draft.Amount)
        : new SendCargo(new(draft.From), new(draft.To), new([new(draft.Good, draft.Amount)]));

    private static CargoPlan Plan(CargoDraft draft) => new(new(draft.From), new(draft.To), new([new(draft.Good, draft.Amount)]), draft.IsDaily);

    // What is filled in

    private CargoDraft Fill(List<(string Id, int Miles)> senders, string to, string good)
    {
        // The nearest one that can keep it up, which is most often the first that is asked. If none can, the one that can for longest.
        (CargoDraft? Draft, long Days) best = (null, 0);
        foreach (var (id, _) in senders)
        {
            var draft = new CargoDraft(id, to, good, 0, true);
            draft = draft with { Amount = Standing(draft) + Missing(to, good) };
            var days = facts.ForecastCargo([Plan(draft)])?[0] is { Code: null, Lands: not null } would ? (would.Fails?.Day ?? long.MaxValue) - today : -1;
            if (days >= LongEnough) return draft;
            if (best.Draft is null || days > best.Days) best = (draft, days);
        }
        return best.Draft!;
    }

    /// <summary>What it lacks or will lack first. Without a need it is fuel.</summary>
    private string Wanted(string station)
    {
        var trouble = facts.Read(station)!.Troubles.OrderBy(x => x.Since).FirstOrDefault()?.Good;
        return trouble ?? facts.ShortDays(station)!.OrderBy(x => x.Day).FirstOrDefault()?.Good ?? ShipFuel;
    }

    /// <summary>What a day takes more than it brings, in full tens. Of a foreign port nothing is known.</summary>
    private long Missing(string station, string good)
    {
        const long Step = 10;
        if (facts.Read(station) is not { } reading) return Step;
        var here = reading.Goods.Single(x => x.Good == good);
        var (out_, in_) = (reading.Shipments.Where(x => x.Good == good && x.From == station).Sum(x => x.Amount), reading.Shipments.Where(x => x.Good == good && x.To == station).Sum(x => x.Amount));
        var missing = here.Uses + here.WorksTake + out_ - here.Makes - here.WorksPut - in_;
        return Math.Max(1, (missing + Step - 1) / Step) * Step;
    }

    private string ShipFuel => facts.World.Economy!.Plan.ShipGood;

    private long Standing(CargoDraft draft) => facts.Read(draft.From)!.Shipments.FirstOrDefault(x => (x.From, x.To, x.Good) == (draft.From, draft.To, draft.Good))?.Amount ?? 0;

    /// <summary>Her ports with merchant ships from which a way leads there, the nearest first.</summary>
    private List<(string Id, int Miles)> Senders(string to) => [.. facts.World.Stations.Where(x => x.Id != to && facts.IsOwnStation(x.Id) && facts.Read(x.Id)!.ShippingPerDay > 0)
        .Select(x => (x.Id, Miles: facts.Way(x.Id, to)?.Miles ?? -1)).Where(x => x.Miles >= 0).OrderBy(x => x.Miles).ThenBy(x => x.Id, StringComparer.Ordinal)];

    private List<(string Id, int Miles)> Receivers(string from) => facts.Read(from)!.ShippingPerDay == 0 ? [] : [.. facts.World.Stations.Where(x => x.Id != from)
        .Select(x => (x.Id, Miles: facts.Way(from, x.Id)?.Miles ?? -1)).Where(x => x.Miles >= 0).OrderBy(x => x.Miles).ThenBy(x => x.Id, StringComparer.Ordinal)];

    // What it says

    private GoodReading Name(string good) => facts.Read(facts.World.Stations.First(x => facts.IsOwnStation(x.Id)).Id)!.Goods.Single(x => x.Good == good);
    private string Goods(string good, long amount) => Name(good) is var x ? $"{x.Name} {amount} {x.Unit}" : "";

    private string Spare(string station, string good)
    {
        var here = facts.Read(station)!.Goods.Single(x => x.Good == good);
        return $"{Math.Max(0, here.Stock - here.Reserve)} {here.Unit} to spare.";
    }

    private IEnumerable<string> Results(CargoDraft draft, CargoForecast would)
    {
        var (from, to, good) = (story.NameOf(draft.From), story.NameOf(draft.To), Name(draft.Good).Name.ToLowerInvariant());
        yield return would.Lands is { } lands ? $"{(draft.IsDaily ? "The first lands" : "It lands")} on Day {lands}." : "By these figures nothing lands within a year.";
        // A port that could not send what it should is asked about first, because that is the need.
        var mended = would.ReceiverShipments.Where(x => x.Good == draft.Good && x.Without.From != today).ToList();
        foreach (var x in mended)
            yield return x.With.From is not { } full ? $"{to} still cannot send all of its {Goods(x.Good, x.Amount)} a day to {story.NameOf(x.To.Value)} for a whole month on end within a year."
                : $"{(full == today ? "Now" : $"From Day {full}")} {to} can send its {Goods(x.Good, x.Amount)} a day to {story.NameOf(x.To.Value)} in full again{(x.With.FailsAgain is { } again ? $", for {Days(again - full)}" : "")}.";
        if (mended.All(x => x.With.From is null) && would.Receiver.FirstOrDefault(x => x.Good == draft.Good) is { } store && OfReceiver(to, good, store, today, IsComing(draft)) is { } of) yield return of;
        if (draft.IsDaily)
            yield return would.Fails is not { } stop ? $"{from} can send this for a year or longer."
                : stop.Day <= today ? $"{from} cannot send all of it from the first day on: {Why(stop.Code)}." : $"{from} can send all of it for {Days(stop.Day - today)}. Then {Why(stop.Code)}.";
        foreach (var x in would.Sender.Where(x => IsSooner(x.Without, x.With)))
            yield return x.With <= today ? $"{from} itself is then short of {Name(x.Good).Name.ToLowerInvariant()} at once." : $"{from} itself then has {Name(x.Good).Name.ToLowerInvariant()} for only {Days(x.With!.Value - today)}{(x.Without is { } before && before > today ? $" instead of {Days(before - today)}" : "")}.";
        foreach (var x in would.SenderShipments.Where(x => IsSooner(x.Without, x.With)))
            yield return $"Its {Goods(x.Good, x.Amount)} a day to {story.NameOf(x.To.Value)} then {(x.With <= today ? "no longer sail in full" : $"sail in full for only {Days(x.With!.Value - today)}")}{(x.Without is { } before && before > today ? $" instead of {Days(before - today)}" : "")}.";
        if (!facts.IsOwnStation(draft.To)) yield return $"What {to} has is not known.";
        if (would.HasMoreUnknown || would.NotPlayed.Any(x => x.Value != draft.To)) yield return "Ports abroad that send to one of the two count as if they had plenty.";
        if (facts.Orders.Any(x => x.Entry is null && WayOf(x.Order.Command) != WayOf(Command(draft)))) yield return "An order that still waits for the next minute is not counted.";
        yield return $"{(draft.IsDaily ? "What there is to spare is looked at each day. " : "")}All this holds if nothing else changes.";
    }

    /// <summary>Other cargo with the same good is under way to it, or is sent there every day. It can end a shortage before this order lands.</summary>
    private bool IsComing(CargoDraft draft) => facts.Read(draft.To) is { } there
        && (there.Incoming.Any(x => x.Goods.Amounts.ContainsKey(draft.Good)) || there.Shipments.Any(x => x.To == draft.To && x.Good == draft.Good));

    /// <summary>Null where the order says nothing about it. A day is one with whose close it is short, so the landing itself can still be too little.</summary>
    private static string? OfReceiver(string to, string good, GoodForecast store, long today, bool isComing)
    {
        if (store.Without is not { } without) return $"{to} is not short of {good} within a year anyway.";
        if (store.Lands is not { } lands) return null;
        if (without >= lands)
            return store.With is not { } then ? $"{to} then has {good} for a year or longer instead of {Days(without - today)}."
                : Days(then - today) == Days(without - today) ? $"{to} has {good} for {Days(without - today)}, with it or without." : $"{to} then has {good} for {Days(then - today)} instead of {Days(without - today)}.";
        if (store.With <= lands) return $"{(without <= today ? $"{to} stays short of {good}" : $"{to} still runs short of {good} on Day {without}")}. This is too little.";
        return $"From Day {lands} {to} has {good} for {(store.With is { } next ? Days(next - lands) : "a year or longer")}. Until then it {(without > today ? "can be" : isComing ? "can stay" : "stays")} short.";
    }

    /// <summary>And by so much that the texts differ. A few days in many are no news.</summary>
    private bool IsSooner(long? without, long? with) => with is { } then && (without is not { } before || (then < before && Days(then - today) != Days(before - today)));

    private static string Why(string code) => code switch
    {
        EconomyCodes.ShippingCapacity => "more has to leave than its merchant ships load in a day",
        EconomyCodes.ShippingBusy => "another cargo goes there on that day",
        OrderCodes.FuelReserve => "it has too little fuel to spare for the merchant ships",
        _ => "it is down to what it keeps back"
    };

    /// <summary>Of days ahead. Over twenty it is an estimate.</summary>
    internal static string Days(long days) => days > Exact ? $"about {(days + 5) / 10 * 10} days" : Count(days, "day");
}
