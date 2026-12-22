#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build Maritime.slnx
dotnet format whitespace Maritime.slnx --verify-no-changes --no-restore
dotnet run --project tests/Unit --no-build
python3 tests/check.py
if [[ -n ${GODOT:-} ]]; then
    bash tools/scene.sh 'SCENARIO_OK Stations=2 Routes=1 Escorts=1'
    # The scene must match the pinned command-line result at any speed. These runs are independent.
    result='CHECKSUM 70b98b6c849da9040826a116005da22b6c1d2a3c0b880a39b447024841e3346c at minute 500'
    script="$PWD/samples/voyage.json"
    bash tools/scene.sh "$result" --replay "$script" 173 & slow=$!
    bash tools/scene.sh "$result" --replay "$script" 5000 & fast=$!
    bash tools/scene.sh UI_CHECK_OK --ui-check & controls=$!
    failed=0
    for job in $slow $fast $controls; do wait "$job" || failed=1; done
    ((failed == 0)) || { echo 'A desktop check failed.' >&2; exit 1; }
elif [[ -n ${CI:-} ]]; then
    echo 'CI must run the scene check. GODOT is not set.' >&2
    exit 1
else
    echo 'Scene check skipped. Set GODOT to the .NET executable to include it.'
fi
