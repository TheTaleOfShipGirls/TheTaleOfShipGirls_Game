# The inside of the Economy module

Status: built, 2026-12-25. The game closes days with it since 2026-12-26, see [how it joins](economy-wiring.md). Its orders are not called yet. The names of types and calls were agreed with the owner of the campaign's core before any rule was written.

**Goal.** Stations hold goods, use and make them each day, turn iron into steel and build hulls. All of it is pure functions over one immutable state, tested alone. This plan ends there. Wiring it into the campaign, saves, orders and screens is a later change by another author.

## Rules

| Rule | What happens |
| --- | --- |
| Goods are data | A plan lists goods, station classes and hull classes. The code names none of them |
| The day | The caller unloads arrivals, then closes the day. Each station uses, smelts, makes, then its yard works. Projects come last |
| Use | Down to 0. What is missing is reported as `SHORT` and not made up later |
| Work | A station short of its working good, here supplies, makes nothing that day and its yard stands still |
| Works | Whole batches of a recipe, iron into steel, up to a daily limit and the steel store's full mark. Too little iron: `WORKS_WAITING`. Iron made today is smelted tomorrow |
| Make | Up to the full mark. Cargo may go above it |
| Yard | One hull at a time, or `YARD_BUSY`. A day without its steel is lost: `YARD_WAITING` |
| Project | One for each government, or `PROJECT_TAKEN`. When it ends, one station receives a fifth good, and hulls laid down afterwards take fewer days |
| Awakening | Costs an amount of that fifth good at one station, or `MATERIAL_SHORT` and nothing is spent |
| Cargo | Leaves only above the reserve, with the escorts' fuel, or `FUEL_RESERVE` or `CARGO_RESERVE` and nothing moves. A cargo for the station it is at is `ALREADY_THERE`. Each good is split evenly over the cargo ships in whole units. What is left over goes one unit each to the first ships by identifier. A ship that sinks takes her share, and the rest is credited on arrival |

Whole numbers only. No clock, no random number: the caller says which day it closes. The module stores no history. It returns its entries, and the caller decides what is recorded.

It does not know who holds a station, when a convoy arrives, or what becomes of a finished hull. Those belong to World, Operations and Government ([ADR-0009](../adr/0009-modules-and-who-owns-what.md)).

## Worked examples, which become the first tests

| Example | Input | Result |
| --- | --- | --- |
| Quiet days | A port with 500 t of fuel and 3,690 t of supplies, two days | Fuel 496, then 492. Supplies 3,700, the full mark, on both |
| Supplies run out | A yard 7 days into a hull, with 300 t of steel and 30 t of supplies; 250 t of supplies come on day 5 | Works on days 1 and 2, short by 8 t and then 22 t, works again on day 5: 10 days done |
| Relief of a base | A port with 4,400 t of fuel and a reserve of 450 is asked for 3,900 t and 120 t for the escorts | `CARGO_RESERVE`. 2,100 t and 120 t may sail |
| A hull | Two yards lay down an escort, 12 t of steel a day for 40 days, with 900 t of steel and with none | Day 40: the first is finished with 740 t left. The second has 26 days done |
| A project | Begun on day 0, 70 days. Hulls laid down on days 50 and 90 | Finished on days 90 and 120: the second takes 30 days |
| A cruiser | 110 days. An escort is ordered at the same yard on day 50 | `YARD_BUSY`. The cruiser is finished on day 110 |
| Iron stops | A yard with 30 t of steel and 38 t of iron; 600 t of iron come on day 6 | The works wait on days 3 to 5, the yard on days 5 and 6. Building again on day 7 |
| An awakening | A yard with 13 units of the fifth good and a base with none, price 6 | At the base `MATERIAL_SHORT`. After 6 units arrive, it is paid |
| Part of a convoy sinks | 1,000 t of fuel and 50 t of supplies on three cargo ships. The first is lost on day 4 | 334 t and 17 t are lost with her. On day 16 the others bring 666 t and 33 t |

Every number here and in the tests is invented. A game's own figures come from data, so none of them is in the code.

## Tests besides

- Every refusal: unknown good, station, convoy or hull class, a busy yard, no yard, too little stock, a bad amount. A refusal changes nothing.
- A second set of goods and classes with other names runs through the same code and gives the same numbers.
- Stations given in another order give the same result. A state taken apart and restored goes on the same. Contradictory parts are refused.
- A year of an invented world of 96 stations gives the stocks and counts of a calculator written apart from this code.

## Measured

One year of 96 stations through the module alone, Release build, Apple M5, .NET 11.0.1, the middle of 40 runs: 8 ms and 15 MiB allocated. With yards that never rest, seven projects and 234 convoys of three ships: 21 ms and 20 MiB.

## For the wiring

- Compare parts of two states, not the states: `==` on `Stores` or on what it holds compares references.
- The module takes any text as a government, except a blank one, which is `NO_GOVERNMENT`. `LayDown` throws for that, because its refusal is not told the government.
- A plan with a missing part is refused with `ECONOMY_MISSING` and the name of the part.
- `Stores.Open` and `Stores.Restore` make the state. Its parts `Day`, `Stations`, `Cargo` and `Projects` are plain records, and a save has to hold all four.
- Unload what arrives on a day, then close that day. Each day is closed once and in order. Arrivals and losses name the open day, `Day` + 1, or they throw.
- Every order has a refusal beside it that returns a code or null. An order given in spite of one throws.
- `CloseDay` returns an entry for every short day, about 37,000 in a year of the invented world. Record the first and the last day of a shortage, not each.
- `CARGO_RECEIVED` and `CARGO_LOST` come once for each good aboard. A convoy without cargo is unknown here, so ask `Cargo` first.
- `Load` is given the identifiers of the cargo ships. Without any of their own, name one after the convoy, because a ship that already carries a cargo is `SHIP_COMMITTED`. `LoseShip` takes one with her share, `Lose` the whole convoy.
- A finished hull is an entry with her class. Making the ship belongs to Operations.
- A project gives its yield to the station named at its start, even if that station has changed hands since.

## Left out

More than one hull at a time, trade, money, workers, repair, a reader for a data file, and everything outside the module. The module `Supply`, which held only fuel, stayed until the wiring replaced it.
