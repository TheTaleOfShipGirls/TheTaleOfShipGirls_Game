# Figures

How long things take, how much memory they need and how large a save gets. Nothing here is a promise: the times belong to one machine and one day.

**In short.** The convoy sample is far from any limit. A campaign is comfortable for some thousands of dated records. **Somewhere between 10,000 and 20,000 the window would use a whole frame before it draws anything**, depending on how busy the machine is. So the history needs summarizing, or the screens must stop rereading it, before then. A hundred ships that are always busy write 10,000 in 17 days of campaign time and 20,000 in 33.

## Method

```bash
bash tools/figures.sh
```

Release build, Apple M5, 24 GB, macOS, .NET 11.0.1, 2026-12-24. Three runs, and the table gives the lowest and the highest. Other programs were using the machine, so a quiet one is faster. Each time for a save, a load and the reports is the middle one of 20, after a first one that also compiles the code. The first load of a small save takes 35 to 54 ms for that reason. Saving and loading are measured without the disk.

A **record** is a dated entry of the log or a dated event with everyone who learned of it.

## The sample

| What | Time | Peak memory |
| --- | --- | --- |
| The 32 comparison runs, 20 days each, with their files | 0.46 to 0.67 s together | 85 MiB |
| Save at the end of the sample, 6.8 kB | 0.09 to 0.14 ms | 74 MiB with the load |
| Load that save | 0.9 to 1.4 ms | |
| One day in which nothing happens, minute by minute | 0.18 to 0.27 ms | 72 MiB with the year |
| One year in which nothing happens, minute by minute | 47 to 69 ms | |
| The same year in one step | 0.001 ms or less | |

An empty minute costs about 0.1 microseconds. Time that passes is free. What happens in it is not.

## Growth

Three ships sail to and fro without a pause, in the sample's world but with endless fuel. They write 18 records a day, which is 6 for each ship. One order already leaves several records, so the smallest case has 9 and not 1.

| Records | Campaign days | Save | In memory | Save time | Load time | The leader's reports, read once |
| ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| 9 | 0 | 3.8 kB | 0.03 MiB | 0.1 ms | 0.5 to 0.7 ms | 0.01 ms or less |
| 99 | 5 | 24 kB | 0.07 MiB | 0.3 to 0.4 ms | 1.2 to 1.8 ms | 0.02 to 0.04 ms |
| 534 | 30, like the sample | 122 kB | 0.3 MiB | 1.5 to 2.6 ms | 6 to 9 ms | 0.2 to 0.3 ms |
| 5,394 | 300, ten times as long | 1.2 MB | 3 MiB | 8 to 14 ms | 23 to 49 ms | 1 to 2 ms |
| 9,999 | 556 | 2.3 MB | 6 MiB | 24 to 33 ms | 44 to 91 ms | 1 to 6 ms |
| 99,999 | 5,560 | 23 MB | 58 MiB | 129 to 180 ms | 0.5 to 0.7 s | 13 to 14 ms |

Everything grows in step with the records: about 230 bytes each in a save and 610 in memory. Ten times the length gives ten times the size. Playing the 30 days took 0.3 to 0.4 s and the 300 days 1.1 to 3.6 s. The process that made 100,000 records and loaded them over and over peaked at 0.9 to 1.1 GiB.

## When the history needs summarizing

The screens read the leader's reports again whenever they are drawn, and not once: the top bar, the map and the inbox each read them, and each looks through the log. A frame at 60 a second lasts 16.7 ms. Two independent reviews of this page measured what a redraw costs while the clock runs, without the engine's own drawing: advance, top bar and map.

| Records | Redraw while the clock runs |
| ---: | ---: |
| 10,000 | 7 to 20 ms |
| 20,000 | 14 to 18 ms, measured in one of them |
| 100,000 | 197 to 235 ms |

They come from temporary tests on this machine while other programs used it. The first review had 19.6 and 197 ms, the second 7 to 9 and 202 to 235. `tools/figures.sh` does not repeat them.

- **Between 10,000 and 20,000 records** a running clock stops keeping 60 frames a second. At 10,000 a save takes up to 33 ms, about two frames.
- **At about 100,000 records** every frame takes twelve or more, a save stops the picture for eight to eleven, and a file has 23 MB.

The cheaper step comes first: build each screen's facts once for a minute, not once for each part of the screen. Summarizing the history has to follow before campaigns with many ships.

| Ships always at sea | 10,000 records after | 100,000 records after |
| ---: | ---: | ---: |
| 3 | 1.5 years | 15 years |
| 20 | 83 days | 2.3 years |
| 100 | 17 days | 5.5 months |

The last table is reckoned from 6 records for each ship and day, not measured. Battles, supply and politics would add records of their own.

## What is checked by machine

A unit test fails if a save grows by more than 250 bytes for each record. No time is checked in CI: the same step took up to three times as long from one run to the next here, and a hosted machine varies more.

## Not measured

The window with a long history, other machines, saving to a slow disk, and one campaign with many ships in the sample's kind of world. `bench` covers many ships in the older, simpler world. See the kernel measurements in the [engineering record](engineering.md).
