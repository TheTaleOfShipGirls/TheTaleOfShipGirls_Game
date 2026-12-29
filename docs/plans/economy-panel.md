# Stores on a station's page

Status: built, 2026-12-28, for scenarios without a news delay. It is part 2 of the wiring of the economy, whose part 1 is pull request 47. The figures it waited for came with pull request 60.

The leader opens one of her stations and sees what it has, what will run out and when, and what already stands still. Every figure says which day it is from.

**Where it is seen:** on the pages of [a scenario of your own](scenario-window.md). The convoy sample has no economy, so its stations show the row for fuel as before.

**Not built from this plan:** the entries of the inbox, because that kind of run has none. The line of news tells of a shortage instead.

## What she sees

The station's page keeps its rows. **Stores** takes the place of the row for fuel.

| Row | Shows |
| --- | --- |
| From when | "Now, you are here" in the leader's own port, "Now" where news take no time, "From the close of Day 9", or "From the start". Always the first row of the stores. If a ship sailed since and she has heard of it: "less what ships took since" |
| A good | Stock, what is kept back from ships, what it makes and uses a day, and either its trouble or the day on which it will be short |
| Yard | "None", "Builds nothing now", or the class, the fleet it is for and the days done |

- **Trouble stands in the row of its good:** "Short since Day 12", "The works wait for it since Day 7". It has a word and a mark, never a colour alone. A good that is short already shows no day to come.
- **Goods in the order of need:** those in trouble, the oldest first, then those that will be short, the soonest first, then the others by name. A good that the station neither has, makes, uses nor can store is left out.
- **A station that is short of the good it works on makes nothing at all.** A row says so, and what it would make otherwise is left out. The same holds for what is full: "Full, so the works stand".
- Another nation's station shows no stores and says "Not known", as today.
- A scenario without an economy shows the row for fuel as today.
- The page can be longer than the window. It scrolls, and every row can be reached with the keyboard.

## Example

The sample `supply.json`, whose news take six hours. The leader is at Amber Quay. It is Day 11, 00:00.

```
Saltmere
Stores     From the close of Day 9
Supplies   17 t, 10 kept back. Uses 7 a day. Short on Day 12
Fuel       93 t, 20 kept back. Uses 3 a day. Short on Day 41, sooner if ships load here
Yard       None

Amber Quay
Stores     Now, you are here
Iron       ! The works wait for it since Day 7. 3 t. The works take 10 t a day
Fuel       370 t, 60 kept back. Uses 5 a day. Short on Day 85, sooner if ships load here
Steel      64 t. The works put out 4 a day
Supplies   170 t, 30 kept back. Makes 16 and uses 11 a day
Yard       Builds nothing now
```

## The day a good runs short comes from the core

A day counts as short if the station had less than it uses. Use comes first in a day, what is made comes after it, and what is kept back from ships is not kept back from the station itself.

For one good on its own that is a short sum: 17 t at the close of Day 9 and 7 t a day leave 10 t on Day 10 and 3 t on Day 11, so Day 12 is short. But **the sum is not safe on a screen.** It is wrong in these cases, all tried or read in the rules:

- **A full mark below the stock or below a day's use.** Stock 30, use 10, make 5, full mark 12: the sum says Day 6, the game is short on Day 4.
- **A sailing that is already taken off.** The leader sends a ship from Saltmere on Day 11. The query then gives 78 t of fuel and still says Day 9. The sum says Day 36, the game is short on Day 37.
- **A good that the works or the yard take,** and a station that is short of the good it needs to work.

So the core plays the days on from what the office has heard, without cargo and without sailings to come, and hands out the day. The page only writes it. If that day has passed by now and no news of a shortage has come, it says "By these figures short since Day 12".

## News of a shortage

The line of news tells when a shortage begins and when it ends: "Saltmere is short of Supplies since Day 12. 4 t were missing". Both open the station's page. Many can come at the close of one day, and the line shows only the last, so the list **Stations** marks each station in trouble.

## How it is proven

- **The day comes true.** In random economies without cargo and sailings, with works, full marks and several goods that depend on each other, each good is short on the day the page gave, from any day it is asked. The two counterexamples above are cases of their own.
- **Nothing is ahead of the news.** Two campaigns that differ only in what she has not heard show the same page. One of them changes what is kept back.
- **The page says how old it is,** with news that take 0, 6 and 24 hours, in her own port, elsewhere and on Day 0.
- A station that is never short, one that is short from the first day, one without a yard, and a scenario without an economy.
- The window check opens the page by mouse and by keyboard, from the list and from the line of news.

## Not in it

Orders for cargo, for ships and for the project, a table of all stations, and curves over time.
