#!/usr/bin/env bash
# tools/labapi-tests.sh <dedicated server> <SCP Secret Laboratory> [filter] [jobs]
#
# Runs the tests of the game with LabAPI and its plugins listening: `<dedicated server>` is a folder with SCPSL_Data, `<SCP Secret
# Laboratory>` the folder with LabAPI/plugins/global. VeloxSL must have run with both once, because it prepares the game's files then.
# There is one .NET runtime per process, so every test has a process of its own. The plugins need a map from the start, which some tests do
# not expect: those that fail with nothing but the map, too, do not count.
set -euo pipefail
cd "$(dirname "$0")/.."
export SL_LAB=1 SL_DOTNET="$(realpath "$1")" SL_DOTNET_APP="$(realpath "$2")"
filter=${3:-.} jobs=${4:-$(nproc)}
results=$(mktemp -d)
trap 'rm -r "$results"' EXIT
tests=$(cargo test -p sl-game --lib --no-run --message-format=json | sed -n 's/.*"executable":"\([^"]*\)".*/\1/p' | tail -1)
one() {
    local log="$2/${3//:/_}.log" run=(timeout 300 "$1" --exact "$3" --nocapture --test-threads 1)
    if ! "${run[@]}" > "$log" 2>&1 && SL_LAB=map "${run[@]}" > "$log.map" 2>&1; then
        echo "failed: $3"
        grep -a "panicked" -A3 "$log" | head -8 || true
        echo "$3" >> "$2/failed"
    fi
}
export -f one
(cd crates/sl-game && "$tests" --list 2> /dev/null | sed -n 's/: test$//p' | grep -E "$filter" | xargs -P "$jobs" -I{} bash -c 'one "$@"' _ "$tests" "$results" {})
if [ -e "$results/failed" ]; then
    echo "$(wc -l < "$results/failed") tests failed"
    exit 1
fi
echo "all fine"
