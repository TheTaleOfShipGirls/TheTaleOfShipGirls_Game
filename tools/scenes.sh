#!/bin/bash
# Run every desktop check, in the editor build or in the app named by APP.
set -euo pipefail
cd "$(dirname "$0")/.."
bash tools/scene.sh 'SCENARIO_OK Stations=2 Routes=1 Escorts=1'
# The scene must match the pinned command-line result at any speed. These runs are independent.
result='CHECKSUM 70b98b6c849da9040826a116005da22b6c1d2a3c0b880a39b447024841e3346c at minute 500'
names='CHECKSUM 2b846a568fa387b2a4d398aa6a4375d3e07a9486faa50fb1abbfc9ceb94b8667 at minute 260'
bash tools/scene.sh "$result" --replay "$PWD/samples/harbor.json" "$PWD/samples/voyage.json" 173 & slow=$!
bash tools/scene.sh "$result" --replay "$PWD/samples/harbor.json" "$PWD/samples/voyage.json" 5000 & fast=$!
bash tools/scene.sh "$names" --replay "$PWD/samples/names.json" "$PWD/samples/names-voyage.json" 2000 & unusual=$!
bash tools/scene.sh UI_CHECK_OK --ui-check & controls=$!
failed=0
for job in $slow $fast $unusual $controls; do wait "$job" || failed=1; done
((failed == 0)) || { echo 'A desktop check failed.' >&2; exit 1; }
