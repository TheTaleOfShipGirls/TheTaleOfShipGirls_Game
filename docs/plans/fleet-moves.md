# Fleets go anywhere: moves, agreements, stays

Status: part A is built, 2026-12-28, and parts B and C, 2026-12-29. Step 4 of the plan for a thin and complete game.

**Goal.** A leader sends a fleet from any station to any other of her government, over as many routes as it takes. With an agreement it may use the stations of another government. It can also lie in a station's waters for some days and come home. Each order is carried out or refused with its reason, survives a reload, and is heard of like other news.

## Three pull requests, each leaves a game that runs

| # | What | Done when |
| --- | --- | --- |
| A | The shortest way over several routes, for every voyage and for cargo. The order to move a fleet, and what it would cost | M1 to M6. The screen of the move order can be built |
| B | Stations of others by agreement, for warships. Cargo already goes everywhere, see the plan for [cargo](cargo.md) | M7 to M10 |
| C | The order to stay in a station's waters, and the recall | M11 to M15. Battles need it, nothing else does |

Two gaps of a larger world close with A: a ship reaches every station of her government that routes lead to, and **an officer reaches a vacant post of a station**, because she is her ship and sails there first. A post of a fleet needs only that she is in some port, as today.

## Orders

| Order | Who gives it | Refused with |
| --- | --- | --- |
| `MoveFleet(Fleet, From, To)` | The fleet's office | In this order: `UNKNOWN_FLEET`, `UNKNOWN_STATION`, `ALREADY_THERE`, `NO_SHIPS` (none of the fleet lies in `From` when it acts), `NO_ROUTE`, `FOREIGN_DESTINATION`, `FUEL_RESERVE` |
| `SetAccess(Guest, IsAllowed)`: whether the warships of another government may use all stations of the leader's | The leader's office | `UNKNOWN_GOVERNMENT`, `OWN_GOVERNMENT` |
| `StayAt(Fleet, From, Waters, Days)`. `Waters` may be those of `From` | The fleet's office | In this order: `UNKNOWN_FLEET`, `UNKNOWN_STATION`, `ORDER_AMOUNT` for fewer than 1 or more than 365 days, `NO_SHIPS`, `NO_ROUTE`, `FOREIGN_DESTINATION` if `From` belongs to a government that no longer admits her, `FUEL_RESERVE` |
| `RecallFleet(Fleet, Waters)` | The fleet's office | `NOT_STAYING`: no ships of the fleet are on their way there or lie there |

The leader can instruct a fleet as she does today. `DispatchEscort`, for one ship, stays as it is and gains the longer way.

## Worked examples

The figures are invented. A lies 240 miles from B, and B 300 miles from C. No route joins A and C. A, B and C belong to one government, X to another, 100 miles from C. Every ship burns 0.05 t a mile. News take 360 minutes.

| Example | Input | Result |
| --- | --- | --- |
| M1 Two routes | A ship of 12 knots, A to C | 540 miles, 2,700 minutes, 27 t from A. She passes B without a stop, and B is told nothing |
| M2 A fleet | Three ships in A of 12, 15 and 20 knots, and one in B. `MoveFleet(fl, A, C)` | The three sail together at 12 knots and land in one minute. 81 t from A. The one in B stays |
| M3 Not enough | The same with 80 t above the reserve | `FUEL_RESERVE`. None sails, and nothing is taken |
| M4 A way that is shorter | A route of 600 miles is added from A to C | Still 540 miles over B. With one of 500 miles, that one |
| M5 A vacant post | The post of station C is vacant, and an officer's ship lies in A | Appointed at once, she takes the post in the minute she lands in C. Today she never could |
| M6 The offer | `Moves(leader, fl, A)` | The three ships that would sail. B: 240 miles, 1,200 minutes, 36 t. C: 540, 2,700, 81 t. X: `FOREIGN_DESTINATION` |
| M7 Without an agreement | A fleet from C to X | `FOREIGN_DESTINATION` |
| M8 With one | X's leader allows our ships. One ship goes to X and back to C | She lands. The fuel home comes from X, 5 t, never below X's reserve. Our government owes X 5 t |
| M9 It ends | X ends it while she is on her way | She lands all the same, and may sail to a station of her own government only, on fuel that is owed too. The next ship to X: `FOREIGN_DESTINATION` |
| M10 News of it | X's leader ends the agreement in minute 1,000. Our leader is told in minute 1,360 | Until then the offers and the check of an order still allow X. A ship that is sent in minute 1,100 is refused with `FOREIGN_DESTINATION`, and our leader learns it from that |
| M11 A stay | One ship of 12 knots from A in the waters of B for 3 days. She sails in minute 1,001 | Arrives 2,201. Her whole days are days 3 to 5. She leaves at 7,200 and is home at 8,400. A gives 12 t for the way out, 39 t for four days and 12 t for the way home |
| M12 The first minute | She arrives in minute 2,880 | That day does not count. She leaves at 8,640 |
| M13 A recall there | In minute 4,000 | She leaves in minute 4,001. The fuel is not given back |
| M14 A recall on the way out | In minute 1,500 | She goes on to B, turns round there at once and is home at 3,401 |
| M15 In her own port | The same ship in the waters of A for 3 days, from minute 1,001 | She is there at once. Her whole days are days 2 to 4, and she docks at 5,760. 39 t for four days, and none for a way |

M11: 4 days × 1,440 minutes × 8 knots × 0.05 t ÷ 60 is 38.4 t, rounded up.

## Choices for A

- **One function says how far it is.** `ISeaRoutes.Distance` answers with the shortest way along the routes and no longer with the direct route only, so ships, convoys, cargo and the game's own planning take it without a change of their own. All ways are worked out once when a scenario is loaded. Of two ways that are equally long, the one with fewer routes counts, then the one whose stations come first by identifier. A file of version 1 keeps direct routes.
- **The published samples do not change,** because in none of them is a way shorter than its direct route. A test holds that.
- **A way passes a station's waters, not its port.** She takes no fuel there, nobody asks for her, and the station does not hear of her. So a way may pass stations of anyone. From the step of war on, somebody may meet her there.
- **The whole way is paid at the start,** as every voyage today. A fleet that would need more than its port can give must go by a station in between, with a second order. There are no tanks yet.
- **The move is one order and one voyage for each ship.** A record for each ship says the rest, as today. The pace of the slowest is saved with the voyage, so that a loaded save can check the arrival.
- **Which ships go is settled when the order acts:** all of the fleet in that port. A ship that another order of the minute took first has sailed, and the rest go. The screen says which ships she believes to be there.
- **The offer** is `Campaign.Moves(office, fleet, from)`: `FleetMoves(Ships, Offers)` with a `MoveOffer(To, Way, Refusal)` for each station. `Way` is null if no route leads there, and else a `MoveWay(Past, Miles, Minutes, Fuel, FuelLeft)`. `Past` is the stations it passes, for the map. It answers as the office has heard, by the same function that carries the order out. What promises it would break is still the question for `Forecast`.
- **There is no recall of a move.** A stay has one, because its end is open until then.

## Choices for B

- **An agreement is a permission that one government gives another,** for its warships at all its stations, fuel included. It works one way, can be ended at any time and needs no answer. Asking for one, with a deadline and a refusal, needs somebody on the other side who decides, so it comes with war and peace and with the game's own planning.
- **At the start a scenario says it:** `agreements[]` with `host` and `guest`. Without the list nobody admits the warships of another. Every government admits the cargo of every other one. That can only change with war, so the list says nothing of cargo until then. Everyone is at peace until the step of war.
- **It is asked when the ship sails** and not when she lands. Whoever is under way arrives.
- **Fuel is owed and counted,** in tonnes for each pair of governments. Nothing asks for it back yet.
- **What a foreign port has is not told.** For a fleet in such a port the offer leaves `FuelLeft` empty, and the check of an order says nothing of fuel. The order itself can then still be refused with `FUEL_RESERVE`, and that is an answer the port would give.
- **Who hears of it.** Both leaders of an agreement. Of a landing and a sailing the port and its leader too, as anyone who is there.
- **What is owed is a figure of both leaders.** Each counts it from the sailings she has heard of. The host's leader reads of each, because it happens in her port, and the guest's because it is her ship.
- **Whether it is allowed is news like any other.** The order asks the truth. Offers, checks and forecasts ask what the person who decides has heard.
- **Those at home take scarce fuel first.** Fleets of the port's own government go before its guests. Among guests a draw decides, because the priority that one government gives its fleets says nothing to another.
- **She has to be able to go home.** A ship in a foreign port may always sail to her own government's stations, with or without the agreement.

## Choices for C

- **A stay is one voyage that ends where it began.** It has three times: when she is there, when she leaves, when she is home. So nothing new can be docked nowhere. The step of battles reads from it who lies in which waters.
- **A day counts if she was there for the whole of it.** Her first is the one after she arrives.
- **All fuel is taken when she sails:** the way out, the days ordered and one more, and the way home. Lying there costs as much as 8 knots. The scenario gives that speed as `stayKnots`, and it is 8 if it says nothing. Each of the three is rounded up for each ship.
- **A fleet can stay in the waters of the port where it lies.** Otherwise it could not defend its own port, because battles are fought only by those who were ordered to stay. The way out and home are then 0 miles.
- **Any station's waters will do,** also those of others and without an agreement, because she does not dock.
- **Two news of it:** that she has arrived there and that she has left. Nothing else happens there before the step of battles. In the waters of her own port there is neither: she sails and docks in sight of it.
- **A recall is a third, and told at once** to the office of the fleet, its leader and whoever is aboard, whoever ordered it. It moves the minute she is home. If it were told later, a leader who asks about that minute would learn of it from the answer, or be told a wrong one. This was not in the plan. The one exception came with the battles: a recall that the leader did not order, after a battle that is still news, is news too. See [the war](war.md).
- **A recall is for the whole fleet in those waters.** A ship on her way out goes on and turns round there. One in the waters of her own port docks in the same minute.
- **Recalls act before every sailing of their minute.** So a recall is only for ships that sailed before, and one who comes into port by it can sail on at once. In the sequence they were given they could not act: the fleets of a port go before its guests, and one fleet can be both in one minute. Whoever wants to take back an order that still waits gives another one for that port. A stay and a move from one port are the same subject, so only the newer acts.
- **The offer** is `Campaign.Stay(office, fleet, from, waters, days)`: the ships, the minutes she is there, leaves and is home, the fuel, what it leaves in the port, and the code that would refuse it. For one place, not for all as with a move, because the days are part of the question.
- **She comes back to where she began, also abroad.** So a stay from a foreign port is refused once its government no longer admits her. She can sail home instead.

## After C: fuel for a port's own fleets, and the way home

Two gaps that B left. A guest who sails a minute before the fleets of the port can take all its spare fuel, because those at home only go first within one minute. Several guests can empty a port together. And nothing tells a leader that her fleet may not get away again from a port abroad.

- **`fuelForOwnFleets`, in tonnes, for a class of station,** and a station can have its own figure. An order of a guest may take only what lies above it. The port's own fleets and its cargo are held back by the reserve alone, as before. The higher of the two marks holds for a guest, so they are not added up.
- **Without the figure everything stays as it is.** It is data of the scenario. No order changes it during a campaign and no reading shows it, also not to the host, which is accepted for now. A mark that a port never exceeds is allowed: such a port gives guests no fuel.
- **The refusal is `FUEL_RESERVE`, as today,** and only when she would sail. The check and the offer say nothing of it, because the port does not tell what it has.
- **An offer says `IsReturnUnsure`** for every station of another government: what fuel she would find there is not known. It is no refusal. Offers for cargo never say it, because merchant ships do not come back on the port's fuel.

| Example | Given | Expected |
| --- | --- | --- |
| M16 A minute earlier | X has 123 t and keeps 100 for its own fleets. A guest wants 24 t, and in the next minute a fleet of X wants 60 | The guest is refused with `FUEL_RESERVE`, the fleet of X sails |
| M17 Enough above the mark | The same with 124 t | The guest sails, and 100 t are left. The next guest is refused |
| M18 The way home | Offers from A | X says `IsReturnUnsure`, B does not |

## The save

A and C add fields that may be absent. B adds the agreements and what is owed. The rules number was to rise with A. It does not have to: **saves from before A still load.** Only those of a world with a direct route that is longer than a way around can be refused, if somebody or something sailed it. ADR-0013 has the cases. No published sample has such a route.

## Tests besides

- Every refusal, by the office itself and by an instruction. All ways of random maps against a second, slower calculation.
- Random campaigns with all orders: reloaded, cut and played in other steps they end the same. Without a news delay an offer keeps its word: ships, time, fuel and refusal are those that follow.
- Two plays that differ only in what the leader has not heard give her the same offers and pages. The same for the fuel of a foreign port.
- Damaged saves: a pace that no ship of the group has, a way that does not exist, a stay that leaves before it arrives.
- Only the rules of supply write the stocks: a test of the sources holds the list of callers.
- 96 stations and 300 ships: loading, one offer for all stations (target 100 ms), and a year.

## Not here

Stops on the way, patrols, joining and splitting fleets, a place at sea that is no station's, tanks, repayment, an agreement for a single station, a convoy with escorts made by an order, loss of any kind.

## Open, with the answer this plan takes

1. **Is the stay in this step?** It is planned here as the last part. If war is wanted sooner, C can be the first part of that step, and nothing in A or B changes.
2. **May cargo cross between governments without anyone asking?** Yes, as long as there is peace. Built with cargo.
3. **Does a passage need an agreement?** No. Straits and canals that somebody can close belong to the step of war.
