#!/bin/bash
# record.sh [x86-64-v3 | x86-64 | windows] [15.0 | 14.2.9]: records the profiles anew, which another version of Rust or clang needs. The
# server plays what servers do and counts how often each piece of code runs. As root, with SL_INSTALL and what tools/compare needs, for
# the version of the game in question. With SL_LABAPI, a folder like LabAPI with some plugins, it also counts what they need. SL_INSTALL
# has to be a whole dedicated server then.
#
# `windows` also records on Linux, but with the standard library built along, as in the programs for Windows: the one that comes with the
# compiler gives many functions another flow of control. The names of the functions come from the last run of windows.sh.
FOR=${1:-x86-64-v3}
export SL_GAME=${2:-15.0}
set -- "${FOR/windows/x86-64-v3}"
. "$(dirname "$0")/flags.sh"
cd "$ROOT"
END= FEATURES=()
[ "$SL_GAME" = 14.2.9 ] && END=-14.2.9 FEATURES=(--features v14)
export CARGO_TARGET_DIR="$WORK/record-$FOR$END" CXX=clang++
RAW=$(mktemp -d "$WORK/raw.XXXX")
play() {
    for what in network few dummies ${SL_LABAPI:+plugins}; do unshare -n python3 "$HERE/train.py" "$1" $what; done
}
SERVER=$CARGO_TARGET_DIR/release/sl-server
MORE=()
if [ "$FOR" = windows ]; then
    SERVER=$CARGO_TARGET_DIR/x86_64-unknown-linux-gnu/release/sl-server
    MORE=(--target x86_64-unknown-linux-gnu -Zbuild-std=std,panic_abort,profiler_builtins)
    # What writes the profile is C++ that rust-src does not have. The compiler's own library does.
    ar x --output "$RAW" "$(rustc --print sysroot)"/lib/rustlib/x86_64-unknown-linux-gnu/lib/libprofiler_builtins-*.rlib
    ar crs "$RAW/libprofiler_rt.a" "$RAW"/*Profiling*.o
    export RUSTC_BOOTSTRAP=1 LLVM_PROFILER_RT_LIB="$RAW/libprofiler_rt.a"
fi
RUSTFLAGS="$RUST_FLAGS -Cprofile-generate=$RAW/build" CXXFLAGS="$CXX_FLAGS" \
    cargo build --release --locked -p sl-server "${FEATURES[@]}" "${MORE[@]}"
LLVM_PROFILE_FILE="$RAW/%m.profraw" play "$SERVER"
python3 "$HERE/raw2text.py" "$WORK/$FOR$END.proftext" "$RAW"/*.profraw
if [ "$FOR" = windows ]; then
    BUILT=$WORK/windows-x86-64-v3$END/x86_64-pc-windows-gnu/release
    python3 "$HERE/names.py" "$WORK/$FOR$END.proftext" "$BUILT/deps" "$BUILT/sl-server.exe" sl_server "$WORK/windows-names.proftext"
    xz -9ec "$WORK/windows-names.proftext" > "$HERE/profiles/windows$END.proftext.xz"
    exit
fi
xz -9ec "$WORK/$FOR$END.proftext" > "$HERE/profiles/rust-$FOR$END.proftext.xz"
[ "$FOR$END" = x86-64-v3 ] || exit 0

# The same for the C++ in it, which is PhysX. Its functions are the same everywhere.
CARGO_TARGET_X86_64_UNKNOWN_LINUX_GNU_LINKER="$HERE/profile-link" CXXFLAGS="$CXX_FLAGS -fprofile-generate" RUSTFLAGS="$RUST_FLAGS" \
    cargo build --release --locked -p sl-server
LLVM_PROFILE_FILE="$RAW/physx-%m.profraw" play "$SERVER"
llvm-profdata merge --text -o "$WORK/physx.proftext" "$RAW"/physx-*.profraw
sed "s|$ROOT|@ROOT@|g" "$WORK/physx.proftext" | xz -9ec > "$HERE/profiles/physx.proftext.xz"
