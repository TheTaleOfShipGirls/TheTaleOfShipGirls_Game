# Engineering guide

Work on one outcome in an isolated branch. Check existing edits and agree on file ownership. Keep public examples synthetic and self-contained. Never include credentials, unrelated source data, machine paths, local exports or restricted links in changes, logs or discussions.

Contracts defines records and ports. Adapters reads and writes files. Simulation owns rules. Each depends only on Contracts. The desktop and headless hosts compose them. Desk, a library without engine code, decides what a leader is shown, and only its LeaderFacts class reads the campaign's state. Keep Godot dependencies in Desktop. Its convoy scene draws what Desk hands out and does not use the simulation. Architecture tests and the [banned symbol list](src/BannedSymbols.txt) enforce these rules. Shared libraries and Desktop target net10.0. The standalone CLI targets net11.0 to run with the SDK 11 runtime.

Inside Simulation, each folder owns its state. Kernel holds time, order and randomness and knows no gameplay. World holds fixed geography. Operations moves escorts. Government knows which office may order what, who holds a post and who is appointed to one. Supply holds fuel. People holds commitments, letters and trust. Intelligence holds who knows of which event. Campaign composes them, and no folder may refer to it or to another folder. What one asks another is an interface in Contracts. A new rule goes into the folder that owns the state it changes. [ADR-0009](docs/adr/0009-modules-and-who-owns-what.md) names the owners.

Document changes to identifiers, units and compatibility before changing the contract. Provide valid and failing fixtures. Run bash tools/check.sh with GODOT configured. Report revisions, commands, results, skipped checks and remaining risks. Attach a screenshot for visual changes. A reviewer should reproduce the result before integration. The [pull request template](.github/pull_request_template.md) asks for two or three real examples of what the change achieves and for its place in the plan.

Record meaningful changes in the [engineering record](docs/engineering.md) and significant decisions in an [ADR](docs/adr).
