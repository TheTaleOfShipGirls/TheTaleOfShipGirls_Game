# ADR-0010 — How history stays bounded

## Status
Accepted as proposed, 2026-12-25 03:00 UTC. Part of the module split of [ADR-0009](0009-modules-and-who-owns-what.md). The cut is built since 2026-12-26 and the archive since 2026-12-29: see the [plan](../plans/bounded-history.md), which also says where the build differs. Since 2026-12-31 the list of cargo in a scenario of one's own asks the archive for older days. No other screen does, and nothing deletes parts.

**2026-12-26 03:04 UTC, a temporary departure from what was accepted.** The economy is built before the archive. Until the archive lands, records older than the period are dropped. The results of the game lose nothing by it, which a test proves, and the journal on screen says that older days are not kept yet. **The archive must land before step 5 (war and battle), and before anyone is given a scenario to play that is longer than its period.**

**2026-12-29, one exception.** A scenario of one's own may be watched for longer than its period, because that mode has no journal, no orders and no saves. The archive must land before that mode gives orders.

## Context
Every record of a campaign stays in memory and in every save. 300 ships that never rest, on voyages of 600 miles, write about 880 a day. A year leaves 327,765 records, a save of 75 MB that takes half a second, and 1.5 s to load it ([Figures](../figures.md)). Shorter voyages write more: with 240 miles, the convoy sample's distance, an independent review counted 66,832 records and 15.2 MB after 30 days, against 26,390 and 6 MB. Somewhere between 10,000 and 20,000 records the window needs a whole frame before it draws.

Nothing can be left out today, for three reasons:

- **Rules search the past.** Who is at fault, why a ship is late and how the leader decided are found by looking back through the events and the log.
- **Loading checks the whole past.** It wants event numbers from 1 without a gap, compares the log with the events, and wants an event for every promise, meeting and letter that was ever judged.
- **Screens reread everything.** Each part of a screen goes through all events of all nations to find what the leader was told.

What happened must still be open to an audit, so old records may not simply vanish.

## Decision
Four parts of history, each with its own rule:

| Part | Owner | Kept |
| --- | --- | --- |
| **The present**: ships, posts, stocks, and everything still open | Each module | Whole. A rule reads only this |
| **Recent records**: orders, departures, arrivals, delays | Kernel | For a period that the scenario names, 30 days if it names none, and never more than 30,000 records. Where traffic is dense that is fewer days: about 13 in the review's case |
| **What a person remembers**: promises, meetings, letters, posts, losses, and whatever the rule about memories marks as significant | People | Whole for the campaign. It grows with what people live through, not with traffic |
| **Older records** | Kernel | In an archive beside the save. The state keeps sums for each month and fleet: voyages, miles, fuel |

**What the present has to hold**, so that no rule looks back:
- for a voyage: its order, who decided it and how, the planned arrival, the promise's deadline, ships asked for and supplied, and the number of its departure event;
- for a delay: its event's number, and who was told of it;
- for an open appointment, a meeting, a letter or a judged promise: the number of its event, because a later event names it as its cause;
- for a meeting or a promised place that an order has already broken: how that order was decided, and the number of its departure event. It may be judged up to 30 days later;
- for each reader: how many reports there have been, and which orders were a silence. A silence is dropped in the cut that takes its order away, unless something still open carries that order. So this list is bounded as the records are;
- for each office: how many of its orders were refused. Government owns this count, as it owns who may order what;
- for news on the way: a copy of the event they tell of. The event itself goes into the archive with its day, so the kept numbers never have a gap. Whoever hears of it later reads the copy, which leaves the reader's list in that list's next cut;
- the last event number, so that counting goes on after quiet months in which nothing is kept.

**Rules that change**, because each looks back today:

| Rule | Looks for | Carried forward in |
| --- | --- | --- |
| Arrival and delay of a ship | Her last departure | The voyage |
| Who hears that the leader was silent | The order behind the cause of an event | The voyage, or what broke the meeting or promise. The voyage may be gone when a meeting is judged |
| Whether the leader ordered or was silent, when a meeting or a promise fails | The order in the log | What broke it, kept with the meeting or promise |
| Cause of a judged meeting, and who was told of the delay behind it | The last departure and the last delay of a person | One of each for every officer, until her next replaces it |
| Cause of a judged promise | The last departure or delay of its convoy | The convoy's voyage |
| Taking up a post, sending a letter, closing a letter | The event of the appointment, the judged meeting, the letter | Each of the three |
| Forecast of a promise | The event that judged it | The judged promise keeps its reason and says whether the leader is at fault |
| Reports of a reader: number, and a silence once known | All events | The reader's list |
| The next event number | The length of the list | The last number |
| The check at loading | All events and the log | The kept days alone |
| Preview of an order | The refusal in the log, one minute ahead | The rule returns the result itself |

Causes are found by their place in the list today, and by number then. A kept event may name a cause that was cut.

**Readers outside the rules** look back as well:

| Reader | Looks for | Then |
| --- | --- | --- |
| The leader's desk: a convoy | Whether it sailed, is late, arrived or still waits for a decision, from all reports and the whole log | Intelligence keeps what the leader last heard of each convoy, and the last order for it. The voyage must not serve here: it knows an arrival that the leader has not heard of |
| The desk: a ship | The last report of her sailing or arriving. Without one it says that she has been at her first station "since before the run", which is false after a cut | Intelligence keeps what the leader last heard of each ship, with its time. "Since before the run" is said only if there has never been a word of her |
| The desk: an officer | Whether the officer was delayed, and whether the meeting was judged | The judged meeting keeps its time, its cause and the last delay before it. It is a memory, so it is never cut |
| The board: refused orders | It counts them in the whole log | The office's count |
| The board: is the run on the script | Which orders acted in the whole run | Only the sample has a script. Its scenario names a period longer than its run, so nothing is cut there. After a cut the heading is left out and not guessed |
| Headless `replay` and `--reports` | Every order and every report | They print the kept days. If something was cut, the first line says from which day on, and how many reports there have been in all |
| The printed state (`--state`) | One entry for each departure, arrival, delay and order | It lists the kept days only. That changes what its fields mean, so `stateVersion` goes up |

Trust is already kept as a number and changes as things happen. It never looks back.

**The two limits.** The period is an optional field of a scenario, at least 1 day. Changing it makes a new scenario, so saves of the old one no longer fit. The number of records is one constant in the code, because the size of a save depends on it. It decides what a state holds, so changing it needs a new number for the rules, and older saves are then refused. If the number and not the period cut the history, the journal says so where the player reads it, for example "Kept: 13 of 30 days, because of the number of records", and the printed state and `tools/figures.sh` name the days kept and which limit cut.

**The cut** is an event of the campaign's own clock at midnight, so the size of a time step cannot change a result (ADR-0002). It takes out whole days, the oldest first, until both limits hold. Between two cuts one day comes on top.

**The archive** is one folder for all saves. It is made of closed parts, one for each day that had records. A part never changes and is named by its checksum, and it holds the name of the part before it. The state keeps only the name of the newest.
- **Two names, because of the comparison.** A player and an AI who give the same orders must end with the same effects checksum, and it leaves out who decided. A part holds who decided, so its name would differ after the first cut. The state therefore keeps a second name, made of the same records without who decided and of the second name before it. The effects checksum leaves out the first name and holds the second, so it still covers all that was cut. The full checksum holds both.
- A part that was cut waits in memory, outside the state, until the next save. That save writes the waiting parts first and then itself. If it fails, they go on waiting. A stop in between leaves parts that nothing uses, and the old save is still whole.
- Going on from an earlier save starts a second line from the same parts. Nothing is cut back, and both saves keep their full past. The same holds for the previous save of a slot.
- A part may be deleted only when no save, current or previous, leads to it. Nothing is deleted while a save cannot be read or a part is missing, because parts behind the gap only look unused.
- A forecast plays a copy and throws its parts away.
- No rule reads the archive. If a part is missing or damaged, the journal says from which day back it cannot be shown, and the campaign goes on. A campaign without any archive loads and plays to the same end, and a test proves it.

**Loading** checks the kept days as strictly as today: numbers without a gap from the first one kept to the last one given, and log and events in agreement. A promise, meeting or letter needs its event only if that day is kept. Of a day that was cut, only what still has a trace can be checked: the order that sailed a convoy has to agree with her sailing. How many orders were refused, or whether the leader was silent about a single ship, is taken as saved.

**Amounts are not records.** What a station makes and uses each day changes its stock. It keeps the last 30 daily sums and then monthly ones.

**A screen may read** the present, the monthly sums, and at most the newest 100 entries of its own reader, all once for a redraw. Intelligence keeps a list for each reader, which loses its oldest entries in the same cut. Older ones come in pages when someone asks.

If there are more, the list ends with a line such as "The newest 100 of 412" and a button for older ones. The number is known, because the state counts each reader's reports. Without the archive the line says "Older entries are not with this save".

**Bounds**

| What | Bound | Without this | Why this number |
| --- | ---: | ---: | --- |
| Recent records after a cut | 30,000 | 327,765 after a year | 26,390 are 30 days of 300 ships on long voyages |
| A save | 10 MB | 75 MB after a year | 30,000 records are about 7 MB at 230 bytes. The rest is for memories, sums and what later steps add |
| Entries read for a redraw | 100 | All | Must not depend on the length of a campaign |

Two tests hold the first two, in a made-up campaign of two years with short voyages. They count records and bytes, so they cannot fail at random. Memories and monthly sums grow, so the second has a fixed limit and does not compare one year with the other. Records take up to 7.4 MB just before a cut, and memories add about 0.7 MB a year. The limit therefore holds for about three years before any sums, and is measured again when the economy exists. Time is measured by `tools/figures.sh`: a save of 7.5 MB took 40 to 47 ms.

**In this order**
1. Step 2, with Intelligence: rules stop searching the past, each reader has a list of its own, and screens read once.
2. Between step 2 and step 3: the cut, the archive, the new check at loading and the tests.
3. With the economy: daily and monthly sums.

**Tests of the second change**, besides the bounds: a campaign with and without its old records goes on in the same way; going on from an earlier save keeps the later one whole; a stop between the two writes loses nothing; a new campaign in a used slot leaves the previous save its past; any division of time gives the same parts; a leader's silence breaks a meeting that is due after the cut; an officer takes up a post after the cut that ended her appointment's day; 30 quiet days; dense traffic names the number as the limit that cut, and quiet traffic the period; the desk shows the same convoys before and after a cut, and no arrival that the leader has not heard of; the printed state works when a departure was cut and its delay was kept.

And these, one for each promise made above:
- A player and an AI with the same orders have the same effects checksum after a cut, and different full ones. Another order that was cut still changes the effects checksum.
- A missing part and a damaged one each give their message with the right day, and the campaign goes on.
- A part that a save still leads to is never deleted, neither while another save cannot be read nor behind a gap.
- A forecast across midnight leaves no part behind, in memory or on disk.
- With 412 reports the list ends with "The newest 100 of 412", and without the archive with the other line.
- A ship last heard of before the cut is shown where the leader last heard of her, and the count of refused orders stays.
- News on the way over a midnight still arrive when the cut has taken the day they tell of. The kept numbers have no gap then, and the save loads.
- After two years no list of silences holds an order that is neither kept nor carried by something open.

## Alternatives
- **One archive file that grows, cut back when the player returns to an earlier save.** The first version of this proposal. The review showed that a stop between the two writes would destroy records that the later save still needs.
- **Delete old records.** Simplest, but what is gone cannot be brought back, and an audit or a longer journal could never be added.
- **Keep everything and make it faster.** Lists for each reader would cure the screens, but not the save, which grows by 75 MB a year.
- **A fixed period in the code.** Simpler, but a small world can afford a longer one, so it belongs to the scenario.
- **A length in days alone.** It does not bound anything: shorter voyages gave two and a half times as many records.
- **Fewer kinds of record.** A single voyage is written five times today, in the log and in the events. One shared record would save perhaps two of the five. Worth doing in step 2, but the growth stays.

## Consequences
- A save has a folder of small files beside it, up to 365 for a year. Copying a save by hand without them loses the older journal and nothing else.
- Whoever deletes a save has to look at which parts the others still use.
- Someone who never saves keeps all waiting parts in memory, as today. The first save after a long time writes many files at once: 1.4 s for a year of a large world.
- The form of a save changes in step 2, again between step 2 and step 3 with the cut and the archive, and in step 3 with the economy. Older saves are refused with a sentence that says so (ADR-0003).
- Not measured: how long the lists for each reader become, and how many memories a long campaign makes. At ten a year for each of 300 officers they would add about 0.7 MB a year, reckoned from 230 bytes each.
