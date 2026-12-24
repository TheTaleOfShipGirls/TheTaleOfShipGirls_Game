# ADR-0007 — What the screens may read

## Status
Accepted, 2026-12-23, with pull request 16. Builds on [ADR-0006](0006-people-and-promises.md).

## Context
The desktop shows one escort and prints the campaign's whole state. The convoy sample needs screens for a leader who learns things from reports and answers for promises. `Campaign.View` holds hidden facts, such as the cause of a delay and what other governments do. If the scene reads it, a leak is one line away and only a person looking at the window would notice. Code inside the scene can also be tested only through the engine.

## Decision
- **A library between campaign and scene.** `src/Hosts/Desk` turns a campaign into what the leader sees: the clock, stations, convoy, inbox, promises, orders, journal and comparison, as plain records with their text. It has no engine code, so unit tests cover it. The scene draws these records, sends input back and holds no text about the campaign.
- **One class reads the campaign.** It uses the reports of the leader and of the leader's office, the state of the leader's own stations and ships in port, the leader's own orders, letters, promises and standings, and the fixed scenario. Ships at sea come from reports only. A test keeps the full state out of the rest of the desk, and out of the convoy scene once there is one.
- **When the leader was asked.** The decision is open from the first minute of the run. Passing its last minute without an instruction needs a confirmation that names the default. The desk hands out that question as an object, and only the object can give the fleet's order with `AskedLeader`. It refuses unless its text was read and still holds. Whether the player saw the text is up to the scene. The simulation cannot check either.
- **A run remembers how it began.** The interrupted run is a scripted disruption that the host gives. A save does not say that it is still to come. The desk stores one file that holds the kind of run, the items already read, the unchanged save and a checksum over all three. Only the exact bytes the desk would write are accepted, and anything else is refused with `RUN_UNREADABLE`. The run stored before it can then be resumed. Otherwise a resumed run could lose its interruption, or gain one, without a word. This is for scripted test runs only. It is not a general feature of saves.
- **Finished runs.** The desk stores the comparison values of a finished run on this machine. A column is shown only for a run the player finished.

## Alternatives
- Read `Campaign.View` in the scene: less code, but nothing stops a leak and nothing tests the text without the engine.
- Put the kind of run in the save: cleaner for the host, but it puts a demonstration's script into the state that every campaign keeps, and changes the format.
- A second file beside the save, tied to it by the save's hash: built first and dropped. Until the interruption both kinds of run have equal saves, so the hash could not tell them apart, and the older of two runs resumed as the newer kind.
- Put the texts into Simulation: the headless host could print them, but wording would then change with the rules' version.

## Consequences
There is one more project. Every new fact on a screen needs a line in the desk, which is the point. Standings are known only as they are now. Standings therefore stand beside a report and not in it, and a report reads the same whenever it is opened. A stored run is not a campaign save, so the headless host cannot read it. The checksum finds damage and casual edits, not a forger.
