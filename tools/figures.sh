#!/bin/bash
# Print the figures of docs/figures.md. Each kind has a process of its own, so its peak memory is its own.
# Close other programs first. The numbers belong to this machine.
set -euo pipefail
cd "$(dirname "$0")/.."
dotnet build src/Hosts/Headless -c Release -v quiet
errors=$(mktemp)
trap 'rm -f "$errors"' EXIT
for kind in runs save idle records length world; do
    echo "== $kind"
    run=(dotnet src/Hosts/Headless/bin/Release/net11.0/Headless.dll figures "$kind" .)
    # .NET does not know the peak on macOS, so the system's own tool measures it there.
    if [[ $(uname) == Darwin ]]; then
        /usr/bin/time -l "${run[@]}" 2> "$errors" || { cat "$errors" >&2; exit 1; }
        awk '/maximum resident set size/ { printf "Peak memory of this process: %.0f MiB.\n", $1 / 1048576 }' "$errors"
    else
        "${run[@]}"
    fi
done
