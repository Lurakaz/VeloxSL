#!/bin/bash
# package.sh <version> <folder of the programs> <out folder>: the packages, from what linux.sh and windows.sh made. The folder has
# linux-x86-64-v3, linux-x86-64, windows-x86-64-v3 and windows-x86-64 in it.
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
ROOT=$(cd "$HERE/../.." && pwd)
VERSION=$1
PROGRAMS=$(realpath "$2")
mkdir -p "$3"
OUT=$(realpath "$3")
TEMP=$(mktemp -d)
python3 "$HERE/third_party.py" "$TEMP/THIRD-PARTY.txt"
one() {
    # <package> <folder of its programs> <name of the server> <name of the launcher>
    local folder=$TEMP/$1
    mkdir "$folder"
    cp "$PROGRAMS/$2/$3" "$PROGRAMS/$2/$4" "$ROOT/LICENSE" "$TEMP/THIRD-PARTY.txt" "$folder/"
    sed "s/@VERSION@/$VERSION/g; s/@SERVER@/$3/g; s/@LAUNCHER@/$4/g" "$HERE/INSTALL.txt" > "$folder/INSTALL.txt"
}
for level in x86-64-v3 x86-64; do
    [ $level = x86-64 ] && more=-older-processors || more=
    one "VeloxSL-$VERSION-linux$more" linux-$level sl-server overseer
    tar -C "$TEMP" --owner=0 --group=0 -czf "$OUT/VeloxSL-$VERSION-linux$more.tar.gz" "VeloxSL-$VERSION-linux$more"
    one "VeloxSL-$VERSION-windows$more" windows-$level sl-server.exe overseer.exe
    sed -i 's/$/\r/' "$TEMP/VeloxSL-$VERSION-windows$more"/*.txt
    rm -f "$OUT/VeloxSL-$VERSION-windows$more.zip"
    (cd "$TEMP" && zip -q9r "$OUT/VeloxSL-$VERSION-windows$more.zip" "VeloxSL-$VERSION-windows$more")
done
ls -l "$OUT"
