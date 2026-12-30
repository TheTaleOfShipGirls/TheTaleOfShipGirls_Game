# The window's frame: the map under everything

Status: part A is built, 2026-12-29. Part B has [a plan of its own](window-look.md). It follows [one map](one-map.md).

**Goal.** Somebody who opens a scenario sees a world map that fills the window, what is theirs on it, and how they stand, without knowing a key. Lists and pages lie on the map as panels and never push it aside.

Today the window is a bar of two rows, a rail of words, and a map that takes what is left. It is drawn anew in another size whenever a page opens. The bar names keys, not figures.

## Two pull requests

| | Holds | Done when |
| --- | --- | --- |
| **A, the frame** | The map under everything, turning without end. Bar of one row with figures. Rail of pictures. Left and right columns | A1 to A7 |
| **B, the look** | Light chart, one style of panel, borders without stairs, three steps of signs and names, smaller type | B1 to B4 |

A comes first, because B's sizes are counted from A's whole-world scale. Each leaves a window that can be used.

## A, the frame (points, at 1280 by 720)

| Part | Now | Then |
| --- | --- | --- |
| Map | Beside the rail and the page, 1,182 by 644 or less | The whole window, under everything. Always the same size |
| Farthest view | All ports, with margins. Beyond the cut the world is darkened | The world fills the window: the larger of height ÷ the world's height and width ÷ 360. It turns without end to the left and right |
| Bar | Two rows, 76 | One row, 44: nation, where the leader is, stations supplied and in need, sailed today, ships and those at sea; then clock, pause and speeds, menu |
| Rail | Words, 98 wide | Pictures with a word, 56 wide: Yours, Reports, Nations. The convoy sample also has its inbox, orders, promises and journal |
| Lists | Fleets, ships and stations apart, 418 wide | **Yours** holds the three, 240 wide, open at the start. Other lists are 352 wide in its place. One at a time |
| Page of what was pressed | 380 wide, at the edge | 340 wide, 8 from the edge, only as tall as what it holds |
| Below the map | A strip of 82 for notes and the legend | Gone. The tools and one line of notes stand at the lower left of the free part |

**The bar's figures** come from `Campaign.Overview`, which the window asks once after a midnight, news or an order, and keeps. The window adds nothing up itself. A scenario without an economy shows only ships.

**Keys.** All stay, but for two: `M` shows the whole world, and `F`, `H` and `T` open Yours at that part. New: `Q` opens and closes Yours. The box with the colours of the nations opens from a button on the map and with `V`, which will later go through the kinds of map.

**The convoy sample** has no place in a world. It keeps its drawing between the columns, under the same bar. That drawing still changes its size when a page opens.

## Choices

- **What a panel covers is known to the names.** A name or a sign under a panel is not counted as seen, and what is opened comes into the free part. So the map does not have to shrink.
- **The names are placed again when a panel opens or closes.** The land is drawn again with them, but its shapes are made only once.
- **A place has one longitude and is drawn at each turn in sight.** At the whole-world scale the window can show at most one turn, so nothing is seen twice.
- **A world may lack the ports of a scenario.** A line on the map names the missing ports, as today. Later the first page should say so if none has a place, and offer no start. That is not built.
- **A page and the list of colours take turns.** Both together would leave 222 points of the map.
- **Pictures on the rail are drawn by the program,** simple shapes with their word below. No icon of another game or set is used.

## How it will be proven

| | Criterion | Check |
| --- | --- | --- |
| A1 | A panel never resizes or moves the map | Window check: size and view before and after each list and page |
| A2 | The world fills the window at any size, and turns without end | Unit test of places in views at each longitude. Looked at in a window |
| A3 | No name or sign that counts as seen lies under a panel, a tool or another one | The unit test of names in 200 views, now with panels |
| A4 | What is opened comes into the free part, which is at least 500 wide | Unit test and window check |
| A5 | The bar says what the game says, and asks once for each midnight | Unit test with counted questions |
| A6 | Everything can be done with the mouse alone and with keys alone | The window check, played twice |
| A7 | The clock keeps up | The time of a picture with 100 ports, printed by the window check. A figure at 2560 by 1440 on mains belongs in the pull request |
| B1 | No text or sign on the map exceeds the table of the design | Window check in all three steps |
| B2 | Text stands out from what is under it by 4.5 to 1, signs by 3 to 1 | Computed from the colours in a unit test |
| B3 | Neighbours share one border line, and no line runs over water | Unit test |
| B4 | One style for every panel | Window check |

## Not here

Supply and its map, alerts, the new page of a station, orders in a scenario, sea zones as a kind of map, a scale in the menu. They follow in this order: the supply view and alerts, cargo on a station's page, another nation inside the window, the order sheet, moving a fleet.
