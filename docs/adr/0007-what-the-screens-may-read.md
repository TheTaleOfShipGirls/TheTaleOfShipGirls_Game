# ADR-0007 — What the screens may read

## Status
Proposed, 2026-12-22. Builds on [ADR-0006](0006-people-and-promises.md).

## Context
The desktop shows one escort and prints the campaign's whole state. The convoy sample needs screens for a leader who learns things from reports and answers for promises. `Campaign.View` holds hidden facts, such as the cause of a delay and what other governments do. If the scene reads it, a leak is one line away and only a person looking at the window would notice. Code inside the scene can also be tested only through the engine.

## Decision
- **A library between campaign and scene.** `src/Hosts/Desk` turns a campaign into what the leader sees: the clock, stations, convoy, inbox, promises, orders, journal and comparison, as plain records with their text. It has no engine code, so unit tests cover it. The scene draws these records, sends input back and holds no text about the campaign.
- **One class reads the campaign.** It uses the reports of the leader and of the leader's office, the state of the leader's own stations and ships in port, and the fixed scenario. Fleets at sea come from reports only. An architecture test keeps `Campaign.View` out of the scene.
- **When the leader was asked.** The decision is open from the first minute of the run. Passing its last minute without an instruction needs a confirmation that names the default. Only that confirmation lets the desk give the fleet's order with `AskedLeader`. The simulation cannot check this, so a test does.
- **A run remembers how it began.** The interrupted run is a scripted disruption that the host gives. A save does not say that it is still to come. The desk stores the kind of run and the save's checksum in a second file beside the save. If that file is missing or belongs to another save, the save is refused with a sentence. Otherwise a resumed run could lose its interruption without a word.
- **Finished runs.** The desk stores the comparison values of a finished run on this machine. A column is shown only for a run the player finished.

## Alternatives
- Read `Campaign.View` in the scene: less code, but nothing stops a leak and nothing tests the text without the engine.
- Put the kind of run in the save: cleaner for the host, but it puts a demonstration's script into the state that every campaign keeps, and changes the format.
- Put the texts into Simulation: the headless host could print them, but wording would then change with the rules' version.

## Consequences
There is one more project. Every new fact on a screen needs a line in the desk, which is the point. Two files make up a resumable run, and a crash between writing them leaves a save that is refused. The previous pair then has to stay usable.
