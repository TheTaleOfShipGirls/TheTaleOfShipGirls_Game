# Cargo between stations

Status: planned, 2026-12-27. Part B of the [orders for a station](yard-orders.md). No code yet.

**Goal.** A shortage at one station ends because another one sent the good. A larger world keeps going without a person who gives every order.

## Two pull requests

| # | What | Done when |
| --- | --- | --- |
| B1 | One sailing: a station's office orders it, the goods are at sea, and they are credited on arrival | C1 to C7 |
| B2 | Standing shipments: a station sends the same goods again and again. A scenario can open with some | C8 to C10 |

**B2 is what keeps a larger world alive.** With B1 alone a person would have to order each sailing of each station, and nobody orders for the other governments before their planning exists.

## The orders

| Order | Who gives it | Refused with |
| --- | --- | --- |
| B1 `SendCargo(From, To, Goods)`: an amount of each good | The office of `From`, alone or on the leader's word | `NO_SHIPPING`, `ALREADY_THERE`, `FOREIGN_DESTINATION`, `NO_ROUTE`, `UNKNOWN_GOOD`, `ORDER_AMOUNT`, `SHIPPING_CAPACITY`, `SHIPPING_BUSY`, `FUEL_RESERVE`, `CARGO_RESERVE` |
| B2 `SetShipment(From, To, Good, Amount)`: 0 ends it | The same | The same, but nothing about stocks, reserves or capacity, which are asked at each sailing |

## The merchant ships

They are a capacity and not ships with names. The plan of the economy gets an optional part, and the figures are data:

- For all of them: one speed, and one use of fuel for each nautical mile.
- For each class of station, or a station of its own: how much may leave in one sailing, in units of all goods together.

**A station sends one sailing a day at most.** Without that a capacity for each sailing would limit nothing, because an order can be given every minute. A second one on the same day is `SHIPPING_BUSY`.

## Worked examples

With `samples/supply.json`, whose figures are invented. New in it: 8 knots, 40 thousandths of fuel for a mile, and a capacity of 60 at `st-a1` and `st-a2`. The way is 240 miles, so a sailing takes 1,800 minutes and 10 of fuel. News take 360 minutes. Without cargo `st-a2` is short of supplies on day 12.

| Example | Input | Result |
| --- | --- | --- |
| C1 Relief | `st-a1` sends 60 of supplies at minute 1,440 | They leave at 1,441. `st-a1` has 65 of supplies and 405 of fuel left. They arrive at 3,241, on day 3. `st-a2` has 119 when that day closes and is short on day 21 |
| C2 Too much | 61 of supplies, or 40 of supplies and 21 of steel | `SHIPPING_CAPACITY` |
| C3 The reserve | `st-a1` keeps back 70 of its 125 of supplies, and 60 are to go | `CARGO_RESERVE`. 55 may go |
| C4 Twice a day | A second sailing at minute 1,500, and one at 2,880 | `SHIPPING_BUSY`. The second leaves |
| C5 Who knows | The sailing of C1. The leader is at `st-a1` | She and that office know at once. `st-a2` reads at 1,801 what comes and when, and only then its short day goes from 12 to 21. It sees the arrival at 3,241, and she reads of it at 3,601 |
| C6 Another government | A sailing to `st-b1` | `FOREIGN_DESTINATION` |
| C7 A reload | Saved at sea and loaded | The same stocks at the same minutes |
| C8 A standing shipment | `st-a1` sends 5 of supplies a day to `st-a2` | One sailing each day, right after the close |
| C9 Not enough | Only 3 above the reserve | It sends 3. With nothing to spare, or without the fuel, nothing sails and nobody is told each day |
| C10 A world that keeps going | A year of the sample with standing shipments in its file, and no order | No station of `gov-a` is short of supplies |

The amounts of C8 to C10 are checked against the sample before B2 is built, because its yard makes only 5 more of supplies a day than it uses, and the port uses 7. The sample may need another figure.

## Choices

- **Only to stations of the same government, on a direct route.** The wider case is not free: another government has to agree, and has to hear of what it gets. The step for moves opens it.
- **No escort is needed, and none can be given yet.** A warship sails only by an order of her fleet. Until battles exist nothing attacks a cargo, so nothing sinks.
- **The planned convoys of a scenario stay without cargo.** The Economy module could load them, but no order would say what.
- **A sailing gets an identifier that is made:** `cargo:` and a running number. The save holds the number.
- **A cargo above the full mark is credited whole,** as the module does today.
- **In one minute** cargo arrives with the ships, then the day closes, then warships take their fuel, then cargo leaves. So a cargo never takes the fuel that a warship ordered in the same minute.
- **What is known of a stock gets harder.** Until now only a sailing warship changed a stock within a day, and she told how much fuel was left. A sailing and an arrival of cargo tell the same for each of their goods. Whoever has heard of it counts from there. This is the risky part of B1.
- **The days until a shortage count the cargo that the reader has heard of,** on the day it is due. Of standing shipments they count those that the reader knows, as long as the sender's last known stock allows it.
- **A reading lists what is on its way to a station:** from where, which goods, and when it is due.
- **Standing shipments are not repeated orders.** They write no order into the log. Each sailing is an event like any other, so a year of 96 stations that send every day adds about 200 events a day. A campaign keeps 30,000 records at most, so the size and the midnight are measured again before B2 is handed over.

## The save

Cargo at sea, the running number, the day of the last sailing for each station and the standing shipments. If they can be absent, saves of format 6 still load, as in part A.

## Tests besides

- **Nothing is lost:** in random plays, what is in stock and at sea changes only by what is made, used and burnt.
- Every refusal, alone and on the leader's word. The check before an order says the same.
- Pairs of random plays that differ in one unheard sailing: no answer to the leader or to the receiving station differs before the news arrive.
- Random campaigns with cargo: reloads, cuts and other steps of the clock change nothing.
- Damaged saves: a cargo without an arrival, or due in the past, to another government, of an unknown good, or with the number of a later one.

## Not here

Single merchant ships, losses at sea, escorts for cargo, several routes in one sailing, trade between governments, prices, and a rule that decides by itself who needs what.

## Open, with the answer this plan takes

1. **One sailing a day for each station?** Yes. The other way is a number of merchant ships that are away until they return. It is closer to life, and can replace this rule later.
2. **Are standing shipments part of this step?** Yes, as B2. Without them a larger world still runs dry unless a person orders each sailing.
3. **Does the leader hear of every sailing?** Yes, as of ships. With standing shipments that is many reports, so the screens should gather them.
