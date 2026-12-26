# Stores on a station's page

Status: proposed, 2026-12-26. A plan only. Nothing here is built. It draws what the economy in pull request 47 lets an office read, and waits until that is on `main`.

The leader opens one of her stations and sees what it has, what will run out and when, and what already stands still. Every figure says which day it is from.

## What she sees

The station's page keeps its rows. **Stores** takes the place of the row for fuel.

| Row | Shows |
| --- | --- |
| From when | "Now, you are here", or "From the close of Day 9". Always the first row of the stores |
| Trouble | Each shortage that is open, oldest first: "Short of supplies since Day 12", "The works wait for iron since Day 7" |
| A good | Stock, what is kept back from ships, what it makes and uses a day, and the day on which it will be short |
| Yard | What is being built and how far it is. Until ships can be ordered: "Nothing can be ordered here yet" |

- **Goods in the order of need:** those in trouble, then those that will be short, the soonest first, then the others by name. A good that the station neither has, makes, uses nor can store is left out.
- **Trouble has a word and a mark,** never a colour alone.
- Another nation's station shows no stores and says "Not known", as today.
- A scenario without an economy shows the row for fuel as today.
- The page can be longer than the window. It scrolls, and every row can be reached with the keyboard.

## Example

The sample `supply.json`, whose news take six hours. The leader is at Amber Quay. It is Day 11, 00:00.

```
Saltmere
Stores     From the close of Day 9
Supplies   17 t, 10 t kept back. Uses 7 t a day. Short on Day 12
Fuel       93 t, 20 t kept back. Uses 3 t a day. Short on Day 41, sooner if ships load here
Yard       None

Amber Quay
Stores     Now, you are here
! Works    Wait for iron since Day 7
Supplies   170 t, 30 t kept back. Makes 16 t and uses 11 t a day
Fuel       370 t, 60 t kept back. Uses 5 t a day. Short on Day 85, sooner if ships load here
Iron       3 t
Steel      64 t
Yard       Nothing can be ordered here yet
```

## When a good runs short

A day counts as short if the station had less than it uses. Use comes first in a day and what is made comes after it, and what is kept back from ships is not kept back from the station itself.

With stock *S* at the close of day *D*, use *U* and make *M* a day:

- *U* is not more than *M*, and *S* is at least *U*: it does not run short.
- *S* is less than *U*: short on day *D* + 1.
- Otherwise: short on day *D* + 2 + (*S* − *U*) ÷ (*U* − *M*), rounded down.

For the supplies of Saltmere: 9 + 2 + (17 − 7) ÷ 7 = Day 12. **Played to the end, the sample is short on exactly the days this gives from its start:** supplies in Saltmere on Day 12, fuel there on Day 41, fuel in Amber Quay on Day 85.

- The figure counts no cargo and no ship that loads later. The page says so for fuel.
- A station that is short of the good it needs to work makes nothing that day. So where that good runs short first, no day is given for what the station makes itself.
- If the day has passed by now and no news of a shortage has come, the page says "By these figures short since Day 12".

## News of a shortage

The inbox gets one entry when a shortage begins and one when it ends: "Saltmere is short of supplies since Day 12. 3 t were missing on the first day." Both open the station's page. They come when the news reach her, not before.

## What the core gives, and what is missing

| Needed | Today in pull request 47 |
| --- | --- |
| Stock, kept back, make and use a day, for each good | `StationReading` with a `GoodReading` for each |
| The day of the figures | `Day` and `IsPresent` |
| Shortages, and since when | `Troubles`, and two events for the inbox |
| **What the works take and put out a day** | **Missing.** The works at Amber Quay take 10 t of iron a day and put out 4 t of steel, but the reading says that iron is not used. The page would promise nothing and iron would run out on Day 7 |
| Whether there is a yard, what it builds, days done and days needed | Missing. `YARD_WAITING` alone says that it stands still. It can wait until ships can be ordered |

The page does not work out the works itself: the rule is the core's, and two versions of it would differ one day. Until the core gives it, a good that the works take says "Also used by the works" and names no day.

## How it will be proven

- **The day comes true.** In random economies without cargo and sailings, each good is short on the day the page gave, from any day it is asked.
- **Nothing is ahead of the news.** Two campaigns that differ only in what she has not heard show the same page.
- **The page says how old it is.** With a delay, the day of the figures is the last close she heard of. In her own port they are of this minute.
- A station that was never short, one that is short from the first day, one without a yard, and a scenario without an economy.
- The window check opens the page by mouse and by keyboard, scrolls to the last row, and opens it from the inbox. The longest page is looked at in a window.

## Not in it

Orders for cargo, for ships and for the project, a table of all stations, and curves over time.
