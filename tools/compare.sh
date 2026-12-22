#!/bin/bash
# Play the 24 comparison runs of the convoy sample and check them. The results go to <folder>/runs.json.
set -euo pipefail
folder=${1:?Usage: tools/compare.sh <new or empty folder>}
mkdir -p "$folder"
folder=$(cd "$folder" && pwd)
cd "$(dirname "$0")/.."
dotnet build src/Hosts/Headless -v quiet
# A difference between runs also ends the host with 1. The check below then names it.
status=0
dotnet src/Hosts/Headless/bin/Debug/net11.0/Headless.dll --fixture compare samples/convoy.json \
    tests/fixtures/convoy-14399.json 14700 "$folder" \
    samples/convoy-on-time.json samples/convoy-at-home.json samples/convoy-interrupted.json || status=$?
[[ $status -eq 0 || $status -eq 1 && -f $folder/runs.json ]] || exit 2
python3 tests/compare.py "$folder/runs.json"
exit "$status"
