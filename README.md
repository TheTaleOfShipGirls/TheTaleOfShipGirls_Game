# Harbor Check

A naval strategy starter with a synthetic two-station scenario. The command-line host validates a scenario using the same C# libraries. A deterministic simulation kernel runs one voyage from numbered orders. A campaign can be saved, checked and resumed exactly. The desktop window plays a convoy sample as its leader sees it: decide on the escort, read reports, answer a letter and compare finished runs. A world map, loaded from a file, shows stations, their holders and the convoy on its way.

## Run from the repository root

Install .NET SDK 11.0.101, Python 3.10+ and Godot 4.8 stable .NET. First restore requires NuGet access. To play, see [how to play the convoy sample](docs/play.md). To check everything, on macOS with the default application name run

```bash
export GODOT=/Applications/Godot_mono.app/Contents/MacOS/Godot
bash tools/check.sh
bash tools/play.sh
```

`tools/play.sh` builds the desktop scene and starts it. On a Mac it finds Godot in Applications by itself. Use it after every pull. The engine alone starts the last build, and an outdated one fails with errors such as `Script inherits from native type`.

On Linux set GODOT to the absolute path of the .NET executable. The window check draws about 8,100 frames and is ended after 900 seconds. The parts of the check run at the same time after one build. On a machine that is short of cores, `ONE_BY_ONE=1 bash tools/check.sh` runs them one after another. Only one whole check runs at a time on a computer: the next one waits for its turn and says who has it. `CHECK_TURN=off` does not wait. The first and the last line of the check name the commit that it checked. `WINDOW=1 bash tools/scenes.sh` runs the desktop checks again in real windows, after a build. On Linux without a display put `xvfb-run --auto-servernum --server-args='-screen 0 1920x1080x24' env` before `WINDOW=1`, as CI does. If your machine draws fewer than about 20 frames a second, give it longer: `LIMIT=1800 bash tools/check.sh`. Without GODOT the checks still build both hosts and run the CLI tests. Before a merge, `python3 tools/gate.py <number>` looks at a pull request, runs the whole check of it in a folder of its own and says on one screen what is off. If the engine crashes in the scenes and nothing else is wrong, it plays them again, three times at most, and its last line names the try. On a Mac with Apple Silicon `--package` also builds the app from nothing, as in a fresh clone. It needs `gh` with a login, and never merges. To validate a file independently run

```bash
dotnet run --project src/Hosts/Headless -- samples/harbor.json
```

Expected output is `Stations=2 Routes=1 Escorts=1`. Replay scripted orders and print the resulting log and checksum with

```bash
dotnet run --project src/Hosts/Headless -- replay samples/harbor.json samples/voyage.json
```

Equal orders give equal checksums on every platform. Add `--via-save 100 <folder>` to save and reload at minute 100 on the way. `resume samples/harbor.json <folder> 500` continues that save in a new process. It gives no further orders unless the script follows `500`, and then only those after the save's minute. [ADR-0003](docs/adr/0003-save-format.md) lists the refusal codes. `bench <escorts> <days>` runs a synthetic load. Use a Release build for timings. `bash tools/figures.sh` prints the [figures for the convoy sample](docs/figures.md).

`bash tools/compare.sh <empty folder>` plays 32 runs of the convoy sample that must agree, and writes what each one did to `runs.json`.

The window opens the convoy sample. [How to play it](docs/play.md) has the keys, the branches and where saves go.

![The convoy at sea](docs/images/convoy.png)

![The convoy on the world map](docs/images/world.png)

`bash tools/play.sh -- --harbor` starts the older scene with one escort, which the replay checks use. `bash tools/play.sh -- --convoy-check <folder>` plays the convoy checks in a visible window and saves a picture of every screen. Give the absolute path of an existing folder. Nothing ends this run if it hangs, and it only counts attempts to close its window. Press Ctrl+C in the terminal then.

On a Mac with Apple Silicon, `bash tools/package.sh` builds `build/Harbor Check.app` and runs the desktop checks inside it. It needs the export templates for Godot 4.8 .NET, which the editor installs from Editor > Manage Export Templates. The app is not signed for distribution, so macOS blocks it on other computers.

Run only the unit tests with `dotnet run --project tests/Unit`. The [notices](THIRD-PARTY-NOTICES.md) name what the app contains of others. See the [contract](contracts/README.md) and [contributing guide](CONTRIBUTING.md).
