# The move order's screen

Status: proposed, 2026-12-26. A plan only. Nothing here is built, because the core has no command that moves a fleet. It belongs to step 4.

The leader chooses a fleet, then a station, sees what the voyage costs and which promise it breaks, and only then confirms. The order is an instruction to the fleet's office, like every order of hers ([ADR-0005](../adr/0005-offices-and-voyages.md)).

## The steps

| | She does | She sees |
| --- | --- | --- |
| 1 | Chooses a fleet: its row in the list (`F`) and then **Order to move**, or its mark on the world map | A fleet that cannot be ordered keeps the action and says why: "Its post is vacant" |
| 1b | Chooses the port, only if the fleet lies in more than one | Each port with the ships she believes to be there |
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

All ships of the fleet that are in the port sail together at the speed of the slowest, each charged for the whole way.

## What the core gives

This is the draft of the game's core for step 4. Its own plan and review can still change it.

- **The command** is `MoveFleet(FleetId Fleet, StationId From, StationId To)`. `From` says which part of a fleet moves if it lies in two ports.
- **All stations in one question:** `Campaign.Moves(office, fleet, from)` gives a `MoveOffer(To, Miles, Minutes, Fuel, FuelLeft, Refusal)` for each station, by the function that also carries the order out. The window works nothing out itself.
- **It answers as the office has heard,** from the stocks and ships it was told of. So a refusal tells no news.
- **Broken promises** come from `Forecast`, for the station she has chosen.

| Question | Answer |
| --- | --- |
| Does a fleet move as a whole? | All its ships that are in `From` when the order acts. She does not pick ships. A single one is sent as before |
| Ships at sea or in another port? | They stay where they are and do not follow. If none is in `From` when it acts, the order is refused then, and she reads that in a report |
| Is a direct route needed? | No. It takes the shortest way along the routes, in one voyage without a stop, to a station of her own government |
| Can it be called back at sea? | No |

**Still to settle:** the window names the ships that would sail. It needs them from the same answer, or it could name others than the fuel was counted for.

## How it will be proven

- **One command, however it is given.** The same move from the map, the list and a script leaves the same checksum.
- **The screen keeps its word.** In random situations without a news delay, the ships, time, fuel, refusal and broken promises shown are those that follow. With a delay they are those that follow if what she was told is still true. Such a test exists for single ships and the convoy.
- **Nothing is ahead of the news.** Two campaigns that differ only in what she has not heard show the same window.
- The window check gives one move by mouse and one by keyboard, goes back from each step, and finds Confirm off until a station is chosen.
- Choosing a station answers within 100 ms with 96 stations and 300 ships.

## Not in it

Several stops, a patrol, joining and splitting fleets, and orders to another nation's fleet.
