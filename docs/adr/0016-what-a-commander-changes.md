# ADR-0016 — What a commander changes

## Status
Accepted, 2026-12-30, with [the plan](../plans/commander-effect.md). It replaces one sentence of [ADR-0011](0011-abilities-and-delegation.md): "No rule reads fitness."

## Context
A leader could choose an officer for a post, and the choice changed nothing. The rule had to be small, the same for every scenario, and off in worlds that were measured without it.

## Decision
The fitness of a station's commander moves the cargo that may leave in a day. That of a fleet's commander moves the fuel that its warships take. A scenario names the fitness at which nothing changes, what each point counts, the greatest change, and optionally the fitness that a vacant post counts with. Without that block nothing changes.

**The change is worked out when it is asked and never stored.** Who holds a post is saved already. So a save has no new field, and the figure cannot disagree with the holder.

**Whoever asks before an order is answered with the commander he has heard of.** The order finds the one who is there.

**With the block, the weights belong to what identifies a scenario,** because a rule reads them now. Without it they can still be tuned under a saved campaign.

## Alternatives
- Zero effect at fitness 0 instead of a reference: every world would get more loading and cheaper voyages at once.
- A vacant post always worse than any officer: that is a choice about a world, so it is a figure of the scenario.
- A change to speed: arrival times are in promises, schedules and forecasts, so far more would move.
- Store the loading for each day: exact checks of a save, for a new field and a second truth.

## Consequences
Giving a post to someone else has a result in the next minute. The check of a save allows a day the most that any commander could have allowed, because the one of that day may have left. A look-ahead counts with today's commanders for the whole year. Whoever writes a scenario should choose the reference near the average of those who hold posts at the start.
