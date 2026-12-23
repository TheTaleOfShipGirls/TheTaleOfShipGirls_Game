# Harbor Check

A naval strategy starter with a synthetic two-station scenario. The command-line host validates a scenario using the same C# libraries. A deterministic simulation kernel runs one voyage from numbered orders. A campaign can be saved, checked and resumed exactly. The desktop window plays a convoy sample as its leader sees it: decide on the escort, read reports, answer a letter and compare finished runs.

## Run from the repository root

Install .NET SDK 11.0.101, Python 3.10+ and Godot 4.8 stable .NET. First restore requires NuGet access. On macOS with the default application name run

```bash
export GODOT=/Applications/Godot_mono.app/Contents/MacOS/Godot
bash tools/check.sh
bash tools/play.sh
```

`tools/play.sh` builds the desktop scene and starts it. Use it after every pull. The engine alone starts the last build, and an outdated one fails with errors such as `Script inherits from native type`.

On Linux set GODOT to the absolute path of the .NET executable. Without GODOT the checks still build both hosts and run the CLI tests. To validate a file independently run

```bash
dotnet run --project src/Hosts/Headless -- samples/harbor.json
```

Expected output is `Stations=2 Routes=1 Escorts=1`. Replay scripted orders and print the resulting log and checksum with

```bash
dotnet run --project src/Hosts/Headless -- replay samples/harbor.json samples/voyage.json
```

Equal orders give equal checksums on every platform. Add `--via-save 100 <folder>` to save and reload at minute 100 on the way. `resume samples/harbor.json <folder> 500` continues that save in a new process. It gives no further orders, so save after the last one in the script to compare results. [ADR-0003](docs/adr/0003-save-format.md) lists the refusal codes. `bench <escorts> <days>` runs a synthetic load. Use a Release build for timings.

`bash tools/compare.sh <empty folder>` plays 32 runs of the convoy sample that must agree, and writes what each one did to `runs.json`.

In the window, choose a passage and decide on the escort. Every button works with the mouse or with `Tab` and `Enter`. `P` pauses and goes on, `1` to `3` set the speed, `I`, `O`, `R` and `J` open the inbox, orders, promises and journal, and `Esc` closes what was opened last. The clock starts paused and stops at the decision until you have made it. Saves go to the engine's user data folder, outside the checkout.

![The convoy at sea](docs/images/convoy.png)

`bash tools/play.sh -- --harbor` starts the older scene with one escort, which the replay checks use. `bash tools/play.sh -- --convoy-check <folder>` plays the convoy checks in a visible window and saves a picture of every screen. Give the absolute path of an existing folder.

On a Mac with Apple Silicon, `bash tools/package.sh` builds `build/Harbor Check.app` and runs the desktop checks inside it. It needs GODOT and the export templates for Godot 4.8 .NET, which the editor installs from Editor > Manage Export Templates. The app is not signed for distribution, so macOS blocks it on other computers.

Run only the unit tests with `dotnet run --project tests/Unit`. See the [contract](contracts/README.md) and [contributing guide](CONTRIBUTING.md).
