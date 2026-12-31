# The first order in a scenario of the player's own

Status: built, F1 to F10 in the first pull request and F11 to F13 in the second, 2026-12-31.

**Goal.** A player whose port runs short mends it herself: she finds the port, sends cargo, sees it land, and can close the window without losing the run. Until now this mode only looked on, because days that were cut would have been lost. The [archive](bounded-history.md) ended that.

No rule changes. The core has every order and every answer that is needed here.

## Two pull requests

| # | What | Done when |
| --- | --- | --- |
| 1 | The order sheet for cargo, the list of orders, saving and resuming | F1 to F10 |
| 2 | Older reports from the archive | F11 to F13 |

Orders and saves come together. Orders that cannot be kept are worse than none.

After them, each by itself: the alert that a shipment did not sail, then the yard with **Lay down a ship**. The vacant post and the friend's port wait for rules that are being built.

## The sheet

It opens from a station's page, at the right, in the place of the page. The figures in the drawing are invented.

| Page | Button | Filled in |
| --- | --- | --- |
| One of hers | **Bring cargo here** | This port receives |
| One of hers | **Send cargo from here** | This port sends |
| Another nation's | **Send cargo here** | This port receives |

```
Cargo                                     Back (Esc)
  From    > Amber Quay   240 nmi. 90 t to spare.
  To      > Saltmere     240 nmi. Yours.
  Goods   > Supplies     90 t to spare.
  Amount  [-10] [-1]  10 t  [+1] [+10]
  (o) Every day   ( ) Once

  The first lands on Day 3.
  Saltmere then has supplies for about 40 days
  instead of 11 days.
  Amber Quay can send all of it for 18 days.
  Then it is down to what it keeps back.

  [Send this every day]
```

- **The clock stands while it is open** and then goes on at the speed it had. That also holds for `Esc`.
- **Filled in from the start.** The good is the one that is short or runs short first, else fuel. The amount is what is missing in a day, rounded up to ten: what the port uses and sends each day, less what it makes and what comes. The sender is the nearest of her ports that can keep it up for 60 days, or else the one that can for longest.
- **From** lists her ports from which a way leads, the nearest first, each with its miles and what it has to spare. One that cannot send stays in the list with its reason.
- **It asks the core and works out no result.** `Campaign.ForecastCargo` plays a year for each sender and gives the landing and how long the stores last. `Campaign.Preview` gives the refusal, beside the orders that wait. Both are asked when a field changes and never for each picture.
- **A press on the map** chooses the sender, or the receiver if the sheet was opened from the port that sends. `B` and `S` open the sheet on the page of a port, `+` and `-` change the amount.
- **A refusal stands where the result would be,** and the button is off.
- **What it replaces is named:** "7 t go there every day now. This takes their place." The same for an order that still waits. For the core, two cargoes for one port in one minute are one order, and the newer counts.
- **Change** on a shipment that stands offers only the amount. Another port or good would be a second shipment.
- **It is filled in anew each time it opens,** because the need changes.
- **How long both stores then last** is an estimate and reads like one: over 20 days it says "about" and full tens, and it ends with "All this holds if nothing else changes." Where the receiver could not send its own shipments in full, the sheet says first from which day it can again, or that it cannot for a whole month on end. It does not say why not, because the core does not.

**One good for each order.** The core takes several at once. The sheet does not offer it yet.

**Who gives it.** The sending port's office, on the leader's word, as the convoy's fleet does. If nobody holds that post, the order is carried out all the same.

### What a refusal says

The core's codes in words, with what can be done.

| Code | Text |
| --- | --- |
| `NO_SHIPPING` | No merchant ships serve this port. |
| `NO_ROUTE` | No route leads there. |
| `ALREADY_THERE` | It is the same port. Choose another one. |
| `SHIPPING_CAPACITY` | More than may still leave the port today. Send less, or tomorrow. |
| `SHIPPING_BUSY` | A cargo has left for that port today. Send it tomorrow, or raise what goes every day. |
| `FUEL_RESERVE` | The port has too little fuel to spare for the merchant ships. |
| `CARGO_RESERVE` | The port keeps back what it has left of this. Send less. |
| `ORDER_AMOUNT` | Choose an amount. |

**Every day is refused only for its way and its amount.** What there is to send is asked anew each midnight. The sheet says so, because an order that is taken can still send nothing: "What the port has to spare is looked at each day."

## Orders (`O`)

A button on the rail and a window at the left, two parts:

1. **Given.** What waits for the next minute, and what was refused since, with the reason. An order that was refused is also a line of news that stays until it is dismissed. The newest eight are listed.
2. **Every day.** What stands, by sender, each with **Change**, which opens the sheet, and **End**. After it: "What is at sea still lands."

## Saving

- **Save** in the top bar and `Ctrl+S` or `Cmd+S`, as in the convoy. Leaving with something unsaved asks first.
- **One save for each scenario and each nation led.** Its name in the folder is made from the checksum of the scenario file and the nation, so playing one never overwrites the other. The save before it is kept too.
- **A file that was changed is another scenario.** Its old save stays in the folder and is not offered. The first page then says that there is no save of it yet and why. With the file exactly as it was, the save is offered again.
- **Starting anew** has a button that says so. The first save of the new run asks once: "Replace your save?". Esc keeps the old one. After a yes the old one is still there as the save before, until the second save of the new run. If the newest save was damaged and the one before it was offered, the first save already replaces that one. It asks also when there is a save that cannot be opened.
- **Loading and drawing are two frames.** The core takes up to 85 MB to load a save of the large scenario, and .NET must not clear its memory inside a frame (see [window-crash.md](window-crash.md)).
- **The first page** has **Resume** beside **Your scenario**, with the day it was saved on.
- **Days that are cut** go to `history` beside the saves before the save itself. `KeepsHistory` is set after a start and after each load. If the archive cannot be written, nothing is saved, and the line says so.
- **Beside the campaign's save** the file has the nation, and a checksum over all of it. Which first goals were shown can join it later as an optional field.

## Older reports

**Reports** ends with a row "Before Day 12" and **Show older**. Without older days there is no such row.

- One press reads a week more, or up to the first day. `Campaign.Earlier` gives pages of 100 reports, which can end in the middle of a day, so pages are asked for until the oldest day is whole. A half day is never shown as if it were all. (The plan was one page for each press. In a scenario of 96 ports that brought two or three days.)
- The focus goes to the first day that is new in the list.
- If a part is missing or damaged, the last row says from which day on nothing can be shown, and the button is off. At the first day it is off too.
- After each midnight the older days leave the list and are read again on a press, because a day that was cut meanwhile could be there twice or not at all. A page of such a day says how to bring it back.
- The journal of the convoy said that older days "are not kept yet". That run has no archive, so it now says that they are no longer kept.

## Worked examples

With `samples/supply.json`, whose figures are invented. Amber Quay and Saltmere are hers, 240 miles apart. The expected days are those of C1 in [cargo](cargo.md).

| # | In | Out |
| --- | --- | --- |
| F1 Relief | Day 2: **Bring cargo here** at Saltmere, 60 t of supplies, once | It leaves in the next minute and is on the map. Saltmere is short on Day 21 and no longer on Day 12 |
| F2 Too much | 61 t | `SHIPPING_CAPACITY` in words, the button is off, no order is in the list |
| F3 Every day | 10 t a day | It is under **Every day**. The first sails after the next midnight |
| F4 Twice | The order of F3, then 20 t for the same two ports and good | The sheet names the 10 t. After it there is one shipment, of 20 t |
| F5 End | **End** on it | It is gone from the list. A cargo at sea still lands |
| F6 It changes on the way | An order that the sheet allowed is refused in its minute | A line of news with the reason, and the same under **Given** |
| F7 A port of another nation | **Send cargo here** on its page | The sheet says the landing and nothing of what that port has |
| F8 Close and go on | Give F3, save, close, open, resume | The same day, the same shipment, the same checksum of the campaign |
| F9 Two scenarios | Save in one, start the other and save | Both can be resumed |
| F10 A damaged save | One byte is changed | The page says so and offers the save before it |
| F11 Older days | Days 1 to 5 were cut. **Show older** | Their cargoes, each day once and whole |
| F12 A missing part | The part of Day 3 is deleted | Days 5 and 4, then "Nothing before Day 4 can be shown" |
| F13 A save on the way | Cut, save, resume, then **Show older** | As F11 |

## How it will be proven

| What | Where |
| --- | --- |
| F1 to F13, and that the sheet's landing is the day on which it lands | Unit tests of the desk, without the engine |
| A leader reads nothing of a foreign port's stock in the sheet, the list and the refusals | Unit test: other stocks abroad change no word of the sheet |
| Each code that a cargo order can be refused with has a text of its own | Unit test over the codes of the core's refusals |
| Every button works with mouse and keys, every text fits, the clock stands and goes on | The window check |
| F8 through the window: give, save, close, resume | The window check |
| A mended shortage from the first page on | By hand, in a window |

## Risks

- **A run gets longer than any before.** The mode was watched for some weeks. Now somebody may play a year. The cut and the archive are tested in the core, not yet through the window.
- **The core's readers may get slower with 96 ports.** The sheet asks only when a field changes. The time of one change will be printed by the window check.
- **To go back:** revert. The saves of this mode then lie unused in the folder, and nothing else reads them.

## Needed from the core's owner

Lines in `LeaderFacts.cs`: the forecast, an order to a station's office with its refusal, and whether an order waits. They only pass questions on. `Campaign.Shipping` was not needed: the forecast has the landing, and `Way` the miles.
