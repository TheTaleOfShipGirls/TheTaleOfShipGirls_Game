# Stores on a station's page

Status: proposed, 2026-12-26. A plan only. Nothing here is built. It is part 2 of the wiring of the economy, whose part 1 is pull request 47.

The leader opens one of her stations and sees what it has, what will run out and when, and what already stands still. Every figure says which day it is from.

**It waits for three things:** pull request 47 on `main`, the figures the core does not give yet (below), and the end of the last faults with a news delay ([ADR-0012](../adr/0012-news-takes-time.md)), because no scenario with a delay may use the screens before.

## What she sees

The station's page keeps its rows. **Stores** takes the place of the row for fuel.

| Row | Shows |
| --- | --- |
| From when | "Now, you are here" in the leader's own port, "Now" where news take no time, "From the close of Day 9", or "From the start". Always the first row of the stores. If a ship sailed since and she has heard of it: "less what ships took since" |
| A good | Stock, what is kept back from ships, what it makes and uses a day, and either its trouble or the day on which it will be short |
| Yard | "None", or what is being built and how far it is. Until ships can be ordered: "Nothing can be ordered here yet" |

- **Trouble stands in the row of its good:** "Short since Day 12", "The works wait for it since Day 7". It has a word and a mark, never a colour alone. A good in trouble shows no day to come.
- **Goods in the order of need:** those in trouble, the oldest first, then those that will be short, the soonest first, then the others by name. A good that the station neither has, makes, uses nor can store is left out.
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
! Iron     3 t. The works wait for it since Day 7
Fuel       370 t, 60 t kept back. Uses 5 t a day. Short on Day 85, sooner if ships load here
Steel      64 t
Supplies   170 t, 30 t kept back. Makes 16 t and uses 11 t a day
Yard       Nothing can be ordered here yet
```

## The day a good runs short comes from the core

A day counts as short if the station had less than it uses. Use comes first in a day, what is made comes after it, and what is kept back from ships is not kept back from the station itself.

For one good on its own that is a short sum: 17 t at the close of Day 9 and 7 t a day leave 10 t on Day 10 and 3 t on Day 11, so Day 12 is short. But **the sum is not safe on a screen.** It is wrong in these cases, all tried or read in the rules:

- **A full mark below the stock or below a day's use.** Stock 30, use 10, make 5, full mark 12: the sum says Day 6, the game is short on Day 4.
- **A sailing that is already taken off.** The leader sends a ship from Saltmere on Day 11. The query then gives 78 t of fuel and still says Day 9. The sum says Day 36, the game is short on Day 37.
- **A good that the works or the yard take,** and a station that is short of the good it needs to work.

So the core plays the days on from what the office has heard, without cargo and without sailings to come, and hands out the day. The page only writes it. If that day has passed by now and no news of a shortage has come, it says "By these figures short since Day 12".

## News of a shortage

The inbox gets one entry when a shortage begins and one when it ends: "Saltmere is short of supplies since Day 12. 4 t were missing on the first day." Both open the station's page. They come when the news reach her, not before.

## What the core gives, and what is missing

Part 1 gives stock, make and use a day for each good (`StationReading`, `GoodReading`), the day of the figures (`Day`, `IsPresent`), what is in trouble and since when (`Troubles`), and two events for the inbox. The page needs these as well:

| Missing | Why |
| --- | --- |
| The first day on which each good will be short, or that none is in sight | The sum above is not safe |
| What the works take and put out a day | At Amber Quay they take 10 t of iron and put out 4 t of steel, and the reading shows 0 for both. Iron ran out without a word before |
| The day of a stock from which a sailing was taken off since | It can already hold a later close than `Day` says |
| What is kept back, as she has heard it | It is read from the present. If Saltmere's office keeps back 77 t, the leader reads it a minute later beside figures of Day 9 |
| Which good ships burn | For "sooner if ships load here" |
| Whether there is a yard | For the row of the yard. What it builds can wait until ships can be ordered |

The page does not guess any of them. If it has to be built sooner, it leaves out the days to come and the row of the yard, and does not call a good unused.

## How it will be proven

- **The day comes true.** In random economies without cargo and sailings, with works, full marks and several goods that depend on each other, each good is short on the day the page gave, from any day it is asked. The two counterexamples above are cases of their own.
- **Nothing is ahead of the news.** Two campaigns that differ only in what she has not heard show the same page. One of them changes what is kept back.
- **The page says how old it is,** with news that take 0, 6 and 24 hours, in her own port, elsewhere and on Day 0.
- A station that is never short, one that is short from the first day, one without a yard, and a scenario without an economy.
- The window check opens the page by mouse and by keyboard, scrolls to the last row, and opens it from the inbox. The longest page is looked at in a window.

## Not in it

Orders for cargo, for ships and for the project, a table of all stations, and curves over time.
