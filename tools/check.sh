#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build Maritime.slnx
dotnet format whitespace Maritime.slnx --verify-no-changes --no-restore
python3 tests/check.py
if [[ -n ${GODOT:-} ]]; then
    log=$(mktemp)
    trap 'rm -f "$log"' EXIT
    "$GODOT" --headless --path src/Hosts/Desktop --quit-after 5 | tee "$log"
    grep -Fxq 'SCENARIO_OK Stations=2 Routes=1 Escorts=1' "$log"
else
    echo 'Scene check skipped. Set GODOT to the .NET executable to include it.'
fi
