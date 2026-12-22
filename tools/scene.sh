#!/bin/bash
# Run the desktop scene headlessly. Godot exits 0 after an unhandled exception, so inspect the log.
# Limit: the engine does not log an exception lost in an unobserved background task.
# Usage: scene.sh <expected line> [scene arguments...]
set -euo pipefail
cd "$(dirname "$0")/.."
expected=$1
shift
log=$(mktemp)
trap 'rm -f "$log"' EXIT
if (($#)); then
    "$GODOT" --headless --path src/Hosts/Desktop -- "$@" 2>&1 | tee "$log"
else
    "$GODOT" --headless --path src/Hosts/Desktop --quit-after 5 2>&1 | tee "$log"
fi
if grep -Eq '^(SCRIPT |USER )?ERROR:' "$log"; then
    echo 'The scene reported an error.' >&2
    exit 1
fi
grep -Fxq "$expected" "$log" || { echo "Missing line: $expected" >&2; exit 1; }
