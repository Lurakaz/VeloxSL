# Changes for rust-sl

This is [`physx-sys` 0.8.2](https://crates.io/crates/physx-sys/0.8.2), which contains PhysX 4.1.1,
without its examples, build scripts and other files a build does not need. Two files of
`PhysX/physx/source/physxcharacterkinematic/src` differ, both marked with `rust-sl`:

- `CctCharacterController.cpp`: the second try of a move that ran into something too steep undid an
  upward motion it never made, so players dropped by the height of a step. PhysX 5 has the same fix,
  and Unity's PhysX behaves as if it had it.
- `CctCharacterControllerCallbacks.cpp`: the corners of a box are added up in the order Unity's
  build does it. The last bit of the result decides whether a vertical side leans in or out, and so
  whether a player gets onto a crate or stays in front of it.

The test `moves_end_where_the_original_ends_them` in `sl-game` compares both with the original.

## Changes for VeloxSL

All of them are marked with `veloxsl`. The results stay those of PhysX, up to the last digits unless
`veloxsl_set_literal` is on; [`docs/CHANGES.md`](../../docs/CHANGES.md) says how that is checked.

`PhysX/physx/source/physxcharacterkinematic/src`, the part that moves players:

- `CctCharacterController.cpp`, `.h`: a controller hears where static shapes changed and keeps what it
  knows of the rest. It gathers a little more around a move than PhysX, and less often. The triangles
  near a move are found once for all of its passes, four at a time. `sweepUpright` takes the same
  steps as `Gu::sweepCapsuleTriangles`, and skips every triangle that certainly comes later than the
  best one so far. `veloxsl_sphere_cast` answers the question for the floor below a player from the
  same triangles.
- `CctCharacterControllerCallbacks.cpp`: there is room for more than a hundred shapes, and the memory
  for them is not cleared first.
- `CctController.cpp`, `.h`, `CctCharacterControllerManager.cpp`: a controller can do without its actor,
  because nothing in the server asks for that.

Building with MinGW, for Windows programs made on Linux: `PxPreprocessor.h`, `PsWindowsSocket.cpp`,
`PsWindowsThread.cpp`, `build.rs` and `src/lib.rs`.

`src/physx_api.cpp`: a build for processors with AVX2 says so on one without, instead of crashing.
