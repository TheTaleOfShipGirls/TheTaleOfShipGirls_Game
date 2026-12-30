using System.Collections.Immutable;
using Maritime.Simulation.Economy;
using Maritime.Simulation.Government;
using Maritime.Simulation.Kernel;
using Maritime.Simulation.People;
using Maritime.Simulation.World;

namespace Maritime.Simulation;

/// <summary>Carries out the orders of one minute. See docs/adr/0005-offices-and-voyages.md.</summary>
internal sealed class OrderRules(WorldMap map, Offices offices, PeopleRules people, SupplyRules supply, CargoRules cargo, StayRules stays, DutyRules duty)
{
    /// <summary>The code for an order that could never be handled, or null. A save may not contain one either.</summary>
    public string? Unacceptable(Order order)
    {
        if (string.IsNullOrWhiteSpace(order.Issuer) || !PlainText.CanBeSaved(order.Issuer)
            || (offices.Exist && offices.Find(order.Issuer) is null)) return OrderCodes.Issuer;
        if (!IsKnown(order.Command)) return OrderCodes.Command;
        if (!Texts(order.Command).All(PlainText.CanBeSaved)) return OrderCodes.Text;
        // Only for a station or fleet, and only its own leader, who either gave an instruction or did not.
        if (order.InstructedBy is not null && order.AskedLeader is not null) return OrderCodes.Instruction;
        return (order.InstructedBy ?? order.AskedLeader) is { } leader && !(offices.Find(order.Issuer) is { Kind: OfficeKind.Station or OfficeKind.Fleet } post
            && leader == Offices.LeaderOf(post.Government)) ? OrderCodes.Instruction : null;
    }

    /// <summary>A v1 world has no fuel, convoys or offices to command.</summary>
    public bool IsKnown(Command command) =>
        command is DispatchEscort || (offices.Exist && command is SailConvoy or MoveFleet or StayAt or RecallFleet or SetFuelReserve or SetReserve or LayDownHull or BeginProject or SendCargo or SetShipment or SetFleetPriority or SetFleetDelegation or SetAccess or AppointOfficer
            or AnswerLetter { Answer: LetterAnswer.Explain or LetterAnswer.Promise });

    public static IEnumerable<string?> Texts(Command command) => command switch
    {
        DispatchEscort dispatch => [dispatch.Escort.Value, dispatch.Destination.Value],
        SailConvoy sail => [sail.Convoy.Value, .. sail.Escorts.Select(ship => ship.Value)],
        MoveFleet move => [move.Fleet.Value, move.From.Value, move.To.Value],
        StayAt stay => [stay.Fleet.Value, stay.From.Value, stay.Waters.Value],
        RecallFleet recall => [recall.Fleet.Value, recall.Waters.Value],
        SetFuelReserve reserve => [reserve.Station.Value],
        SetReserve reserve => [reserve.Station.Value, reserve.Good],
        LayDownHull lay => [lay.Station.Value, lay.Hull, lay.Fleet.Value],
        BeginProject begin => [begin.Station.Value],
        SendCargo send => [send.From.Value, send.To.Value, .. send.Goods?.Amounts.Keys ?? (IEnumerable<string?>)[null]],
        SetShipment set => [set.From.Value, set.To.Value, set.Good],
        SetFleetPriority priority => [priority.Fleet.Value],
        SetFleetDelegation delegation => [delegation.Fleet.Value],
        SetAccess access => [access.Guest],
        AppointOfficer appoint => [appoint.Officer, appoint.Post],
        AnswerLetter answer => [answer.Letter],
        _ => throw new NotSupportedException(command.GetType().Name)
    };

    /// <summary>The code that prevents a command, or null. Without an office, authority is not checked.</summary>
    /// <param name="now">The minute in which it acts. The clock of the state stands still until a whole step is done.</param>
    /// <param name="isInstruction">The leader acts for a post that nobody holds, so her instruction needs no holder there.</param>
    public string? Refusal(CampaignState state, SimTime now, string? office, Command command, bool isInstruction = false)
    {
        if (Unknown(state, office, command) is { } unknown) return unknown;
        if (offices.Exist && office is not null && !offices.MayOrder(office, command, state.Fleet.FleetOf)) return OrderCodes.NotAuthorized;
        if (offices.Exist && office is not null && !isInstruction && people.HolderOf(state, office) is null) return OrderCodes.Vacant;
        return command switch
        {
            DispatchEscort dispatch => state.Fleet.Refusal(map, dispatch.Escort, dispatch.Destination)
                ?? DepartureRefusal(state, dispatch.Escort, dispatch.Destination, dispatch),
            SailConvoy sail => state.Convoys.Refusal(state.Fleet, sail.Convoy, sail.Escorts)
                ?? DepartureRefusal(state, sail.Escorts[0], new(state.Convoys.Plans[sail.Convoy].To), sail),
            MoveFleet move => MoveRefusal(state, move),
            StayAt stay => StayRefusal(state, stay),
            RecallFleet recall => state.Fleet.In(recall.Fleet, recall.Waters).Any(ship => StayRules.IsHeld(state, ship)) ? OrderCodes.InBattle
                : state.Fleet.Staying(recall.Fleet, recall.Waters, now).IsEmpty ? OrderCodes.NotStaying : null,
            SetFuelReserve reserve => reserve.Tonnes < 0 ? OrderCodes.Amount : null,
            SetReserve reserve => state.Stores.ReserveRefusal(reserve.Station, reserve.Good, reserve.Amount),
            LayDownHull lay => state.Stores.LayDownRefusal(lay.Station, lay.Hull)
                ?? (offices.GovernmentOf(lay.Fleet) != offices.GovernmentOf(lay.Station) ? EconomyCodes.ForeignFleet : null),
            BeginProject begin => state.Stores.ResearchRefusal(offices.GovernmentOf(begin.Station), begin.Station),
            SendCargo send => cargo.Refusal(state, send),
            SetShipment set => cargo.Refusal(state, set),
            SetAccess access => office is not null && offices.Find(office)!.Government is var host && host == access.Guest ? OrderCodes.OwnGovernment
                : office is not null && access.IsAllowed && state.Wars.AreEnemies(offices.Find(office)!.Government, access.Guest) ? OrderCodes.AtWar : null,
            _ => people.Refusal(state, command)
        };
    }

    public CampaignState CarryOut(CampaignState state, SimTime now)
    {
        var orders = state.Waiting;
        state = state with { Waiting = [] };
        if (!offices.Exist) return orders.Aggregate(state, (next, order) => CarryOut(next, now, order));

        // One order acts for each office and subject: an instruction first, then the newest.
        var acting = orders.GroupBy(order => Key(state, order))
            .ToDictionary(group => group.Key, group => group.OrderBy(order => order.InstructedBy is not null).ThenBy(order => order.Number).Last());
        // A station's cargo leaves after the warships, so it never takes the fuel that one of them was ordered to sail with.
        // Recalls act before every sailing. They want no fuel, can bring ships into port, and are for those that sailed before.
        foreach (var (kind, isApart) in new[] { (OfficeKind.Leader, false), (OfficeKind.Station, false), (OfficeKind.Fleet, true), (OfficeKind.Fleet, false), (OfficeKind.Station, true), (OfficeKind.Person, false) })
        {
            var given = orders.Where(order => offices.Find(order.Issuer)!.Kind == kind && kind switch
            {
                OfficeKind.Station => order.Command is SendCargo == isApart,
                OfficeKind.Fleet => order.Command is RecallFleet == isApart,
                _ => true
            })
                .OrderBy(order => order.Issuer, StringComparer.Ordinal)
                .ThenByDescending(order => order.InstructedBy is not null).ThenBy(order => order.Number).ToList();
            if (kind == OfficeKind.Fleet && !isApart) (state, given) = RankFleets(state, now, given, acting.Values);
            foreach (var order in given)
            {
                var chosen = acting[Key(state, order)];
                state = chosen == order ? CarryOut(state, now, order) : people.NotCarriedOut(
                    state with { Log = state.Log.Add(new OrderReplaced(now, AsItCounts(state, order), chosen.Number)) }, now, AsItCounts(state, order), EventKind.Replaced, Reasons.NewerOrder);
            }
        }
        return state;
    }

    /// <summary>One order acts for each of these. A station keeps back each good by itself and sends to each other one, with a standing shipment for each good, and a government has one project.</summary>
    private static (string Issuer, (string Kind, string Id), string? Of) Key(CampaignState state, Order order) => order.Command switch
    {
        SetFuelReserve => (order.Issuer, Offices.Subject(order.Command), state.Stores.ShipGood),
        SetReserve reserve => (order.Issuer, Offices.Subject(order.Command), reserve.Good),
        BeginProject => (order.Issuer, ("project", ""), null),
        SendCargo send => (order.Issuer, Offices.Subject(order.Command), send.To.Value),
        SetShipment set => (order.Issuer, Offices.Subject(order.Command), $"{set.To} {set.Good}"),
        MoveFleet move => (order.Issuer, Offices.Subject(order.Command), move.From.Value),
        StayAt stay => (order.Issuer, Offices.Subject(order.Command), stay.From.Value),
        RecallFleet recall => (order.Issuer, Offices.Subject(order.Command), recall.Waters.Value),
        _ => (order.Issuer, Offices.Subject(order.Command), null)
    };

    /// <summary>
    /// Fleets can want the same fuel. In a port of their own government they go before any guest, and priority decides, then a draw.
    /// Among the guests of a port only a draw decides. All other fleets cannot affect each other, so their identifiers may order them.
    /// </summary>
    private (CampaignState, List<Order>) RankFleets(CampaignState state, SimTime now, List<Order> given, IEnumerable<Order> acting)
    {
        var wanted = given.Intersect(acting).GroupBy(order => order.Issuer).SelectMany(orders => Wanted(state, now, [.. orders])).ToList();
        // With enough for everyone, the sequence cannot matter. What a port keeps for its own fleets makes fuel scarce for guests only.
        var totals = wanted.GroupBy(want => want.Need.Origin).Select(group => (Origin: group.Key, Tonnes: group.Sum(want => want.Need.Tonnes))).ToList();
        var stores = state.Stores;
        var scarce = new[] { false, true }.ToDictionary(isGuest => isGuest,
            isGuest => totals.Where(total => !CanTake(stores, total.Origin, total.Tonnes, isGuest)).Select(total => total.Origin).ToHashSet());
        // An order that leaves a port abroad cannot take the ships of one that leaves a port at home, so the two may change places.
        // Two that leave the same port may not, also if the second of them is going to be refused.
        var abroad = given.Where(order => Leaves(state, order.Command) is { } port && state.Stores.Stations.ContainsKey(port)
            && IsGuest(port, offices.Find(order.Issuer)!.Government)).ToHashSet();
        var ranked = new List<(bool IsGuest, string Issuer)>();
        foreach (var equals in given.Select(order => (IsGuest: abroad.Contains(order), order.Issuer)).Distinct()
            .GroupBy(x => (x.IsGuest, Government: x.IsGuest ? "" : offices.Find(x.Issuer)!.Government, Priority: x.IsGuest ? 0 : state.Priorities.GetValueOrDefault(offices.Find(x.Issuer)!.Of)))
            .OrderBy(group => group.Key.IsGuest).ThenBy(group => group.Key.Government, StringComparer.Ordinal).ThenByDescending(group => group.Key.Priority))
        {
            var fleets = equals.Select(x => x.Issuer).ToList();
            var isGuest = equals.Key.IsGuest;
            if (scarce[isGuest].Any(origin => wanted.Where(want => want.Need.Origin == origin && abroad.Contains(want.Order) == isGuest && fleets.Contains(want.Order.Issuer))
                .Select(want => want.Order.Issuer).Distinct().Count() > 1))
            {
                // An order that is refused anyway takes no fuel, so it goes first and has no part in the draw.
                List<string> idle = [.. fleets.Where(id => wanted.All(want => want.Order.Issuer != id || abroad.Contains(want.Order) != isGuest))];
                ranked.AddRange(idle.Select(id => (isGuest, id)));
                fleets = [.. fleets.Except(idle)];
                for (var left = fleets.Count; left > 1; left--)
                {
                    var (pick, random) = state.Random.Draw("fuel-lots", left);
                    state = state with { Random = random };
                    (fleets[pick], fleets[left - 1]) = (fleets[left - 1], fleets[pick]);
                }
                state = state with { Log = state.Log.Add(new LotsDrawn(now, [.. fleets])) };
            }
            ranked.AddRange(fleets.Select(id => (isGuest, id)));
        }
        return (state, [.. given.OrderBy(order => ranked.IndexOf((abroad.Contains(order), order.Issuer)))]);
    }

    /// <summary>
    /// What each possible order of one fleet needs. Which ships a move takes depends on the orders of the fleet that act before
    /// it, so with a move or a stay among them each order is asked after the ones before it.
    /// </summary>
    private IEnumerable<(Order Order, (StationId Origin, long Tonnes) Need)> Wanted(CampaignState state, SimTime now, List<Order> orders)
    {
        var hasMove = orders.Any(order => order.Command is MoveFleet or StayAt);
        foreach (var order in orders.Where(order => Refusal(state, now, order) is null))
        {
            yield return (order, Need(state, order.Command));
            if (!hasMove) continue;
            state = state with { Fleet = Depart(state, order.Command, now).Next };
        }
    }

    /// <summary>The port that an order wants to leave. Null for a ship that is at sea or unknown, and for a convoy, which always leaves a port of its own government.</summary>
    private static StationId? Leaves(CampaignState state, Command command) => command switch
    {
        MoveFleet move => move.From,
        StayAt stay => stay.From,
        DispatchEscort dispatch => state.Fleet.Escorts.GetValueOrDefault(dispatch.Escort)?.Station,
        _ => null
    };

    /// <summary>The fuel a possible departure takes, and where.</summary>
    private (StationId Origin, long Tonnes) Need(CampaignState state, Command command)
    {
        var (ships, destination, days) = Sailing(state, command);
        var origin = state.Fleet.Escorts[ships[0]].Station!.Value;
        return (origin, ships.Sum(ship => FuelFor(state, ship, origin, destination, days)));
    }

    /// <summary>For one way, or for a stay: the way out, the days and the way home, each in whole tonnes. The commander of the fleet changes the sum.</summary>
    private long FuelFor(CampaignState state, EscortId ship, StationId from, StationId to, int days)
    {
        var fleet = state.Fleet;
        return duty.Fuel(state.Posts, fleet.FleetOf(ship), days == 0 ? fleet.FuelFor(ship, map.Distance(from, to)!.Value)
            : 2 * fleet.FuelFor(ship, Operations.Fleet.StayDistance(map, from, to)!.Value) + fleet.FuelFor(ship, stays.Miles(days)));
    }

    /// <summary>The ships that a possible order takes, as they sail.</summary>
    private (Operations.Fleet Next, Operations.Voyage Voyage) Depart(CampaignState state, Command command, SimTime now) => Sailing(state, command) is var (ships, destination, days) && days == 0
        ? state.Fleet.Depart(map, ships, destination, now) : state.Fleet.Depart(map, ships, destination, days, now);

    /// <summary>Which ships an order takes, and where to. Days is 0 unless they stay there and come back.</summary>
    private static (ImmutableArray<EscortId> Ships, StationId Destination, int Days) Sailing(CampaignState state, Command command) => command switch
    {
        DispatchEscort dispatch => ([dispatch.Escort], dispatch.Destination, 0),
        SailConvoy sail => (sail.Escorts, new StationId(state.Convoys.Plans[sail.Convoy].To), 0),
        MoveFleet move => (state.Fleet.ShipsIn(move.From, move.Fleet), move.To, 0),
        StayAt stay => (state.Fleet.ShipsIn(stay.From, stay.Fleet), stay.Waters, stay.Days),
        _ => throw new NotSupportedException(command.GetType().Name)
    };

    /// <summary>Under delegation nobody has to ask the leader, so a default is the fleet's own order. An instruction stays one.</summary>
    public Order AsItCounts(CampaignState state, Order order) =>
        order.AskedLeader is not null && offices.Find(order.Issuer) is { Kind: OfficeKind.Fleet } post && state.Delegated.Contains(post.Of)
            ? order with { AskedLeader = null } : order;

    // The missing leader comes first. Otherwise the fleet that acted before would decide which reason is given.
    private string? Refusal(CampaignState state, SimTime now, Order given) => AsItCounts(state, given) is var order
        && order.DecidingOffice != order.Issuer && people.HolderOf(state, order.DecidingOffice) is null ? OrderCodes.Vacant
            : Refusal(state, now, order.Issuer, order.Command, order.InstructedBy is not null);

    /// <summary>Carry out one order now if it is possible. If not, nothing is written of it, and the code says why.</summary>
    public (CampaignState State, string? Refusal) TryOne(CampaignState state, SimTime now, Order order) =>
        Refusal(state, now, order) is { } refusal ? (state, refusal) : (CarryOut(state, now, order), null);

    private CampaignState CarryOut(CampaignState state, SimTime now, Order order)
    {
        order = AsItCounts(state, order);
        var refusal = Refusal(state, now, order);
        if (refusal is { } code)
        {
            if (code is OrderCodes.UnderWay or OrderCodes.NoShips && offices.Exist && HasJustSailed(state, now, order.Command)) code = OrderCodes.Committed;
            return people.NotCarriedOut(state with { Log = state.Log.Add(new OrderRefused(now, order, code)) }, now, order, EventKind.Refused, code);
        }
        state = state with { Log = state.Log.Add(new OrderCarriedOut(now, order)) };
        switch (order.Command)
        {
            case DispatchEscort or MoveFleet or StayAt:
                return SetOut(state, now, order);
            case RecallFleet recall:
                // In the waters of the port they dock at once, and that can have become an enemy's.
                return stays.Recall(state, now, order, recall) is var called ? LeaveEnemies(called, now, called.Fleet.ShipsIn(recall.Waters, recall.Fleet)) : state;
            case SailConvoy { Convoy: var convoy, Escorts: var escorts }:
                var (convoys, fleet, started) = state.Convoys.Sail(map, state.Fleet, convoy, escorts, now, people.HolderOf(state, order.DecidingOffice)!);
                return Refuel(state with
                {
                    Convoys = convoys,
                    Fleet = fleet,
                    Schedule = state.Schedule.Add(started.Arrives, Phase.Completion, convoy.Value, new ConvoyDue(convoy))
                }, now, order, escorts, fleet.Escorts[escorts[0]].Voyage!);
            case SetFuelReserve { Station: var station, Tonnes: var tonnes }:
                return supply.KeepBack(state, now, station, state.Stores.ShipGood, tonnes, order.DecidingOffice);
            case SetReserve { Station: var store, Good: var good, Amount: var amount }:
                return supply.KeepBack(state, now, store, good, amount, order.DecidingOffice);
            case LayDownHull lay:
                return supply.LayDown(state, now, order, lay);
            case BeginProject begin:
                return supply.BeginProject(state, now, order, begin.Station);
            case SendCargo send:
                return cargo.Send(state, now, order, send);
            case SetShipment set:
                return supply.SetShipment(state, now, set, order.DecidingOffice);
            case SetFleetPriority { Fleet: var ranked, Priority: var priority }:
                // The default is not stored, so equal states stay equal.
                return state with
                {
                    Priorities = priority == 0 ? state.Priorities.Remove(ranked.Value) : state.Priorities.SetItem(ranked.Value, priority)
                };
            case SetFleetDelegation { Fleet: var trusted, IsDelegated: var isDelegated }:
                return state with { Delegated = isDelegated ? state.Delegated.Add(trusted.Value) : state.Delegated.Remove(trusted.Value) };
            case SetAccess access:
                return Allow(state, now, order, access);
            case AppointOfficer appoint:
                return people.Appoint(state, now, order, appoint);
            case AnswerLetter answer:
                return people.Answer(state, now, order, answer);
            default:
                throw new NotSupportedException(order.Command.GetType().Name);
        }
    }

    /// <summary>Another order of this minute took one of the ships.</summary>
    private static bool HasJustSailed(CampaignState state, SimTime now, Command command) =>
        state.Fleet.Escorts.Any(x => x.Value.Voyage is { } voyage && voyage.Departed == now && command switch
        {
            SailConvoy sail => sail.Escorts.Contains(x.Key),
            MoveFleet move => voyage.From == move.From && state.Fleet.FleetOf(x.Key) == move.Fleet,
            StayAt stay => voyage.From == stay.From && state.Fleet.FleetOf(x.Key) == stay.Fleet,
            _ => ((DispatchEscort)command).Escort == x.Key
        });

    /// <summary>The ships of this order, all in one station, sail together and without a convoy.</summary>
    /// <param name="isFree">She takes no fuel.</param>
    private CampaignState SetOut(CampaignState state, SimTime now, Order order, bool isFree = false)
    {
        var ships = Sailing(state, order.Command).Ships;
        var (sailing, voyage) = Depart(state, order.Command, now);
        state = state with
        {
            Fleet = sailing,
            Schedule = ships.Aggregate(state.Schedule, (all, ship) => all.Add(voyage.Next(now), Phase.Completion, ship.Value, new EscortDue(ship)))
        };
        return offices.Exist ? Refuel(state, now, order, ships, voyage, isFree) : state;
    }

    /// <summary>
    /// Those of these ships that lie in a port that has become an enemy's leave at once for the nearest station of their government. It is
    /// an order of their fleet's office like any other, so that every rule about a voyage holds, but nobody checks it and no fuel is taken.
    /// If no way leads home they stay.
    /// </summary>
    public CampaignState LeaveEnemies(CampaignState state, SimTime now, IEnumerable<EscortId> ships)
    {
        if (state.Wars.Since.IsEmpty) return state;
        foreach (var ship in ships)
        {
            if (state.Fleet.Escorts[ship].Station is not { } port || HomeFrom(state, ship, port) is not { } home) continue;
            var post = offices.PostOf(state.Fleet.FleetOf(ship).Value);
            // The leader answers for a post that nobody holds.
            var order = new Order(post, (state.LastOrders.GetValueOrDefault(post)?.Number ?? 0) + 1, new DispatchEscort(ship, home))
            {
                InstructedBy = people.HolderOf(state, post) is null ? Offices.LeaderOf(offices.Find(post)!.Government) : null,
                DecidedBy = Decider.Ai
            };
            state = SetOut(state with { LastOrders = state.LastOrders.SetItem(post, order), Log = state.Log.Add(new OrderCarriedOut(now, order)) }, now, order, isFree: true);
        }
        return state;
    }

    /// <summary>Whether a ship that docks there is gone again in the same minute.</summary>
    public bool LeavesAtOnce(CampaignState state, EscortId ship, StationId port) => HomeFrom(state, ship, port) is not null;

    /// <summary>How she leaves an enemy's port: when the war begins, or later when she docks there. Null if she may lie there, or has to.</summary>
    /// <param name="then">When she sailed from there or, if that was before the war, any time before it.</param>
    public Operations.Voyage? WayHome(CampaignState state, EscortId ship, StationId port, SimTime then)
    {
        if (HomeFrom(state, ship, port) is not { } home) return null;
        var began = state.Wars.Began(offices.GovernmentOf(port), offices.GovernmentOf(state.Fleet.FleetOf(ship)));
        var leaves = then < began ? began : then;
        return new(port, home, leaves, leaves.Plus(Operations.Fleet.TravelMinutes(map.Distance(port, home)!.Value, state.Fleet.Speed(ship))));
    }

    /// <summary>The nearest station of her government, if she lies in an enemy's port and a way leads there.</summary>
    private StationId? HomeFrom(CampaignState state, EscortId ship, StationId port) =>
        !state.Wars.Since.IsEmpty && offices.GovernmentOf(state.Fleet.FleetOf(ship)) is var own && state.Wars.AreEnemies(offices.GovernmentOf(port), own)
            ? state.Stores.Stations.Keys.Where(x => offices.GovernmentOf(x) == own).Select(x => (Station: (StationId?)x, Miles: map.Distance(port, x)))
                .Where(x => x.Miles is not null).OrderBy(x => x.Miles).ThenBy(x => x.Station).FirstOrDefault().Station : null;

    /// <summary>The only place that takes fuel for warships.</summary>
    private CampaignState Refuel(CampaignState state, SimTime now, Order order, ImmutableArray<EscortId> ships, Operations.Voyage voyage, bool isFree = false)
    {
        ImmutableArray<long> charges = [.. ships.Select(ship => isFree ? 0 : FuelFor(state, ship, voyage.From, voyage.Stay?.Waters ?? voyage.To, (int)(voyage.Stay?.Days ?? 0)))];
        foreach (var (ship, fuel) in ships.Zip(charges))
        {
            state = state with
            {
                Stores = state.Stores.Release(voyage.From, fuel),
                Log = state.Log.Add(new EscortDeparted(now, ship, voyage.From, voyage.To, voyage.Arrives, fuel, voyage.Convoy, voyage.Stay?.Waters))
            };
        }
        var (host, guest) = (offices.GovernmentOf(voyage.From), offices.GovernmentOf(state.Fleet.FleetOf(ships[0])));
        if (host != guest) state = state with { Agreements = state.Agreements.Owe(host, guest, charges.Sum()) };
        return people.Departed(state, now, order, ships, charges, voyage);
    }

    /// <summary>Both leaders hear of a change. Without one there is nothing to tell.</summary>
    private CampaignState Allow(CampaignState state, SimTime now, Order order, SetAccess access)
    {
        var host = offices.Find(order.Issuer)!.Government;
        if (state.Agreements.Between(host, access.Guest).IsAllowed == access.IsAllowed) return state;
        return people.Record(state with { Agreements = state.Agreements.Allow(host, access.Guest, access.IsAllowed) }, now, access.IsAllowed ? EventKind.AccessGranted : EventKind.AccessEnded, order, null,
            new() { Subject = access.Guest }, [.. people.Desks(state, PeopleRules.ByWhom(order), order.Issuer, Offices.LeaderOf(access.Guest))]);
    }

    private string? MoveRefusal(CampaignState state, MoveFleet move) => move.From == move.To ? OrderCodes.AlreadyThere
        : state.Fleet.ShipsIn(move.From, move.Fleet) is not [var first, ..] ? OrderCodes.NoShips
        : state.Fleet.Refusal(map, first, move.To) ?? DepartureRefusal(state, first, move.To, move);

    // The voyage ends where it began. So whoever is a guest there has to be admitted, as for any other voyage to that port.
    private string? StayRefusal(CampaignState state, StayAt stay) => stay.Days is < 1 or > Operations.Stay.MostDays ? OrderCodes.Amount
        : state.Fleet.ShipsIn(stay.From, stay.Fleet) is not [var first, ..] ? OrderCodes.NoShips
        : Operations.Fleet.StayDistance(map, stay.From, stay.Waters) is null ? OrderCodes.NoRoute : DepartureRefusal(state, first, stay.From, stay);

    /// <summary>What a stay would take, and what would refuse it.</summary>
    /// <param name="now">The minute in which the order acts.</param>
    public StayOffer OfferStay(CampaignState state, SimTime now, string office, StayAt command, bool isInstruction)
    {
        var ships = state.Fleet.ShipsIn(command.From, command.Fleet);
        var refusal = Refusal(state, now, office, command, isInstruction);
        if (ships.IsEmpty || refusal is OrderCodes.Amount or OrderCodes.NoRoute) return new(ships, null, refusal);
        var (voyage, fuel) = (Depart(state, command, now).Voyage, Need(state, command).Tonnes);
        return new(ships, new(voyage.Stay!.There, voyage.Stay.Leaves, voyage.Arrives, fuel, FuelLeft(state, command.From, command.Fleet, fuel)), refusal);
    }

    /// <summary>A port of another government does not tell what it has.</summary>
    private long? FuelLeft(CampaignState state, StationId from, FleetId fleet, long fuel) =>
        offices.GovernmentOf(from) != offices.GovernmentOf(fleet) ? null : state.Stores.Stations[from].Stock[state.Stores.ShipGood] - fuel;

    /// <summary>What it would take to move these ships, which lie in one station, and what would refuse it.</summary>
    /// <param name="isInstruction">Whether the leader asks. She may order a fleet whose post nobody holds.</param>
    public FleetMoves Moves(CampaignState state, SimTime now, string office, FleetId fleet, StationId from, bool isInstruction)
    {
        var ships = state.Fleet.ShipsIn(from, fleet);
        return new(ships, ships.IsEmpty ? [] : [.. state.Stores.Stations.Keys.Where(to => to != from).Select(to =>
        {
            var command = new MoveFleet(fleet, from, to);
            return new MoveOffer(to, map.Way(from, to) is { } way && Need(state, command).Tonnes is var fuel ? new(way.Past, way.Miles,
                Operations.Fleet.TravelMinutes(way.Miles, ships.Min(state.Fleet.Speed)), fuel,
                FuelLeft(state, from, fleet, fuel)) : null, Refusal(state, now, office, command, isInstruction), IsGuest(to, offices.GovernmentOf(fleet)));
        }).OrderBy(x => x.Way?.Miles ?? int.MaxValue).ThenBy(x => x.To)]);
    }

    /// <summary>The same for cargo. Null in a scenario without merchant ships.</summary>
    /// <param name="goods">Null while nothing is chosen.</param>
    public IReadOnlyList<MoveOffer>? Shipping(CampaignState state, SimTime now, string office, StationId from, GoodAmounts? goods, bool isInstruction) =>
        state.Stores.Rules.Shipping is null ? null : cargo.Offers(state, from, goods, send => Refusal(state, now, office, send, isInstruction));

    /// <summary>All ships are docked at one station and the route exists.</summary>
    private string? DepartureRefusal(CampaignState state, EscortId first, StationId destination, Command command)
    {
        if (!offices.Exist) return null;
        var (origin, tonnes) = Need(state, command);
        // It is asked when she sails. Whoever is under way lands, and may always come home from there.
        var government = offices.GovernmentOf(state.Fleet.FleetOf(first));
        if (state.Wars.AreEnemies(offices.GovernmentOf(origin), government)) return OrderCodes.NoStation;
        if (!state.Agreements.Admits(offices.GovernmentOf(destination), government)) return OrderCodes.ForeignDestination;
        return CanTake(state.Stores, origin, tonnes, IsGuest(origin, government)) ? null : OrderCodes.FuelReserve;
    }

    private bool IsGuest(StationId station, string government) => offices.GovernmentOf(station) != government;

    private static bool CanTake(Stores stores, StationId station, long tonnes, bool isGuest) =>
        isGuest ? stores.CanReleaseToGuest(station, tonnes) : stores.CanRelease(station, tonnes);

    private string? Unknown(CampaignState state, string? office, Command command) => command switch
    {
        DispatchEscort dispatch => !state.Fleet.Escorts.ContainsKey(dispatch.Escort) ? OrderCodes.UnknownEscort : null,
        SailConvoy sail => !state.Convoys.Plans.ContainsKey(sail.Convoy) ? OrderCodes.UnknownConvoy : null,
        MoveFleet move => !state.Fleet.HasFleet(move.Fleet) ? OrderCodes.UnknownFleet
            : !state.Stores.Stations.ContainsKey(move.From) || !state.Stores.Stations.ContainsKey(move.To) ? OrderCodes.UnknownStation : null,
        StayAt stay => !state.Fleet.HasFleet(stay.Fleet) ? OrderCodes.UnknownFleet
            : !state.Stores.Stations.ContainsKey(stay.From) || !state.Stores.Stations.ContainsKey(stay.Waters) ? OrderCodes.UnknownStation : null,
        RecallFleet recall => !state.Fleet.HasFleet(recall.Fleet) ? OrderCodes.UnknownFleet : !state.Stores.Stations.ContainsKey(recall.Waters) ? OrderCodes.UnknownStation : null,
        SetFuelReserve reserve => !state.Stores.Stations.ContainsKey(reserve.Station) ? OrderCodes.UnknownStation : null,
        SetReserve reserve => !state.Stores.Stations.ContainsKey(reserve.Station) ? OrderCodes.UnknownStation : null,
        LayDownHull lay => !state.Stores.Stations.ContainsKey(lay.Station) ? OrderCodes.UnknownStation : !state.Fleet.HasFleet(lay.Fleet) ? OrderCodes.UnknownFleet : null,
        BeginProject begin => !state.Stores.Stations.ContainsKey(begin.Station) ? OrderCodes.UnknownStation : null,
        SendCargo send => !state.Stores.Stations.ContainsKey(send.From) || !state.Stores.Stations.ContainsKey(send.To) ? OrderCodes.UnknownStation : null,
        SetShipment set => !state.Stores.Stations.ContainsKey(set.From) || !state.Stores.Stations.ContainsKey(set.To) ? OrderCodes.UnknownStation : null,
        SetFleetPriority priority => !state.Fleet.HasFleet(priority.Fleet) ? OrderCodes.UnknownFleet : null,
        SetFleetDelegation delegation => !state.Fleet.HasFleet(delegation.Fleet) ? OrderCodes.UnknownFleet : null,
        SetAccess access => !offices.HasGovernment(access.Guest) ? OrderCodes.UnknownGovernment : null,
        AppointOfficer or AnswerLetter => people.Unknown(state, office, command),
        _ => OrderCodes.Command
    };
}
