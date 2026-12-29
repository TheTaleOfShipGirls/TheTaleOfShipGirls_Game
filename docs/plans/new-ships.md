# A finished hull becomes a ship

Status: built, 2026-12-29. Part C of the [orders for a station](yard-orders.md), which has the choices behind it. The reasons are in [ADR-0014](../adr/0014-ships-that-a-yard-builds.md).

**Goal.** A hull that a yard has finished lies in its port as a ship of the fleet that was named, and sails by that fleet's order. She has no character yet.

## Worked examples

With `samples/supply.json`, whose figures are invented, and a class of escorts that says 12 knots and 50 thousandths of a tonne a mile. The tests add these two, because the sample with other values would refuse its older saves. News take 360 minutes. An escort takes 9 days.

| Example | Input | Result |
| --- | --- | --- |
| N1 She joins | Laid down at `st-a1` on day 1 for `fl-a` | In the close of day 9, minute 12,960, she lies at `st-a1` as `ship:st-a1:9`. An order of the fleet can sail her in that same minute |
| N2 Who knows | The leader is at the other end | The station's office reads of her at once. The leader's list of ships has her from minute 13,320, with the news, and so has the office of her fleet if its holder is elsewhere |
| N3 She sails | To `st-a2`, 240 miles | 12 t, 1,200 minutes. Reports name the ship and no person |
| N4 No post | She is alone in a port whose post is vacant | She cannot be appointed: `UNKNOWN_OFFICER`, as she is nobody yet. The post stays vacant |
| N5 In a convoy | She is one of its escorts | She counts for a promise like any other ship. Nobody's trust or meeting hangs on her |
| N6 A class without a speed | An older file | The hull is reported as finished, as in part A, and there is no ship |
| N7 A reload | Saved on days 5, 9 and 12 | The same ship, the same place, the same end |

## Choices

- **Her identifier says where and when she was finished:** `ship:`, the station and the day. A yard finishes one hull at a time and a hull takes a day at least, so it is unique. The plan before this one had a running number for each class. Its gaps would have told of hulls that nobody has reported, as with cargo. No scenario can hold such an identifier, because a colon is not allowed there.
- **`HullClass` gets `speedKnots` and `burnMilliPerNm`,** both or neither, from 1 to 1,000,000 like every amount of the economy. (The plan said the ranges of a ship.) One of the two alone is refused with `ECONOMY_HULL`.
- **The Fleet module owns the ships.** It holds those of the scenario and those that were built: `Built(Id, Hull, Fleet, Station, Day)`. Every rule asks it for a ship's fleet, speed and fuel, as today. The scenario stays what it was at the start.
- **The hosts get a list.** `Campaign.Ships(office)` gives `ShipReading(Id, Fleet, SpeedKnots, BurnMilliPerNm, Hull, BuiltAt, Day)`, for ships of that government. The last three are empty for a ship of the scenario. A ship is on it for whoever was told that she is finished. Today the screens take this list from the scenario, and they have to take it from here.
- **She has no name yet.** A screen can write her class and her yard, for example "Escort of Amber Quay, day 9". The name comes with her character.
- **The report of the finished hull names her,** so that a page can link from it.
- **An older saved hull keeps its rule.** What a class says of speed belongs to the scenario, which a save holds. So nobody's class changes under a running campaign.

## Rules that read a ship's character, and what they do without one

The samples already hold a few ships without a character, so most of these lines are built and have been played. What is new is that ships can be added.

| Rule | Without a character |
| --- | --- |
| Who hears of a sailing, a delay, a landing | Nobody aboard. The offices hear as before |
| Meetings, letters, trust | Skipped. They begin with a character and look for her ship, never the other way |
| Holder and presence for a post | She cannot hold one |
| Lines of a report, links of a page | The ship's own line instead of a person's. This part belongs to the screens |
| The check of a saved game | Takes the ships from the Fleet module |
| Forecast and the check of an order | A ship whose completion is still news is left out, and an order to her is checked as for an unknown one |

## The save

A list `builtShips` that may be absent. Loading checks each entry: a yard that exists, a class with a speed, a fleet of the same government, a day that has closed, no two alike. Saves without the list still load.

## Tests

- N1 to N7, and each fault of a save.
- Random campaigns with hulls laid down and new ships sent about: reloaded, cut and played in other steps they end the same.
- Two plays that differ in one unheard ship give the leader the same list, pages and forecasts.
- Every question a host can ask, in a campaign where every second ship has no character.
- With 96 stations: a year in which every yard builds.

## Not here

Names, characters and awakening. More than one hull at a yard. Repair and scrapping. A limit on ships in a port or a fleet.

## What changed while it was built

- **The office of her fleet is told as well.** It is the one that may order her.
- **In the last minute of a day** an order can already count on a ship that is due at the close, also for a leader who is elsewhere: she expects it. From the close on she waits for the news.
- **Whoever sails with her, or reads that her convoy has sailed, knows her** before the news of the yard come.
- **The review found two errors that stopped the program:** the page for sending a new ship, and the check of an order by an office that had not heard of a ship at sea whose sailing was no longer news to anyone. It also found that the check for a vacant post told of an unheard ship. All three are fixed and tested.
- **A known limit:** a person who saw her in port and leaves again before the news come does not have her on the list until then.
