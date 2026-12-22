#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build Maritime.slnx
dotnet format whitespace Maritime.slnx --verify-no-changes --no-restore
dotnet run --project tests/Unit --no-build
python3 tests/check.py
if [[ -n ${GODOT:-} ]]; then
    bash tools/scene.sh 'SCENARIO_OK Stations=2 Routes=1 Escorts=1'
elif [[ -n ${CI:-} ]]; then
    echo 'CI must run the scene check. GODOT is not set.' >&2
    exit 1
else
    echo 'Scene check skipped. Set GODOT to the .NET executable to include it.'
fi
