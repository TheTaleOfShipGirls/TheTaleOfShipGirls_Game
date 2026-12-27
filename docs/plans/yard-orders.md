# Orders for a station: keep back, build, research

Status: planned, 2026-12-27. Part 3 of [the economy](economy-wiring.md).

**Goal.** A player keeps a good back, lays down a hull and begins the project. Each order is carried out or refused with its reason, survives a reload, and is heard of like other news. A finished hull becomes a ship that can sail.

## Two pull requests, each leaves a game that runs

| # | What | Done when |
| --- | --- | --- |
| A | The three orders, their events, the save, and what an office reads of a yard and of the project | Y1 to Y5. A hull that is finished is reported, and is not a ship yet |
| B | A finished hull joins a fleet | Y6 and Y7 |

## Orders

| Order | Who gives it | Refused with |
| --- | --- | --- |
| `SetReserve(Station, Good, Amount)` | The station's office | `UNKNOWN_GOOD`, `ORDER_AMOUNT` |
| `LayDownHull(Station, Hull, Fleet)` | The station's office | `UNKNOWN_HULL_CLASS`, `NO_YARD`, `YARD_BUSY`, `UNKNOWN_FLEET`, or `FOREIGN_FLEET` for a fleet of another government |
| `BeginProject(Station)`: the station that receives the yield | The leader's office | `NO_PROJECT`, `PROJECT_TAKEN`, or `FOREIGN_STATION` |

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

- **The order names the fleet.** Otherwise a rule would have to guess it, or a ship would lie somewhere without an office that can send her.
- **The hull's class says how the ship sails.** `HullClass` gets an optional speed and use of fuel. A class without them, as in older files, ends in part A's report and gives no ship. A file that names only one of the two is refused.
- **Her identifier is made and not drawn:** the class with a running number, the first that no one in the scenario or the game has. The save holds the ships that were built. Names for her come later, with the persons aboard.
- **She has no commander,** like other ships without one. She can sail alone or with others. Who goes aboard is a later order.
- **Ships come from the state and no longer from the scenario alone.** This is the risky part of B: the fleet, the offices, the check of a save and the screens take the list from the scenario today. One place will hold it.
- **News.** Three events for part A: a hull laid down, a hull finished, and a project begun or ended. The station's office and the leader's hear of them, as of a shortage. A finished ship is shown to the leader only once that news has arrived.
- **What an office reads of a yard** is the class, the days done and the days in all, as of the day of the reading. `ShortDays` counts the steel of a yard that the office has heard of, which closes the gap named in [station-figures](station-figures.md).
- **Reserves of all goods** use the list of changes that exists for fuel.

## The save

Part A adds the yard's job and the projects, and the form gets a new number. Older saves are refused with the sentence that exists. Part B adds the ships that were built. If both parts land close together, they can share the number.

## Tests besides

- Each refusal, by the office itself and by an instruction. Two hulls for one yard in one minute: the newer order replaces the older, as today.
- Random campaigns with these orders: reloaded, cut and played in other steps they end the same, and a reader is never told of an event early. Two plays that differ in one unheard hull show the leader the same page.
- A damaged save: a job at a station without a yard, more days done than there are, a project of an unknown government, a built ship with a taken identifier.
- Without an economy every campaign ends as before.

## Not here

Workers and money, a second hull at a yard, repair, stopping or changing an order, cargo, the price of an awakening, a name for the project and for the hull's class, and who may use a yard that has changed hands.

## Open, with the answer this plan takes

1. **May the station's office lay down a hull without the leader?** Yes, as it sets its reserve today. She can instruct it, and hears of it.
2. **What if the station falls while she is built?** The step for war decides. Until then no station changes hands.
