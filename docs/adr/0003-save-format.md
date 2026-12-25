# ADR-0003 — Save format and recovery

## Status
Accepted, 2026-12-22.

## Context
A save must resume exactly, on another platform too. Files can be truncated, edited, or belong to another scenario or version. A failed write must never cost the player an existing save.

## Decision
- A save is one JSON object with `format`, `rules`, `checksum` and `state`. The checksum covers the exact bytes of `state`, which hold the scenario fingerprint, clock, seed, stream positions, pending events, last orders, waiting orders, escort locations and log. v2 worlds add convoys, fuel, fleet priorities and used disruptions ([ADR-0005](0005-offices-and-voyages.md)), and posts, commitments, letters, judged promises, trust and events ([ADR-0006](0006-people-and-promises.md)). Since format 2 an event no longer says who knew of it: each reader has a list of what she knows, and the last sailing of each ship and convoy is kept, so that no rule searches the record for it.
- Text outside ASCII is always written as escapes, with an encoder named in the code. The bytes must not follow a library default.
- Loading checks in this order and stops at the first failure.

| Code | Meaning |
| --- | --- |
| `SAVE_MISSING` | No save in that slot |
| `SAVE_UNREADABLE` | Not a save file |
| `SAVE_FORMAT` | Written in another file format |
| `SAVE_RULES` | Written under other simulation rules |
| `SAVE_CORRUPT` | The state does not match its checksum |
| `SAVE_SCENARIO` | Belongs to another scenario |
| `SAVE_INVALID` | Contents contradict each other or the scenario |

- After restoring, the state is encoded again and must equal the original bytes.
- Loading never changes the file and never falls back to other content.
- Writing goes to a temporary file, which is flushed, read back and compared before it replaces the slot. Only then does a flushed copy of the replaced save become the previous one, so a write that stops at any step leaves a good save.
- Simulation encodes and decodes bytes. An adapter stores them behind a port, so rules stay free of file access.
- Until a release promises compatibility, a format or rules change raises its number and older saves are refused. After that, each change needs a migration and a stored example.

## Alternatives
- Binary format: smaller and faster, but hard to inspect. Revisit with measurements.
- Saving orders only and replaying them: small, but load time grows with campaign length and any rules change breaks it.

## Consequences
The checksum detects damage. It is not protection against deliberate editing. A save contains scenario identifiers, so treat saves of private scenarios as private.
