#!/bin/bash
# Run the desktop scene headlessly. Godot exits 0 after an unhandled exception, so inspect the log.
# Limit: the engine does not log an exception lost in an unobserved background task.
# Set APP to test an exported app in place of the editor build.
# Usage: scene.sh <expected line> [scene arguments...]
set -euo pipefail
cd "$(dirname "$0")/.."
expected=$1
shift
log=$(mktemp)
home=
trap 'rm -rf "$log" ${home:+"$home"}' EXIT
if [[ -n ${APP:-} ]]; then
    # Start from an empty environment, so the app cannot borrow an installed .NET,
    # and in a new home folder, so it leaves nothing in the user's profile.
    home=$(mktemp -d)
    run=(env -i "HOME=$home" "TMPDIR=${TMPDIR:-/tmp}" PATH=/usr/bin:/bin "$APP" --headless)
else
    run=("$GODOT" --headless --path src/Hosts/Desktop)
fi
if (($#)); then
    "${run[@]}" -- "$@" 2>&1 | tee "$log"
else
    "${run[@]}" --quit-after 5 2>&1 | tee "$log"
fi
if [[ -n $home && -z $(ls -A "$home") ]]; then
    echo 'The app did not use its temporary home folder.' >&2
    exit 1
fi
if grep -Eq '^(SCRIPT |USER )?ERROR:' "$log"; then
    echo 'The scene reported an error.' >&2
    exit 1
fi
grep -Fxq "$expected" "$log" || { echo "Missing line: $expected" >&2; exit 1; }
