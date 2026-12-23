#!/bin/bash
# Play the 32 comparison runs of the convoy sample and check them. The results go to <folder>/runs.json.
# Exit 0: all runs are right. 1: a run is wrong. 2: the runs could not be played.
set -euo pipefail
stop() { echo "$1" >&2; exit 2; }
[[ $# -eq 1 && -n $1 ]] || stop 'Usage: tools/compare.sh <new or empty folder>'
mkdir -p "$1" 2>/dev/null && folder=$(cd "$1" && pwd) || stop 'The folder cannot be used.'
# Older results must never be judged as new ones.
[[ -z $(ls -A "$folder") ]] || stop 'FOLDER_NOT_EMPTY'
cd "$(dirname "$0")/.."
dotnet build src/Hosts/Headless -v quiet || stop 'The build failed.'
# A difference between runs also ends the host with 1. The check below then names it.
status=0
dotnet src/Hosts/Headless/bin/Debug/net11.0/Headless.dll --fixture compare samples/convoy.json \
    tests/fixtures/convoy-14399.json 14700 "$folder" \
    samples/convoy-on-time.json samples/convoy-at-home.json samples/convoy-interrupted.json samples/convoy-default.json || status=$?
[[ $status -le 1 && -f $folder/runs.json ]] || exit 2
python3 tests/compare.py "$folder/runs.json" || exit 1
exit "$status"
