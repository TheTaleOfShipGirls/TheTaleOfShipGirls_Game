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

The identifier form, the name table, whole knots and the fuel unit are confirmed by a producer of scenario data. Fuel stocks, ownership, characters, posts and leaders are authored in the scenario. Those fields can still change under the same version number until a rule uses them. See [the sample](../samples/convoy.json) and the [decision](../docs/adr/0004-scenario-v2.md). v1 files keep their rules and results. A campaign refuses to start from v2 with `RULES` until rules for fuel and offices exist.

JSON rules and number ranges are those of v1. Every field is required except `escort` or `station` of a character, entries in `names`, and `fixture`. `leader` and `holder` are required but can be null. For `escort` and `station` of a character, null means the same as leaving the field out. A file needs at least two stations and one route, escort, government and fleet.

| Collection | Fields | Rules |
| --- | --- | --- |
| `names` | identifier → display name | Every entry belongs to an identifier in the file. An identifier without an entry is shown by its identifier. Two entries may share a name. Names are not blank, have no outer spaces or control characters, and never affect a result |
| `governments` | `id`, `leader` | The leader is a character of that government, or null |
| `factions` | `id`, `government` | |
| `stations` | `id`, `government`, `fuel`, `fuelReserve` | Whole tonnes, 0 ≤ `fuelReserve` ≤ `fuel`. A neutral port belongs to a government that takes no side |
| `routes` | `from`, `to`, `distanceNm` | As in v1 |
| `fleets` | `id`, `government` | |
| `escorts` | `id`, `fleet`, `station`, `speedKnots`, `burnMilliPerNm` | `speedKnots` is the one speed the ship sails at, and `burnMilliPerNm` is her fuel use at that speed, in thousandths of a tonne per nautical mile. Both are above 0. The government follows from the fleet |
| `characters` | `id`, `government`, `factions`, and either `escort` or `station` | With `escort` she is that ship, and her location is the ship's. A ship is at most one character, of its own government. Factions are of the same government |
| `posts` | `id`, `kind`, `of`, `holder` | Exactly one post per station (`station`) and per fleet (`fleet`). The holder is a character of the same government who is a ship, or null |

Identifiers are permanent, unique across the whole file and 1 to 64 characters of `a-z`, `0-9` and `-`. A prefix has no meaning.

`fixture` holds scripted test data. **Published files never contain it.** The reader reports `FIXTURE` if the field is present at all, unless the host allows it, for example `Headless --fixture <scenario.json>`. Minutes count from the campaign start, and every number is above 0.

| Collection | Fields | Rules |
| --- | --- | --- |
| `convoys` | `id`, `fleet`, `from`, `to`, `escorts` | A direct route. Different escorts of that fleet, all at `from` |
| `promises` | `id`, `convoy`, `by`, `to`, `escorts`, `deadline` | One post promises another a number of escorts by a minute. It can promise more than the convoy has |
| `meetings` | `id`, `station`, `start`, `by`, `to` | A commitment one character made to another |
| `disruptions` | `id`, `convoy`, `delay` | Minutes. Does nothing until a script activates it |

Exit 1 reports one code: `INVALID_JSON` (malformed, or a field that is missing, unknown, repeated, of the wrong type or out of range), `VERSION`, `FIXTURE`, `INCOMPLETE`, `ID`, `NAME`, `ROUTE`, `DISTANCE`, `LOCATION`, `SPEED`, `GOVERNMENT`, `LEADER`, `FUEL`, `FLEET`, `BURN`, `PRESENCE` (not exactly one known location), `SHIP` (bound twice or to another government), `FACTION`, `POST`, `HOLDER`, `CONVOY`, `PROMISE`, `MEETING` or `DISRUPTION`.

# Replay script

A developer format for tests and comparisons, not for published data. It has no version and can change with the rules. See [the sample](../samples/voyage.json).

| Field | Type and meaning |
| --- | --- |
| seed | Unsigned 64-bit integer |
| orders | In time order. Each has `atMinute`, `issuer`, `escort` and `destination`. An order takes effect in the minute after `atMinute` |
| untilMinute | Minute to stop at, later than the last `atMinute` |

Exit 1 reports `INVALID_REPLAY` for a malformed file and `REPLAY_TIME` for times that are out of order or leave an order no time to act. `ORDER_ISSUER` means a blank issuer. An order that cannot be carried out is logged with its reason, for example `NO_ROUTE`, and the replay continues.
