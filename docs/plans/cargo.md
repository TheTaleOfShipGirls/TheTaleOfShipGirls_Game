# Cargo between stations

Status: B1 is built, 2026-12-27, and B2 and B3, 2026-12-28. B4, 2026-12-29. Part B of the [orders for a station](yard-orders.md).

**Goal.** A shortage at one station ends because another one sent the good. A larger world keeps going without a person who gives every order.

## Four pull requests

| # | What | Done when |
| --- | --- | --- |
| B1 | One sailing: a station's office orders it, the goods are at sea, and they are credited on arrival | C1 to C7 |
| B2 | Standing shipments: a station sends the same goods again and again. A scenario can open with some | C8 to C11 |
| B3 | Both may go to a station of another government | C6 and C12 to C15 |
| B4 | A page can say what a sailing would take, and why a standing shipment did not sail | C16 to C21 |

**B2 is what keeps a larger world alive.** With B1 alone a person would have to order each sailing of each station, and nobody orders for the other governments before their planning exists.

## The orders

| Order | Who gives it | Refused with |
| --- | --- | --- |
| B1 `SendCargo(From, To, Goods)`: an amount of each good | The office of `From`, alone or on the leader's word | `NO_SHIPPING`, `ALREADY_THERE`, `NO_ROUTE`, `UNKNOWN_GOOD`, `ORDER_AMOUNT`, `SHIPPING_CAPACITY`, `SHIPPING_BUSY`, `FUEL_RESERVE`, `CARGO_RESERVE` |
| B2 `SetShipment(From, To, Good, Amount)`: 0 ends it | The same | The same, but nothing about stocks, reserves or capacity, which are asked at each sailing |

## The merchant ships

They are a capacity and not ships with names. The plan of the economy gets an optional part, and the figures are data:

- For all of them: one speed, and one use of fuel for each nautical mile.
- For each class of station, or a station of its own: **the capacity for a day.** That is how much may leave in all its sailings of that day, in units of all goods together.

**A station can supply several ports on one day.** All its sailings of a day share the capacity, and what goes beyond it is `SHIPPING_CAPACITY`. To each destination there is one sailing a day at most, and a second one is `SHIPPING_BUSY`. A day begins with the minute in which the one before it is closed.

### How standing shipments divide a day

- They sail in the minute of the close, after the orders of that minute. So an order that a person gives for that minute comes first.
- They take their turn **in the order in which they were set,** or in which the scenario lists them. A new amount keeps the place. A shipment that was ended and is set again goes to the end.
- Each takes as much of its amount as the rest of the capacity and the stock above the reserve allow. The next one gets what is left. That can be nothing.
- Several goods for one destination sail together, as one sailing, at the turn of the first of them. Its fuel is taken once. Without that fuel nothing goes there, and the next destination gets its turn.
- A destination that a person has served in that minute is left out for the day. Later on that day an order to a port that a standing shipment has served is `SHIPPING_BUSY`. Whoever wants to send more there raises the shipment.

## Worked examples

With `samples/supply.json`, whose figures are invented. New in it: 8 knots, 40 thousandths of fuel for a mile, and a capacity of 60 a day at `st-a1` and `st-a2`. The way is 240 miles, so a sailing takes 1,800 minutes and 10 of fuel. News take 360 minutes. Without cargo `st-a2` is short of supplies on day 12.

| Example | Input | Result |
| --- | --- | --- |
| C1 Relief | `st-a1` sends 60 of supplies at minute 1,440 | They leave at 1,441. `st-a1` has 65 of supplies and 405 of fuel left. They arrive at 3,241, on day 3. `st-a2` has 119 when that day closes and is short on day 21 |
| C2 Too much | 61 of supplies, or 40 of supplies and 21 of steel | `SHIPPING_CAPACITY`. The same for 40 to `st-a2` and, on the same day, 21 to a third port |
| C3 The reserve | `st-a1` keeps back 70 of its 125 of supplies, and 60 are to go | `CARGO_RESERVE`. 55 may go |
| C4 Twice a day | 20 to `st-a2` at minute 1,440, 20 more at 1,500 and 20 more at 2,880 | The second is `SHIPPING_BUSY`, although 40 of the capacity are left. The third leaves, on the next day |
| C5 Who knows | The sailing of C1. The leader is at `st-a1` | She and that office know at once. `st-a2` reads at 1,801 what comes and when, and only then its short day goes from 12 to 21. It sees the arrival at 3,241, and she reads of it at 3,601 |
| C6 Another government | A sailing to `st-b1` | Until B3 `FOREIGN_DESTINATION`. Since then it sails, as C1. The way is 480 miles, so it takes 3,600 minutes and 20 of fuel |
| C7 A reload | Saved at sea and loaded | The same stocks at the same minutes |
| C8 A standing shipment | `st-a1` sends 5 of supplies a day to `st-a2` | One sailing in the minute of each close. An order for 5 more on the same day is `SHIPPING_BUSY` |
| C9 Not enough | Only 3 above the reserve | It sends 3. With nothing to spare, or without the fuel, nothing sails and nobody is told each day |
| C10 One sender, two receivers | A third port `st-a3`, also 240 miles from `st-a1`. Shipments of 40 of supplies to `st-a2` and then 40 to `st-a3`. `st-a1` has 125 and keeps back 30 | On that day 40 go to `st-a2` and 20 to `st-a3`, which is the capacity of 60. If `st-a1` keeps back 75, 40 and 10 go. If it keeps back 90, 35 go to `st-a2` and nothing to `st-a3` |
| C12 Who hears abroad | The sailing of C6, at minute 1 | The port `st-b1` and its leader read of it at 361: what comes and when. The leader of the sender reads of the landing 360 minutes after it |
| C13 What nobody reads abroad | The reports of C12 | What is left in the other government's port is in neither report. Its pages stay closed |
| C14 A shipment abroad | `st-a1` sends 7 of supplies a day to `st-b1`, and sets it to 0 at minute 100 | `st-b1` and its leader count on it until 460, and on the whole amount, whatever `st-a1` has |
| C15 What the sender does besides | `st-a1` also sends to `st-a2` | Nothing that `st-b1` or its leader can ask tells of that shipment |
| C16 What it would take | `st-a1` asks at minute 1,440, without goods | `st-a2`: 240 miles, 1,800 minutes, 10 of fuel, no refusal. `st-b1`: 480 miles, 3,600 minutes, 20 of fuel, no refusal |
| C17 With goods | 61 of supplies, and 60 of fuel | The first says `SHIPPING_CAPACITY` for every port. The second leaves 70 less of fuel at `st-a1` when it goes to `st-a2` |
| C18 Who may ask | `st-a2` or the leader of `gov-b` asks about `st-a1` | Null |
| C19 No fuel | `st-a1` keeps back all its fuel. 5 of supplies a day stand for `st-a2` | After the midnight that closes day 1 its reading says: supplies to `st-a2`, day 1, `FUEL_RESERVE`. No event. The leader, who is elsewhere, reads it 360 minutes later. `st-a2` never does |
| C20 One goes, one does not | Supplies and steel stand for `st-a2`, and all steel is kept back | The supplies sail. Steel has `CARGO_RESERVE` |
| C21 The next night | The fuel of C19 is released | It sails, and the reason is gone |
| C11 A world that keeps going | A year with a shipment of 7 of supplies a day to `st-a2` in the file, and no order. `st-a1` makes 18 of supplies and 15 of fuel a day | `st-a2` is never short of supplies |

C11 needs those two figures. In the sample `st-a1` makes only 5 more of supplies a day than it uses, and the port uses 7. Nobody there makes fuel, so after some weeks none would be left for the sailings. The test changes the figures and the sample stays.

## Choices

- **Until B3 only to stations of the same government.** At first on a direct route, and since [moves over several routes](fleet-moves.md) on the shortest way. The wider case is not free: another government has to hear of what it gets.
- **To other governments, since B3.** All are at peace until war exists, so every government takes the cargo of every other one. A way for a scenario or a leader to forbid it comes with the agreements in the plan for [moving fleets](fleet-moves.md). Nothing is said about prices, and nothing is counted as owed. The sender pays the fuel. A shipment in the scenario is the trade agreement for now.
- **Across a border each side reads what it is part of, and no stocks.** The receiving port and its leader hear of a sailing, a landing, and a shipment to them that is set or ended. The sender's leader hears of the landing. What a report says was left in a port is for the leader of that port. Of a foreign sender they know only the shipments to themselves, so they count on the whole amount, even if its capacity is too small for all.
- **No escort is needed, and none can be given yet.** A warship sails only by an order of her fleet. Until battles exist nothing attacks a cargo, so nothing sinks.
- **The planned convoys of a scenario stay without cargo.** The Economy module could load them, but no order would say what.
- **Two orders of one minute for different destinations both act.** For the same destination the newer replaces the older.
- **A sailing gets an identifier that is made** from the two stations and the day, for example `cargo:st-a1:st-a2:2`. There is one a day to each destination, so it names one sailing. The first plan had a running number. A gap in it would have told a reader of sailings that she has not heard of.
- **A cargo above the full mark is credited whole,** as the module does today.
- **In one minute** cargo arrives with the ships, then the day closes, then warships take their fuel, then cargo leaves. So a cargo never takes the fuel that a warship ordered in the same minute.
- **What is known of a stock gets harder.** Until now only a sailing warship changed a stock within a day, and she told how much fuel was left. A sailing and an arrival of cargo tell the same for each of their goods. Whoever has heard of it counts from there. This is the risky part of B1.
- **The days until a shortage count the cargo that the reader has heard of,** on the day it is due. Of standing shipments they count those that the reader knows. **The leader's office lets each sailing take what its sender will have,** counted day by day from the last stocks that she has heard of, through all stations that feed it. **An office of a station counts on the whole amounts,** as far as the capacity of the sender allows. It does not know what others have, and a shorter day would tell it. This differs from the first plan, which had one rule for both.
- **Whoever knows of a shipment expects its sailings.** Between a midnight and the news of it the leader counts what will have sailed, so a check of an order for the same port says `SHIPPING_BUSY` at once. If the yard did something else that she has not heard of, she is wrong until the news come.
- **A reading says how much of the day's capacity has been used,** as far as the reader has heard.
- **A reading lists what is on its way to a station:** from where, which goods, and when it is due. Cargo stays in the list until the reader hears that it landed, so for the leader it can be past its hour.
- **What the station then holds is told to the leader's office only,** like the fuel that a warship leaves. A port hears what comes, and not how much the sender has.
- **Standing shipments are not repeated orders.** They write no order into the log. Each sailing is an event like any other, so a year of 96 stations that send every day adds about 200 events a day. A campaign keeps 30,000 records at most, so the size was counted again, see the [figures](../figures.md). A midnight with shipments stays within its target of 50 ms.

## What the pages may ask (B4)

**What a sailing would take.** `Campaign.Shipping(office, from, goods)` answers with one offer for each other station, the nearest first, in the form that `Moves` has for a fleet: the stations between, miles, minutes, fuel, the fuel left, and the code that would refuse the order.

- The office of `from` and its leader's office may ask. Anyone else gets null, and so does everyone in a scenario without merchant ships.
- It counts from what the asking person has heard, as the check of an order does, and with the same code. So an offer and `Preview` of the same order cannot differ.
- Without goods the code is what stops even one unit of every good. A page can show the list of ports before anything is chosen.
- The fuel left is after the way and after any fuel among the goods.
- It says nothing about the receiving port.

**Why a standing shipment did not sail.** A station's reading gets a list of the shipments from there that sent nothing, or less than they were set to (see the [forecast](cargo-forecast.md)), at the last midnight, each with the day that closed and one code:

| Code | Meaning |
| --- | --- |
| `SHIPPING_CAPACITY` | Orders and the shipments before it used up the day |
| `SHIPPING_BUSY` | An order of that minute had already sent a cargo to that port |
| `FUEL_RESERVE` | Too little fuel above the reserve for the way |
| `CARGO_RESERVE` | Nothing of the good above the reserve |

- They are asked in the order of the table, as for an order of one unit.
- **One midnight is kept with the shipments, and no event is written.** An event a day for each shipment that waits would fill the record of a large world. Where news take time, the midnight before is kept as well, for whoever has not heard of the last one.
- **Only those who may read the stocks of the sender read a reason:** its office at once, and its leader's when the news of that midnight have arrived, or at once if she is there. The receiving port reads nothing, because a reason tells what the sender has.
- **A shipment that sent a part has no reason.** The report of the sailing says how much left.
- The reason stays until the next midnight, also if the amount has been changed since. A shipment that has ended shows none. If it is set again on the same day, it shows the reason again, because it is still what happened.

## The save

B4 adds the reasons of the last midnight, and of the one before where news take time. The field may be absent, so older saves load and have no reasons until the next midnight. An older build refuses a save that has some. Loading compares the last midnight with what sailed.


B1 adds the cargo at sea and what each station has sent on the present day and where to. Both may be absent, so saves of format 6 still load, as in part A. Loading compares them with the record of what sailed. B2 adds the standing shipments in their order and, where news take time, the changes that not everyone has heard of. Both may be absent as well.

## Tests besides

- **Nothing is lost:** in random plays, what is in stock and at sea changes only by what is made, used and burnt.
- The division of a day: random shipments, stocks, reserves and capacities against a second calculation written apart from the code. No capacity is passed, no reserve touched, and the order of the file decides.
- Every refusal, alone and on the leader's word. The check before an order says the same.
- Pairs of random plays that differ in one unheard sailing: no answer to the leader or to the receiving station differs before the news arrive.
- Random campaigns with cargo: reloads, cuts and other steps of the clock change nothing.
- Damaged saves: a cargo without an arrival, or due in the past, of an unknown good, or with the event of another one.

## Not here

Single merchant ships, losses at sea, escorts for cargo, several routes in one sailing, prices, debts, and a rule that decides by itself who needs what.

## Decided

1. **The limit is a capacity for a day, and one sailing a day to each destination.** The first draft allowed a station one sailing a day. A yard that supplies three ports could then have served one of them. A number of merchant ships that are away until they return would be closer to life, and can replace this rule later.
2. **Standing shipments are part of this step,** as B2. Without them a larger world runs dry unless a person orders each sailing.
3. **The leader hears of every sailing,** as of ships. It was measured what 96 stations with standing shipments do to the 30,000 records and to her list of reports, see the [figures](../figures.md). There is one event for each sailing, and the screens gather them.
