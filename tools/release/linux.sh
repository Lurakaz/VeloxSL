#!/bin/bash
# linux.sh [x86-64-v3 | x86-64]: the programs of the package for Linux
. "$(dirname "$0")/flags.sh"
profiles
cd "$ROOT"
CARGO_TARGET_DIR="$WORK/linux-$LEVEL" CXX=clang++ CXXFLAGS="$CXX_FLAGS -fprofile-use=$WORK/physx.profdata" \
    RUSTFLAGS="$RUST_FLAGS -Cprofile-use=$WORK/rust-$LEVEL.profdata" \
    cargo build --release --locked -p sl-server -p sl-overseer
# Ubuntu 22.04 has glibc 2.35, and Debian 12 a newer one.
python3 "$HERE/weaken.py" 2.35 "$WORK/linux-$LEVEL/release/sl-server" "$WORK/linux-$LEVEL/release/overseer"
ls -l "$WORK/linux-$LEVEL/release/sl-server" "$WORK/linux-$LEVEL/release/overseer"
