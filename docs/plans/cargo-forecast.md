# What an order for cargo does to both stores

Status: planned, 2026-12-30, nothing built yet. It follows the [list of cargo offers](cargo-list.md) and [what needs a leader now](leader-alerts.md).

**Goal.** Before she sends cargo, a leader reads how long the receiver will last with it, and from which day the sender can no longer keep it up. Afterwards she reads of every shipment that sent less than it should.

Everything means **"if nothing changes"**: no new orders, no ship that takes fuel, no interruption.

## Part 1: a shipment that sent less

Today only a shipment that sent nothing is reported. One that sends 5 of 8 every day looks healthy.

- At each midnight the record says for every standing shipment that sent less than it was set to: the amount set, the amount sent, and the one reason that held it back.
- The reason is the one that was tightest: the day's loading (`SHIPPING_CAPACITY`), or the stock above the reserve (`CARGO_RESERVE`). One that sent nothing keeps the reasons of today.
- `UnsentReading` and `Alert` gain `Amount` and `Sent`. A part that sailed is an alert of its own kind, `SailedShort`, so no page says that it did not sail. It is gone after a midnight on which all of it sails.
- In the overview it still counts as sailed.
- **Saved:** two optional fields beside the reason. An older save loads. It has no amounts until its next midnight, and the reading then says so.

## Part 2: the forecast

`Campaign.ForecastCargo(office, from, to, goods, isDaily)`

| Answer | Meaning |
| --- | --- |
| `Code` | Why the order would be refused, or null. With a code there is no more. A daily shipment is refused only for its way and its amounts, because its stock is asked anew each midnight |
| `Receiver`, for each good she sends | The first day it is short without this order, and with it. Null: not within a year |
| `FailsFrom` | For a daily shipment the first day on which it no longer sails in full, with the good and the reason |
| `Sender`, for each good the sender uses | The first day it is short without this order, and with it |
| `InFullFrom`, `FailsAgain` | For the receiver's **own** standing shipments, with this order: the first day of a stretch of at least 30 days on which all of them sail in full, and the day after it on which one does not. "Already in full" is today. Null: not within a year |
| `NotPlayed` | Stations that take part and whose stocks this office does not know, such as those of another government. They count as if they had plenty |

- **One run of days gives all of it,** on a copy of the stocks as this office has heard them: what is made and used, works, hulls, all standing shipments with fuel and loading, and cargo at sea. A second run without the order gives the days "without". No answer has a formula of its own, so two of them cannot contradict each other.
- **A year ahead,** 365 days. The run goes 30 days further, only to see whether a stretch that begins late holds. The 30 is written in one place.
- **Who may ask:** the office of the sender and its leader's, as for the offers. An office of a station does not know the stock of the receiver, so for it `Receiver`, `InFullFrom` and `FailsAgain` are empty.
- **News take time.** She is answered by what she has heard. The order itself can then find something else.
- **It gives no order and changes nothing.**

It uses the counting ahead that the shortage days have today. That learns two things: to take one more cargo or shipment, and to say what each shipment sent.

## Worked examples

All figures are invented. Fuel for the voyage is left out here, but not in the game. Stocks are above the reserve.

| # | In | Out |
| --- | --- | --- |
| F1 A part sails | A shipment of 8 a day, 5 are there | Alert `SailedShort`: 8 set, 5 sent, `CARGO_RESERVE`. The overview counts it as sailed |
| F2 The loading is full | Shipments of 6 and 6 to two ports, 10 can be loaded a day | The second: 6 set, 4 sent, `SHIPPING_CAPACITY` |
| F3 One cargo | A port has 80, uses 7 a day and gets none. 70 are sent and arrive on day 3 | Short from day 12 without it, and from day 22 with it: 150 last 21 days |
| F4 Every day | The sender has 200 and makes 4 a day. A shipment of 14 a day | In full up to day 20. `FailsFrom` day 21: only 4 are there |
| F5 It can be kept up | The same, and the sender makes 14 | `FailsFrom` null |
| F6 **The receiver sends again** | The receiver has nothing and should itself send 10 a day. The new shipment brings it 12 a day from day 4 | `InFullFrom` day 4, `FailsAgain` null |
| F7 A short stretch does not count | As F6, but the sender can keep it up for 20 days only | `InFullFrom` null |
| F8 It fails later | As F6, and the sender can keep it up for 100 days | `InFullFrom` day 4, and `FailsAgain` a day |
| F9 The sender's own office asks | F6 | `FailsFrom` and `Sender`, nothing of the receiver |
| F10 Another government's port | F3 to a foreign port | It is in `NotPlayed`, and nothing is said of its stock |

## Tests besides

- **The forecast is what happens:** in random worlds without a news delay, ask, give the order, play a year without other orders, and compare every day it named.
- With a delay: two campaigns that differ only in what the office has not heard give the same answer.
- The days "without" are those of `ShortDays`, for every station and good.
- Asking changes no checksum. A save from before this change loads.
- Time for the largest world, for one question.

## Not here

Which port should send instead, a proposal, prices, and orders by date. No screen: that is a pull request of its own.
