# Scenario v1

One UTF-8 JSON object per file. See [the fixture](../samples/harbor.json). All fields are required, names are case sensitive and unknown properties fail. Repeated property names fail. This initial contract covers topology and escort placement only.

| Field | Type and meaning |
| --- | --- |
| schemaVersion | Integer 1 |
| stations | At least two unique string IDs |
| routes | One or more directed edges with distinct existing station IDs `from` and `to`, and positive integer `distanceNm` in nautical miles. Each ordered pair occurs once. From version 2 on a voyage takes the shortest way over them and passes the stations between. In version 1 it needs a direct route |
| escorts | One or more entries with unique string `id`, existing `station` and positive integer `speedKnots` in knots |

Numbers fit signed 32-bit integers. IDs are nonblank, have no leading or trailing whitespace, line breaks or control characters, and compare ordinally within each collection. **In every world and scenario file** the two Unicode separators for lines and paragraphs (U+2028 and U+2029) count as line breaks, and half of a character pair is refused like a control character. A file with another schema version reports `VERSION` even if it has unfamiliar fields. Disconnected stations are permitted. Exit 0 reports counts. Exit 1 reports a validation code and exit 2 indicates usage or unreadable input. The [test cases](../tests/check.py) specify the diagnostics. Increment the schema version for incompatible changes. Keep prior fixtures for migration tests.

# Scenario v2

The identifier form, the name table, whole knots and the fuel unit are confirmed by a producer of scenario data. Fuel stocks, ownership, characters, posts and leaders are authored in the scenario. Factions have no rule yet and can still change under the same version number. See [the sample](../samples/convoy.json) and the [decision](../docs/adr/0004-scenario-v2.md). v1 files keep their results, without fuel or offices.

JSON rules and number ranges are those of v1. Every field is required except `escort` or `station` of a character, entries in `names`, and `fixture`. `leader` and `holder` are required but can be null. For `escort` and `station` of a character, null means the same as leaving the field out. A file needs at least two stations and one route, escort, government and fleet.

| Collection | Fields | Rules |
| --- | --- | --- |
| `names` | identifier → display name | Every entry belongs to an identifier in the file. An identifier without an entry is shown by its identifier. Two entries may share a name. Names are not blank, have no outer spaces, line breaks or control characters, and never affect a result |
| `governments` | `id`, `leader` | The leader is a character of that government, or null |
| `factions` | `id`, `government` | |
| `stations` | `id`, `government`, `fuel`, `fuelReserve` | Whole tonnes, 0 ≤ `fuelReserve` ≤ `fuel`. A file with an `economy` leaves both out. A neutral port belongs to a government that takes no side |
| `routes` | `from`, `to`, `distanceNm` | As in v1 |
| `fleets` | `id`, `government` | |
| `escorts` | `id`, `fleet`, `station`, `speedKnots`, `burnMilliPerNm` | `speedKnots` is the one speed the ship sails at, and `burnMilliPerNm` is her fuel use at that speed, in thousandths of a tonne per nautical mile. Both are above 0. The government follows from the fleet, and it owns the station too |
| `characters` | `id`, `government`, `factions`, and either `escort` or `station` | With `escort` she is that ship, and her location is the ship's. A ship is at most one character, of its own government. Without `escort` she must be the leader of her government: no rule gives anyone else without a ship a meaning yet. Factions are of the same government |
| `posts` | `id`, `kind`, `of`, `holder` | Exactly one post per station (`station`) and per fleet (`fleet`). The holder is a character of the same government who is a ship, or null. An officer holds at most one post |

Identifiers are permanent, unique across the whole file and 1 to 64 characters of `a-z`, `0-9` and `-`. Dots may join parts, as in `station.001`, but not stand at an end or beside each other. A prefix has no meaning.

**Version 3** is version 2 with these additions. The sample has it. Version 2 is still read, and refuses all of them, though not a field that is null. See the [decision](../docs/adr/0011-abilities-and-delegation.md).

| Field | Rules |
| --- | --- |
| `fitness` | Required. `fleet` has `tactics` and `logistics`, `station` has `logistics` and `administration`: how much each counts in such a post, in tenths. 0 to 10, and the two of one post add up to 10 |
| `fitness.effect` | Optional. What the commander of a station changes in the cargo that may leave in a day, and that of a fleet in the fuel its ships take. `reference`: the fitness at which nothing changes, in tenths, 10 to 200. `station` and `fleet`: thousandths for each whole point above or below, 0 to 1000. `most`: the greatest change, in thousandths, 0 to 500. `vacant` (optional): the fitness that an empty post counts with, 10 to 200, and the reference without it. See the [decision](../docs/adr/0016-what-a-commander-changes.md) |
| `abilities` of a character | `tactics`, `logistics` and `administration`, each from 1 to 20. Required with `escort`, and not allowed without |
| `historyDays` | Optional. Whole days of the record kept before today, 1 to 3650, and 30 without it. Older days are cut, and sooner if there are more than 30,000 records. See the [decision](../docs/adr/0010-how-history-stays-bounded.md) |
| `economy` | Optional. Stations make and use goods each day, see below. Without it stations have fuel only, and nothing refills it |
| `agreements` | Optional. `host` and `guest`, two governments: the warships of the guest may use all stations of the host. It works one way, and each pair stands once. Without it no government admits the warships of another. Cargo needs none. See the [decision](../docs/adr/0015-warships-in-foreign-ports.md) |
| `orders` | Optional, and only with an economy. `id`, `office` (a leader's, like `leader:gov-b`), `fromDay`, `untilDay` (optional) and `effect` with `module`, `command` and `values`, which are all texts. After each of these days closes the leader orders it, until it was carried out once. Commands: `Operations` `move-fleet` (`fleet`, `from`, `to`) and `stay` (`fleet`, `from`, `waters`, `days`: 1 to 365), `Government` `admit` (`guest`), `Economy` `send-cargo` and `set-shipment` (`from`, `to`, `good`, `amount`) and `lay-down` (`station`, `hull`, `fleet`). One that could never be carried out is refused with `ORDERS`. See [the plan](../docs/plans/dated-orders.md) |
| `wars` | Optional, and only with an economy. `sides`, two governments, and `day`, from 2. From the first minute of that day on they are at war, and it does not end. No cargo leaves one for the other, neither uses the stations of the other, and agreements between them end. Each pair stands once. Every station then needs a `zone`, every ship a `class`, every class of hull that becomes a ship a `battle`, and no leader may be aboard a ship. Enemies fight only with `battle`. See [the plan](../docs/plans/war.md) |
| `zone` of a station | The sea zone of its waters. Required with a war, optional without. Not blank, no outer spaces, line breaks or control characters. Enemies who stay in the waters of one zone meet, also at two stations |
| `class` of an escort | What the ship is in a battle: a key of `battle.classes` if there is `battle`, and else any name. As for `zone` |
| `battle` | Optional, and only with an economy. The figures of battles, see below. Without it enemies who meet do nothing to each other |
| `shipNames` of a government | Optional. The names of the ships that its yards finish, in this order, each once. Later ones have none. Like all names they never affect a result, and they may change under a saved campaign |
| `stayKnots` | Optional. 1 to 100, and 8 without it. A ship that lies in the waters of a station burns as much as if she sailed at this speed. See [the plan](../docs/plans/fleet-moves.md) |
| `newsDelay` | Required. Minutes from 0 to 1440 until an event is known to those who were not there. See the [decision](../docs/adr/0012-news-takes-time.md) |
| `picture` of a character | Optional. The name of a picture: 1 to 64 characters of `a-z`, `0-9` and `-`, without a dot. It never affects a result, and nothing checks that the picture exists |

**`economy`** makes the stocks of stations change at the end of each day. [The sample](../samples/supply.json) has one, and the [plan of the module](../docs/plans/economy.md) says how a day is counted. Everything is data: a file names its own goods and classes, and no rule knows one by name. Amounts are whole numbers from 0 to 1,000,000. A list of amounts is an object from good to number, and a good it leaves out counts as 0.

| Field | Meaning |
| --- | --- |
| `plan.goods` | The names of all goods |
| `plan.shipGood`, `plan.workGood` | What ships burn. What a station needs to work at all: if it is short of it, its works and its yard rest that day |
| `plan.classes[]` | `id`, and for each station of the class: `makes` and `uses` a day, `opening` (the stock at the start), `reserve` (kept back from departing ships at the start), `full` (it makes no more above this), `hasYard`, and `worksPerDay`, the most its works put out in a day. All are required. Optional is `shippingPerDay`, the most that may leave as cargo in a day, all goods and destinations together. Without it nothing leaves, and with it the plan needs `shipping`. Optional is also `fuelForOwnFleets`, from 0 to 1,000,000 tonnes: warships of other governments may take fuel only above this mark, and above the reserve. It binds neither the station's own fleets nor its cargo. Without it only the reserve holds |
| `plan.works` | Optional. One batch of the works: `input`, `inputAmount`, `output`, `outputAmount` |
| `plan.hulls[]` | Required, can be empty. `id`, `material`, and `terms` and `afterProject`, each with `days` and `perDay`: what a hull takes before and after its government's project. Optional are `battle`, the class of the ship in a battle, which only a hull that sails can have, and `speedKnots` and `burnMilliPerNm`, both or neither, from 1 to 1,000,000: then a finished hull is a ship of the fleet that was named, from the close of the day on which she is finished. She lies at the yard's station and her identifier is `ship:<station>:<day>`, for example `ship:st-a1:9`. The first day is 1. Orders name her by it in `escort` and `escorts`. Without a speed and a use of fuel a finished hull is only reported. Saves belong to a file with the same values |
| `plan.project` | Optional. `days`, and then `amount` of `good`. |
| `plan.awakening` | Optional. `good` and `amount` that an awakening costs. Nothing awakens yet |
| `plan.shipping` | Optional. The merchant ships that carry cargo: `speedKnots`, and `burnMilliPerNm`, thousandths of the fuel for each nautical mile. A sailing burns the fuel for the whole way when it leaves, rounded up |
| `plan.labels[]` | Optional. `good`, the `name` that is shown for it, and optionally its `unit`. Without them the identifier is shown, and `t`. They never affect a result, and they may change under a saved campaign |
| `stations[]` | `id` and `class`, once for every station of the scenario. Optional are its own `makes` and its own `opening`, which replace the class's figure for the goods they name, and its own `worksPerDay`, `shippingPerDay` and `fuelForOwnFleets` |
| `shipments[]` | Optional. The standing shipments at the start: `from`, `to`, `good`, and `amount` from 1 to 1,000,000. Every day `from` sends `to` this much, or what there is of it. The second may belong to another government. Routes lead from the first to the second, and `from` has a `shippingPerDay` above 0. The same good to the same station stands once. **For each `from` the order in the file decides who gets less when not all of it can go:** the first one listed has the first turn. The [plan](../docs/plans/cargo.md) says how a day is divided |

`battle` has these fields. Every figure is a whole number, and what they do is in [the plan of the battle](../docs/plans/battle.md).

| Field | Content |
| --- | --- |
| `rules` | `version` (1), `minutes` until the result, `aircraftFire`, `aircraftLayers[]`, `luckLeast` and `luckMost`, `lossMost` and `lossEven` |
| `latestEndMinutes` | A battle ends at the latest this long after its start, 1 to 1440 |
| `area` | `width` and `height` in metres |
| `weapons{}` | By name: `type`, `targetLayer`, `mostRange`, `reload`, `base`, `falloff`, `damage`, `penetrationNear`, `penetrationFar`, `critical` |
| `classes{}` | By name: `kind`, `class` (what the enemy sees), `layer`, `hullPoints`, `weapons{}` (the salvos of each) and optionally `aircraft` |
| `guns` | Optional. Guns ashore: `stationClasses[]` (every station of these classes has them), and `kind`, `class`, `layer`, `hullPoints`, `weapons{}` |

A ship's speed and use of fuel are her own. A block with which some ship or gun could not fight is refused with `BATTLE`, and a class that is not in it with `CLASS`.

- A station that makes a good needs a `full` above 0 for it, and works need one for what they put out.
- Names of goods and classes are not blank and have no outer spaces, line breaks or control characters. Their order in the file does not matter. Of the lists in `economy` only `shipments` has one that does.
- Day 1 closes in minute 1,440, day 2 in minute 2,880 and so on, after arrivals and losses and before orders.

`fixture` holds scripted test data. **Published files never contain it.** The reader reports `FIXTURE` if a well-formed file has the field at all, even as null, unless the host allows it, for example `Headless --fixture <scenario.json>`. `--fixture` also comes first for `replay` and `resume`. Minutes count from the campaign start, and every number is above 0.

| Collection | Fields | Rules |
| --- | --- | --- |
| `convoys` | `id`, `fleet`, `from`, `to`, `escorts` | Stations of one government with a way from the first to the second over one or more routes. Different escorts of that fleet, all at `from` |
| `promises` | `id`, `convoy`, `by`, `to`, `escorts`, `deadline` | One post promises another a number of escorts by a minute. Both belong to the government of the convoy. It can promise more than the convoy has |
| `meetings` | `id`, `station`, `start`, `by`, `to` | The leader of the government that owns the station promised an officer of that government to meet her there. A leader without a ship must already be there |
| `disruptions` | `id`, `convoy`, `delay` | Minutes. Does nothing until a script activates it |

Exit 1 reports one code: `INVALID_JSON` (malformed, or a field that is missing, unknown, repeated, of the wrong type or out of range), `VERSION`, `FIXTURE`, `INCOMPLETE`, `ID`, `NAME`, `ROUTE`, `DISTANCE`, `LOCATION`, `SPEED`, `GOVERNMENT`, `LEADER`, `FUEL`, `FLEET`, `BURN`, `FOREIGN` (a ship that starts in a station of another government), `PRESENCE` (not exactly one known location), `SHIP` (bound twice or to another government), `SHIPLESS` (neither a ship nor the leader), `FACTION`, `FITNESS`, `NEWS`, `STAY`, `AGREEMENT`, `BATTLE`, `WAR`, `LEADER_ABOARD` (with a war), `ZONE`, `CLASS`, `SHIP_NAMES`, `ABILITY`, `PICTURE`, `ECONOMY` (the field in another version), `ECONOMY_LABEL` (a label that is repeated, or has a blank name or unit), `ECONOMY_STATIONS` (a station without an entry, or an entry without a station), `SHIPMENT` (a standing shipment of an amount that is not from 1 to 1,000,000, of an unknown good, between stations that cannot send it, or listed twice), `POST`, `HOLDER`, `CONVOY`, `PROMISE`, `MEETING` or `DISRUPTION`. A fault inside `economy` also says what is wrong, for example `ECONOMY_CLASS Station 'st-a1' has the unknown class 'town'.` Its codes are `ECONOMY_MISSING`, `ECONOMY_GOOD`, `ECONOMY_CLASS`, `ECONOMY_HULL`, `ECONOMY_STATION`, `ECONOMY_WORKS` and `ECONOMY_AMOUNT`.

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
| Move a fleet | `issuer`, `fleet`, `station`, `destination`: all its ships in `station` sail together, as fast as the slowest | The post of that fleet |
| Let a fleet stay | `issuer`, `fleet`, `station`, `waters`, `days`, from 1 to 365: all its ships in `station` sail to the waters of the station `waters`, which can be the same one, stay for whole days and come back to `station` | The post of that fleet |
| Call a fleet back | `issuer`, `fleet`, `waters`: all its ships that stay there or are on their way to it. It acts before every sailing of its minute | The post of that fleet |
| Sail a convoy | `issuer`, `convoy`, `escorts`: exactly the ships that go | The post of its fleet |
| Keep fuel back | `issuer`, `station`, `fuelReserve`: whole tonnes | The post of that station |
| Keep any good back | `issuer`, `station`, `good`, `amount` | The post of that station. For what ships burn it is the same order as the one above |
| Lay down a hull | `issuer`, `station`, `hull`: its class, `fleet`: the one it will join | The post of that station |
| Send cargo | `issuer`, `station`, `destination`, `cargo`: an object from good to amount | The post of `station` |
| Set a standing shipment | `issuer`, `station`, `destination`, `good`, `amount`, up to 1,000,000: every day, and 0 ends it | The post of `station` |
| Begin the project | `issuer`, `project`: the station that receives the yield | The leader |
| Rank a fleet | `issuer`, `fleet`, `priority`: any integer, higher first, 0 at the start | The leader |
| Delegate a fleet | `issuer`, `fleet`, `delegation`: `delegated`, or `limited` as at the start | The leader |
| Admit the warships of another government | `issuer`, `guest`, `access`: `allowed` or `ended`. For all stations of the issuer's government | The leader |
| Appoint an officer | `issuer`, `officer`, `post` | The leader |
| Answer a letter | `issuer`, `letter`, `answer`: `explain` or `promise` | None. The issuer is the character it is addressed to |
| Start a disruption | `disruption` | None. Each works once |

- In a v1 world the issuer is any name, and only a ship can be dispatched. In a v2 world it is a post, or `leader:` and a government, for example `leader:gov-a`, or a character for her own letters.
- The letter about the meeting `me-1` is `letter:me-1`.
- A post that nobody holds gives no order of its own: `OFFICE_VACANT`. With `instructedBy` the leader acts for it, and the order counts as the leader's. A standing shipment needs no holder and no leader.
- Orders can have `instructedBy`, the office of the leader who told a post to give it, for example `leader:gov-a`, and `decidedBy`: `player` or `ai`. In place of `instructedBy`, `askedLeader` names the leader's office that was asked and did not answer in time. The order is then the declared default and counts as that leader's choice. Leave it out if nobody asked the leader. For a delegated fleet it has no effect: the order is the fleet's own. No result depends on `decidedBy`.
- If a port has too little fuel for all who want to leave it in one minute, the fleets of its own government go first, by their rank, and equal ones draw. Then come the fleets of others, which draw.
- Orders of one minute act in the sequence of [ADR-0005](../docs/adr/0005-offices-and-voyages.md), and in v1 in the sequence of the file.

Exit 1 reports `INVALID_REPLAY` for a malformed file and `REPLAY_TIME` for times that are out of order or leave an order no time to act. `ORDER_ISSUER` means a blank issuer, or in v2 one that is no office or character. Other codes that stop a replay are `ORDER_COMMAND` (not available in v1), `ORDER_INSTRUCTION` (`instructedBy` or `askedLeader` for something other than a post, for another government's leader, or both at once), `ORDER_TEXT`, `UNKNOWN_DISRUPTION` and `DISRUPTION_USED`. An order that cannot be carried out is logged with its reason, for example `NO_ROUTE`, and the replay continues.

Reasons in v2: `NOT_AUTHORIZED`, `UNKNOWN_CONVOY`, `CONVOY_SAILED`, `CONVOY_ESCORTS` (none, repeated, or of another fleet), `ESCORT_ELSEWHERE`, `SHIP_COMMITTED` (another order of that minute took her), `FUEL_RESERVE`, `FOREIGN_DESTINATION` (for a ship: a station of a government that does not admit her when she sails. She may always sail home, and cargo may go anywhere but to an enemy in a war. A stay ends in the port where it began, so it asks for that one), `UNKNOWN_FLEET`, `ORDER_AMOUNT`, `OFFICE_VACANT`, `UNKNOWN_OFFICER`, `UNKNOWN_POST`, `NOT_AN_OFFICER`, `ALREADY_APPOINTED`, `UNKNOWN_LETTER` (not written, or to someone else), `ALREADY_ANSWERED` and `EXPIRED`, `NO_SHIPS` (no ship of the fleet lies in that station), `NOT_STAYING` (none of the fleet stays in those waters or is on her way there), `IN_BATTLE` (a battle holds the ships that are called back), `UNKNOWN_GOVERNMENT`, `OWN_GOVERNMENT`, `AT_WAR` (an enemy cannot be admitted), `NO_STATION` (the ship lies in a port that became an enemy's, and no way leads home. Any other leaves at once), besides those of v1: `UNKNOWN_ESCORT`, `UNKNOWN_STATION`, `ESCORT_UNDER_WAY`, `ALREADY_THERE` and `NO_ROUTE`. Orders for a station add `UNKNOWN_GOOD`, `UNKNOWN_HULL_CLASS`, `NO_YARD`, `YARD_BUSY`, `FOREIGN_FLEET`, `NO_PROJECT` and `PROJECT_TAKEN`. Cargo adds `NO_SHIPPING` (nothing may leave that station), `SHIPPING_CAPACITY` (more than may still leave that day), `SHIPPING_BUSY` (cargo has left for that station that day) and `CARGO_RESERVE`. It asks for them in this order: `NO_SHIPPING`, `ALREADY_THERE`, `NO_ROUTE`, `FOREIGN_DESTINATION`, `UNKNOWN_GOOD`, `ORDER_AMOUNT`, `SHIPPING_CAPACITY`, `SHIPPING_BUSY`, `FUEL_RESERVE`, `CARGO_RESERVE`. A standing shipment is refused with the first six of them only, and one to an enemy can still be ended, because what there is and what can leave is asked at each sailing. The state output does not show cargo at sea, standing shipments or agreements yet.

# World file v1

The map of a world: one UTF-8 JSON object. See [the sample](../samples/world.json), an invented world. All fields except `holdings` are required, and unknown or repeated ones fail. The game opens the sample, or another file named by `--world <full path>` or, without that option, by the variable `MARITIME_WORLD`. Without either, it opens the [player's own world](../docs/play.md#look-at-the-world) if there is one. `Headless world <file>` checks a file and prints its counts.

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
| `holdings` | Optional. Which station the land belongs to, in cells of one degree. At most one row for each `lat`, the southern edge of the row in whole degrees, with `runs` of `[west, east, station]` in whole degrees between -180 and 180. Rows and runs may come in any order. Runs of a row may touch but not overlap. Land across the date line needs two runs. The land follows whoever holds the station. Land without a run belongs to nobody, except that a map may give a cell with no land in its middle to the holder beside it. A game from before this field refuses a file that has it |

- An `id` occurs once in its list. Identifiers and names are not blank and have no outer spaces, line breaks or control characters.
- The map is for looking at. It gives no distance to a rule, and a scenario still has its own stations and routes. The convoy of a run is shown if the world has stations with the same `id` as its two ports.
- Drawn in the Miller projection. Land shows as flat shapes, and east and west join.

A refusal starts with a code and says what is wrong, for example `WORLD_NATION Station 'st-a1' is held by the unknown nation 'gov-x'.` The codes are `WORLD_JSON`, `WORLD_VERSION`, `WORLD_VIEW`, `WORLD_LAND`, `WORLD_ZONE`, `WORLD_NATION`, `WORLD_STATION`, `WORLD_ROUTE`, `WORLD_HOLDING`, and in the window also `WORLD_MISSING` and `WORLD_PATH`. The window never opens the sample in place of a file that the option or the variable names. In place of a player's own world that cannot be used it does, and says so on the first page.

# Reports

`Headless replay <scenario> <script> --reports <observer>` prints what one post, leader's office or character was told, for checks. The game reads the same facts from `Campaign.Reports`. [ADR-0006](../docs/adr/0006-people-and-promises.md) states who learns what, and [ADR-0012](../docs/adr/0012-news-takes-time.md) when. A line starts with when it happened. If the observer heard of it later, `told` follows. Lines are in the order of hearing.

**Who is told of a delay at sea:** everyone aboard whose ship it is, the office of her fleet, the office of her leader, and whoever holds these two offices. Nobody else: not the station she left, and not the station that waits for her. That one reads that she was late when she arrives. Before, it reads only that she has not arrived, and only if a promise to it falls due. In an office without a holder no person is told, and whoever takes the post later reads it in the office's reports, not in her own. Only a convoy can be delayed: no interruption strikes a ship that sails alone. No report names or hints at the cause.

# Going on from a save

`--via-save` keeps days that were cut as files in `history` beside the save. With `--reports <reader>` after it, the reports of those days are printed too, and a first line says from which day back something is missing. `Headless resume <scenario> <folder> <until>` loads the save that `replay ... --via-save <minute> <folder>` left and advances it. With a script it gives the orders after the save's minute and no others, because the save already holds those of its own minute. `--state` after the script prints the state in place of the log. A minute before the save or after the script's end is refused with `REPLAY_TIME`. Nothing checks that it is the script the save was made with.

# State output

`Headless replay <scenario> <script> --state` prints the state at the end of the script as one JSON object. It includes hidden facts, so it is for checks and never for a player. `observed` in the comparison results has the same form, with one addition for a run that stopped early, described there.

**The contract is every row without "can change".** `stateVersion` is 2. It is raised when such a field is renamed, removed, or gets another type or meaning, and when a listed code is renamed, removed or gets another meaning. That holds for the reasons of a refusal too, although the script format has no version. New fields and new codes can come without a new version. A reader must ignore a field it does not know, and must report a code it does not know instead of taking it for a known one. Rows marked "can change" can change at any time. A test compares this table with real output.

Minutes count from the campaign start. Fuel is in whole tonnes. Identifiers are those of the scenario. Dated lists are in time order. The sequence within one minute can depend on identifiers and is not promised, so compare the entries of one minute without it. `[]` is a list and `{}` an object with one entry for each identifier.

| Field | Type | Meaning |
| --- | --- | --- |
| `stateVersion` | number | 2 |
| `minute` | number | The minute the state was read |
| `history.from` | number or null | The first day of the record that is kept, counted from 1. `null` if nothing was cut. **The dated lists `departures`, `arrivals`, `delays`, `journal`, `orders` and `reports` hold the kept days, and of older ones only what something still refers to** |
| `history.period` | number | How many days before today the scenario keeps |
| `history.limit` | text or null | What cut the days before that: `PERIOD`, or `RECORDS` if there were too many |
| `places{}` | text | For every ship its station, or `from>to` at sea, and `from>waters>to` from the start to the end of a stay. Free names in a v1 world can contain `>` themselves |
| `fuel{}` | number | For every station what it holds, the reserve included. Empty in a v1 world |
| `stocks[].station` | text | One entry for each station and good. Empty without an economy, and then `fuel` has it all. With one, `fuel` repeats the amounts of `plan.shipGood`, whatever that good is called |
| `stocks[].good` | text | |
| `stocks[].amount` | number | What the station holds, the reserve included |
| `stocks[].reserve` | number | What it keeps back |
| `shortages[].station` | text | One entry for each shortage that is open now |
| `shortages[].code` | text | `SHORT` (it used less than it needs), `WORKS_WAITING`, `YARD_WAITING` |
| `shortages[].good` | text | What is missing |
| `shortages[].since` | number | The first day that closed with it |
| `departures[].ship` | text | One entry for each departure. Empty in a v1 world, which logs only arrivals |
| `departures[].minute` | number | |
| `departures[].fuel` | number | What this ship took for the whole voyage, with all days of a stay |
| `arrivals[].ship` | text | One entry for each arrival |
| `arrivals[].minute` | number | |
| `arrivals[].station` | text | |
| `delays[].convoy` | text | One entry for each interruption that delayed a convoy at sea |
| `delays[].minute` | number | When it began |
| `delays[].minutes` | number | How much later the convoy arrives than planned before it. If an earlier delay of hers was cut, its minutes are in the first one that is kept |
| `commitments[].id` | text | Sorted by this. A meeting of the scenario, or `offer:` and its identifier for one that a letter promised |
| `commitments[].kind` | text | `MEETING`, `VOYAGE` |
| `commitments[].by` | text | The character who gave it |
| `commitments[].to` | text | The character it was given to |
| `commitments[].due` | number | A meeting of the scenario is judged at this minute. One that a letter promised is kept as soon as it happens and missed at this minute |
| `commitments[].outcome` | text | `OPEN`, `KEPT`, `MISSED`, `LAPSED`: the one it was given to was lost with her ship before it fell due |
| `commitments[].isMakersFault` | true or false | Whether the one who gave it answers for a miss |
| `commitments[].isSettled` | true or false | Whether a miss was explained or made good |
| `promises[].id` | text | Sorted by this. The convoy promises of the scenario |
| `promises[].deadline` | number | The minute at which it is judged |
| `promises[].outcome` | text | `OPEN`, `KEPT`, `PARTLY_KEPT`, `MISSED`. Open until the deadline, even if every escort has arrived before |
| `promises[].asked` | number | Escorts promised |
| `promises[].supplied` | number | Escorts that sailed in the promised convoy and arrived with it by the deadline. A ship sent on her own does not count. 0 while the promise is open |
| `letters[].id` | text | Sorted by this. `letter:` and the identifier of the meeting |
| `letters[].from` | text | |
| `letters[].to` | text | |
| `letters[].sent` | number | |
| `letters[].replyBy` | number | Without an answer by then, `answer` becomes `NO_REPLY` |
| `letters[].answer` | text or null | `NO_REPLY`, `EXPLAIN`, `PROMISE`, `LAPSED`: the one who wrote it was lost before an answer. Null while the letter is open |
| `orders[].office` | text | One entry for each order that acted, was replaced or was refused. Who gave it. Disruptions stand in a script's orders but are not listed here |
| `orders[].number` | number | Counts the orders of this office from 1 |
| `orders[].instructedBy` | text or null | As in the script |
| `orders[].askedLeader` | text or null | As in the script. Null if the fleet was delegated when the order acted |
| `orders[].decidedBy` | text | `UNSTATED`, `PLAYER`, `AI`. As in the script |
| `orders[].minute` | number | When it acted, was replaced or was refused |
| `orders[].result` | text | `CARRIED_OUT`, `REPLACED` or the reason of a refusal from the list above |
| `orders[].order` | text | Can change. What was ordered, in words |
| `hullPoints{}` | number | For every damaged ship what she has left. A ship that is not listed is whole or sunk |
| `sunk[]` | text | The ships that were sunk. They are not in `places` any more |
| `guns{}` | number | For every station whose guns ashore are damaged what they have left, and 0 if they are silent. They are whole again when no enemy is in their zone |
| `battles[].zone` | text | One entry for each battle that lasts now |
| `battles[].since` | number | The minute it began |
| `battles[].one` | text | A government that fights |
| `battles[].other` | text | The other one |
| `zones{}` | text | For every sea zone that is held the government that holds it. A zone that nobody holds is left out |
| `trust[].from` | text | Can change, like all of `trust`: the numbers are provisional. A pair at its first value is left out |
| `trust[].to` | text | Can change |
| `trust[].value` | number | Can change. 0 to 100, 50 at the start |
| `trust[].shown` | text | Can change. `COOLER`, `WARMER` |
| `journal[].person` | text | Can change, like all of `journal`: what characters learned about themselves |
| `journal[].minute` | number | Can change |
| `journal[].kind` | text | Can change |
| `journal[].outcome` | text or null | Can change |
| `journal[].reason` | text | Can change |
| `reports{}[]` | text | Can change. The lines of `--reports` for every observer who was told anything |

# Comparison results

`tools/compare.sh <new or empty folder>` plays 32 runs of the convoy sample, writes `runs.json` and checks it. Every run stops at each day boundary to be compared, so no step is longer than a day. It prints one line for each run and ends with `COMPARE_OK 32`. Exit 1 means a run failed, exit 2 that the runs could not be played or written.

A run is named by branch (`A` on time, `B` kept at home, `C` interrupted, `D` the fleet's default after the leader did not answer), decider (`P` player, `I` AI), step (`N` 7 minutes, `F` one day) and save (`C` continuous, `R` reloaded), for example `C-I-F-R`.

| Field | Meaning |
| --- | --- |
| `formatVersion` | 1 |
| `scenario`, `save`, `scripts` | File name and SHA-256 of each input |
| `runs` | `name`, `branch`, `decider`, `stepMinutes`, `stops` and `longestStep` (counted while it ran), `reloadMinute` and `reloadSha256` (of the save read back, null if continuous), `error` (null if the run finished), `days` and `observed`. The saves are in the folder `saves` |
| `days` | For each day boundary, and the end: `minute`, `checksum` of the full state, `effects` (the same without who decided) and `places` of all ships. `from>to` is a ship at sea |
| `observed` | The state at the end, as `--state` prints it. An item that happened twice is listed twice. If the run has an `error`, orders that were handed in but had not acted yet stand last, with `minute` null and `WAITING` as their `result` |
| `differences` | For two runs that should be equal: the first differing `day` and `minute`, the `path` in the saved state and both values. If they differ only in the longer steps, `inSmallSteps` is false and `minute` is that `day` |
