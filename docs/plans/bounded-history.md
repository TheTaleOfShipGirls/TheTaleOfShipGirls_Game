# Bounded history

Status: parts 1 and 2 are built, 2026-12-26, in one pull request (43). Part 3 is open. It builds [ADR-0010](../adr/0010-how-history-stays-bounded.md), which is accepted and gives the reasons. This page only says in which parts, and what each is tested by.

**Goal.** A campaign can run for years. The state and a save keep the present, what people remember, and the last days of the record. Older days go into closed parts, and nothing that a rule, a load or a screen needs is lost with them.

**What is done already.** Since step 2 no rule searches the past, and each reader has a list of what they were told. Only the check at loading, the desk and the printed output still go through everything.

## Parts

Each leaves a game that runs. Parts 1 and 2 became one pull request: what the present must hold is known only from what the cut takes away, and together they break saves once and not twice.

| # | What | Done when |
| --- | --- | --- |
| 1 | The record is read by number and not by its place in a list. The present holds what loading and the desk still look back for: the last word a leader has of each ship and convoy, the last order for a convoy, how many orders of an office were refused, how many reports a reader has had, and a copy of each event whose news are on the way | Nothing is cut yet. All results, reports and forecasts are as before. Only the form of a save changes |
| 2 | The cut at midnight, with its two limits. Whole days leave the state as closed parts, each with its two names. Loading checks the days that are kept | The tests below. The convoy sample cuts nothing, and its 32 comparison runs give the same |
| 3 | The archive on disk beside the saves, and the lines on screen for what is older: "The newest 100 of 412" | A stop between the two writes loses nothing. A missing or damaged part is named with its day, and the campaign goes on |

After part 2 the days that were cut are gone. The state keeps only the name of the newest part. **That is a loss of the journal and never of the game,** and the journal says so. The economy is wired in before part 3. **Part 3 must land before step 5 (war and battle), and before anyone is given a scenario to play that is longer than its period.**

## Worked examples for the cut

A scenario with a period of 2 days. **Every number is invented.** Day 1 begins at minute 0, and the cut comes at the end of the first minute of a day.

| Example | Input | Result |
| --- | --- | --- |
| C1 The period cuts | Records on days 1 to 4, and day 5 begins | Days 1 and 2 are closed as two parts. Days 3 and 4 are kept |
| C2 A quiet day | The same, without records on day 2 | One part, for day 1 |
| C3 The number cuts | A limit of 100 records. Days 3 and 4 have 60 each, and day 5 begins | Day 3 goes as well. The journal says that 1 of 2 days is kept, because of the number of records |
| C4 One day alone is too much | A limit of 100, and day 4 has 130 | Day 4 goes as well, and none is kept. The limit always holds after a cut |
| C5 Numbers go on | The last event was 57, and everything was cut | The next event is 58 |
| C6 A late arrival | A ship sails on day 1 and arrives on day 5 | She arrives as if nothing had been cut. Her voyage holds who ordered it |
| C7 News on the way | An event at 23:59 of day 1, a news delay of a day, and a limit of 0 records | The news arrive and are read, although the event was cut. A period alone cannot do this: it always keeps yesterday, and no delay is longer than a day |
| C8 Who decided | The same orders by a player and by an AI | The names of the parts differ, and so do the full checksums. The effects checksums are equal |

## Tests besides

- **Cutting changes nothing.** Random campaigns, each played with a short period and with one that never cuts. Positions, promises, meetings, letters, trust, forecasts, refusals and every report still kept are the same. This is the main test.
- **Any division of time gives the same parts,** by name.
- **A save and a load at every midnight** goes on to the same end.
- **Two years with short voyages** stay below 30,000 records after a cut and below 10 MB for a save.
- **The desk** shows the same ships and convoys before and after a cut, and no arrival that the leader has not heard of.
- The other tests that ADR-0010 lists for the archive belong to part 3.

## Choices

- **One break of the save:** format 5 and rules 6. Older saves are refused with a sentence, as before.
- **An event that something still refers to is held beside the kept days, as a copy with its number.** That one rule stands in for the separate lists that part 1 names. `HistoryRules.Needed` says what is held: what people remember, the last sailing and the delays of each ship and convoy, news on the way, everything a leader heard of a convoy, what she had last heard of each ship and of each station's fuel when the kept days began, and the report that a hull was laid down which is still being built.
- **Counts and convoy orders are added up only when a day is cut.** Until then the log has them, so the state and a save of a short campaign stay as they were.
- **Once something was cut, the first kept day moves with the clock,** through quiet days too.
- **The period is an optional field of a scenario.** The convoy sample names none: with 30 days nothing is cut in its run.
- **The number of records is counted over the events and the log together,** because both make up a save.

## What the first build got wrong

- After a cut, a save could not be loaded if a ship had been delayed and had sailed again since: the check at loading still wanted the departure. Random campaigns found it.
- The first version took 3.3 s for one midnight in dense traffic, because it went through every reader's whole list for each day. It looks only at the old end of each list now, and the longest midnight of the same two years took 0.06 s.

- **A version 1 campaign could write a save that did not load,** if an order had been refused and was cut: the check at loading looked for an office, and that world has none. The review found it.
- A report of a kept day could say that a ship was at sea long after she had arrived, because only her newest move was held. Now the last move before the kept days is held. A report from before them says that the place is no longer on record.
- An order refused to one office took the place of the leader's own in what is kept for each convoy. Each office has its own now.

## Not here

The last page of a run looks back at everything, also at single ships that were sent away. It is right only if nothing of the run was cut, so it needs the archive. The run of the sample ends before any cut.

The line "The newest 100 of 412" comes with part 3. That older days are not kept is said by the journal, the command line and the printed state. A convoy's events are held for the whole campaign, which is a few for each convoy. If the economy lets convoys sail again and again, they need an end.
Daily and monthly sums of goods come with the economy. When a part may be deleted is for the time when a player can delete saves.
