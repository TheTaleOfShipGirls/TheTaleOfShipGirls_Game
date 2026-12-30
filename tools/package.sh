#!/bin/bash
# Build the macOS app for Apple Silicon, which opens the convoy sample, then run its checks. The engine exits 0 after an export that
# leaves out the game code, so only a running app proves anything.
set -euo pipefail
cd "$(dirname "$0")/.."
[[ $(uname -sm) == 'Darwin arm64' ]] || { echo 'This build needs a Mac with Apple Silicon.' >&2; exit 2; }
# The usual place on a Mac.
usual=/Applications/Godot_mono.app/Contents/MacOS/Godot
[[ -n ${GODOT:-} || ! -x $usual ]] || GODOT=$usual
export GODOT
: "${GODOT:?Set GODOT to the .NET executable.}"
app='build/Harbor Check.app'
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
sources() { git status --porcelain; git diff; }
before=$(sources)
# The editor loads the scripts that start with the app. In a fresh clone it has none until they are built, and the export would fail.
dotnet build src/Hosts/Desktop/Desktop.csproj >"$work/build.log" 2>&1 || { cat "$work/build.log" >&2; exit 1; }
"$GODOT" --headless --path src/Hosts/Desktop --import >"$work/import.log" 2>&1 || { cat "$work/import.log" >&2; exit 1; }
"$GODOT" --headless --path src/Hosts/Desktop --export-release macOS "$work/Harbor Check.app" >"$work/export.log" 2>&1 \
    && ! grep -Eq '^(SCRIPT |USER )?ERROR:' "$work/export.log" \
    || { cat "$work/export.log" >&2; echo 'The export failed.' >&2; exit 1; }
[[ $(sources) == "$before" ]] || { git status --short >&2; echo 'The export changed the sources.' >&2; exit 1; }
# The notices as a file too, for a person who does not start the app. Only the app itself can say what is in it.
env -i "HOME=$work" PATH=/usr/bin:/bin "$work/Harbor Check.app/Contents/MacOS/Harbor Check" --headless -- --notices "$work/Licences.txt" >"$work/notices.log" 2>&1 && [[ -s $work/Licences.txt ]] \
    || { cat "$work/notices.log" >&2; echo 'The app did not write its notices.' >&2; exit 1; }
mv "$work/Licences.txt" "$work/Harbor Check.app/Contents/Resources/"
# Another file breaks the seal of the export. It is made again in the same way, with the same rights.
codesign --force --sign - --preserve-metadata=identifier,entitlements,flags,runtime "$work/Harbor Check.app" 2>"$work/sign.log" || { cat "$work/sign.log" >&2; exit 1; }
codesign --verify --deep --strict "$work/Harbor Check.app"
APP="$work/Harbor Check.app/Contents/MacOS/Harbor Check" bash tools/scenes.sh
# Only an app that passed takes the place of an earlier one.
mkdir -p build
rm -rf "$app" # Another run may have finished meanwhile. Moving onto it would nest the apps.
mv "$work/Harbor Check.app" "$app"
echo "PACKAGE_OK $app"
echo "Open it with: open '$PWD/$app'"
