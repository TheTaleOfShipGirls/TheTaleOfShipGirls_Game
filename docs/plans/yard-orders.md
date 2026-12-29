# Orders for a station: keep back, build, research

Status: built. Part A on 2026-12-27, part B on 2026-12-28 and part C on 2026-12-29. Part 3 of [the economy](economy-wiring.md).

**Goal.** A player keeps a good back, lays down a hull and begins the project. Each order is carried out or refused with its reason, survives a reload, and is heard of like other news. A finished hull becomes a ship that can sail.

## Three pull requests, each leaves a game that runs

| # | What | Done when |
| --- | --- | --- |
| A | The three orders, their events, the save, and what an office reads of a yard and of the project | Y1 to Y5. A hull that is finished is reported, and is not a ship yet |
| B | Cargo: goods are loaded, sail and are credited on arrival. It has [a plan of its own](cargo.md) | A shortage at one station ends because another one sent the good |
| C | A finished hull [joins a fleet](new-ships.md) | Y6 and Y7 |

Cargo comes before the new ships, because without it nothing relieves a shortage and every station of a larger world runs dry in the end.

## What a larger world still cannot do, and what closes it

| Gap | Closed by |
| --- | --- |
| A ship sails only to a station of her own government that has a route to hers | The step after this one: moves over several routes, and stations of others by agreement |
| Only test data can hold a convoy, so nothing is delivered | Part B |
| An officer takes a post only where she is, so posts far away stay vacant | The same step as the first: she needs a way to get there |
| The port she leaves pays the fuel of the whole voyage | An opening stock for each station in the scenario, which exists. A refuel on the way would need tanks and stops, and is not planned |
| A faction has only an identifier and a government | The step for politics and events |

## Orders

| Order | Who gives it | Refused with |
| --- | --- | --- |
| `SetReserve(Station, Good, Amount)` | The station's office | `UNKNOWN_GOOD`, `ORDER_AMOUNT` |
| `LayDownHull(Station, Hull, Fleet)` | The station's office | `UNKNOWN_HULL_CLASS`, `NO_YARD`, `YARD_BUSY`, `UNKNOWN_FLEET`, or `FOREIGN_FLEET` for a fleet of another government |
| `BeginProject(Station)`: the station that receives the yield | The leader's office | `NO_PROJECT`, `PROJECT_TAKEN`, or `NOT_AUTHORIZED` for a station of another government |

- The leader can instruct a station as she does today. An unknown station or office is refused as for every order.
- `SetFuelReserve` stays. It is `SetReserve` for what ships burn. The two are one subject for that good, so the newer order of a minute replaces the older.
- Both `LayDownHull` and `BeginProject` cost nothing when they are given. A yard takes its steel day by day. There is no order to stop either.

## Worked examples

With `samples/supply.json`, whose figures are invented. `st-a1` has a yard, 40 of steel, 63 of iron, and works that turn 10 of iron into 4 of steel a day. An escort takes 9 days and 5 of steel a day. News take 360 minutes.

| Example | Input | Result |
| --- | --- | --- |
| Y1 A hull | Laid down on day 1 | Steel 39 after day 1 and 34 after day 6. Then the iron is gone: 29, 24, and 19 after day 9, when she is finished |
| Y2 A busy yard | A second one on day 5 | `YARD_BUSY`. On day 10 the yard is free |
| Y3 No yard | A hull at `st-a2` | `NO_YARD` |
| Y4 The project | Begun on day 1 for `st-a1` | Ended on day 21 with 8 of essence there. A hull laid down on day 22 takes 6 days and not 9. A second project: `PROJECT_TAKEN` |
| Y5 Who knows | The leader is at the other end. The office at `st-a1` lays down a hull on its own | The office reads of it at once, the leader 360 minutes later. If she instructed it, she knows at once |
| Y6 She joins the fleet | The hull of Y1, for `fl-a` | From the close of day 9 she lies at `st-a1` in `fl-a` with her class's speed and use of fuel, and can sail in that minute |
| Y7 A reload | Saved on day 5 and on day 9, and loaded | The same ship with the same identifier at the same minute |

## Choices

- **Cargo is ordered by the office of the station that sends it.** Merchant ships that belong to no fleet carry it, and they sail alone unless a fleet orders an escort. Every sailing of a warship stays an order of her fleet, which the leader can instruct.
- **Merchant ships are a capacity and not ships with names:** for each station, how much may leave in one sailing, as data, with one speed and one use of fuel for all of them. It is simpler, because nobody commands or repairs them yet. The Economy module allows it: a convoy without cargo ships of its own counts as one. The price: a loss at sea takes the whole cargo and not a share. When battles need single merchant ships, the capacity is divided into them.
- **The order names the fleet.** Otherwise a rule would have to guess it, or a ship would lie somewhere without an office that can send her.
- **The hull's class says how the ship sails.** `HullClass` gets an optional speed and use of fuel. A class without them, as in older files, ends in part A's report and gives no ship. A file that names only one of the two is refused.
- **Her identifier is made and not drawn:** the station and the day on which she was finished. The [plan of part C](new-ships.md) says why it is no running number. The save holds the ships that were built.
- **She is a ship without a character.** An officer is her ship, so a hull has to exist first. An awakening gives a hull her character, and that order comes later. Until then she sails by her fleet's order, and has no post, abilities, trust or letters. Part C checks every rule that reads a ship's character with a ship that has none: forecasts, standings, reports and the links of the pages.
- **Ships come from the state and no longer from the scenario alone.** This is the risky part of C: the fleet, the offices, the check of a save and the screens take the list from the scenario today. One place will hold it.
- **News.** Four events for part A: a hull laid down and finished, a project begun and ended. The station's office and the leader's hear of them, as of a shortage. A finished ship is shown to the leader only once that news has arrived.
- **What an office reads of a yard** is the class, the days done and the days in all, as of the day of the reading. Of a hull that was laid down since, she reads 0 days. `ShortDays` counts the steel of a yard that the office has heard of, which closes the gap named in [station-figures](station-figures.md). It leaves out what a project will yield.
- **Reserves of all goods** use the list of changes that exists for fuel.

## The save

Part A adds the yard's job and the projects as fields that may be absent, so saves of format 6 still load. That was easier than the new number planned first. Part B adds the cargo at sea, and part C the ships that were built. **Saves are not kept across these three parts.**

## Tests besides

- Each refusal, by the office itself and by an instruction. Two hulls for one yard in one minute: the newer order replaces the older, as today.
- Random campaigns with these orders: reloaded, cut and played in other steps they end the same, and a reader is never told of an event early. Two plays that differ in one unheard hull show the leader the same page.
- A damaged save: a job at a station without a yard, more days done than there are, a project of an unknown government, a built ship with a taken identifier.
- Without an economy every campaign ends as before.

## Not here

A hull that takes a single day: between the news that she was laid down and those of the close, the leader reads of an empty yard. The state output does not list yards and projects yet. Workers and money, a second hull at a yard, repair, stopping or changing an order, the awakening of a hull and its price, a name for the project and for the hull's class, and who may use a yard that has changed hands.

## Open, with the answer this plan takes

1. **May the station's office lay down a hull without the leader?** Yes, as it sets its reserve today. She can instruct it, and hears of it.
2. **What if the station falls while she is built?** The step for war decides. Until then no station changes hands.
