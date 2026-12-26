# The move order's screen

Status: proposed, 2026-12-26. A plan only. Nothing here is built, because the core has no command that moves a fleet. It belongs to step 4.

The leader chooses a fleet, then a station, sees what the voyage costs and which promise it breaks, and only then confirms. The order is an instruction to the fleet's office, like every order of hers ([ADR-0005](../adr/0005-offices-and-voyages.md)).

## The steps

| | She does | She sees |
| --- | --- | --- |
| 1 | Chooses a fleet: its row in the list (`F`) and then **Order to move**, or its mark on the world map | A fleet that cannot be ordered keeps the action and says why: "Its post is vacant" |
| 2 | Chooses a station: a row in the window, or a press on the map | Every station the fleet could be sent to, nearest first, with miles, time and fuel. One it cannot reach stays in the list with the reason |
| 3 | Reads what it costs | Sails, arrives, miles, fuel and what is left at the port. **A promise it would break stands first,** as a warning. Then who gives the order |
| 4 | Presses **Confirm**, or `Esc` to go back one step | The order stands under Orders, waiting. She can replace it until it acts |

- Nothing is ordered before Confirm, and the focus never starts there.
- With a mouse, the right button on a station does steps 1 and 2 for the fleet that is selected. Every step has a key too.
- The clock stands while the window is open only if she paused it. The figures are asked for again when the minute or the state changes, and Confirm orders only what she has read.

## Example

In the convoy sample, First Flotilla has four ships at Amber Quay, and Lark is at Saltmere already. The way is 240 miles, each ship makes 12 knots and burns 0.05 t a mile. The window would say:

```
Move First Flotilla to Saltmere
BREAKS A PROMISE   Meeting with Teal at Amber Quay, Day 11 · 12:00. She would be at sea.
Sails              Day 11 · 00:00
Arrives            Day 11 · 20:00, after 20 h for 240 miles
Ships              Teal, Plover, Marrow and Fulmar. Lark is there already.
Fuel               48 t. Amber Quay has 200 t and would have 152 t left. It keeps 60 t back.
Order              You instruct First Flotilla command (Fulmar). It acts one minute after you confirm.
```

This assumes that all ships of a fleet that are in the port sail together at the speed of the slowest, each charged as today. **The core decides that, not the screen.**

## What the core has to give

| Needed | Why | Today |
| --- | --- | --- |
| A command to move a fleet, naming the fleet and the station | The desk makes it from two identifiers | `DispatchEscort` moves one ship, `SailConvoy` a convoy |
| Its refusal through `Preview`, and the promises through `Forecast` | The window must say the same as the order will do | Both take any command |
| Miles, minutes and fuel for a fleet and one station, from the code that carries out the order | If the window worked it out itself, the two would differ one day | The desk works it out for one ship |
| The same for all stations in one question | One preview for each of 96 stations tries 96 copies of the campaign | Missing |
| An answer for a fleet that is not all in one port, or partly at sea | The list has to say what would sail | Open |
| A refusal that does not tell what she has not heard | With slow news, "she is at sea" would be news | Known fault, [ADR-0012](../adr/0012-news-takes-time.md) |

## Questions for the core

1. Does a fleet move as a whole, or can some ships stay?
2. What happens to ships that are at sea or in another port: refused, left behind, or do they follow?
3. Does it need a direct route, or can it go by way of other stations?
4. Can a move be called back at sea? The first screen assumes it cannot.

## How it will be proven

- **One command, however it is given.** The same move from the map, the list and a script leaves the same checksum.
- **The screen keeps its word.** In random situations, the time, fuel, refusal and broken promises shown are those that follow. Such a test exists for single ships and the convoy.
- **Nothing is ahead of the news.** Two campaigns that differ only in what she has not heard show the same window.
- The window check gives one move by mouse and one by keyboard, goes back from each step, and finds Confirm off until a station is chosen.
- Choosing a station answers within 100 ms with 96 stations and 300 ships.

## Not in it

Several stops, a patrol, joining and splitting fleets, and orders to another nation's fleet.
