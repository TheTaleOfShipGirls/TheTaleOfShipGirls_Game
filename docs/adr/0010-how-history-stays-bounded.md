# ADR-0010 — How history stays bounded

## Status
Proposed, 2026-12-25. Part of the module split of [ADR-0009](0009-modules-and-who-owns-what.md). To be decided before the economy adds records.

## Context
Every record of a campaign stays in memory and in every save. 300 ships that never rest write about 880 a day, so a year leaves 327,765 records, a save of 75 MB that takes half a second, and 1.5 s to load it ([Figures](../figures.md)). At about 10,000 records, after 11 to 12 such days, the window needs a whole frame before it draws.

Nothing can be left out today, for two reasons:

- **Rules search the past.** Who is at fault, why a ship is late and how the leader decided are found by looking back through the events and the log.
- **Screens reread everything.** Each part of a screen goes through all events of all nations to find what the leader was told.

What happened must still be open to an audit, so old records may not simply vanish.

## Decision
Four parts of history, each with its own rule:

| Part | Owner | Kept |
| --- | --- | --- |
| **The present**: ships, posts, stocks, and everything still open | Each module | Whole. A rule reads only this. What it needs from the past is written here when it happens, for example on the voyage: who decided it and how |
| **Recent records**: orders, departures, arrivals, delays | Kernel | Whole for 30 days, and longer while something open refers to them |
| **What a person remembers**: promises, meetings, letters, posts, losses | People | Whole for the campaign. It grows with what people live through, not with traffic |
| **Older records** | Kernel | Taken out of the state once a day and added to an archive beside the save. The state keeps their number, one chained checksum, and sums for each month and fleet: voyages, miles, fuel |

- **The archive is only added to.** The game never needs it to go on, and no rule reads it. If it is missing or damaged, the journal says that older entries cannot be shown. The chained checksum shows whether it belongs to the campaign.
- **Amounts are not records.** What a station makes and uses each day changes its stock. It keeps the last 30 daily sums and then monthly ones, a fixed number for each station and resource.
- **A screen may read** the present, the monthly sums, and at most the newest 100 entries of its own reader, all once for a redraw. Intelligence keeps a list for each reader, so nobody looks through other nations' events. Older entries come in pages when someone asks.

**Bounds**, for 300 ships that never rest:

| What | Bound | Today after a year | Why this number |
| --- | ---: | ---: | --- |
| Recent records in the state | 30,000 | 327,765 | 30 days gave 26,390 |
| A save | 10 MB | 75 MB | 30 days gave 6 MB. The rest is for memories, sums and what later steps add |
| Entries read for a redraw | 100 | All | Must not depend on the length of a campaign |

The first two become tests: the second year of a made-up campaign may not hold more than the first. They count records and bytes, so they cannot fail at random. Time is measured by `tools/figures.sh`: a save of that size took 29 to 40 ms.

**In this order**
1. Step 2, with Intelligence: rules stop searching the past, each reader has a list of its own, and screens read once.
2. The first change of step 3: records older than 30 days go to the archive, with the two tests. No economy before it.
3. With the economy: daily and monthly sums.

## Alternatives
- **Delete old records.** Simplest, but what is gone cannot be brought back, and an audit or a longer journal could never be added.
- **Keep everything and make it faster.** Lists for each reader would cure the screens, but not the save, which grows by 75 MB a year.
- **Save only what is new.** Quick to write, but a load would have to read every part, and one lost part would lose the campaign. The archive has that form, for the part that the game can do without.
- **Fewer kinds of record.** A single voyage is written five times today, in the log and in the events. One shared record would save perhaps two of the five. Worth doing in step 2, but the growth stays.
- **Another length than 30 days.** 60 days would mean about 12 MB, over the bound, and twice the pause for a save. The number stands in one place.

## Consequences
- A save has a second file. Copying a save by hand without it loses the older journal and nothing else.
- Every save at a day's end may write to two files. The archive is written first: after a stop in between it holds more than the save knows of, and the next write cuts it back to what the save counted.
- Going on from an earlier save shortens the archive in the same way. The later save that was left then still plays, but its journal has a gap. Two saves of one campaign that went different ways need an archive each, so it belongs to the slot and is copied with it.
- "Something open refers to it" needs a list of such references. A test has to prove that a campaign with and without the old records goes on in the same way.
- The form of a save changes in step 2 and again in step 3. Older saves are refused with a sentence that says so (ADR-0003).
- Not measured: how many memories a long campaign makes. At ten a year for each of 300 officers they would add about 0.7 MB a year, reckoned from 230 bytes each.
