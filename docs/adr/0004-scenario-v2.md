# ADR-0004 — Scenario v2 beside v1

## Status
Accepted, 2026-12-22. A producer of scenario data confirmed the identifier form, the name table, whole knots and the fuel unit. Rules for offices, fuel and convoys followed in [ADR-0005](0005-offices-and-voyages.md).

Version 3 adds to it, see [ADR-0011](0011-abilities-and-delegation.md).

## Context
Voyages that cost fuel, and orders that come from an office, need facts v1 does not have: who governs a station, which fleet a ship belongs to, who holds a post. v1 also uses one string as identifier and display name. Files and saves that use v1 must keep working.

## Decision
- v2 is a second file shape with its own version number. The reader picks the shape by `schemaVersion`. The rules, codes and counts of v1 do not change.
- Identifiers are permanent, unique across the whole file and limited to `a-z`, `0-9` and `-`, and since 2026-12-26 also a dot between two parts, because the world file has it in the identifiers of its stations. Names are a separate table and never affect a result.
- `STATION_ID` and `ESCORT_ID` remain v1 codes. In v2 the identifier rule comes first and reports `ID`.
- An officer who is a ship is stored as a person and a ship with separate identifiers, bound once. Her location is always the ship's. Whoever holds a post must be bound to a ship. A government's leader may be either.
- Scripted convoys, promises, meetings and disruptions sit in one `fixture` section. The reader refuses it unless the host asks for test data.
- Until ADR-0005 a campaign refused to start from v2 with `RULES`. Ignoring fuel silently would have given wrong results that look right.

## Alternatives
- Adding optional fields to v1: old readers would fail on them anyway, and a missing owner would have no clear meaning.
- Converting v1 files to v2: v1 lacks the facts, so the converter would invent them.
- One identifier for an officer and her ship: a hull and a person can outlive each other.

## Consequences
Two shapes to maintain. v2 can change in place until it is accepted. After that, a change raises the version.

A ship has one speed and one rate of fuel use at that speed. A source that gives a higher maximum speed must convert first. Separate maximum and cruising speeds need a later version.
