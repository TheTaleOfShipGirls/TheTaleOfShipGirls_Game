# ADR-0017 — Orders that are written beforehand

## Status
Accepted, 2026-12-30, with [the plan](../plans/dated-orders.md).

## Context
A government that nobody plays should be able to do one thing by itself before there is a planner. Written events will need the same soon: what a choice does is a command in plain words. Two ways to turn words into commands would drift apart.

## Decision
`WrittenOrders` is the one place where words of a file become commands, and the one place that carries them out. It takes a list of effects and carries out all of them or none, and says which code stopped it. An order by date is a list of one, tried after the close of each of its days until it was carried out once.

**What is carried out is an order like any other,** of the post it belongs to and on the leader's instruction. The same rules refuse it, and the same news tell of it. It has no other powers.

**A day on which it is not possible leaves no trace,** and no trial plays a written order, so nothing that a player can ask tells of one.

A save holds the names of those that were carried out, and nothing else.

## Alternatives
- Queue it like the order of a player: a refusal would be written every day, and it could not be seen in time that it was not possible.
- A small language of conditions: the rules for orders already are the condition, and they are what the player meets too.
- A command of its own for each case, with its own code: that is what this replaces.

## Consequences
A new command that a file may ask for is one line in `CommandOf` and one in the check of the file. The events of a later step bring their inbox and conditions, and use `TryAll`. An order acts on the present and not on what its leader has heard, so it can use a port a few hours before the word of it could have come.
