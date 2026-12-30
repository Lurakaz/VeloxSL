#!/usr/bin/env bash
# Builds the two .NET files of the LabAPI support, which the server carries inside of it:
#   dotnet/build.sh <SCPSL_Data/Managed of a dedicated server> [more folders with its files]
# They only refer to the game's files, and hold nothing of them. Needs the .NET SDK (for its C# compiler) and Mono or
# Windows (to run the weaver once).
set -euo pipefail
cd "$(dirname "$0")"
managed=$1
shift
out=${OUT:-bin}
work=$(mktemp -d)
trap 'rm -rf "$work"' EXIT
csc=$(ls "$(dirname "$(readlink -f "$(command -v dotnet)")")"/sdk/*/Roslyn/bincore/csc.dll | tail -1)
find_file() { for d in "$managed" "${more[@]}"; do [ -f "$d/$1" ] && { echo "$d/$1"; return; }; done; echo "There is no $1." >&2; exit 1; }
more=("$@")
compile() { dotnet "$csc" -nologo -noconfig -nostdlib+ -deterministic+ -pathmap:"$PWD=/veloxsl" -optimize+ -unsafe+ -langversion:latest -debug- "$@"; }
# The files of 14.2.9 call the game by another name, and lack much of what 15.0 has. They get a bridge of their own.
define=()
bridge=$out
[ -f "$managed/Northwood.SCPSL.dll" ] || { define=(-define:V14); bridge=$out/14.2.9; }
base=(-r:"$(find_file mscorlib.dll)" -r:"$(find_file System.dll)" -r:"$(find_file System.Core.dll)")

mkdir -p "$bridge"
find ../vendor/cecil -name "*.cs" | sort > "$work/cecil.rsp"
compile "${base[@]}" -define:"NET_4_0;NET40" -nowarn:3021,618,3001,3002,3003,1591 -target:exe -out:"$out/VeloxSL.Weaver.exe" @"$work/cecil.rsp" Weaver/*.cs
# The bridge uses members the game keeps to itself.
mono "$out/VeloxSL.Weaver.exe" --open "$managed" "$work/open" "${more[@]}"
refs=()
for f in "$work"/open/*.dll; do refs+=(-r:"$f"); done
find Bridge -name "*.cs" | sort > "$work/bridge.rsp"
compile "${base[@]}" -r:"$(find_file netstandard.dll)" "${refs[@]}" "${define[@]}" -nowarn:8632,649,169,1591,1701,1702,612,618 -target:library -out:"$bridge/VeloxSL.Bridge.dll" @"$work/bridge.rsp"
mono "$out/VeloxSL.Weaver.exe" --public "$bridge/VeloxSL.Bridge.dll" "$managed" "${more[@]}"
ls -l "$out" "$bridge"
