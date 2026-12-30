#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
# One whole check at a time on one computer, whoever started it. CHECK_TURN=off does not wait.
[[ -n ${CHECK_TURN:-}${CI:-} ]] || exec python3 -B tools/turn.py 'The check of the game' bash tools/check.sh
# Which commit this is, because a folder that is used again may hold an old one.
commit() { git rev-parse HEAD 2>/dev/null || echo 'no commit'; }
changed() { git status --porcelain 2>/dev/null | wc -l | tr -d ' ' || true; }
checked=$(commit)
echo "Checking $checked with $(changed) changed files."
# The parts below use one build and write only to temporary folders, so they run at the same time. ONE_BY_ONE=1 runs them
# one after another, for a machine that is short of cores. Each keeps its output and shows it whole when all are done.
names=() jobs=() out=$(mktemp -d) home= hang=
stop() {
    # Each part has a process group of its own, so that an engine it started ends with it.
    for job in ${jobs[@]+"${jobs[@]}"}; do kill -- "-$job" 2>/dev/null || true; done
    # What was not shown yet, so that a check that ran out of time says how far it came.
    cat "$out"/* 2>/dev/null || true
    rm -rf "$out" ${home:+"$home"} ${hang:+"$hang"}
}
trap stop EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
part() {
    local name=$1
    shift
    set -m
    (
        SECONDS=0 status=0
        "$@" || status=$?
        echo "$name took $SECONDS seconds and ended with $status."
        exit "$status"
    ) >"$out/$name" 2>&1 </dev/null &
    set +m
    names+=("$name") jobs+=($!)
    [[ -z ${ONE_BY_ONE:-} ]] || wait $! || true
}
dotnet build Maritime.slnx
if [[ -n ${GODOT:-} ]]; then
    # Starting the scene must replace an outdated build.
    : >src/Hosts/Desktop/.godot/mono/temp/bin/Debug/Desktop.dll
    # Both are named, so that a world or a scenario the developer keeps beside the saves is not read.
    started=$(MARITIME_WORLD="$PWD/samples/world.json" MARITIME_SCENARIO=samples/supply.json bash tools/play.sh --headless --quit-after 5 2>&1) || { echo "$started" >&2; exit 1; }
    grep -Fxq CONVOY_SCENE_OK <<<"$started" \
        || { echo "$started" >&2; echo 'play.sh did not start the current scene.' >&2; exit 1; }
    # The variables name a world and a scenario as the options do.
    world=$(MARITIME_WORLD=samples/world.json MARITIME_SCENARIO=samples/supply.json bash tools/play.sh --headless --quit-after 5 2>&1)
    grep -Fxq 'WORLD_REFUSED WORLD_PATH The path must be a full one.' <<<"$world" \
        || { echo "$world" >&2; echo 'MARITIME_WORLD was not read.' >&2; exit 1; }
    grep -Fxq 'SCENARIO_REFUSED PATH' <<<"$world" || { echo "$world" >&2; echo 'MARITIME_SCENARIO was not read.' >&2; exit 1; }
    # Without either, the player's own world and scenario are read, from the folder of the saves. A new home keeps this apart from the real one.
    home=$(mktemp -d)
    case $(uname) in Darwin) kept="$home/Library/Application Support/Godot" ;; *) kept="$home/data/godot" ;; esac
    mkdir -p "$kept/app_userdata/Harbor Check"
    echo '{' >"$kept/app_userdata/Harbor Check/world.json"
    echo '{' >"$kept/app_userdata/Harbor Check/scenario.json"
    own=$(env -u MARITIME_WORLD -u MARITIME_SCENARIO -u MARITIME_GOVERNMENT HOME="$home" XDG_DATA_HOME="$home/data" "$GODOT" --headless --path src/Hosts/Desktop --quit-after 5 2>&1) \
        || { echo "$own" >&2; exit 1; }
    [[ $own == *'WORLD_REFUSED WORLD_JSON '*'WORLD_OK '* ]] \
        || { echo "$own" >&2; echo "The player's own world was not read, or nothing took its place." >&2; exit 1; }
    [[ $own == *$'SCENARIO_REFUSED INVALID_JSON\n'*CONVOY_SCENE_OK* && $own != *scenario.json* ]] \
        || { echo "$own" >&2; echo "The player's own scenario was not read, the first page did not open, or the log names the file." >&2; exit 1; }
    # A scene that hangs must be ended from outside and must not pass, even if it did
    # everything else that is asked of it.
    hang=$(mktemp)
    printf '#!/bin/sh\necho READY\n: >"$HOME/used"\nexec sleep 20\n' >"$hang"
    chmod +x "$hang"
    hung=$(APP=$hang LIMIT=1 bash tools/scene.sh READY 2>&1) && { echo 'A hung scene passed.' >&2; exit 1; }
    grep -Fq 'was ended after 1 seconds' <<<"$hung" || { echo "$hung" >&2; echo 'A hung scene was not ended.' >&2; exit 1; }
    # Neither may a program that prints its line and then fails.
    printf '#!/bin/sh\necho READY\n: >"$HOME/used"\nexit 3\n' >"$hang"
    APP=$hang bash tools/scene.sh READY >/dev/null 2>&1 && { echo 'A failed program passed.' >&2; exit 1; }
    # A window that was asked for must have been opened.
    # It prints the engine's own first line, which says nothing about a window.
    printf '#!/bin/sh\necho "%s"\necho READY\n: >"$HOME/used"\n' "Godot Engine v$("$GODOT" --version) - https://godotengine.org" >"$hang"
    APP=$hang WINDOW=0 bash tools/scene.sh READY >/dev/null || { echo 'A program that did everything was refused.' >&2; exit 1; }
    APP=$hang WINDOW=1 bash tools/scene.sh READY >/dev/null 2>&1 && { echo 'A missing window passed.' >&2; exit 1; }
    # Always test the sources, even if APP is left over from testing an app.
    part scenes env -u APP bash tools/scenes.sh
elif [[ -n ${CI:-} ]]; then
    echo 'CI must run the scene check. GODOT is not set.' >&2
    exit 1
else
    echo 'Scene check skipped. Set GODOT to the .NET executable to include it.'
fi
part format dotnet format whitespace Maritime.slnx --verify-no-changes --no-restore
part unit dotnet run --project tests/Unit --no-build
part programs python3 tests/check.py
part gate python3 -B tests/gate_tests.py
part turn python3 -B tests/turn_tests.py
echo "Running: ${names[*]}"
failed=()
for i in "${!jobs[@]}"; do
    wait "${jobs[i]}" || failed+=("${names[i]}")
    cat "$out/${names[i]}"
    rm "$out/${names[i]}"
done
jobs=()
((${#failed[@]} == 0)) || { echo "Failed: ${failed[*]}" >&2; exit 1; }
[[ $(commit) == "$checked" ]] || { echo "The folder went from $checked to $(commit) during the check." >&2; exit 1; }
echo "Checked $checked with $(changed) changed files."
