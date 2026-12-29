# ADR-0005 — Offices give orders, voyages use fuel

## Status
Accepted, 2026-12-22. Amends the tie rule of [ADR-0002](0002-time-and-event-order.md).

## Context
Orders of one minute were handled by issuer name, so a name could decide who got a ship. Voyages were free. Scenario v2 names the offices, stocks and fuel use needed for better rules.

## Decision
**Authority.** Orders come from an office: the leader of a government, or the post of a station or fleet. Every subject has one office.

| Order | Subject | Office |
| --- | --- | --- |
| Sail a convoy with named escorts | the convoy | its fleet |
| Dispatch one ship | the ship | its fleet |
| Set the fuel reserve | the station | that station |
| Set a fleet's priority | the fleet | the leader |

- A leader can instruct a station or fleet. The instruction is an order of that office that names the leader's office.
- An office is not a person. Whether a player or an AI decided is recorded and never read by a rule.

**One minute.** Orders of a minute are handled together: leaders, then stations, then fleets. Within an office, instructions come first, then order numbers.

- Several orders of one office on one subject: one acts. An instruction beats other orders. Otherwise the newest wins. The rest are logged as replaced, even if the winner is then refused.
- If all orders together ask for more fuel than a station can release, the fleets act by priority. The sum counts a ship once per order, so a draw can occur that turns out not to matter. Equal priority uses a recorded random draw.
- A ship wanted by two orders goes with the first in this sequence. The other is refused.
- Identifiers order only orders that cannot affect each other.

**Fuel.** Each ship uses distance × its rate, rounded up to whole tonnes, taken once at departure. The station releases fuel only above its reserve and only to its own government. If the whole convoy cannot be supplied, nobody sails and nothing is taken.

**Convoys.** The ships of a convoy leave and arrive together at the speed of the slowest. Fuel use per mile stays that of each ship.

**Interruptions.** An interruption affects a convoy that is already at sea when losses are handled. It moves the one arrival event. The voyage keeps its planned time and its delay, so nothing departs or is charged twice.

**v1 worlds** have no offices or fuel. Their orders act in the sequence they were given. Until now the name of the issuer decided, so a v1 contest between two issuers in one minute can end differently.

## Alternatives
- Handle orders one by one as they arrive in the schedule: a later order could not replace an earlier one, and names decided ties.
- Let the station answer each fuel request with its own order: two offices would have to act in the right sequence for every departure.
- Cancel the voyage and start another after an interruption: it would depart and be charged twice.

## Consequences
Older saves are refused with `SAVE_RULES`. A ship cannot refuel in another government's port, so she cannot be sent there. Vacant posts give no orders of their own, but the leader may act for them. Both follow from [ADR-0006](0006-people-and-promises.md). A voyage records its delay, which leaves room for later rules for ships that cannot continue.
