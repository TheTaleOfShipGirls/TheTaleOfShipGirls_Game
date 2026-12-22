# Harbor Check

A naval strategy starter with a synthetic two-station scenario. The desktop scene displays the first route. The command-line host validates a scenario using the same C# libraries. A deterministic simulation kernel runs one voyage from numbered orders. Campaign saves and desktop controls are still ahead.

## Run from the repository root

Install .NET SDK 11.0.101, Python 3.10+ and Godot 4.8 stable .NET. First restore requires NuGet access. On macOS with the default application name run

```bash
export GODOT=/Applications/Godot_mono.app/Contents/MacOS/Godot
bash tools/check.sh
"$GODOT" --path src/Hosts/Desktop
```

On Linux set GODOT to the absolute path of the .NET executable. Without GODOT the checks still build both hosts and run the CLI tests. To validate a file independently run

```bash
dotnet run --project src/Hosts/Headless -- samples/harbor.json
```

Expected output is `Stations=2 Routes=1 Escorts=1`. Replay scripted orders and print the resulting log and checksum with

```bash
dotnet run --project src/Hosts/Headless -- replay samples/harbor.json samples/voyage.json
```

Equal orders give equal checksums on every platform. `bench <escorts> <days>` runs a synthetic load. Use a Release build for timings.

Run only the unit tests with `dotnet run --project tests/Unit`. See the [contract](contracts/README.md) and [contributing guide](CONTRIBUTING.md).
