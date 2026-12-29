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
| Government | Nations, offices and what each may order, war and peace, factions | `Simulation/Government`: offices, who holds a post and who is appointed to one |
| Economy | Stocks, cargo, standing shipments, production, yards, research | `Simulation/Economy`: stocks and their days. Orders for a station call its rules |
| Operations | Fleets, hulls, voyages, convoys | `Simulation/Operations` |
| People | Officers, trust, promises, letters, memory | `Simulation/People` holds the state. Most of its rules are in `PeopleRules.cs`, above the modules |
| Intelligence | Who knows what, and since when | `Simulation/Intelligence`: what each reader knows, and what a report shows. Who is told is still decided in `PeopleRules.cs` |
| Battle | An engagement while it lasts | `Simulation/Battle`: two sides meet, and one result comes after a set time. Not connected to the campaign yet |
| Narrative | Written events with choices and deadlines | `Simulation/Narrative`: opens, lapses and closes written events. Not connected to the campaign yet. Letters belong to People |
| Planning | Nothing. Gives ordinary orders for nations no player runs | `Simulation/Planning`: proposes orders from what a nation knows. Not connected to the campaign yet |
| Interface | Nothing. Reads queries and sends commands | `Hosts/Desk` and `Hosts/Desktop` |

**Dependencies.** Contracts lie at the bottom. A module depends on Contracts and never on another module, on the files above the modules, or on a host. What one module has to ask another is an interface in Contracts: Operations asks `ISeaRoutes` for a distance. Planning and Interface see only what Intelligence lets their viewer know.

**A command that touches several modules** has one handler above them. It asks every module whether it agrees, lets each return its next state, and then replaces the whole campaign state once, or not at all. State is immutable, so a refusal leaves nothing to undo. The handler makes the change atomic. It does not decide what a value means: that rule belongs to the module that owns the value.

**Every rule has one owner**, even while it still sits above the modules. Those that matter for the split:

| Rule today | Where | Owner |
| --- | --- | --- |
| Who may order what, and which of several orders of one office acts | `Government`, `OrderRules` | Government |
| Whether the station can release the fuel, and who gets it when it is scarce | `OrderRules` | Economy |
| Rank of a fleet, which the leader sets | `CampaignState.Priorities` | Government. Economy reads it |
| Whether a fleet is delegated, and whose order its plan then is | `CampaignState.Delegated`, `OrderRules` | Government |
| How well an officer suits a post | `People` | People |
| Whether a ship can sail, when she arrives, and how much fuel the voyage burns | `Fleet`, `Convoys` | Operations |
| No voyage to a station of another government | `OrderRules` | Government |
| Disruptions at sea | `Campaign` | Operations |
| Order numbers and the list of waiting orders | `Campaign` | Kernel |
| Forecasts | `Campaign` | The handler plays forward, Intelligence decides what may be asked |
| Who holds a post, and what an appointment replaces | `Government` | Government |
| Meetings, promises, who is at fault, letters, trust | `PeopleRules` | People |
| Who is told of an event, and for what reason | `PeopleRules` | Intelligence |
| Which reason counts, who may read of a silence, what a report shows | `Intelligence` | Intelligence |
| What happened, stored once | `CampaignState.Log` and `Events` | Kernel |
| Which old days are cut, and which events are still needed | `HistoryRules`, which asks every module what it refers to | Kernel |
| Whether a save fits together | `StateReader`, `PeopleCheck`, `HistoryRules` | Each module for its own state. The handler for references between them |

A rule moves in the step that next changes it. Until then `PeopleRules.cs` may not grow.

**Tests in `ArchitectureTests` fail the build** when

- a project references another it may not;
- a module names another module, a type from above the modules, or is new and has no rule;
- a file is added above the modules without a line in the list there, or `PeopleRules.cs` grows;
- a namespace comes from a project file, a global using or another name, because the tests could not see it;
- a host reaches past `Campaign` into a module, except three calls to pure functions that the test names.

They compare names in the source, so a value handed on without its type being named would pass. So would a rule in the wrong module that names nothing foreign. The table above is for the reviewer.

Folders keep their names until a step works on them. `Supply` becomes `Economy` then.

## Alternatives
- Separate services: more ways to fail and nothing gained for a game on one computer. A module with a clean contract can still move into a process of its own.
- One project for each module: the compiler would enforce the rule fully. Eleven more projects are a cost today, and the tests can be replaced by projects later without changing the rule.
- Move all rules now: a large change without anything new to play.

## Consequences
- A step can be reviewed against one table.
- The world file and a scenario both name stations and their holders, and only a test keeps the samples alike. They have to become one source before control can change, because a capture must also move authority. Today each station's government is fixed when the campaign starts.
- An event says what happened, and Intelligence keeps who knows of it. So a rule that needs the past has to carry it forward in the module that owns it. Only the check at loading searches the record.
- `Campaign.Forecast` plays the whole hidden state forward. It is safe only for what one person answers for, so Planning may not use it for anything else.
- The one record of what happened is cut each midnight. [ADR-0010](0010-how-history-stays-bounded.md) says what each module will keep.
- Until the rules of `PeopleRules.cs` have moved, a change to who is told of an event still touches a file shared by three modules.
