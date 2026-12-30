# What an order for cargo does to both stores

Status: built, 2026-12-30, without a screen. It follows the [list of cargo offers](cargo-list.md) and [what needs a leader now](leader-alerts.md).

**Goal.** Before she sends cargo, a leader reads how long the receiver will last with it, and from which day the sender can no longer keep it up. Afterwards she reads of every shipment that sent less than it should.

Everything means **"if nothing changes"**: no new orders, no ship that takes fuel, no interruption.

## Part 1: a shipment that sent less

Today only a shipment that sent nothing is reported. One that sends 5 of 8 every day looks healthy.

- At each midnight the record says for every standing shipment that sent less than it was set to: the amount set, the amount sent, and the one reason that held it back.
- The reason is the one that was tightest: the day's loading (`SHIPPING_CAPACITY`), or the stock above the reserve (`CARGO_RESERVE`). One that sent nothing keeps the reasons of today, among them `FUEL_RESERVE` for too little fuel for the cargo ships. That one never leaves a part: the fuel is there for the whole sailing or nothing sails.
- `UnsentReading` and `Alert` gain `Amount` and `Sent`. A part that sailed is an alert of its own kind, `SailedShort`, so no page says that it did not sail. It is gone after a midnight on which all of it sails.
- In the overview it still counts as sailed.
- **Saved:** two optional fields beside the reason. An older save loads. It has no amounts until its next midnight, and the reading then says so.

## Part 2: the forecast

`Campaign.ForecastCargo(office, orders)`, one answer for each order: from, to, goods, once or daily. A page that compares several senders asks once, and the days without any order are counted once.

| Answer | Meaning |
| --- | --- |
| `Code` | Why the order would be refused, or null. With a code there is no more. A daily shipment is refused only for its way and its amounts, because its stock is asked anew each midnight |
| `Lands` | The day with whose close the first cargo is there. A daily shipment can wait days for its first sailing, until the sender has something to spare. Null: none within a year |
| `Receiver`, for each good she sends | The first day it is short without this order, and with it, and the day on which the first cargo of that good is there. If it is short before that day, it can be short until then, unless other cargo comes, and a page has to say so. A day before the first cargo of that good is there counts for "with it" only if the port would not be short on it without the order. Such days exist: goods of one order share the loading, so more of one can hold back another. Null: not within a year |
| `Fails` | For a daily shipment the first day on which it no longer sails in full, with the good and the reason |
| `Sender`, for each good the sender lacks within the year | The first day it is short without this order, and with it |
| `SenderShipments` | The sender's **other** standing shipments, each with receiver, good and set amount: the first day on which it no longer sails in full, without this order and with it. A new order can empty the stock that carried them |
| `ReceiverShipments` | The receiver's own standing shipments, each by itself. `InFullFrom`: the first day of a stretch of at least 30 days on which it sails in full. `FailsAgain`: the day after that stretch. Both without this order and with it. "Already in full" is today. Null: not within a year |
| `NotPlayed` | Stations whose stocks this office does not know, and that are the receiver or send to the sender or the receiver directly. They count as if they had plenty. `HasMoreUnknown` says whether there are others further up |

- **Only shipments that fail within the year are listed,** without the order or with it. An empty list means that all of them hold.
- **A daily order replaces a shipment of the same good to the same port,** as `SetShipment` does. "With this order" counts the new amount in place of the old one, and never both. An amount of 0 asks what ending it would do.
- **The reasons are those of part 1:** `SHIPPING_CAPACITY` for the day's loading, `FUEL_RESERVE` if there is too little fuel for the cargo ships, `CARGO_RESERVE` if there is too little of the good itself. A single cargo that is ordered in the last minute of a day sails before that midnight's shipments, so one to the same port waits a day with `SHIPPING_BUSY`.
- **An order that has been given but has not acted yet is not counted,** as for the other questions before an order.
- **One run of days gives all of it,** on a copy of the stocks as this office has heard them: what is made and used, works, hulls, all standing shipments with fuel and loading, and cargo at sea. A second run without the order gives the days "without". No answer has a formula of its own, so two of them cannot contradict each other.
- **A year ahead,** 365 days. The run goes 30 days further, only to see whether a stretch that begins late holds. The 30 is written in one place.
- **Who may ask:** the office of the sender and its leader's, as for the offers. An office of a station does not know the stock of the receiver, so for it `Receiver` and `ReceiverShipments` are empty.
- **News take time.** She is answered by what she has heard. The order itself can then find something else.
- **What a research project yields is left out,** as in the shortage days.
- **It gives no order and changes nothing.**

It uses the counting ahead that the shortage days have today. That learns two things: to take one more cargo or shipment, and to say what each shipment sent.

## Worked examples

All figures are invented. Fuel for the voyage is left out here, but not in the game. Stocks are above the reserve.

| # | In | Out |
| --- | --- | --- |
| F1 A part sails | A shipment of 8 a day, 5 are there | Alert `SailedShort`: 8 set, 5 sent, `CARGO_RESERVE`. The overview counts it as sailed |
| F2 The loading is full | Shipments of 6 and 6 to two ports, 10 can be loaded a day | The second: 6 set, 4 sent, `SHIPPING_CAPACITY` |
| F3 One cargo | A port has 80, uses 7 a day and gets none. 70 are sent and arrive on day 3 | Short from day 12 without it, and from day 22 with it: 150 last 21 days |
| F4 Every day | The sender has 200 and makes 4 a day. A shipment of 14 a day | In full up to day 20. `Fails` day 21: only 4 are there |
| F5 It can be kept up | The same, and the sender makes 14 | `Fails` null |
| F6 **The receiver sends again** | The receiver has nothing and should itself send 10 a day. The new shipment brings it 12 a day from day 3 | For that shipment `InFullFrom` day 3, `FailsAgain` null |
| F7 A short stretch does not count | As F6, but the sender can keep it up for 20 days only | `InFullFrom` null |
| F8 It fails later | As F6, and the sender can keep it up for 100 days | `InFullFrom` day 3, `FailsAgain` day 125: the works add 24, and 2 a day were left over |
| F9 The sender's own office asks | F6 | `Fails`, `Sender` and `SenderShipments`, nothing of the receiver |
| F10 Another government's port | F3 to a foreign port | It is in `NotPlayed`, and nothing is said of its stock |
| F11 **A higher amount** | The sender has 200, makes 4 a day and sends 10 a day to A. The order raises that to 14 | Counted as 14 and not as 24: `Fails` day 21, as in F4 |
| F12 **Another port pays for it** | The sender has 200, makes 4 a day and sends 10 a day to A. The order is 14 a day to B | A in `SenderShipments`: fails on day 34 without it, on day 11 with it |
| F13 One of two is mended | The receiver should send 10 fuel and 10 steel a day and has neither. The order brings 12 fuel | Fuel: `InFullFrom` a day. Steel: null |
| F14 Ending one | F12 after the order was given, and B is set to 0 | A fails later again. The shipment to B is not listed, but `Receiver` says how long B lasts without it |

## Tests besides

- **The forecast is what happens:** in random worlds without a news delay, ask, give the order, play a year without other orders, and compare every day it named.
- With a delay: two campaigns that differ only in what the office has not heard give the same answer.
- The days "without" are those of `ShortDays`, for every station and good.
- Asking changes no checksum. A save from before this change loads.
- Time for one order and for eleven at once, for a nation of 14 stations and one of 96.

## Not here

Which port should send instead, a proposal, prices, and orders by date. No screen: that is a pull request of its own.
