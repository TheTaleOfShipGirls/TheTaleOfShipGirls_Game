# ADR-0019 — A battle holds its ships until it ends

## Status
Accepted, 2026-12-30, with [the plan for the war](../plans/war.md).

## Context
The battle is a module that is told everything and hands back records. The campaign has to start one, wait for it, and carry out what comes back. Until now one event at a known minute said when a ship leaves or arrives, and every rule, check and forecast relied on it. A battle ends in a minute that nobody may know beforehand.

## Decision
**A ship in a battle has no next event.** When a battle begins, the arrival or the end of the stay of each ship in it is taken off the clock. It is put back when the battle ends, with the dates that hold then. "In a battle" and "no event" are the same thing, and loading checks it.

**The battle is asked every minute.** The campaign does not look up when it will end, so another implementation can take longer or shorter.

**A save names the ships, not the request.** The request is made again from the scenario and the state.

**A trial begins no battle and ends none.** A forecast that depends on one gets no answer, and is the same for every seed.

**For whoever has not heard of a battle, it did not happen.** Before her order is tried, the ships in it get back the voyage they were ordered to make. The minute they were to leave and arrive stands in the record of their sailing, which is held until she has heard.

## Alternatives
- Keep the events and ignore them while a battle lasts: each rule that looks at the clock would have to remember to ask.
- Save the whole request: several hundred values that repeat the scenario, each of which a damaged save could change.
- Refuse a leader's orders while news of a battle are on the way: the refusal would be the news.

## Consequences
Whatever else can hold a ship later, such as a landing, can use the same rule. Whoever adds a value to a ship that a battle changes has to say what it was before, for those who have not heard. If a battle module ever takes orders during a battle, a save needs what was changed.
