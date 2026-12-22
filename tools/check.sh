#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build Maritime.slnx
dotnet format whitespace Maritime.slnx --verify-no-changes --no-restore
dotnet run --project tests/Unit --no-build
python3 tests/check.py
if [[ -n ${GODOT:-} ]]; then
    # Starting the scene must replace an outdated build.
    : >src/Hosts/Desktop/.godot/mono/temp/bin/Debug/Desktop.dll
    started=$(bash tools/play.sh --headless --quit-after 5 2>&1) || { echo "$started" >&2; exit 1; }
    grep -Fxq 'SCENARIO_OK Stations=2 Routes=1 Escorts=1' <<<"$started" \
        || { echo "$started" >&2; echo 'play.sh did not start the current scene.' >&2; exit 1; }
    # Always test the sources, even if APP is left over from testing an app.
    env -u APP bash tools/scenes.sh
elif [[ -n ${CI:-} ]]; then
    echo 'CI must run the scene check. GODOT is not set.' >&2
    exit 1
else
    echo 'Scene check skipped. Set GODOT to the .NET executable to include it.'
fi
