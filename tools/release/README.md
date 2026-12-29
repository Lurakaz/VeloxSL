# How the packages are made

| Script | What it does | What it needs |
|---|---|---|
| `linux.sh [x86-64-v3 \| x86-64]` | The programs for Linux | Rust, clang, `llvm-profdata`, `xz`, Python 3 |
| `windows.sh [x86-64-v3 \| x86-64]` | The programs for Windows, made on Linux | MinGW (`g++-mingw-w64-x86-64-posix`) and Rust's component `rust-src`, too |
| `package.sh <version> <programs> <out>` | The packages, with the licenses of everything in them | `zip` |
| `record.sh [x86-64-v3 \| x86-64 \| windows]` | Records the profiles anew | What [`tools/compare`](../compare) needs, and for plugins `SL_LABAPI`: a folder like `LabAPI` with some of them |

`x86-64-v3` is for processors with AVX2 (Intel since 2013, AMD since 2015), and `x86-64` for all others.

**The profiles.** The compiler makes better decisions if it knows how often each piece of code runs. `profiles` has that, recorded while the
server was playing with network players, dummies and plugins for LabAPI. It makes the server about a tenth faster. The names in it depend on the version of the
compiler: these are from Rust 1.97.0 (with `--ignore-rust-version`, because a library asks for 1.98) and clang 18. With another version the build still
works, but does not recognise most of it. Then record the profiles again.

**PhysX** is built with clang on both systems, without SSE4.2 and fused operations: with them it takes other shortcuts, and players would end
up somewhere else in the last digits.

**Older systems.** The programs for Linux start on glibc 2.35 and newer (Ubuntu 22.04, Debian 12), wherever they were built. That is what
`weaken.py` is for.
