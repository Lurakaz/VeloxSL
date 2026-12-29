#!/bin/bash
# windows.sh [x86-64-v3 | x86-64]: the programs of the package for Windows, made on Linux with clang and MinGW. The standard library
# is built along, so it needs the component rust-src.
. "$(dirname "$0")/flags.sh"
profiles
cd "$ROOT"
export CARGO_TARGET_DIR="$WORK/windows-$LEVEL" RUSTC_BOOTSTRAP=1
export CXX_x86_64_pc_windows_gnu="$HERE/mingw-clang++" CC_x86_64_pc_windows_gnu=x86_64-w64-mingw32-gcc-posix
export AR_x86_64_pc_windows_gnu=x86_64-w64-mingw32-ar CXXFLAGS_x86_64_pc_windows_gnu="$CXX_FLAGS -fprofile-use=$WORK/physx.profdata"
# The C++ library goes into the program, too.
export CXXSTDLIB_x86_64_pc_windows_gnu=static=stdc++ CARGO_TARGET_X86_64_PC_WINDOWS_GNU_LINKER="$HERE/mingw-link"
export CARGO_TARGET_X86_64_PC_WINDOWS_GNU_RUSTFLAGS="$RUST_FLAGS -Ctarget-feature=+crt-static \
-Lnative=$(dirname "$(x86_64-w64-mingw32-g++-posix -print-libgcc-file-name)") -Cprofile-use=$WORK/windows.profdata"
cargo build --release --locked -p sl-server -p sl-overseer -Zbuild-std=std,panic_abort --target x86_64-pc-windows-gnu
ls -l "$CARGO_TARGET_DIR"/x86_64-pc-windows-gnu/release/*.exe
