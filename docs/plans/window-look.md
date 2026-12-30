# The look of the window

Part B of [the window's frame](window-frame.md). Part A put the map under everything. This part changes how it looks: a light sea chart, small signs, few names, and one style for every panel. No fact is added that the leader was not told, and no rule changes.

## The map

**Three steps,** counted from the scale at which the whole world fills the window: World below 1.6 times that, Region to 4.5 times, Close above. The nearest is 13.5 times. So a large window does not begin with large signs.

| Points | World | Region | Close |
| --- | --- | --- | --- |
| Her station · one with a yard, filled | 7 · 9 | 10 · 12 | 14 · 16 |
| Another nation's station | 4 | 6 | 10 |
| Her names | 11: yards, where she is, what is open | 12: all with room | 13 |
| Other names | None | 11: who trades with her | 12 |
| A nation's name, by the width of its land | 11 to 18 | to 25 | to 26 |
| Cargo at sea | A dot, 3 | A hull, 9 by 4 | 13 by 5.5 |

A press still takes the nearest sign within 16 points, and every sign keeps its button for the keys, with its whole name.

**Colours.** Pale sea with a darker band along the coast, thin lines for the degrees, land in the colour of its nation at half strength. Magenta is hers and what is open. No nation gets it. The names have a pale edge, so they can be read on any land.

**Borders** are one thin line, cut through the middle of each step between the cells of the world file, so no stairs are seen. The rule stands once in `WorldHolders`, where a press asks for the holder, and is repeated in the shader that paints the land. A check in a window compares the two.

**Home waters** fade out, because nobody has drawn a line in the open sea. A press still says whose they are.

**Routes.** From afar only those that her standing shipments use, or all if she has none. Nearer all of them. The routes of the open station are magenta.

## Panels

One paper, one thin edge, one soft shadow. The bar and the rail are one dark colour. Text is 14, second lines 12, headings and the clock 16, a panel's title 20, the rail 11. Rows and buttons stay 32 high.

## Two things that a real scenario showed

- The bar counts each good of a shipment, the reports count ships, so the same day read "34 sailed" and "23 cargoes sailed". The two get words that tell them apart.
- At the fastest speed a picture took 32 to 34 ms with 96 stations. With this change it took 13 to 33 ms on the same computer, by how much else ran there. So nothing is proven to be faster. Building the window again takes 4 to 11 ms of it, a step of the clock 2 to 3. It has to be measured once on a quiet computer.

## Found while building

- A leader without a yard would read almost no names from afar, so she reads those of all her ports.
- The colours of some lands were too dark for the magenta signs. They are made lighter until 3.1 to 1 is reached.
- Her nation's name comes before those of her ports, except the port where she is and the one that is open. Else the ports fill the land. If it finds no room in the middle of the land, it moves up to two lines away and then takes smaller letters. The names of other nations move one line and are left out then.
- To paint the home waters, each degree of the sea is asked for its zone when a world is loaded. A review found that this doubled the time to load a large world, so a zone is skipped now when the place lies outside its box.
- The focus stays amber on the dark bar, because magenta does not stand out there.

## How it will be proven

| | Criterion | Check |
| --- | --- | --- |
| B1 | No sign or name on the map exceeds the table | Unit test over many views, in all three steps |
| B2 | Text stands out by 4.5 to 1. Signs, and names of nations from 20 points, by 3 to 1 | Computed from the colours in the window check |
| B3 | Neighbours share one border line, and it has no stairs | Unit test of the rule. Pixels compared with it in a window |
| B4 | One style for every panel | Window check |
| B5 | The signs of her stations are told from others without colour | A thick ring or a filled disc against a thin one. Looked at |

## Not here

Signs of trouble, alerts, the maps of supply and sea zones, fleets as hulls, ships in port as a number on the map, a scale in the menu.
