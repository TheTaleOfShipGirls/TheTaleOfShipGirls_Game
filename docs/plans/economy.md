# The inside of the Economy module

Status: proposed, 2026-12-25. The names of types and calls are being agreed with the owner of the campaign's core. No rule is written before that.

**Goal.** Stations hold goods, use and make them each day, turn iron into steel and build hulls. All of it is pure functions over one immutable state, tested alone. Nothing in the game calls it yet: wiring it into the campaign, saves, orders and screens is a later change by another author.

## Rules

| Rule | What happens |
| --- | --- |
| Goods are data | A plan lists goods, station classes and hull classes. The code names none of them |
| The day | The caller unloads arrivals, then closes the day. Each station uses, smelts, makes, then its yard works. Projects come last |
| Use | Down to 0. What is missing is reported as `SHORT` and not made up later |
| Work | A station short of its working good, here supplies, makes nothing that day and its yard stands still |
| Works | Whole batches, 3 t of iron into 2 t of steel, up to a daily limit and the steel store's full mark. Too little iron: `WORKS_WAITING`. Iron made today is smelted tomorrow |
| Make | Up to the full mark. Cargo may go above it |
| Yard | One hull at a time, or `YARD_BUSY`. A day without its steel is lost: `YARD_WAITING` |
| Project | One for each government, or `PROJECT_TAKEN`. When it ends, one station receives a fifth good, and hulls laid down afterwards take fewer days |
| Awakening | Costs an amount of that fifth good at one station, or `MATERIAL_SHORT` and nothing is spent |
| Cargo | Leaves only above the reserve, with the escorts' fuel, or `FUEL_RESERVE` or `CARGO_RESERVE` and nothing moves |

Whole numbers only. No clock, no random number: the caller says which day it closes. The module stores no history. It returns its entries, and the caller decides what is recorded.

It does not know who holds a station, when a convoy arrives, or what becomes of a finished hull. Those belong to World, Operations and Government ([ADR-0009](../adr/0009-modules-and-who-owns-what.md)).

## Worked examples, which become the first tests

| Example | Input | Result |
| --- | --- | --- |
| Quiet days | A port with 600 t of fuel and 4,990 t of supplies, two days | Fuel 595, then 590. Supplies 5,000, the full mark, on both |
| Supplies run out | A yard 10 days into a hull, with 500 t of steel and 40 t of supplies; 300 t of supplies come on day 5 | Works on days 1 and 2, short by 10 t and then 30 t, works again on day 5: 13 days done |
| Relief of a base | A port with 6,000 t of fuel and a reserve of 600 is asked for 5,400 t and 150 t for the escorts | `CARGO_RESERVE`. 3,000 t and 150 t may sail |
| A hull | Two yards lay down an escort, 16 t of steel a day for 75 days, with 1,500 t of steel and with none | Day 75: the first is finished with 1,050 t left. The second has 46 days done |
| A project | Begun on day 0, 120 days. Hulls laid down on days 100 and 175 | Finished on days 175 and 235: the second takes 60 days |
| A cruiser | 225 days. An escort is ordered at the same yard on day 100 | `YARD_BUSY`. The cruiser is finished on day 225 |
| Iron stops | A yard with 40 t of steel and 40 t of iron; 900 t of iron come on day 6 | The works wait from day 3, the yard on days 5 and 6. Building again on day 7 |
| An awakening | A yard with 20 units of the fifth good and a base with none, price 10 | At the base `MATERIAL_SHORT`. After 10 units arrive, it is paid |

## Tests besides

- Every refusal: unknown good, station, convoy or hull class, a busy yard, no yard, too little stock, a bad amount. A refusal changes nothing.
- A second set of goods and classes with other names runs through the same code and gives the same numbers.
- Stations given in another order give the same result. A state taken apart and restored goes on the same. Contradictory parts are refused.
- Goods balance: what is there at the end is what was there, plus made and received, less used and sent.

## Measured

One year of 96 stations through the module alone: time and allocations, in the pull request.

## Left out

More than one hull at a time, trade, money, workers, repair, a reader for a data file, and everything outside the module. The existing `Supply` stays as it is until the wiring replaces it.
