# One map: the world under the ports of a run

Status: built, 2026-12-29.

**Goal.** A run on a player's own world shows land, coasts, whose land it is, ports, routes and cargo in one picture. Nobody needs a key to switch between "where the land is" and "where the ships are".

Today the map of a run has ports and routes on plain sea, and the land is on another map behind `M`. The signs are 30 points wide and the names stand in boxes of up to three lines, so a world of a hundred ports hides itself.

## What changes

| Part | Now | Then |
| --- | --- | --- |
| Under the ports | Plain sea | Land with its coast in the colour of its holder, and home waters, from the same world file and with the same colours as the world map |
| `M` in such a run | Opens the other map | Opens and closes a box on the same map: which colour is whose. Pressing land or sea opens it too, and says whose that is |
| A port's sign | 30 points wide with a letter | 10 points on the whole world, growing to 18 with a letter as one comes nearer. Its press area stays 32 points |
| A port's name | 16-point text in a box, up to three lines | 14-point text with a dark edge and no box. The name alone from afar; commander, fuel and ships when near |
| Miles of a route | Always, if there is room | Only when near |
| Cargo at sea | Not shown | A small ship for each cargo that the leader was told of, moving along its route |
| The day | In the list `C` | Also a line below the map, for example "Day 12: 31 cargoes sailed, 28 landed. 214 at sea." Pressing it opens that day |

The convoy sample keeps its drawing without land, because its ports have no place in a world. It gets the smaller signs (18 points) and names. There `M` opens the invented world as before.

## Choices

- **A cargo stands where the plan has it,** between the minute it sailed and the minute it is due. Both were told. The screens do this for the convoy already. This departs from an earlier design in which cargo at sea has no place: the owner wants to see that something moves.
- **Sign and land have one colour.** Signs take the colour of the nation in the world file that holds most of the government's stations. Who holds a station is still what the scenario says.
- **The world is shown at most about once.** What lies beyond the cut is darkened, so a coast that is seen twice is not taken for two.
- **The land is drawn again only when the view changes.** Cargo has a layer of its own, which is all that a running clock redraws.
- **14 points stays the smallest text,** because the window check asks for it.

## How it will be proven

| Criterion | Check |
| --- | --- |
| The land lies under its ports, at every zoom and across the date line | Unit test on places; in a window, colours of pixels |
| No two names or signs that are drawn hide each other | The unit test of names in 200 views |
| Cargo moves with the clock, only between ports and only if it was told | Unit tests; the window check compares places before and after |
| The day's line says what the list says | The window check |
| Everything can be reached with keys | The window check does it twice, with the mouse and with keys. A single cargo can only be pressed: with keys its day is in the list `C` |
| The clock keeps up | A frame at the owner's size at the fastest speed, written in the pull request |

## Changed while building

- A coast is a line only where land is seen beside water. The file's outlines overlap, and drawing each of them put lines on the open sea.
- Two cargoes that meet keep to their right, so both are seen.
- A cargo's mark is 10 points long on the whole world and 14 when near.
- A nation's name comes before the names of foreign ports, or it would find no room among them.
- `Enter` on the map says what lies in its middle, where a cross stands. Whose land or sea a place is could be asked only with the mouse before.
- Names from afar are kept until something that is written changes.

## Not here

Fleets at sea in a run that only looks on (none sails there yet), the supply view, and names of sea zones on this map. The box names a zone when it is pressed.
