# ADR-0014 — Ships that a yard builds

## Status

Accepted, 2026-12-29

## Context

Until now every ship came from the scenario, and many rules and screens looked her up there. A yard could finish a hull, but the hull was only reported. It has to become a ship that can sail, in a campaign that is saved, reloaded and cut, and in which news take time.

## Decision

- **The Fleet module owns all ships.** It holds those of the scenario and those that were built, and every rule asks it for a ship's fleet, speed and use of fuel. The scenario stays what it was at the start.
- **Her identifier is made of the yard's station and the day,** for example `ship:st-a1:9`. A yard finishes one hull a day at most, so it is unique. A scenario cannot hold it, because its identifiers have no colon.
- **Her class says how she sails.** `speedKnots` and `burnMilliPerNm` are optional, both or neither. Without them a hull is only reported, so older files play as before.
- **She has no character.** Whatever needs one leaves her out. An awakening will give her one.
- **She is news like any other.** The yard's office, the office of her fleet and the leader are told. Until someone has read of her or sees her, she is on none of that person's lists, offers and checks.
- **The hosts ask `Campaign.Ships(office)`** and no longer read the scenario for ships.

## Alternatives

- **A running number for each class.** Its gaps would tell of hulls that nobody has reported.
- **A copy of the scenario with the new ship in it.** A save names its scenario by a checksum, which would change with each ship.
- **A character for every hull.** She would need abilities, factions and a picture before anyone has awakened her.

## Consequences

- A ship no longer has to be in the scenario. A page that looks her up there stops with an error, so each has to use the list.
- A save has the new list `builtShips`, which may be absent. Older saves load. An older build refuses a save with a new ship.
- Nothing limits how many ships a government has, except the material and the days.
- In the last minute of a day an order can already count on a ship that is due at the close. For someone elsewhere that is what she expects. Once the day has closed she waits for the news, as for everything else.
