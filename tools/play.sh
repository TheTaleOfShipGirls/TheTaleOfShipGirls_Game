#!/bin/bash
# Build the convoy sample, then open it. The engine runs the last build and does not notice newer sources.
set -euo pipefail
cd "$(dirname "$0")/.."
# The usual place on a Mac.
usual=/Applications/Godot_mono.app/Contents/MacOS/Godot
[[ -n ${GODOT:-} || ! -x $usual ]] || GODOT=$usual
: "${GODOT:?Set GODOT to the .NET executable.}"
dotnet build src/Hosts/Desktop/Desktop.csproj --verbosity quiet
exec "$GODOT" --path src/Hosts/Desktop "$@"
