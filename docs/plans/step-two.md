# Step 2 · Who holds which office, and what each was told

Status: proposed, 2026-12-25. The parts after the first start when this plan is accepted.

**Goal.** On the map, open a station, a fleet or a person and see who commands, what that office may order, and what the leader has been told and when. Everything in its simplest form, as [ADR-0009](../adr/0009-modules-and-who-owns-what.md) divides it.

## Pull requests

| # | What | Done when |
| --- | --- | --- |
| 1 | Tests that must stand before the save changes its form | A test compares every value in memory with what loading gives back. A script can go on from a save in a new process |
| 2 | What each person knows becomes a module of its own, Intelligence. Government takes over the offices and the rules about them | The 32 comparison runs, every report and every forecast are the same as before. `PeopleRules.cs` has at least 100 lines fewer. Only the form of a save differs |
| 3 | New rules: abilities and fitness for a post, news that takes time, one delegation for each fleet | The worked examples below are tests |
| 4 | Panels for a station, a fleet and a person on the world map, with a picture or a placeholder. The inbox opens there too | The window check opens each with mouse and keyboard, and one of a foreign station shows nothing unknown |

## Rules of pull request 3

- **Abilities**: tactics, logistics and administration, from 1 to 20. They do not change yet.
- **Fitness**, shown when choosing and read by no rule. Fleet: 7 tactics + 3 logistics. Station: 7 logistics + 3 administration. Counted in tenths, so no fraction is needed.
- **News**: a person hears at once of what happens at the station where she is or aboard her ship. An office hears at once of its own station and its own orders. All else comes after one fixed delay for the whole scenario. A judgement counts only what the person has been told.
- **Delegation**, set by the leader for each fleet. *Limited*, the default: the leader is asked before a convoy sails. *Delegated*: the fleet's plan sails as its own order and nobody asks.

| Example | Input | Result |
| --- | --- | --- |
| Fitness | Tactics 15, logistics 10, administration 8 | Fleet 13.5, station 9.4 |
| Fitness | Tactics 8, logistics 14, administration 15 | Fleet 9.8, station 14.3 |
| Authority | A fleet sets a station's reserve from 60 to 40 | `NOT_AUTHORIZED`, still 60 |
| Authority | The leader instructs a station without a commander | `OFFICE_VACANT`, still 60 |
| News | A convoy is interrupted at 15000, the delay is 360 | Aboard it is known at 15000, to the leader at 15360 |
| Delegation | Delegated, and the convoy leaves an officer's meeting unkept | The meeting is missed and the leader is not at fault |

## Choices

- **A save made before pull request 2 cannot be loaded after it.** It is refused with a sentence that says so. No release promises more (ADR-0003). This cannot be undone for saves made later, so it comes once and early.
- **The convoy sample keeps a news delay of 0**, so its results stay comparable. The invented world gets another.
- **Scenario version 3** holds abilities, the delay and a picture's identifier for each officer. Version 2 is still read.
- **Pictures** come from a folder outside the repository, named by an option or a variable. A name of anything but letters, digits and hyphens is refused. A missing or broken file shows a placeholder. No rule, save or checksum knows of them.
- **The screens read the reports once for each redraw.** Today each part reads them again, which takes a whole frame at about 10,000 records. See [Figures](../figures.md).

## Not in this step

Growth, traits, weighted trust, factions, death, grief. A computer player: later it will use the same orders, and a replay will print each decision with minute, office and order. Pull request 2 gives it the place to read from: only what Intelligence hands to its office.
