# Step 2 · Who holds which office, and what each was told

Status: accepted by the project lead, 2026-12-25. It takes the place of an earlier plan for one appointment, and holds what is still useful from it.

**Goal.** On the map, open a station, a fleet or a person and see who commands, what that office may order, and what the leader has been told and when. Everything in its simplest form, as [ADR-0009](../adr/0009-modules-and-who-owns-what.md) divides it.

## Pull requests

| # | What | Done when |
| --- | --- | --- |
| 1 | Tests that must stand before the save changes its form | A test compares every value in memory with what loading gives back. A script can go on from a save in a new process |
| 2 | What each person knows becomes a module of its own, Intelligence. Government takes over the offices and the rules about them | No rule searches the past: arrivals, delays, judged meetings and promises, who hears of a silence, posts, letters and forecasts have what they need at hand. Only the check at loading searches. The state and places of the 32 comparison runs, every report and every forecast are the same as before. `PeopleRules.cs` has at least 100 lines fewer. Only the form of a save differs |
| 3 | New rules: abilities and fitness for a post, news that takes time, one delegation for each fleet. In two parts: the news come second | The worked examples below are tests |
| 4 | Panels for a station, a fleet and a person on the world map, with a picture or a placeholder. The inbox opens there too | The window check opens each with mouse and keyboard, and one of a foreign station shows nothing unknown |

Pull request 4 comes in small parts. The first is the frame: who the player is, where the leader is, and the lists of nations, fleets, ships and stations with their actions. A player who tried the convoy sample could not tell the first two. The panels on the world map, appointments, delegation and pictures follow.

## Rules of pull request 3

- **Abilities**: tactics, logistics and administration, from 1 to 20. They do not change yet.
- **Fitness**, shown when choosing and read by no rule. A fleet weighs tactics and logistics, a station logistics and administration. The weights are data in the scenario, in tenths that add up to ten, so no fraction is needed. The examples below use 6 and 4 for a fleet, 8 and 2 for a station. Officers less than a point apart are shown as "little to choose", and the screen says that fitness changes no result yet.
- **Knowledge**: a leader reads the exact abilities of the leader's own officers from the start, and nothing about others.
- **Appointments**: one post for each officer, and a fleet's commander may be docked anywhere, both as built. Before the order is given, the screen says when she takes the post and which one she leaves empty. If another officer is appointed while one still waits, she and the leader are told. Today nobody is.
- **News**: a person hears at once of what happens at the station where she is or aboard her ship. An office hears at once of its own station and its own orders. All else comes after one fixed delay for the whole scenario. How a meeting or a promise is judged does not change (ADR-0006). A forecast must not show a delay before its news: until then it counts with the planned arrival.
- **Delegation**, set by the leader for each fleet. *Limited*, the default: the leader is asked before a convoy sails. *Delegated*: the fleet's plan sails as its own order and nobody asks.

| Example | Input | Result |
| --- | --- | --- |
| Fitness | Tactics 12, logistics 9, administration 6 | Fleet 10.8, station 8.4 |
| Fitness | Tactics 7, logistics 13, administration 16 | Fleet 9.4, station 13.6 |
| Fitness | Two officers with 10.8 and 10.0 | "Little to choose" |
| Appointment | Teal is appointed and still at sea, then Lark is appointed to the same post | Teal and the leader read that her appointment was overtaken |
| Authority | A fleet sets a station's reserve from 60 to 40 | `NOT_AUTHORIZED`, still 60 |
| Authority | A station without a commander gives an order by itself | `OFFICE_VACANT`, still 60. The leader's instruction to it is carried out (changed 2026-12-28, see [ADR-0006](../adr/0006-people-and-promises.md)) |
| News | A convoy is interrupted at 15000, the delay is 360 | Aboard it is known at 15000, to the leader at 15360 |
| Delegation | Delegated, and the convoy leaves an officer's meeting unkept | The meeting is missed and the leader is not at fault |

## Choices

- **A save made before pull request 2 cannot be loaded after it.** It is refused with a sentence that says so. The stored saves are made again in that pull request, and one old save stays as the case that must be refused. No release promises more (ADR-0003). This cannot be undone for saves made later, so it comes early. **Pull request 3 is a second such break**: a delegation must be saved, and news changes the rules.
- **The convoy sample keeps a news delay of 0**, so its results stay comparable. The invented world gets 360 minutes.
- **Scenario version 3** holds abilities, the weights of fitness, the delay and a picture's identifier for each officer. Version 2 is still read.
- **Pictures** come from a folder outside the repository, named by an option or a variable. A name of anything but letters, digits and hyphens is refused. A missing or broken file shows a placeholder. No rule, save or checksum knows of them: the identifier is left out of what identifies a scenario, as names are.
- **The screens read the reports once for each redraw.** Today each part reads them again, which takes a whole frame at about 10,000 records. See [Figures](../figures.md).

## Not in this step

Growth, traits, weighted trust, factions, death, grief. A computer player: later it will use the same orders, and a replay will print each decision with minute, office and order. Pull request 2 gives it the place to read from: only what Intelligence hands to its office.
