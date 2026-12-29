# ADR-0013 — Ways over several routes, and one order for a fleet

## Status
Proposed, 2026-12-28, with the first part of the [plan for moving fleets](../plans/fleet-moves.md).

## Context
A voyage needed a direct route between its two stations. In a large world most stations of a government have none to each other, so ships could not reach them, officers could not reach vacant posts there, and cargo could not be sent. Moving a fleet also took one order for each ship.

## Decision
**A voyage takes the shortest way over the routes.** `ISeaRoutes.Distance` answers with its length, so ships, convoys, cargo, standing shipments and the look-ahead all use it without a rule of their own. All ways are worked out when a scenario is loaded. Of two that are equally long the one over fewer routes counts, then the one whose stations come first by identifier, so the order of the file never matters. A file of version 1 keeps direct routes.

**A ship passes the stations between.** She does not stop, takes no fuel there, and they do not hear of her. All fuel is taken when she sails.

**`MoveFleet` sends all ships of a fleet that lie in one station when it acts**, together and as fast as the slowest. If there is too little fuel for all, none sails. Which ships go is settled when the order acts. Each ship has a voyage and a record of her own, so everything that reads voyages works as before. A ship that keeps a slower pace than her own has it saved with her voyage, so a loaded save can check when she arrives.

**`Campaign.Moves` offers every station with its way, time, fuel and refusal**, by the function that carries the order out, and for what the asking office has heard.

## Alternatives
- One voyage for each route, with a stop at each station between: it needs fuel, permission and news at every stop.
- The whole fleet as one thing at sea: every rule that asks where a ship is would need a second answer.
- Work out a way when it is asked for: the look-ahead asks very often, and a table for 96 stations is small.

## Consequences
- The rules number stays 7 and older saves load. Saves of one kind of world are refused as damaged: where a direct route is longer than a way around, and a ship is at sea on it, or a convoy has ever sailed it, or a sailing or landing of cargo on it is still in the records. A convoy's voyage is checked at every load, for good. No published sample has such a route, and a test holds that.
- Orders that wait in an older save are judged by the new ways. One that had no direct route can now sail, or be refused for another reason: `FOREIGN_DESTINATION` where it was `NO_ROUTE`.
- A scenario may name a convoy or a standing shipment between stations that only several routes join.
- A fleet that needs more fuel than its port can give must stop on the way, with a second order. There are no tanks yet.
- An unheard delay or sailing can make an offer wrong, as it can the check of any order (ADR-0012). Both answer from the same knowledge, so the check of a move does not tell what the offer leaves out. Until 2026-12-28 the check of any order told of an unheard delay.
- Whoever is aboard a ship of a move sees the others sail, and hears it at once. Ships that sail beside each other by single orders are not a move, and their crews hear of each other as before. Ships that land in one minute are still docked one after another, so of the landing of some she hears only as news (ADR-0012).
