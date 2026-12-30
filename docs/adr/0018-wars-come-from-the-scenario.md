# ADR-0018 — Wars come from the scenario and the clock

## Status
Accepted, 2026-12-30, with [the plan for the war](../plans/war.md).

## Context
Two governments go to war on a date that the scenario gives. Many rules ask whether two governments are enemies: orders to sail, cargo, standing shipments, look-aheads that count past days once more. None of them may tell a player of a war that has not begun. Ships that lie in a port of the other side have to get out.

## Decision
**The state holds the wars that have begun, and a save does not.** They are worked out from the scenario and the clock at loading, and added at the close of a day, before the written orders of that midnight. A trial never begins one. Rules ask the state and never the scenario, so nothing can look ahead. Each war has its first minute with it, for the day that screens show and for checks of a save. A look-ahead with old news does not need it: news take at most a day, so it never counts a day from before the war once the war has begun. A longer limit for news would change that.

**A ship leaves an enemy's port by an order,** given by her fleet's office like any other but not checked and without fuel. So the log, the record, the news and every check of a save treat her as a ship that sails.

## Alternatives
- Save the wars: two places could then say different things, and nothing is gained while there is no order for war.
- Ask the scenario with a date: every question about the next minute would have to remember not to.
- A voyage without an order: departures name their order in the log, the record, passages and commitments. Each would need a second form.

## Consequences
An order for war or peace needs a saved field, and it can fill the same value. The number of a fleet's next order can go up without anybody at that office. Whoever sends orders asks for the next number, as before.
