# ADR-0001 — Immutable campaign state and deterministic rules

## Status
Accepted, 2026-12-22.

## Context
An order can touch several modules and must apply completely or not at all. Views and saves need a consistent snapshot. A replay must give the same result on Linux x64 and macOS arm64, and on different .NET runtimes.

## Decision
- Campaign state is one immutable root with a slice per module. A handler builds the new root and swaps it once.
- Slice properties use `private init`, so the compiler rejects changes from outside the owning type.
- State holds no floating-point numbers. Units are explicit and rounding is stated.
- Collections that affect results iterate in ordinal key order.
- Simulation does no I/O and never reads a wall clock, culture or environment. A banned-symbol analyzer fails the build on the known entry points. The list cannot be exhaustive, so reviews still look for others.
- Random numbers come from our own generator with one numbered stream per purpose. The built-in seeded generator is not guaranteed stable across .NET versions.

## Alternatives
- Mutable state with undo logic: cheaper per change, but every multi-module order needs hand-written rollback.
- One assembly per module: stronger isolation, but more build overhead than the current size justifies.

## Consequences
Atomic orders, cheap snapshots and simple saves. The cost is extra short-lived allocation. In a micro-test one change took about 0.3 µs with 100 ships and 0.5 µs with 20,000. A module can switch to an internal mutable structure if campaign profiling requires it.
