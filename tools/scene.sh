#!/bin/bash
# Run the desktop scene, headlessly unless WINDOW=1. Godot exits 0 after an unhandled exception, so inspect the log.
# Limit: the engine does not log an exception lost in an unobserved background task.
# Set WINDOW=1 to draw in a real window. The run then fails if the engine opened none.
# Set APP to test an exported app in place of the editor build.
# LIMIT, in seconds, ends a scene that hangs. The longest check takes about two minutes on a quiet Mac, and once took more
# than 450 seconds beside other heavy work, so the default leaves room. An alarm survives exec and needs nothing from the scene.
# macOS has no timeout command. It ends only that program: a child that keeps the output open is waited for.
# Usage: scene.sh <expected line> [scene arguments...]
set -euo pipefail
cd "$(dirname "$0")/.."
expected=$1
shift
# A machine without a sound card would report errors that say nothing about the scene.
screen=(--headless)
case ${WINDOW:-0} in
0) ;;
1) screen=(--audio-driver Dummy) ;;
*) echo "WINDOW must be 1 or 0, not $WINDOW." >&2; exit 2 ;;
esac
log=$(mktemp)
home=
data=
# Says of a scene that failed whether the engine crashed. Then nothing is known of what the scene had not reached.
# Any other error in the log is a failure of the scene, whatever happened after it.
end() {
    local status=$? said=SCENE_FAILED
    if ((status != 0)); then
        # A crash that says nothing ends with 128 and 11, the number of the signal. One that hangs, 142, was ended from outside.
        # One program reads the whole log: a pipe whose reader stops early fails here, and would hide an error.
        if ((status != 142)) && awk -v crashed=$((status == 139)) '
            /attempted to call a UnmanagedCallersOnly method|Disposable not registered|signal 11([^0-9]|$)/ { crashed = 1; next }
            /^(SCRIPT |USER )?ERROR:|^Unhandled exception/ { failed = 1 }
            END { exit !(crashed && !failed) }' "$log"; then
            said=ENGINE_CRASHED
        fi
        # On a line of its own, even if the last output had no end.
        printf '\n%s %s\n' "$said" "$expected" >&2
    fi
    rm -rf "$log" ${home:+"$home"} ${data:+"$data"}
}
trap end EXIT
if [[ -n ${APP:-} ]]; then
    # Start from an empty environment, so the app cannot borrow an installed .NET,
    # and in a new home folder, so it leaves nothing in the user's profile.
    home=$(mktemp -d)
    run=(env -i "HOME=$home" "TMPDIR=${TMPDIR:-/tmp}" PATH=/usr/bin:/bin ${DISPLAY:+"DISPLAY=$DISPLAY"} ${XAUTHORITY:+"XAUTHORITY=$XAUTHORITY"} "$APP" "${screen[@]}")
else
    # A world that someone set for playing, or keeps beside the saves, is not the sample that the checks expect.
    # The engine finds that folder by HOME on macOS and by the other variable on Linux. Several scenes run at once. On Linux the engine keeps its shader cache here, and one scene read what another was writing.
    data=$(mktemp -d)
    run=(env -u MARITIME_WORLD -u MARITIME_SCENARIO -u MARITIME_GOVERNMENT "HOME=$data" "XDG_DATA_HOME=$data" "$GODOT" "${screen[@]}" --path src/Hosts/Desktop)
fi
limit=${LIMIT:-900}
# An alarm of 0 would mean no limit.
[[ $limit =~ ^[1-9][0-9]*$ ]] || { echo "LIMIT must be a whole number of seconds, not $limit." >&2; exit 2; }
# A check ends by itself. The first page does not, whatever world it is given.
[[ ${1:-} != --world && ${1:-} != --scenario ]] || run+=(--quit-after 5)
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
# The engine names the renderer only if it draws.
if [[ ${WINDOW:-0} == 1 ]] && ! grep -Eq '^(OpenGL|Vulkan|Metal|D3D12) ' "$log"; then
    echo 'The engine opened no window.' >&2
    exit 1
fi
grep -Fxq "$expected" "$log" || { echo "Missing line: $expected" >&2; exit 1; }
