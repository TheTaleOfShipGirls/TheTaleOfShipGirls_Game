#!/bin/bash
# Run the desktop scene headlessly. Godot exits 0 after an unhandled exception, so inspect the log.
# Limit: the engine does not log an exception lost in an unobserved background task.
# Set APP to test an exported app in place of the editor build.
# LIMIT, in seconds, ends a scene that hangs. The longest check draws about 8,100 frames, so a machine that draws
# fewer than 20 in a second needs more than the default. An alarm survives exec and needs nothing from the scene.
# macOS has no timeout command. It ends only that program: a child that keeps the output open is waited for.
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
limit=${LIMIT:-450}
# An alarm of 0 would mean no limit.
[[ $limit =~ ^[1-9][0-9]*$ ]] || { echo "LIMIT must be a whole number of seconds, not $limit." >&2; exit 2; }
if (($#)); then run+=(-- "$@"); else run+=(--quit-after 5); fi
status=0
perl -e 'alarm shift; exec @ARGV or die "Cannot start $ARGV[0]\n"' "$limit" "${run[@]}" 2>&1 | tee "$log" || status=$?
# 128 and the number of the signal.
((status != 142)) || echo "The scene hung and was ended after $limit seconds." >&2
((status == 0)) || exit "$status"
if [[ -n $home && -z $(ls -A "$home") ]]; then
    echo 'The app did not use its temporary home folder.' >&2
    exit 1
fi
if grep -Eq '^(SCRIPT |USER )?ERROR:' "$log"; then
    echo 'The scene reported an error.' >&2
    exit 1
fi
grep -Fxq "$expected" "$log" || { echo "Missing line: $expected" >&2; exit 1; }
