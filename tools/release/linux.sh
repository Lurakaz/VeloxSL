#!/bin/bash
# linux.sh [x86-64-v3 | x86-64]: the programs of the package for Linux
. "$(dirname "$0")/flags.sh"
profiles
cd "$ROOT"
export CXX=clang++ CXXFLAGS="$CXX_FLAGS -fprofile-use=$WORK/physx.profdata"
OUT=$WORK/linux-$LEVEL/release
CARGO_TARGET_DIR="$WORK/linux-$LEVEL" RUSTFLAGS="$RUST_FLAGS -Cprofile-use=$WORK/rust-$LEVEL.profdata" \
    cargo build --release --locked -p sl-server -p sl-overseer
# The server for SCP:SL 14.2.9 comes from the same source.
CARGO_TARGET_DIR="$WORK/linux-$LEVEL-14.2.9" RUSTFLAGS="$RUST_FLAGS -Cprofile-use=$WORK/rust-$LEVEL-14.2.9.profdata" \
    cargo build --release --locked -p sl-server --features v14
cp "$WORK/linux-$LEVEL-14.2.9/release/sl-server" "$OUT/sl-server-14.2.9"
# Ubuntu 22.04 has glibc 2.35, and Debian 12 a newer one.
python3 "$HERE/weaken.py" 2.35 "$OUT/sl-server" "$OUT/sl-server-14.2.9" "$OUT/overseer"
ls -l "$OUT/sl-server" "$OUT/sl-server-14.2.9" "$OUT/overseer"
