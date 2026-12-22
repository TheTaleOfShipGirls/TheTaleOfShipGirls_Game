#!/bin/bash
# Build the desktop scene, then start it. The engine runs the last build and does not notice newer sources.
set -euo pipefail
cd "$(dirname "$0")/.."
: "${GODOT:?Set GODOT to the .NET executable.}"
dotnet build src/Hosts/Desktop/Desktop.csproj --verbosity quiet
exec "$GODOT" --path src/Hosts/Desktop "$@"
