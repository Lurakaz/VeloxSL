# What the scripts here share. They write to WORK, which is target/packages in this repository unless set.
set -euo pipefail
HERE=$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)
ROOT=$(cd "$HERE/../.." && pwd)
WORK=${WORK:-$ROOT/target/packages}
LEVEL=${1:-x86-64-v3}
case $LEVEL in x86-64-v3 | x86-64) ;; *) echo "x86-64-v3 or x86-64, not $LEVEL"; exit 1 ;; esac
mkdir -p "$WORK"
# With SSE4.2 or fused operations the results of PhysX would have other last digits.
CXX_FLAGS="-march=$LEVEL -ffp-contract=off -U__SSE4_2__ -ffile-prefix-map=$ROOT=veloxsl"
# The programs do not say where they were built.
RUST_FLAGS="-Ctarget-cpu=$LEVEL --remap-path-prefix=$ROOT=veloxsl --remap-path-prefix=$WORK=veloxsl/target/packages"
RUST_FLAGS+=" --remap-path-prefix=${CARGO_HOME:-$HOME/.cargo}=cargo"
SOURCES=$(rustc --print sysroot)/lib/rustlib/src/rust
RUST_FLAGS+=" --remap-path-prefix=$SOURCES=rust --remap-path-prefix=$(realpath -m "$SOURCES")=rust"

# The recorded profiles as the compilers read them. The one of PhysX has the places of its files in it.
profiles() {
    xz -dc "$HERE/profiles/physx.proftext.xz" | sed "s|@ROOT@|$ROOT|g" > "$WORK/physx.proftext"
    llvm-profdata merge -o "$WORK/physx.profdata" "$WORK/physx.proftext"
    # Those with 14.2.9 in their name are of the server for that version.
    for name in rust-x86-64-v3 rust-x86-64 windows; do
        for name in "$name" "$name-14.2.9"; do
            xz -dc "$HERE/profiles/$name.proftext.xz" > "$WORK/$name.proftext"
            llvm-profdata merge -o "$WORK/$name.profdata" "$WORK/$name.proftext"
        done
    done
}
