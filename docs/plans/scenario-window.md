# A scenario of your own in the window

Status: built, 2026-12-28. The stores on a station's page follow [their own plan](economy-panel.md).

**Goal.** A player opens the window with a scenario file, sees its ports where the player's world has them, lets days pass, and opens a station to see its stocks change.

The window was built around one scripted convoy, and most of its pages tell that story. A scenario has no such convoy. So this is a second, plain kind of run that only looks on.

## What it has, and what not

| In it | Not in it |
| --- | --- |
| The map of the run, the world map, the clock and its speeds | The convoy, its decision and the ending |
| The lists: nations, fleets, ships, stations | Every page and button that gives an order, and letters |
| The pages of a station and of an officer | The inbox, promises and the journal |
| A line when a good runs short at a station of hers, or a shortage ends | Saves. Leaving the run ends it |

Nobody gives orders in it, so no warship sails. What moves is the economy, with the standing shipments of the file.

## How it is opened

- `--scenario` with a full path, or the variable `MARITIME_SCENARIO` for a program that is started without a command line. The same as for `--world`.
- `--government` with an identifier, or `MARITIME_GOVERNMENT`, says who is led. Without it, the first government of the file that has a leader.
- The first page then has a button for it above everything else. A file that cannot be used is refused there with its reason, and nothing takes its place.

**Refused:** a news delay above 0, because no such scenario may use the screens yet. A file without governments and leaders (version 1). An unknown government, or one without a leader. A file with scripted test data. And whatever the game itself refuses.

## How it is built

- **`Watch`** in the desk layer is the run: it starts a campaign, advances it, and hands out the same records as the convoy's desk: top bar, map, lists, panels. It reads through `LeaderFacts`, so it shows what the leader was told and nothing else.
- **`IRun`** is what both kinds of run have in common. The window draws the map, the lists and the panels from it, and asks for the convoy's desk only on the convoy's pages.
- **A map without a convoy** is possible: `MapScreen.Convoy` can be null.
- **`Stores`** writes the rows of a station's stocks, for both kinds of run. `StationPage` puts them on the page, with what does not come from a convoy.

**Different from the first plan:**

- **The map stays as it is until a day closes or news come.** With 100 ports a new one for each minute took most of a picture, although nothing on it had changed.
- **`G` opens what the line of news is about**, in both kinds of run. With 100 ports the line was gone before `Tab` had passed them all.
- **A fourth speed, only in this run:** two days a second. At the third a year takes 73 minutes. The convoy sample does not have it, because it would pass over the decision and the letters.

## How it is proven

| Criterion | Check |
| --- | --- |
| The figures on a page are those the campaign gives, on several days | Unit test with an invented scenario |
| About 100 ports and ships open and keep a usable speed | A unit test and the window check make such a scenario and print the time of a step. No limit is set for it, because the machines of the hosted checks differ |
| Every refusal has its sentence | Unit test for each |
| A year passes in about three minutes, and Pause holds at once | The window check plays three days at the fastest speed and pauses. The whole year was measured by hand, see the pull request |
| No page gives an order or names a convoy | Unit test over all pages and links of all governments |
| It works with the mouse and with keys alone, and every text fits | The window check |
| The convoy sample is as before | Its own checks |

## Later

Orders in such a run, a save, an inbox, cargo on its way, and a scenario with a news delay.
