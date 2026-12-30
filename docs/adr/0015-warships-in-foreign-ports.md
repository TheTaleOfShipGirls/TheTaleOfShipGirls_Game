# ADR-0015 — Warships in foreign ports

## Status

Accepted, 2026-12-29

## Context

Until now a warship could only enter stations of her own government. Some governments have few stations, and fleets of allies have to be able to use each other's. This touches three things that were settled before: a port's fuel belongs to its government, a leader does not know what another one has, and news take time.

## Decision

- **An agreement is a permission in one direction:** the host lets all warships of the guest use all its stations. The host's leader gives and ends it alone. A scenario can begin with some.
- **It is asked once, when a ship sails.** She lands even if it ended on her way, and she may always sail to a station of her own government.
- **She takes fuel from the port she leaves,** never below its reserve. The tonnes are added up for each pair of governments as owed. Nothing asks for them back yet.
- **When a port has too little for all, its own fleets go first.** Among guests a draw decides. That holds within one minute only. So a scenario can also name what a port keeps for its own fleets, `fuelForOwnFleets`, and guests take only what lies above it (added 2026-12-29).
- **The order asks the truth, and everything else asks what is known.** Both leaders are told of a change like of any other event. Offers, checks and forecasts still count on an agreement until the word of its end arrives.
- **A foreign port never tells its fuel.** In every trial it has enough for our ships. This holds without a news delay too, because it is a secret and not only late. Only a check that names no office still tells it. No page of a government asks that.

## Alternatives

- **Ask again when she lands.** A ship at sea would need somewhere to go, and fuel for it.
- **Keep back for guests what the port's own fleets need for some voyage.** It would change every day, and somebody would have to choose the voyage.
- **Say in the check that a foreign port has too little fuel.** Trying different ships would measure its stock.
- **Save what each government has been told.** The events that are still on their way already say it, so nothing new is saved for it.

## Consequences

- An order can be refused with `FUEL_RESERVE` although its check was good. The player then learns that the port has too little to spare.
- A ship can be stuck abroad while the port keeps its fuel back. An offer for a move to a foreign port says that the way home is unsure.
- A save has the new list `agreements`, which may be absent. Older saves load. An older build refuses a save with one.
- War has to end agreements and say what happens to the ships that lie in such a port.
