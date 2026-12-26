# ADR-0002 — Simulation time and event order

## Status
Accepted, 2026-12-22. The tie rule was amended on 2026-12-22 by [ADR-0005](0005-offices-and-voyages.md): identifiers may order only what cannot affect each other.

## Context
Movement, orders and deadlines can fall on the same instant. The result must not depend on playback speed, frame rate or how advancement is divided.

## Decision
- Time is a whole number of minutes from the campaign start. The kernel jumps between scheduled events.
- Events in one minute run in phases: completions, losses, the end of a day of the economy, commands, deadline defaults, planning, reports. Ties break by source identifier, then sequence number.
- An event may schedule only a later phase of the same minute or a later minute, so every minute ends.
- When the clock shows a minute, that minute is finished. New orders take effect in the next one, for every issuer. A view may preview them. A preview counts an arrival in that next minute and ignores orders already waiting.
- Each issuer numbers its orders from 1. A repeated number never applies twice.
- Playback speed belongs to the host and is not saved.
- Identifiers are permanent. Display names must never affect results.

## Alternatives
- Apply orders immediately while paused: feels more direct, but an order at a deadline could arrive after that deadline was already resolved.
- Seconds or finer: no benefit yet. A later change multiplies saved times and rechecks rounding.

## Consequences
Any division of time gives the same result, and a reply exactly at a deadline wins if it was given before that minute. Changing an identifier can change a tie, so identifiers must stay stable. Contested scarce resources may later need a seeded draw to avoid favouring early names.
