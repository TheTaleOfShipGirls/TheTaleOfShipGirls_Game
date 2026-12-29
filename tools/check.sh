#!/bin/bash
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build Maritime.slnx
dotnet format whitespace Maritime.slnx --verify-no-changes --no-restore
dotnet run --project tests/Unit --no-build
python3 tests/check.py
python3 -B tests/gate_tests.py
if [[ -n ${GODOT:-} ]]; then
    # Starting the scene must replace an outdated build.
    : >src/Hosts/Desktop/.godot/mono/temp/bin/Debug/Desktop.dll
    # The sample is named, so that a world the developer keeps beside the saves is not read.
    started=$(MARITIME_WORLD="$PWD/samples/world.json" bash tools/play.sh --headless --quit-after 5 2>&1) || { echo "$started" >&2; exit 1; }
    grep -Fxq CONVOY_SCENE_OK <<<"$started" \
        || { echo "$started" >&2; echo 'play.sh did not start the current scene.' >&2; exit 1; }
    # The variable names a world as the option does.
    world=$(MARITIME_WORLD=samples/world.json bash tools/play.sh --headless --quit-after 5 2>&1)
    grep -Fxq 'WORLD_REFUSED WORLD_PATH The path must be a full one.' <<<"$world" \
        || { echo "$world" >&2; echo 'MARITIME_WORLD was not read.' >&2; exit 1; }
    # Without either, the player's own world is read, from the folder of the saves. A new home keeps this apart from the real one.
    home=$(mktemp -d)
    trap 'rm -rf "$home"' EXIT
    case $(uname) in Darwin) kept="$home/Library/Application Support/Godot" ;; *) kept="$home/data/godot" ;; esac
    mkdir -p "$kept/app_userdata/Harbor Check"
    echo '{' >"$kept/app_userdata/Harbor Check/world.json"
    own=$(env -u MARITIME_WORLD HOME="$home" XDG_DATA_HOME="$home/data" "$GODOT" --headless --path src/Hosts/Desktop --quit-after 5 2>&1) \
        || { echo "$own" >&2; exit 1; }
    [[ $own == *'WORLD_REFUSED WORLD_JSON '*'WORLD_OK '* ]] \
        || { echo "$own" >&2; echo "The player's own world was not read, or nothing took its place." >&2; exit 1; }
    # A scene that hangs must be ended from outside and must not pass, even if it did
    # everything else that is asked of it.
    hang=$(mktemp)
    trap 'rm -rf "$home" "$hang"' EXIT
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
    env -u APP bash tools/scenes.sh
elif [[ -n ${CI:-} ]]; then
    echo 'CI must run the scene check. GODOT is not set.' >&2
    exit 1
else
    echo 'Scene check skipped. Set GODOT to the .NET executable to include it.'
fi
