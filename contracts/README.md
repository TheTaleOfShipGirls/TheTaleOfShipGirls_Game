# Scenario v1

One UTF-8 JSON object per file. See [the fixture](../samples/harbor.json). All fields are required, names are case sensitive and unknown properties fail. Repeated property names fail. This initial contract covers topology and escort placement only.

| Field | Type and meaning |
| --- | --- |
| schemaVersion | Integer 1 |
| stations | At least two unique string IDs |
| routes | One or more directed edges with distinct existing station IDs `from` and `to`, and positive integer `distanceNm` in nautical miles. Each ordered pair occurs once. |
| escorts | One or more entries with unique string `id`, existing `station` and positive integer `speedKnots` in knots |

Numbers fit signed 32-bit integers. IDs are nonblank, have no leading or trailing whitespace, and compare ordinally within each collection. A file with another schema version reports `VERSION` even if it has unfamiliar fields. Disconnected stations are permitted. Exit 0 reports counts. Exit 1 reports a validation code and exit 2 indicates usage or unreadable input. The [test cases](../tests/check.py) specify the diagnostics. Increment the schema version for incompatible changes. Keep prior fixtures for migration tests.

# Scenario v2

The identifier form, the name table, whole knots and the fuel unit are confirmed by a producer of scenario data. Fuel stocks, ownership, characters, posts and leaders are authored in the scenario. Factions have no rule yet and can still change under the same version number. See [the sample](../samples/convoy.json) and the [decision](../docs/adr/0004-scenario-v2.md). v1 files keep their results, without fuel or offices.

JSON rules and number ranges are those of v1. Every field is required except `escort` or `station` of a character, entries in `names`, and `fixture`. `leader` and `holder` are required but can be null. For `escort` and `station` of a character, null means the same as leaving the field out. A file needs at least two stations and one route, escort, government and fleet.

| Collection | Fields | Rules |
| --- | --- | --- |
| `names` | identifier → display name | Every entry belongs to an identifier in the file. An identifier without an entry is shown by its identifier. Two entries may share a name. Names are not blank, have no outer spaces or control characters, and never affect a result |
| `governments` | `id`, `leader` | The leader is a character of that government, or null |
| `factions` | `id`, `government` | |
| `stations` | `id`, `government`, `fuel`, `fuelReserve` | Whole tonnes, 0 ≤ `fuelReserve` ≤ `fuel`. A neutral port belongs to a government that takes no side |
| `routes` | `from`, `to`, `distanceNm` | As in v1 |
| `fleets` | `id`, `government` | |
| `escorts` | `id`, `fleet`, `station`, `speedKnots`, `burnMilliPerNm` | `speedKnots` is the one speed the ship sails at, and `burnMilliPerNm` is her fuel use at that speed, in thousandths of a tonne per nautical mile. Both are above 0. The government follows from the fleet, and it owns the station too |
| `characters` | `id`, `government`, `factions`, and either `escort` or `station` | With `escort` she is that ship, and her location is the ship's. A ship is at most one character, of its own government. Without `escort` she must be the leader of her government: no rule gives anyone else without a ship a meaning yet. Factions are of the same government |
| `posts` | `id`, `kind`, `of`, `holder` | Exactly one post per station (`station`) and per fleet (`fleet`). The holder is a character of the same government who is a ship, or null. An officer holds at most one post |

Identifiers are permanent, unique across the whole file and 1 to 64 characters of `a-z`, `0-9` and `-`. A prefix has no meaning.

`fixture` holds scripted test data. **Published files never contain it.** The reader reports `FIXTURE` if a well-formed file has the field at all, even as null, unless the host allows it, for example `Headless --fixture <scenario.json>`. `--fixture` also comes first for `replay` and `resume`. Minutes count from the campaign start, and every number is above 0.

| Collection | Fields | Rules |
| --- | --- | --- |
| `convoys` | `id`, `fleet`, `from`, `to`, `escorts` | A direct route between stations of one government. Different escorts of that fleet, all at `from` |
| `promises` | `id`, `convoy`, `by`, `to`, `escorts`, `deadline` | One post promises another a number of escorts by a minute. Both belong to the government of the convoy. It can promise more than the convoy has |
| `meetings` | `id`, `station`, `start`, `by`, `to` | The leader of the government that owns the station promised an officer of that government to meet her there. A leader without a ship must already be there |
| `disruptions` | `id`, `convoy`, `delay` | Minutes. Does nothing until a script activates it |

Exit 1 reports one code: `INVALID_JSON` (malformed, or a field that is missing, unknown, repeated, of the wrong type or out of range), `VERSION`, `FIXTURE`, `INCOMPLETE`, `ID`, `NAME`, `ROUTE`, `DISTANCE`, `LOCATION`, `SPEED`, `GOVERNMENT`, `LEADER`, `FUEL`, `FLEET`, `BURN`, `FOREIGN` (a ship that starts in a station of another government), `PRESENCE` (not exactly one known location), `SHIP` (bound twice or to another government), `SHIPLESS` (neither a ship nor the leader), `FACTION`, `POST`, `HOLDER`, `CONVOY`, `PROMISE`, `MEETING` or `DISRUPTION`.

# Replay script

A developer format for tests and comparisons, not for published data. It has no version and can change with the rules. See a sample for [v1](../samples/voyage.json) and [v2](../samples/convoy-interrupted.json).

| Field | Type and meaning |
| --- | --- |
| seed | Unsigned 64-bit integer |
| orders | In time order. Each has `atMinute` and one of the forms below. It takes effect in the minute after `atMinute` |
| untilMinute | Minute to stop at, later than the last `atMinute` |

| Form | Fields | Office in a v2 world |
| --- | --- | --- |
| Dispatch one ship | `issuer`, `escort`, `destination` | The post of her fleet |
| Sail a convoy | `issuer`, `convoy`, `escorts`: exactly the ships that go | The post of its fleet |
| Keep fuel back | `issuer`, `station`, `fuelReserve`: whole tonnes | The post of that station |
| Rank a fleet | `issuer`, `fleet`, `priority`: any integer, higher first, 0 at the start | The leader |
| Appoint an officer | `issuer`, `officer`, `post` | The leader |
| Answer a letter | `issuer`, `letter`, `answer`: `explain` or `promise` | None. The issuer is the character it is addressed to |
| Start a disruption | `disruption` | None. Each works once |

- In a v1 world the issuer is any name, and only a ship can be dispatched. In a v2 world it is a post, or `leader:` and a government, for example `leader:gov-a`, or a character for her own letters.
- The letter about the meeting `me-1` is `letter:me-1`.
- Orders can have `instructedBy`, the office of the leader who told a post to give it, for example `leader:gov-a`, and `decidedBy`: `player` or `ai`. In place of `instructedBy`, `askedLeader` names the leader's office that was asked and did not answer in time. The order is then the declared default and counts as that leader's choice. Leave it out if nobody asked the leader. No result depends on `decidedBy`.
- Orders of one minute act in the sequence of [ADR-0005](../docs/adr/0005-offices-and-voyages.md), and in v1 in the sequence of the file.

Exit 1 reports `INVALID_REPLAY` for a malformed file and `REPLAY_TIME` for times that are out of order or leave an order no time to act. `ORDER_ISSUER` means a blank issuer, or in v2 one that is no office or character. Other codes that stop a replay are `ORDER_COMMAND` (not available in v1), `ORDER_INSTRUCTION` (`instructedBy` or `askedLeader` for something other than a post, for another government's leader, or both at once), `ORDER_TEXT`, `UNKNOWN_DISRUPTION` and `DISRUPTION_USED`. An order that cannot be carried out is logged with its reason, for example `NO_ROUTE`, and the replay continues.

Reasons in v2: `NOT_AUTHORIZED`, `UNKNOWN_CONVOY`, `CONVOY_SAILED`, `CONVOY_ESCORTS` (none, repeated, or of another fleet), `ESCORT_ELSEWHERE`, `SHIP_COMMITTED` (another order of that minute took her), `FUEL_RESERVE`, `FOREIGN_DESTINATION` (a station of another government, which she could not leave), `UNKNOWN_FLEET`, `ORDER_AMOUNT`, `OFFICE_VACANT`, `UNKNOWN_OFFICER`, `UNKNOWN_POST`, `NOT_AN_OFFICER`, `ALREADY_APPOINTED`, `UNKNOWN_LETTER` (not written, or to someone else), `ALREADY_ANSWERED` and `EXPIRED`, besides those of v1.

# World file v1

The map of a world: one UTF-8 JSON object. See [the sample](../samples/world.json), an invented world. All fields are required, and unknown or repeated ones fail. The game opens the sample, or another file named by `--world <full path>` or, without that option, by the variable `MARITIME_WORLD`. `Headless world <file>` checks a file and prints its counts.

A point is `[latitude, longitude]` in degrees with at most three decimals, north and east positive. An outline may run past 180° so that it does not jump at the date line, up to ±540°. No edge of an outline spans more than 180° from west to east, because nobody could tell which way round it goes: a belt round the world needs a point in between.

| Field | Meaning |
| --- | --- |
| `schemaVersion` | 1 |
| `view` | `north` and `south`: the edges of the map in whole degrees, at most 85. `west`: the meridian at the left edge when it opens |
| `land` | Layers painted in order, each with `kind` (`land` or `sea`) and `outline`. The last one over a point says what is there. An outline that crosses itself is drawn in parts |
| `zones` | `id`, `name`, `anchor` (the middle of its name) and `outline`. An outline may lie over land: the zone is the water in it. Where two overlap, the first counts |
| `nations` | `id`, `name` |
| `stations` | `id`, `name`, `position`, `zone` (as written: whether the station lies in it is not checked), and `nation`: who holds it when the campaign starts |
| `routes` | `from`, `to` and `waypoints` between them, which can be empty. One entry serves both directions. A leg goes the short way round the Earth |

- An `id` occurs once in its list. Identifiers and names are not blank and have no outer spaces or control characters.
- The map is for looking at. It gives no distance to a rule, and a scenario still has its own stations and routes. The convoy of a run is shown if the world has stations with the same `id` as its two ports.
- Drawn in the Miller projection. Land shows as flat shapes, and east and west join.

A refusal starts with a code and says what is wrong, for example `WORLD_NATION Station 'st-a1' is held by the unknown nation 'gov-x'.` The codes are `WORLD_JSON`, `WORLD_VERSION`, `WORLD_VIEW`, `WORLD_LAND`, `WORLD_ZONE`, `WORLD_NATION`, `WORLD_STATION`, `WORLD_ROUTE`, and in the window also `WORLD_MISSING` and `WORLD_PATH`. The window never opens the sample in place of a file it was asked for.

# Reports

`Headless replay <scenario> <script> --reports <observer>` prints what one post, leader's office or character was told, for checks. The game reads the same facts from `Campaign.Reports`. [ADR-0006](../docs/adr/0006-people-and-promises.md) states who learns what.

`--state` in place of `--reports <observer>` prints the state as JSON: places, fuel, departures, arrivals, delays, commitments, promises, letters, trust, the journal, orders with their decider, and all reports. It includes hidden facts and is only for checks.

# Comparison results

`tools/compare.sh <new or empty folder>` plays 32 runs of the convoy sample, writes `runs.json` and checks it. Every run stops at each day boundary to be compared, so no step is longer than a day. It prints one line for each run and ends with `COMPARE_OK 32`. Exit 1 means a run failed, exit 2 that the runs could not be played or written.

A run is named by branch (`A` on time, `B` kept at home, `C` interrupted, `D` the fleet's default after the leader did not answer), decider (`P` player, `I` AI), step (`N` 7 minutes, `F` one day) and save (`C` continuous, `R` reloaded), for example `C-I-F-R`.

| Field | Meaning |
| --- | --- |
| `formatVersion` | 1 |
| `scenario`, `save`, `scripts` | File name and SHA-256 of each input |
| `runs` | `name`, `branch`, `decider`, `stepMinutes`, `stops` and `longestStep` (counted while it ran), `reloadMinute` and `reloadSha256` (of the save read back, null if continuous), `error` (null if the run finished), `days` and `observed`. The saves are in the folder `saves` |
| `days` | For each day boundary, and the end: `minute`, `checksum` of the full state, `effects` (the same without who decided) and `places` of all ships. `from>to` is a ship at sea |
| `observed` | The state at the end, as `--state` prints it. An item that happened twice is listed twice |
| `differences` | For two runs that should be equal: the first differing `day` and `minute`, the `path` in the saved state and both values. If they differ only in the longer steps, `inSmallSteps` is false and `minute` is that `day` |
