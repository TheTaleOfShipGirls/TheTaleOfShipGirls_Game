# What the page of a station needs from the core

Status: built, 2026-12-26. The core's half of part 2 of [the economy](economy-wiring.md). The page itself is planned apart, by the owner of the screens, and lists what is missing here.

**Goal.** An office reads of a station when each good will run short, what the works do in a day, how old each stock is, and what is kept back, and nothing that it has not heard. A scenario can name its goods and give a single station its own opening stock.

## What is added

| # | What | How it is read |
| --- | --- | --- |
| 1 | The first day on which each good will be short | A query of its own, `Campaign.ShortDays(office)` for all stations it may read, or `ShortDays(office, station)` for one: good and day, for those that run short within a year. It plays days, so it is asked for a page and not for a map |
| 2 | What the works take and put out | `GoodReading.WorksTake` and `WorksPut`, a day, if they are not held up. With batches of 5 iron and 2 steel and works that put out 4 a day: 10 and 4 |
| 3 | How old a stock is | `GoodReading.Day`: the last closed day that is in it. Later than the day of the reading if a sailing since then is known before the news of the close, as for a leader who sails away herself |
| 4 | What is kept back, as heard | `GoodReading.Reserve` and every look-ahead. The save gets one optional list for this |
| 5 | What ships burn | `GoodReading.IsShipFuel` |
| 6 | Whether there is a yard | `StationReading.HasYard` |
| 7 | The opening stock of one station | Optional `opening` of a station in the file, good by good, in place of its class's figure. As `makes` does today |
| 8 | A name and a unit for a good | Optional `labels` of the plan: good, name and unit. Without one the identifier is shown and the unit is `t` |

## Choices

- **The day comes from playing the days on,** with the same `CloseDay` as the game. A second sum beside it would go wrong with full marks, with works, and with a station that lacks the good for work. It starts from what the office has heard, puts in the sailings it has heard of on their days, and knows of no cargo and no sailing to come. A year is the limit, because a good that lasts longer is no worry.
- **The day can lie in the past.** By old figures a good may have run out already, and no news of it has come. The query says so and does not hide it.
- **A good that is short already** has the first day of its trouble as its day.
- **What is kept back is remembered as changes, not with each closing.** The save holds station, good, minute, what was kept back before, and the office that decided it. What an office has heard is the newest amount that it decided itself or that had time to reach it. So it also works without an economy, where no day closes, and a quiet campaign saves nothing more. The next change drops those whose news have arrived.
- In her own port, and in the station's own office, the present is read as before.
- **A name is text, not an identifier.** The rules never look at it. It is checked like the other names of a scenario.

## Examples

The sample `supply.json`, whose news take 360 minutes. The leader is at `st-a1`.

| Example | Input | Result |
| --- | --- | --- |
| F1 | `st-a2` has 80 of supplies, uses 7 a day and makes none. She asks on day 1 | Short on day 12: after 11 days 3 are left |
| F2 | The works of `st-a1` | They take 10 of iron and put out 4 of steel a day |
| F3 | The office at `st-a2` keeps 77 of fuel back at minute 14,411, and 20 before | The leader reads 20 until 14,770 and 77 from 14,771 |
| F4 | A stock of 30, 10 used and 5 made a day, full mark 12 | Short on day 4. The simple sum says day 6 |
| F5 | A station of the class `port` with `opening` 40 of supplies | It opens with 40, and with the 120 of fuel of its class |

## Tests

- **The day comes true:** in random economies without cargo and without sailings after the question, each good is short for the first time on the day that was given, asked on any day.
- **Nothing is ahead of the news:** pairs of campaigns that differ in one thing she has not heard give equal readings and equal days. One of these things is what is kept back.
- **The save:** a reload at any minute changes nothing. A change without a station, of an unknown good or from the future is refused.
- **The file:** each new part may be absent, and then nothing changes: the pinned ends of the samples stay. An unknown good, a label twice, an amount out of range and a blank name are refused with a sentence.
- **Time:** one query for a station is measured. It is far below a picture of a window, and it is not asked for a whole map.

## Risks

- **Older saves of format 6 still load.** They only lack the changes that were on the way. The format keeps its number, because a file without the list is a file without such changes.
- A yard that builds uses a good too. Since [the orders for a station](yard-orders.md) the days count a hull that the reader has heard of.

## Not here

The page, cargo, orders for ships and for the project, a price in stars for a promotion, a name for the project.
