# The economy joins the game

Status: part 1 is done, 2026-12-26. Parts 2 and 3 are planned, part 3 in [its own plan](yard-orders.md). It builds on the [Economy module](economy.md) and on the [cut of old days](bounded-history.md).

**Goal.** The clock runs, stations use and make goods each day, and a player can read what each station has. Then she can keep goods back, lay down a hull and begin the project.

## Three parts, each a pull request that leaves a game that runs

| # | What | Done when |
| --- | --- | --- |
| 1 | A scenario may hold an economy. Each day is closed, saved and reported. The command line and the campaign's view show the stocks | The examples below. A scenario without an economy plays to the same end as before, and a test proves it |
| 2 | The core first gives [what the page needs](station-figures.md). The map runs the clock and its station panel shows the stocks. The owner of the screens writes it against the types of part 1 | A person can run ten days and watch a stock fall |
| 3 | Orders: a reserve for each good, lay down a hull, begin the project. A finished hull becomes a ship | An order is given, refused with its reason, or carried out, and survives a reload |

Cargo in convoys comes with moves between any two stations, the step after this one.

## Worked examples for part 1

**Every number is invented.** Day 1 begins at minute 0 and closes at minute 1,440.

| Example | Input | Result |
| --- | --- | --- |
| W1 A quiet day | A port with 500 of fuel uses 4 a day | 496 from minute 1,440, and 492 from minute 2,880 |
| W2 The clock's steps do not matter | Ten days in one step, or minute by minute with a reload after each | The same state |
| W3 A ship arrives and one leaves in the minute of the close | Both at minute 1,440 | The arrival first, then the day is closed, then the order takes its fuel |
| W4 A shortage | Supplies run out on day 3 and come back on day 7 | Two events and none for the days between: short on day 3, and no longer short on day 7, after 4 days |
| W5 Who knows | News take 360 minutes. A port's stock changes at the close of day 1 | Its own office reads the new stock at once, the leader 360 minutes later. Another government never |
| W6 No economy in the file | The convoy sample | Fuel as today: it falls with each departure, and nothing refills it |

## Choices

- **One owner of stocks.** `Stores` replaces `FuelStores`. A scenario without an economy gets a plan with fuel as its only good and a class of its own for each station, which makes and uses nothing. For that, the recipe of the works, the project and the price of an awakening may be absent from a plan. An order for something absent is refused with `NO_PROJECT` or `NO_AWAKENING`.
- **The economy is an optional block of a version 3 scenario:** `economy` with the plan, and for each station its class and its own figures. Goods and classes are data, so no name of a good is in the code. A station with an economy has no `fuel` of its own in the file.
- **The day is closed after arrivals and losses and before orders,** in a new phase. The numbers of the phases change once, with room between them, and no old number is used again.
- **A shortage is a state with a beginning.** The state holds which station is short of which good and since when. Only the first and the last day become events, and the last one says how many days it was, so nobody has to count again. The same holds for works and yards that wait.
- **What the leader reads is a closed day, not the present.** Stocks of the last closed days are kept for as long as news can take, which is a day at most. **A figure always comes with the day it is from,** and the screen says it. A departure she has heard of since then counts as well, as today.
- **A look-ahead closes days like the game does.** It must not tell more than the person knows: today it also counts sailings that she has not heard of. That fault is older, and part 1 mends it, because stocks would make it worse.

## Tests besides

- The conversion changes nothing: the convoy sample and all random campaigns without an economy end as before, apart from the form of the save.
- Random campaigns with an economy, with and without a cut, are equal at every step.
- A year of 96 stations in the invented world: time, memory and the size of a save, measured. The module alone needs 8 ms.
- A damaged save is refused: a stock below 0, a day that was not closed, a shortage without a beginning.

## Risks

- After a cut the screens miss more than the journal: rows of the inbox about single ships, and the count of orders in the top bar. The engineering record names only the journal today, and part 1 corrects it.
- **Saves break again,** with parts 1 and 3. Older ones are refused with a sentence.
- Days that are cut go into an archive since 2026-12-29, for whoever saves through it. See part 3 of the plan for the [history](bounded-history.md).
- A full map needs a scenario with a class for every station. The public repository gets a small invented one. A private one is written elsewhere, against the format of part 1, and lies beside the player's own world file.

## Not here

Trade, money, workers, repair, cargo, a chart of a stock over time, and yards that change hands.
