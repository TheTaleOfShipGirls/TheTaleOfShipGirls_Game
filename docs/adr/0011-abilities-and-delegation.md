# ADR-0011 — Abilities, and who answers for a fleet

## Status
Proposed, 2026-12-25, with the third pull request of [step 2](../plans/step-two.md). Since 2026-12-30 a scenario can let a rule read fitness, see [ADR-0016](0016-what-a-commander-changes.md). Extends [ADR-0004](0004-scenario-v2.md) by a third version of the scenario, and the part on silence in [ADR-0006](0006-people-and-promises.md).

## Context
A leader who appoints officers needs something to choose by. A leader with several fleets cannot be asked before every convoy, and yet silence counts as the leader's choice.

## Decision
**Abilities** are tactics, logistics and administration, whole numbers from 1 to 20. Everyone with a ship has them, and nobody else, because only she can hold a post. They are in the scenario and do not change yet.

**Fitness** for a post is a weighted sum of two of them: tactics and logistics for a fleet, logistics and administration for a station. The rule is code. The weights are data in the scenario, in tenths that add up to ten, so the result is a whole number of tenths. Less than a point apart counts as little to choose. No rule reads fitness.

**Who may read them.** Only a leader's office, and only for officers and posts of its own government. `Campaign.Candidates` gives nothing to anyone else.

**Delegation** is set by the leader for each fleet. Limited is the default: the leader is asked, and silence is a choice. Delegated: an order that says the leader was asked counts as the fleet's own when it acts. It loses that mark in the log, in reports, in forecasts and in every judgement. An instruction stays the leader's. The leader's orders act before those of a fleet, so a delegation counts in its own minute.

**An overtaken appointment.** If another officer is appointed to a post while one still waits for it, the one who waited and the leader are told.

**Scenario version 3** adds the abilities, the weights, and an optional identifier of a picture for each character. The picture and the weights are left out of what identifies a scenario, as names are, because no rule reads them. So the weights can be tuned under a saved campaign. Version 2 is still read and offers no candidates.

## Alternatives
- Weights in code: every scenario would share them, and changing one would need a new program.
- Refuse the mark on a delegated fleet: a host could then lose an order to a delegation of the same minute.
- Let the host leave the mark out: the rule would then be in every host, and a mistake would cost a leader trust.
- Make the fields optional in version 2: a forgotten ability would pass unnoticed.

## Consequences
Saves got format 3 and rules 4, and older ones are refused. A delegated leader pays nothing for what the fleet decides, and gains nothing either. The exception is a leader who also commands that fleet: whoever holds the office decides, so its choices stay the leader's, as in ADR-0006. The commander gets no message about the delegation. The window cannot delegate yet, so its own run is unchanged. [ADR-0012](0012-news-takes-time.md) adds the news delay to version 3 before anything is released with it.
