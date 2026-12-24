# ADR-0009 — Modules and who owns what

## Status
Proposed, 2026-12-24. The list of modules is provisional: a boundary that forces one module to write another's state is drawn again.

## Context
The game will grow by small playable steps. Each step should add or deepen one part without rewriting the others. Two things already work against that. The rules that touch several parts sit in a few files above them, one with 566 lines. And nothing stated what is still to come or who will own it.

## Decision
One program, split into modules. Each module is the only writer of its state. Others read it through queries and change it only by a command.

| Module | Owns | Today |
| --- | --- | --- |
| Kernel | Clock, order of events, random streams, the record of what happened, saves | `Simulation/Kernel`. The record and saves are still above the modules |
| World | Land, sea zones, stations, routes, who controls a station | `Simulation/World`: routes of a scenario and the check of a world file. Control does not change yet |
| Government | Nations, offices and what each may order, war and peace, factions | `Simulation/Authority`: offices only |
| Economy | Stocks, cargo, production, yards, research | `Simulation/Supply`: fuel only |
| Operations | Fleets, hulls, voyages, convoys | `Simulation/Operations` |
| People | Officers, posts, trust, promises, letters, memory | `Simulation/People` holds the state. Its rules are in `PeopleRules.cs`, above the modules |
| Intelligence | Who knows what, and since when | None. Who learns of an event is decided in `PeopleRules.cs` |
| Battle | An engagement while it lasts | None |
| Narrative | Written events with choices and deadlines | None. Letters belong to People |
| Planning | Nothing. Gives ordinary orders for nations no player runs | None |
| Interface | Nothing. Reads queries and sends commands | `Hosts/Desk` and `Hosts/Desktop` |

**Dependencies.** Contracts lie at the bottom. A module depends on Contracts and never on another module, on the files above the modules, or on a host. What one module has to ask another is an interface in Contracts: Operations asks `ISeaRoutes` for a distance. Planning and Interface see only what Intelligence lets their viewer know.

**A command that touches several modules** has one handler above them. It asks every module whether it agrees, lets each return its next state, and then replaces the whole campaign state once, or not at all. State is immutable, so a refusal leaves nothing to undo. The handler makes the change atomic. It does not decide what a value means: that rule belongs to the module that owns the value.

**Tests in `ArchitectureTests` fail the build** when

- a project references another it may not;
- a module names another module, a type from above the modules, or is new and has no rule;
- a file is added above the modules without a line in the list there;
- a host reaches past `Campaign` into a module, except three calls to pure functions that the test names.

They compare names in the source, so a value handed on without its type being named would pass.

Folders keep their names until a step works on them. `Authority` becomes `Government` and `Supply` becomes `Economy` then, and the rules in `PeopleRules.cs` move into People, Government and Intelligence in the step that puts those three on the map.

## Alternatives
- Separate services: more ways to fail and nothing gained for a game on one computer. A module with a clean contract can still move into a process of its own.
- One project for each module: the compiler would enforce the rule fully. Eleven more projects are a cost today, and the tests can be replaced by projects later without changing the rule.
- Move all rules now: a large change without anything new to play.

## Consequences
- A step can be reviewed against one table.
- The world file and a scenario both name stations and their holders, and only a test keeps the samples alike. They have to become one source before control can change, because a capture must also move authority. Today each station's government is fixed when the campaign starts.
- Until the rules of `PeopleRules.cs` have moved, a change to who learns of an event still touches a file shared by three modules.
