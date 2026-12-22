# Scenario v1

One UTF-8 JSON object per file. See [the fixture](../samples/harbor.json). All fields are required, names are case sensitive and unknown properties fail. Repeated property names fail. This initial contract covers topology and escort placement only.

| Field | Type and meaning |
| --- | --- |
| schemaVersion | Integer 1 |
| stations | At least two unique string IDs |
| routes | One or more directed edges with distinct existing station IDs `from` and `to`, and positive integer `distanceNm` in nautical miles. Each ordered pair occurs once. |
| escorts | One or more entries with unique string `id`, existing `station` and positive integer `speedKnots` in knots |

Numbers fit signed 32-bit integers. IDs are nonblank, have no leading or trailing whitespace, and compare ordinally within each collection. A file with another schema version reports `VERSION` even if it has unfamiliar fields. Disconnected stations are permitted. Exit 0 reports counts. Exit 1 reports a validation code and exit 2 indicates usage or unreadable input. The [test cases](../tests/check.py) specify the diagnostics. Increment the schema version for incompatible changes. Keep prior fixtures for migration tests.

# Replay script

A developer format for tests and comparisons, not for published data. It has no version and can change with the rules. See [the sample](../samples/voyage.json).

| Field | Type and meaning |
| --- | --- |
| seed | Unsigned 64-bit integer |
| orders | In time order. Each has `atMinute`, `issuer`, `escort` and `destination`. An order takes effect in the minute after `atMinute` |
| untilMinute | Minute to stop at, later than the last `atMinute` |

Exit 1 reports `INVALID_REPLAY` for a malformed file and `REPLAY_TIME` for times that are out of order or leave an order no time to act. `ORDER_ISSUER` means a blank issuer. An order that cannot be carried out is logged with its reason, for example `NO_ROUTE`, and the replay continues.
