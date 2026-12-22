# Engineering record

A dated history of milestones, decisions and open risks. Significant decisions have an [ADR](adr/). Routine changes need no entry.

## Outstanding risks

- A packaged macOS application has not been built or tested.
- Simulation cost, memory and save growth are unmeasured beyond small synthetic runs.
- The campaign log keeps every entry, about 140 bytes each in memory. It needs summarizing before long campaigns.
- Views are not yet filtered by what an observer knows. There is one observer so far.
- Contract v1 uses one string as both identifier and display name, and whole knots only.

## 2026-12-22 · Milestone M1 started

Goal: a deterministic simulation kernel proven by one escort sailing one route, playable on the desktop and identical in the headless host. It uses scenario v1 without new fields. Delivered in four reviewable steps.

1. Guardrails: unit test project, enforced boundaries, macOS CI and reader fixes.
2. Kernel: clock, event order, orders, random streams, one voyage.
3. Saves: encode, restore, replay and recovery from damaged files.
4. Desktop: pause, speeds, dispatch, status, save and load.

Decisions: [state and determinism](adr/0001-immutable-state-and-determinism.md), [time and event order](adr/0002-time-and-event-order.md), [save format](adr/0003-save-format.md).

### Desktop

The desktop host turns real time into whole minutes and holds no rules. The check runs the sample script through the scene at two speeds and compares both with the pinned command-line checksum. A second scripted run presses the real buttons, saves, loads and compares. Neither replaces a person trying the window.

### Kernel measurements

Release build, Apple M5, 24 GB, .NET 11.0.1. One run per row of `bench`, a synthetic shuttle load with one order per departure.

| Escorts | Days | Events | Days per second | Live memory |
| ---: | ---: | ---: | ---: | ---: |
| 100 | 365 | 125,951 | 1,240 | 18 MiB |
| 2,000 | 365 | 2,519,028 | 76 | 347 MiB |
| 20,000 | 30 | 2,067,268 | 4.9 | 295 MiB |

Most live memory is the log. The load has no economy, planning or combat, so it is not a forecast.

### Baseline findings

- The reader accepted duplicate property names although the contract forbids them.
- A newer schema version with an unfamiliar field was reported as `INVALID_JSON`, hiding the version mismatch.
- Identifiers padded with spaces counted as distinct.
- Godot exits 0 after an unhandled exception in a scene, so an exit code alone proves nothing.
- Code targets .NET 10 but the Godot editor can run it on .NET 11. Results must not depend on the runtime version.
