#!/bin/bash
# Run every desktop check, in the editor build or in the app named by APP.
set -euo pipefail
cd "$(dirname "$0")/.."
bash tools/scene.sh CONVOY_SCENE_OK
# The harbour scene stays for its replay checks. It must match the pinned command-line result at any speed. These runs are independent.
# It is short, so one that hangs is ended sooner than the long checks.
result='CHECKSUM 70b98b6c849da9040826a116005da22b6c1d2a3c0b880a39b447024841e3346c at minute 500'
names='CHECKSUM ee033a5a4656ff530970d793b09adf9ed6885bf08df62c92906f10cadd32057c at minute 260'
LIMIT=${LIMIT:-60} bash tools/scene.sh "$result" --harbor --replay "$PWD/samples/harbor.json" "$PWD/samples/voyage.json" 173 & slow=$!
LIMIT=${LIMIT:-60} bash tools/scene.sh "$result" --harbor --replay "$PWD/samples/harbor.json" "$PWD/samples/voyage.json" 5000 & fast=$!
LIMIT=${LIMIT:-60} bash tools/scene.sh "$names" --harbor --replay "$PWD/samples/names.json" "$PWD/samples/names-voyage.json" 2000 & unusual=$!
LIMIT=${LIMIT:-60} bash tools/scene.sh UI_CHECK_OK --harbor --ui-check & controls=$!
bash tools/scene.sh CONVOY_CHECK_OK --convoy-check & convoy=$!
bash tools/scene.sh WORLD_CHECK_OK --world-check & world=$!
# Another world is loaded by its path, and one that cannot be used is refused by name.
refused=$(mktemp)
plain=$(mktemp)
trap 'rm -f "$refused" "$plain"' EXIT
sed 's/"nation": "gov-b"/"nation": "gov-x"/' samples/world.json >"$refused"
bash tools/scene.sh "WORLD_REFUSED WORLD_NATION Station 'st-b1' is held by the unknown nation 'gov-x'." --world "$refused" & other=$!
# Both options of a scenario arrive, and the file is read as far as its nations.
python3 -c 'import json, sys; s = json.load(open("samples/supply.json", encoding="utf-8")); s.pop("fixture"); s["newsDelay"] = 0; json.dump(s, open(sys.argv[1], "w"))' "$plain"
bash tools/scene.sh "SCENARIO_REFUSED The scenario has no government with the identifier that was named at the start." --scenario "$plain" --government gov-z & scenario=$!
failed=0
for job in $slow $fast $unusual $controls $convoy $world $other $scenario; do wait "$job" || failed=1; done
((failed == 0)) || { echo 'A desktop check failed.' >&2; exit 1; }
