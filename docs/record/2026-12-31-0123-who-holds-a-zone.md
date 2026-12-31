# Who holds a sea zone

The second of three pull requests for the battles of [the war](../plans/war.md). A government holds a sea zone while its warships stay there, it has an interest, and no enemy has ships or firing guns there. Nothing follows from it yet: closed ports are part C.

- New for the screens: `Campaign.Zones(office)`, with the holder that the office has last heard of, and two kinds of reports, `EnemySeen` and `ZoneHeld`.
- New in a save, optional: `holders`. Older builds refuse a save that has it. A save from before loads. If ships lie in a zone in it, nobody holds the zone until the next ship comes or leaves anywhere.
- New in a scenario: the command `stay` in an order by date, so an enemy can come on a day.
- The battles were to be two pull requests and are three. The last one has the trust that a loss costs, and what helps to decide.
- What an office last heard of a zone is kept when old days are cut. Otherwise a zone that is held for long would read as not known.
- `replay ... --state` now shows damaged ships, sunk ships, damaged guns, the battles that last and who holds each zone. The version of that output stays 2, because these fields are new. They are there, empty, without a war too.
- The review found that a fleet sent by date into the waters of its own port was not looked at: no battle began, and the save of that game could not be loaded. It also found that a fleet that lost a zone read for ever that it was held. Both are repaired and tested.
