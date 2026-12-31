using System.Collections.Immutable;
using Maritime.Simulation.Government;
using Maritime.Simulation.Intelligence;
using Maritime.Simulation.Kernel;

namespace Maritime.Simulation;

/// <summary>One day that was cut, as it goes into the archive.</summary>
internal sealed record ClosedDay(long Day, string Name, byte[] Content);

/// <summary>
/// Takes the oldest days out of the state at midnight. See docs/adr/0010-how-history-stays-bounded.md.
/// It asks every module which events it still refers to, so it stands above them.
/// </summary>
internal sealed class HistoryRules(Scenario scenario, Offices offices)
{
    /// <summary>Events and entries of the log together. Part of the rules: whoever changes it raises their number.</summary>
    public const int MostRecords = 30_000;
    private const int DefaultDays = 30;

    public long Days { get; } = scenario.Details?.HistoryDays ?? DefaultDays;

    /// <param name="midnight">The first minute of a day, played to its end. That day always stays.</param>
    public (CampaignState State, ImmutableList<ClosedDay> Closed) Cut(CampaignState state, SimTime midnight, int most)
    {
        var (today, history) = (History.DayOf(midnight), state.Events);
        var since = Math.Max(history.Since, today - Days);
        while (since < today && Records(since) > most) since++;
        var events = Before(history.Kept, x => x.Time, since);
        var entries = Before(state.Log, x => x.Time, since);
        // Until something is cut, the state stays as it is. From then on the first day moves with the clock, through quiet days too.
        if (events + entries == 0 && history.Since == 0) return (state, []);

        var first = history.First + events;
        var needed = Needed(state, since, first);
        // Each reader learned in the order of time, so only the front of a long list is looked at.
        var readers = state.Knowledge.Readers.Values.Select(reader => (Reader: reader, Old: reader.Known.Take(Before(reader.Known, x => x.Told, since)).ToList())).ToList();
        var left = readers.Select(x => (x.Reader, Known: x.Reader.Known.RemoveRange(0, x.Old.Count).InsertRange(0, x.Old.Where(known => needed.Contains(known.Event))))).ToList();
        // News can arrive on a day that is kept, of an event on a day that is not.
        needed.UnionWith(left.SelectMany(x => Early(x.Known, since)).Select(x => x.Event));
        var held = needed.Where(number => number < first).ToImmutableSortedDictionary(number => number, number => history[number]);

        var closed = ImmutableList<ClosedDay>.Empty;
        var (part, effectsPart) = (history.Part, history.EffectsPart);
        for (var day = history.Since; day < since; day++)
        {
            var happened = history.Kept.Take(events).Where(x => History.DayOf(x.Time) == day).ToList();
            var written = state.Log.Take(entries).Where(x => History.DayOf(x.Time) == day).ToList();
            var learned = readers.Select(x => x.Reader with { Known = [.. x.Old.Where(known => History.DayOf(known.Told) == day)] }).Where(x => !x.Known.IsEmpty).ToList();
            if (happened.Count + written.Count + learned.Count == 0) continue;
            var content = StateCodec.Close(day, part, happened, written, learned, withDeciders: true);
            effectsPart = StateCodec.Checksum(StateCodec.Close(day, effectsPart, happened, written, learned, withDeciders: false));
            part = StateCodec.Checksum(content);
            closed = closed.Add(new(day, part, content));
        }
        var (refused, convoyOrders) = (history.Refused, history.ConvoyOrders);
        foreach (var entry in state.Log.Take(entries))
        {
            if (entry is OrderRefused { Order: var turned }) refused = refused.SetItem(turned.DecidingOffice, refused.GetValueOrDefault(turned.DecidingOffice) + 1);
            if (ConvoyKey(entry) is { } key && convoyOrders.GetValueOrDefault(key) is not OrderCarriedOut) convoyOrders = convoyOrders.SetItem(key, entry);
        }
        history = history with { Refused = refused, ConvoyOrders = convoyOrders, First = first, Kept = history.Kept.RemoveRange(0, events), Held = held, Since = since, Part = part, EffectsPart = effectsPart };
        HashSet<string> orders = state.Knowledge.Readers.Values.All(x => x.Silences.IsEmpty) ? [] : Orders(state with { Events = history });
        return (state with
        {
            Events = history,
            Log = state.Log.RemoveRange(0, entries),
            Knowledge = state.Knowledge with
            {
                Readers = state.Knowledge.Readers.SetItems(left.Select(x => KeyValuePair.Create(x.Reader.Id, x.Reader with { Known = x.Known, Silences = x.Reader.Silences.Intersect(orders) })))
            }
        }, closed);

        int Records(long day) => history.Kept.Count + state.Log.Count - Before(history.Kept, x => x.Time, day) - Before(state.Log, x => x.Time, day);
    }

    /// <summary>The convoy that this entry sailed or could not sail, and the office that decided it. Nobody's order can take the place of another's.</summary>
    public static string? KeyOf(CampaignEntry entry) => entry switch
    {
        OrderCarriedOut { Order: { Command: SailConvoy sail } order } => $"{sail.Convoy.Value} {order.DecidingOffice}",
        OrderRefused { Order: { Command: SailConvoy sail } order } => $"{sail.Convoy.Value} {order.DecidingOffice}",
        _ => null
    };

    /// <summary>Only for a convoy that exists, so their number has a bound.</summary>
    private string? ConvoyKey(CampaignEntry entry) => entry is OrderCarriedOut { Order.Command: SailConvoy carried } && Exists(carried)
        || entry is OrderRefused { Order.Command: SailConvoy refused } && Exists(refused) ? KeyOf(entry) : null;

    private bool Exists(SailConvoy sail) => scenario.Details?.Fixture?.Convoys.Any(x => x.Id == sail.Convoy.Value) == true;

    /// <summary>What is kept, for whoever shows it.</summary>
    public HistoryView View(CampaignState state) => state.Events is var history && history.Since == 0 ? new(null, Days, false, history.Refused, [])
        : new(history.Since + 1, Days, History.DayOf(state.Schedule.Now) - history.Since < Days, history.Refused, [.. history.ConvoyOrders.Values.OrderBy(x => x.Time)]);

    /// <summary>The orders that something in the state still carries. A silence about any other is never asked for again.</summary>
    public static HashSet<string> Orders(CampaignState state) => [.. state.Events.All.Select(x => x.Order).Concat(state.Knowledge.OnTheWay.Values.Select(x => x.Order))
        .Concat(state.Society.Commitments.Values.Select(x => x.Cause?.Order)).OfType<string>()];

    /// <summary>What was learned up to the end of the first kept day. News take a day at most, so nothing after that is about a day that was cut.</summary>
    private static IEnumerable<Known> Early(ImmutableList<Known> known, long since) => known.TakeWhile(x => History.DayOf(x.Told) <= since);

    /// <summary>
    /// The numbers of all events before the first kept one that the present refers to, and of some others: what people remember, the last sailing and the delays of every ship and
    /// convoy, what ended the stay of a ship that is still at sea, every ship that was sunk, an appointment that waits, what broke an open meeting, news on the way, all that a leader heard of a convoy, and what
    /// she had last heard of each ship and of the fuel in each station when the kept days began. A report of a kept day looks back to that.
    /// If news take time, the last sailing from each station that anyone had read of, and that a hull was laid down which is still being built.
    /// Every sailing of cargo that is at sea, or whose landing is still news.
    /// A convoy sails once, so that is a few events for each.
    /// </summary>
    public HashSet<long> Needed(CampaignState state, long since, long first)
    {
        var numbers = state.Events.All.TakeWhile(x => x.Id < first).Where(x => x.Kind is EventKind.PromiseJudged or EventKind.CommitmentJudged or EventKind.LetterSent or EventKind.LetterClosed or EventKind.TookPost or EventKind.ShipSunk).Select(x => x.Id).ToHashSet();
        numbers.UnionWith(state.Passages.Ships.Values.SelectMany(x => new[] { x.Departure, x.Delay?.Event }).OfType<long>());
        numbers.UnionWith(state.Fleet.Escorts.Select(x => StayRules.RecallOf(state, x.Key)?.Id).OfType<long>().Where(x => x < first));
        numbers.UnionWith(state.Passages.Convoys.Values.SelectMany(x => x.Delays.Select(delay => delay.Event).Append(x.Departure)));
        numbers.UnionWith(state.Posts.Appointed.Values.Select(x => x.Event));
        // The same for an officer who was lost, until everyone has heard of it.
        foreach (var officer in state.Knowledge.OnTheWay.Keys.Select(x => state.Events.Find(x)).Where(x => x is { Kind: EventKind.ShipSunk, Facts.Person: not null }).Select(x => x!.Facts.Person!))
        {
            if (NewsRules.WaitedFor(state, officer) is { } waited) numbers.Add(waited.Id);
            numbers.UnionWith(state.Society.Commitments.Values.Where(x => x.Outcome == Outcome.Lapsed && (x.By == officer || x.To == officer)).Select(x => x.Cause?.Departure).OfType<long>());
        }
        numbers.UnionWith(state.Society.Commitments.Values.Where(x => x.Outcome == Outcome.Open).Select(x => x.Cause?.Departure).OfType<long>());
        numbers.UnionWith(state.Knowledge.OnTheWay.Keys);
        // Whoever has not heard of a battle counts on the voyage as it was ordered.
        numbers.UnionWith(state.Knowledge.OnTheWay.Keys.Select(x => state.Events.Find(x)).Where(x => x?.Kind is EventKind.ShipReported or EventKind.ShipSunk).Select(x => x!.Cause).OfType<long>().Where(x => x < first));
        // Whoever has heard that cargo sailed counts on it, until it is heard to have landed.
        numbers.UnionWith(state.Stores.Cargo.Values.Select(x => x.Voyage!.Event).Where(x => x != CargoRules.Expected));
        numbers.UnionWith(state.Knowledge.OnTheWay.Keys.Select(x => state.Events.Find(x)).Where(x => x?.Kind == EventKind.CargoArrived).Select(x => x!.Cause).OfType<long>().Where(x => x != CargoRules.Expected));
        foreach (var leader in state.Knowledge.Readers.Values.Where(x => offices.Find(x.Id) is { } office && (office.Kind == OfficeKind.Leader || offices.LeaderIn(office.Government) == x.Id)))
        {
            var heard = Early(leader.Known, since).Select(x => (Item: state.Events[x.Event], IsOlder: History.DayOf(x.Told) < since))
                .Where(x => x.Item.Kind is EventKind.Departed or EventKind.Arrived or EventKind.Delayed or EventKind.Assigned).OrderBy(x => x.Item.Id).ToList();
            numbers.UnionWith(heard.Where(x => x.Item.Facts.Convoy is not null).Select(x => x.Item.Id));
            var moves = heard.Where(x => x.IsOlder && x.Item.Kind is EventKind.Departed or EventKind.Arrived && x.IsOlder).Select(x => x.Item).ToList();
            numbers.UnionWith(moves.GroupBy(x => x.Facts.Ship).Select(x => x.Last().Id));
            numbers.UnionWith(moves.Where(x => x.Kind == EventKind.Departed).GroupBy(x => x.Facts.From).Select(x => x.Last().Id));
        }
        // Whoever asks about a sea zone reads the last that she has heard of it.
        if (!state.Wars.Since.IsEmpty)
            numbers.UnionWith(state.Knowledge.Readers.Values.SelectMany(reader => reader.Known.TakeWhile(x => History.DayOf(x.Told) < since).Select(x => state.Events[x.Event])
                .Where(x => x.Kind == EventKind.ZoneHeld).GroupBy(x => x.Facts.Zone).Select(x => x.Max(y => y.Id))));
        // In a look-ahead everyone counts the fuel that the last sailing she has read of left behind. Without a delay she knows the stock.
        // Where days close, she counts from a closing no older than yesterday's, so an older sailing says nothing. That spares a long search.
        if (scenario.Details is { NewsDelay: > 0 } file && (file.Economy is null || since >= History.DayOf(state.Schedule.Now)))
        {
            numbers.UnionWith(state.Knowledge.Readers.Values.SelectMany(reader => reader.Known.TakeWhile(x => History.DayOf(x.Told) < since).Select(x => state.Events[x.Event])
                .Where(x => x.Kind == EventKind.Departed).GroupBy(x => x.Facts.From).Select(x => x.OrderBy(sailed => sailed.Time).ThenByDescending(sailed => sailed.Facts.FuelLeft).Last().Id)));
            // The same for each good that cargo took or brought.
            numbers.UnionWith(state.Knowledge.Readers.Values.SelectMany(reader => reader.Known.TakeWhile(x => History.DayOf(x.Told) < since).Select(x => state.Events[x.Event])
                .Where(x => x.Kind is EventKind.CargoSailed or EventKind.CargoArrived && x.Facts.Left is not null)
                .SelectMany(x => x.Facts.Left!.Amounts.Keys.Select(good => (x.Id, Of: (x.Kind == EventKind.CargoSailed ? x.Facts.From : x.Facts.Station, good)))).GroupBy(x => x.Of).Select(x => x.Max(y => y.Id))));
            // A reader knows of a hull by the report that she was laid down, until a close that has been told holds the yard.
            numbers.UnionWith(state.Knowledge.Readers.Values.SelectMany(reader => reader.Known.TakeWhile(x => History.DayOf(x.Told) < since).Select(x => state.Events[x.Event])
                .Where(x => x.Kind == EventKind.HullLaidDown
                    && state.Stores.Stations.Any(yard => yard.Key.Value == x.Facts.Station && yard.Value.Job?.Order?.Since == x.Time.Minutes))).Select(x => x.Id));
        }
        return numbers;
    }

    /// <summary>Whether a loaded record is one that play could have left: without a gap, not older than the period, and with all that is needed.</summary>
    public bool Fits(CampaignState state, SimTime now)
    {
        var (history, today) = (state.Events, History.DayOf(now));
        var times = history.Kept.Select(x => x.Time).ToList();
        return history.Since <= today && (history.Since > 0 ? history.Since >= today - Days && IsName(history.Part) && IsName(history.EffectsPart)
                : history is { Since: 0, First: 1, Held.IsEmpty: true, Part: null, EffectsPart: null, Refused.IsEmpty: true, ConvoyOrders.IsEmpty: true })
            && history.Refused.All(x => (offices.Exist ? offices.Find(x.Key) is not null : state.LastOrders.ContainsKey(x.Key)) && x.Value >= 1)
            && history.ConvoyOrders.All(x => ConvoyKey(x.Value) == x.Key && History.DayOf(x.Value.Time) < history.Since)
            // Every convoy whose sailing was cut has the order that sailed it, and no other has one.
            && history.ConvoyOrders.Values.OfType<OrderCarriedOut>().Select(x => (((SailConvoy)x.Order.Command).Convoy.Value, Offices.Reference(x.Order), x.Order.AskedLeader is not null, x.Time))
                .Order().SequenceEqual(state.Passages.Convoys.Values.Where(x => x.Departure < history.First)
                    .Select(x => (x.Convoy, x.Order, x.WasLeaderSilent, state.Events.Find(x.Departure)?.Time ?? default)).Order())
            && history.Kept.Select((item, index) => item.Id == history.First + index).All(fits => fits)
            && times.Zip(times.Skip(1)).All(pair => pair.First <= pair.Second)
            && times.Concat(state.Log.Select(x => x.Time)).All(time => History.DayOf(time) >= Math.Max(history.Since, today - Days))
            && history.Held.Values.All(x => x.Id >= 1 && x.Id < history.First && History.DayOf(x.Time) < history.Since
                && (x.Kind != EventKind.HullLaidDown || state.Stores.Stations.Keys.Any(station => station.Value == x.Facts.Station)))
            && history.Held.Values.Zip(history.Held.Values.Skip(1)).All(pair => pair.First.Time <= pair.Second.Time)
            && Needed(state, history.Since, history.First).All(number => history.Find(number) is not null);

        static bool IsName(string? name) => name is { Length: 64 } && name.All(char.IsAsciiHexDigitLower);
    }

    /// <summary>How many of these, which are in the order of time, lie before a day.</summary>
    private static int Before<T>(ImmutableList<T> items, Func<T, SimTime> time, long day)
    {
        var (low, high) = (0, items.Count);
        while (low < high)
        {
            var middle = (low + high) / 2;
            if (History.DayOf(time(items[middle])) < day) low = middle + 1; else high = middle;
        }
        return low;
    }
}
