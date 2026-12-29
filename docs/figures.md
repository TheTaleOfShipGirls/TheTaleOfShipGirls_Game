# Figures

How long things take, how much memory they need and how large a save gets. Nothing here is a promise: the times belong to one machine and one day.

**In short.** The convoy sample is far from any limit. A campaign is comfortable for some thousands of dated records. **Somewhere between 10,000 and 20,000 the window would use a whole frame before it draws anything**, depending on how busy the machine is. So the history needs summarizing, or the screens must stop rereading it, before then. A hundred ships that are always busy write 10,000 in 17 days of campaign time and 20,000 in 33.

**Since 2026-12-26 old days are cut**, so a campaign never holds more than 30,000 records after a midnight. The next two tables are from after that, the others from before. The first was measured once, with the first version of the cut and at a calmer hour than the second. Its last column is not what the game does now:

| Campaign, first version, 2026-12-26 | Records kept | Save | Load time | Playing days 32 to 365 |
| --- | ---: | ---: | ---: | ---: |
| 30 ships, a year | 2,700 | 0.5 MB | 14 ms | 1.2 s |
| 300 ships, a year | 26,990 | 5.5 MB | 116 ms | 7.1 s |

**What the cut costs.** Three versions played the same year in turns on a busy machine on 2026-12-26, so only the times within this table can be compared:

| Three rounds, days 32 to 365 | Nothing cut | First version of the cut | Now | Middle midnight now | 95 of 100 below | Longest in each round |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 30 ships, voyages of 40 hours | 0.9 to 1.0 s | 2.4 to 3.2 s | 1.5 to 2.2 s | 2 ms | 4 to 6 ms | 7, 10, 23 ms |
| 300 ships, voyages of 40 hours | 4.4 to 5.8 s | 21.4 to 27.4 s | 7.4 to 10.7 s | 7 to 10 ms | 15 to 25 ms | 24, 25, 138 ms |
| 300 ships, voyages of 10 hours | not measured | not measured | 26.0 to 29.3 s | 20 to 22 ms | 34 to 37 ms | 50, 56, 61 ms |

A busy year of 300 ships took four to five times as long with the first version as without a cut, and takes one and a half to two times as long now. The 7.1 s of the table above had made it look like a factor of two, because the times without a cut were taken from another hour of the machine. An earlier sentence here gave 12 ms for the first version, as if it were always so. An independent review measured medians from 19 to 72 ms and a longest of 107 ms.

**Target: 95 of 100 midnights within 50 ms** on this machine, without other heavy work beside it. The command prints whether each case met it, and no check fails on it. With test programs beside it, a second review measured 51 ms once for voyages of 10 hours, and 22 ms in a calmer run. 50 ms are three pictures of a window with 60 a second, once in a day of the campaign. 300 ships that never rest are within it, also on voyages of 10 hours. Single ones are longer, when other programs or the collection of memory come between. So the work is not spread over several minutes: that would add rules about what a half-cut day is. Whatever adds work at midnight measures this again. The number of records holds after a midnight only. During the next day it can grow past 30,000, and the review saw 33,900.

**What an economy adds.** Measured twice on 2026-12-26 at 004c3be on the machine below, one case after another: 96 stations with five goods, works that often wait, some ports without supplies, and news that take six hours.

| 300 ships, days 32 to 365 | Without an economy | With one |
| --- | --- | --- |
| Voyages of 40 hours | 2.5 and 2.9 s. 95 of 100 midnights below 6.8 and 7.4 ms | 3.7 s both times. 7.9 and 8.2 ms |
| Voyages of 10 hours | 29.4 and 9.8 s. 50.4 and 13.4 ms | 32.5 and 17.8 s. 32 and 17 ms |

The second row shows how much the hour of the machine matters: in the first run, beside other programs, one midnight figure missed the target of 50 ms by 0.4, and the case with more work was the faster one.

**Measured again on 2026-12-26, on mains power,** after the review of the economy had changed what a midnight does if news take time. It looked for the last sailing from each station that anyone had read of. With an economy and voyages of 10 hours, 95 of 100 midnights were then below 50.3, 50.6 and 74.6 ms, and the target was missed three times. Before that change they were below 38.9, 43.3 and 44.4 ms in the same hour, and the median rose from 26 to between 31 and 35 ms. The other four cases met the target. Where days close, the search is now made only if yesterday itself is cut. Before the change against now, one after the other, 300 ships on voyages of 10 hours with an economy:

| Round | Before the change, at e635e74 | Now, at 104fb5c |
| --- | --- | --- |
| 1 | median 27.1 ms, 95 of 100 below 47.7 ms | 25.1 and 40.4 ms |
| 2 | 7.3 and 12.2 ms | 7.3 and 12.4 ms |
| 3 | 7.2 and 12.2 ms | 7.0 and 11.8 ms |

All five cases met the target in all three rounds. During the second round the machine became three to four times as fast, for a reason outside the program. So a figure says something only beside another of the same minutes, and the slow hour is close to the target.

**What standing shipments add.** Counted on 2026-12-28: 96 stations with 178 shipments a day, one for every direction of a route, and voyages of ships that take 40 hours. Counts and sizes do not depend on the machine. The times of a midnight follow below.

| After 30 days | Records | Save | Reports the leader can read |
| --- | --- | --- | --- |
| 30 ships, without shipments | 2,672 | 0.5 MB | 186 |
| 30 ships, with them | 12,640 | 3.6 MB | 1,446, of which 1,260 of cargo |
| 300 ships, without | 26,422 | 5.2 MB | 1,628 |
| 300 ships, with them | 29,056, kept from day 8 | 6.9 MB | 2,320, of which 1,008 of cargo |

**The time of a midnight with them.** Two runs one after the other on 2026-12-28, on mains power and with little other work, on the code of a67fbf6. The target is 50 ms for 95 of 100 midnights, days 32 to 365.

| Ships, voyage, shipments a day | Median | 95 of 100 below | Longest |
| --- | --- | --- | --- |
| 30, 40 hours, 178 | 8.3 and 8.9 ms | 14.5 and 14.7 ms | 25.6 ms |
| 300, 40 hours, none | 3.3 and 3.5 ms | 10.4 and 9.6 ms | 16.8 ms |
| 300, 40 hours, 178 | 11.5 and 12.1 ms | 17.9 and 20.6 ms | 39.3 ms |
| 300, 10 hours, none | 10.7 and 10.8 ms | 18.5 and 18.3 ms | 31.5 ms |
| 300, 10 hours, 178 | 14.4 and 14.7 ms | 21.6 and 24.1 ms | 43.3 ms |

**What new ships add.** Two runs for each row, a few minutes apart, on 2026-12-28 (UTC-8), on mains power and with little other work, on the code of ef3cc2b with the case for the yards corrected. 32 yards lay down a hull of ten days whenever they are free, so 928 ships join the 300 in a year. They stay in port. The machine was quieter than for the table above, so compare only within this one.

| Ships, voyage, shipments a day | Median | 95 of 100 below | Longest |
| --- | --- | --- | --- |
| 300, 40 hours, 178 | 7.3 and 7.6 ms | 12.0 and 11.9 ms | 30.5 ms |
| The same, and every yard builds | 7.5 and 7.8 ms | 11.6 and 11.9 ms | 28.2 ms |

The leader's list of ships takes 0.2 ms with them, and the offers for a fleet about 3 ms instead of 1.6. After a year the save has 7.1 MB instead of 6.9.

The target is met in all nine cases. An hour earlier the same program on a very busy computer missed it in two of them, with 53 and 71 ms. The page of a station took 0.17 ms at most, the days until a shortage of all stations of an office 1.2 ms, and the check of an order 6.5 ms.

**Ways over several routes.** On 2026-12-28 a test program built worlds of about 100 stations with a growing number of directed routes, and asked each question for the leader. Three runs on mains power with little other work, on the code of 8e07c62. `tools/figures.sh` does not repeat them.

| Routes | All ways, once at loading | The moves offered to a fleet | The check of an order | Loading a save |
| ---: | --- | --- | --- | --- |
| 202 | 16 to 20 ms | 3 to 5 ms | 2 to 3 ms | 47 to 71 ms |
| 318 | 15 to 19 ms | 3 to 4 ms | 3 ms | 52 to 72 ms |
| 412 | 9 to 17 ms | 4 to 5 ms | 3 to 4 ms | 61 to 105 ms |
| 1,612 | 14 to 47 ms | 7 to 11 ms | 5 to 8 ms | 50 to 84 ms |

Nothing grows faster than the number of routes. The offers take less than a frame of 16 ms. No screen asks for them yet.

**The days until a shortage** were counted for one station at a time, and with shipments that means a year of the whole nation for every page. Now one question answers for all stations of an office, in plain numbers. On 2026-12-28 both ran in the same program, one after the other, for a nation of 14 stations: 4.9 ms now for all 14, and 276 ms before for one. The computer ran on battery beside other heavy work, so only the ratio says something.

A shipment writes two records a day, one for the sailing and one for the landing. So a large world with both reaches the limit of 30,000 after about three weeks instead of 30 days, and older days are cut sooner.

An empty year in one step takes 6 ms, because it stops at each midnight. The command now measures 25,000 records and no longer 100,000, which cannot be reached.

## Method

```bash
bash tools/figures.sh
```

Release build, Apple M5, 24 GB, macOS, .NET 11.0.1, 2026-12-25. Three runs, and the table gives the lowest and the highest. Other programs were using the machine, so a quiet one is faster. Each time for a save, a load and the reports is the middle one of 20, after a first one that also compiles the code. The first load of a small save takes 42 to 79 ms for that reason. Saving and loading are measured without the disk.

A **record** is a dated entry of the log or a dated event. Who learned of an event is stored apart from it, and is part of its size here.

## The sample

| What | Time | Peak memory |
| --- | --- | --- |
| The 32 comparison runs, 20 days each, with their files | 0.51 to 0.88 s together | 86 MiB |
| Save at the end of the sample, 7.3 kB | 0.11 to 0.23 ms | 76 MiB with the load |
| Load that save | 1.1 to 2.1 ms | |
| One day in which nothing happens, minute by minute | 0.20 to 0.40 ms | 73 MiB with the year |
| One year in which nothing happens, minute by minute | 44 to 78 ms | |
| The same year in one step | 0.001 ms or less | |

An empty minute costs about 0.1 microseconds. Time that passes is free. What happens in it is not.

## Growth

Three ships sail to and fro without a pause, in the sample's world but with endless fuel. They write 18 records a day, which is 6 for each ship. One order already leaves several records, so the smallest case has 9 and not 1.

| Records | Campaign days | Save | In memory | Save time | Load time | The leader's reports, read once |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 9 | 0 | 4.5 kB | 0.04 MiB | 0.1 ms | 0.6 to 1.1 ms | 0.01 ms or less |
| 99 | 5 | 22 kB | 0.09 MiB | 0.3 to 0.5 ms | 1.4 to 2.4 ms | 0.01 ms or less |
| 534 | 30, like the sample | 107 kB | 0.4 MiB | 1.9 to 3.1 ms | 7 to 11 ms | 0.05 ms or less |
| 5,394 | 300, ten times as long | 1.1 MB | 4 MiB | 13 to 26 ms | 33 to 42 ms | 0.3 to 0.4 ms |
| 9,999 | 556 | 2.0 MB | 7 MiB | 24 to 34 ms | 42 to 87 ms | 0.4 to 0.8 ms |
| 99,999 | 5,560 | 21 MB | 72 MiB | 115 to 479 ms | 0.6 to 1.2 s | 8 to 11 ms |

Everything grows in step with the records: about 200 bytes each in a save and 750 in memory. Ten times the length gives ten times the size. Playing the 30 days took 0.5 to 0.7 s and the 300 days 1.3 to 1.4 s. The process that made 100,000 records and loaded them over and over peaked at 1.0 GiB.

## A whole world

The tables come from three runs beside other programs. The comparison of two versions further below was made later, in turns and on a quieter machine, so its times for the same year are lower. Compare times within one of the two only. Another run on the same kind of machine, busy with other programs, was slower: 4.1 and 13.7 ms for a day with 30 and 300 ships, and 2.2 s to load the largest save.

96 stations in 7 nations and 300 ships, each with an officer. The world is made up by the command. Every voyage is 600 miles at 15 knots, so a ship writes about 3 records a day. The last column of the first table includes giving the orders.

| Ships always at sea | One day | 334 days, from day 31 to the end of the year |
| ---: | ---: | ---: |
| none, minute by minute | 1.2 to 1.3 ms | not measured |
| 30 | 1.7 to 3.3 ms | 0.7 to 0.8 s |
| 300 | 7.4 to 19 ms | 3.1 to 3.5 s |

| Ships, days | Records | Save | In memory | Save time | Load time | One leader's reports, read once |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| 30, 30 days | 2,640 | 0.5 MB | 2 MiB | 9 to 10 ms | 63 to 86 ms | 0.05 ms or less |
| 30, a year | 32,780 | 6.1 MB | 20 MiB | 46 to 50 ms | 0.25 to 0.30 s | 0.3 to 0.5 ms |
| 300, 30 days | 26,390 | 5.2 MB | 18 MiB | 44 to 49 ms | 0.23 to 0.24 s | 0.1 to 0.2 ms |
| 300, a year | 327,765 | 64 MB | 214 MiB | 0.45 to 0.63 s | 1.2 to 1.8 s | 2 to 6 ms |

- **The size of the world is no problem for the rules.** At the fastest speed, two minutes of the game pass in a frame, and a whole busy day costs about one frame.
- **The history is.** 300 busy ships write about 880 records a day, so they reach the window's limit of 10,000 to 20,000 in 11 to 23 days, and 30 of them in about four to seven months. After a busy year of 300 a save takes half a second and 64 MB.
- The process that measured all of this, with 20 loads of the largest save, peaked at 2.2 GiB.
- **Each reader has a list of what she knows**, kept up to date as things happen. Before that, her reports were found by looking through the events of everyone. In turns on the same machine, the busy year of 300 ships took 1.0 and 1.3 s without the lists (commit `68a0f0e`) and 2.1 and 2.3 s with them (what became `2aeba94`). An independent review of `2aeba94` measured 0.9 and 1.2 s before and 1.6 s after, and 1.0 s before and 1.5 s after for loading the largest save, so loading is slower too. Reading a leader's reports after it went from 22 to 24 ms down to 2 to 6, and a save is 14% smaller.

Only voyages happen in this world. Sea zones have no part in a campaign yet, and neither have production, battles or other nations that plan.

## When the history needs summarizing

The screens read the leader's reports again whenever they are drawn, and not once: the top bar, the map and the inbox each read them, and each looks through the leader's reports and the log. A frame at 60 a second lasts 16.7 ms. Two independent reviews of this page measured what a redraw costs while the clock runs, without the engine's own drawing: advance, top bar and map.

| Records | Redraw while the clock runs |
| ---: | ---: |
| 10,000 | 7 to 20 ms |
| 20,000 | 14 to 18 ms, measured in one of them |
| 100,000 | 197 to 235 ms |

They come from temporary tests on this machine while other programs used it. The first review had 19.6 and 197 ms, the second 7 to 9 and 202 to 235. `tools/figures.sh` does not repeat them. Both measured before each reader had a list of her own, which makes a reading several times faster. The redraw was not measured again, so the limits below are on the safe side.

- **Between 10,000 and 20,000 records** a running clock stops keeping 60 frames a second. At 10,000 a save takes up to 34 ms, about two frames.
- **At about 100,000 records** every frame takes twelve or more, a save stops the picture for seven to 29, and a file has 21 MB.

The cheaper step comes first: build each screen's facts once for a minute, not once for each part of the screen. Summarizing the history has to follow before campaigns with many ships.

| Ships always at sea | 10,000 records after | 100,000 records after |
| ---: | ---: | ---: |
| 3 | 1.5 years | 15 years |
| 20 | 83 days | 2.3 years |
| 100 | 17 days | 5.5 months |

The last table is reckoned from 6 records for each ship and day, not measured. Battles, supply and politics would add records of their own.

## What is checked by machine

A unit test fails if a save grows by more than 250 bytes for each record. Another plays two years with dense traffic and fails above 30,000 records after a midnight or 10 MB for a save. No time is checked in CI: the same step took up to three times as long from one run to the next here, and a hosted machine varies more.

## Not measured

The window with a long history, other machines, saving to a slow disk, and reading or drawing a world file.
