# Architecture

rust-sl reimplements the SCP: Secret Laboratory 15.0 dedicated server. Behaviour is taken from
the decompiled game assemblies (mostly `Northwood.SCPSL`, `Mirror` and `LiteNetLib4Mirror`) and
from values extracted from the game's assets (see [`data/README.md`](../data/README.md)).

## Crates

| Crate | Role | Original counterpart |
|---|---|---|
| `sl-netlib` | LiteNetLib protocol: UDP, channels, ACKs, merging, fragmentation, MTU, A2S | `LiteNetLib4Mirror/LiteNetLib*` |
| `sl-mirror` | Mirror wire format: `NetworkWriter`/`NetworkReader`, compression, batching, message IDs | `Mirror` |
| `sl-core` | Server-side Mirror runtime: connections, spawning, observers, SyncVars, RPCs | `NetworkServer`, `NetworkIdentity` |
| `sl-auth` | Preauth (challenge, ECDSA, bans, whitelist, rate limiting) and central auth | `CustomLiteNetLib4MirrorTransport`, `CentralAuth` |
| `sl-config` | Config files and the dedicated server folder layout | `GameCore.ConfigFile` |
| `sl-physics` | PhysX 4.1 scene for capsules, queries, ragdolls and pickups | Unity physics |
| `sl-game` | Game logic: roles, SCPs, items, rounds, warhead, decontamination and the rest | `Northwood.SCPSL` |
| `sl-server` | The binary: arguments, startup, main loop, wiring | `CustomNetworkManager`, `ServerConsole` |
| `sl-plugin` | The SDK of plugins: events, handles, commands, timers, settings | `LabApi` |
| `sl-plugins` | Loads plugin libraries and runs their handlers | `LabApi.Loader` |
| `sl-dotnet` | VeloxSL: starts the .NET runtime of the dedicated server, for plugins made for LabAPI | `UnityPlayer` |

## Two versions of the game

There is one source for both servers. The feature `v14` of the crates makes the one for SCP:SL 14.2.9, and without it, it is the one for 15.0:

- **Code.** `crate::V14` is a constant, so `if crate::V14 { … }` costs nothing and both sides are always compiled. `#[cfg]` is only used where a type or a
  whole file is missing in one version.
- **Data.** `data` is from 15.0 and `data/14.2.9` from 14.2.9, both made with [`tools/asset-dump`](../tools/asset-dump).
- **Tests** run for both. Where the numbers differ, they say `by_version(<14.2.9>, <15.0>)`, and what 14.2.9 does not have is ignored there.
- **Plugins for LabAPI.** `dotnet/build.sh` makes one bridge for each version, against the DLLs of that version. In C# the difference is `#if V14`.
- **The launcher** looks for `SCPSL_Data/Managed/Northwood.SCPSL.dll`, which only 15.0 has, and starts `sl-server` or `sl-server-14.2.9`.

```sh
cargo test -p sl-game                      # 15.0
cargo test -p sl-game --features v14       # 14.2.9
```

## Plugins

The plugin API is called Patina, and [`PLUGINS.md`](PLUGINS.md) is the guide for authors. This is how it
works inside.

Rust has no stable ABI, so a plugin and the server only share C functions and bytes. A plugin
exports one static, `RUSTSL_PLUGIN`, with the functions that create, call and destroy it. Events,
calls and answers cross the border encoded with `postcard`.

- **Events.** The macros `tell!`, `allowed!` and `ask!` in `sl-game/src/plugins.rs` show an event
  to the plugins. They first look at a table of the events somebody listens to, so the others cost
  one lookup. An event has a number made from its name and its fields; a server and a plugin that
  disagree about one event still work with all others.
- **Calls.** A handle is a number, like a `netId` or a serial. Questions run at once on
  `plugins::Access`. Changes wait in a queue until the game is done with what it is doing, because
  a handler that kills a player in the middle of a shot would pull the floor from under it.
- **Watched events.** Some changes have no single place in the code, like entering a room.
  `plugins/watch.rs` compares them with the last frame, and only if a plugin listens.
- **Unsafe code** is in `sl_plugin::abi` and `sl-plugins`. The game itself forbids it.

`tools/plugin-events.py` runs the tests of `sl-game` with a plugin that listens to everything, and
then cancels every event in turn to see that what comes after it does not happen.

## Plugins made for LabAPI

[`LABAPI.md`](LABAPI.md) says what works. This is how it works inside.

- **The game's files.** `dotnet/Weaver` writes a copy of the game's DLLs in which everything that would talk to the engine or to the
  original server calls `dotnet/Bridge` instead. A class of the bridge says with `[On(typeof(...))]` whose methods it takes over, and
  with `[Replace]` or `[Before]` which. The server has both files inside and starts itself as a second process for this, once per version of
  the game and of VeloxSL (`crates/sl-dotnet/src/lib.rs`).
- **The runtime** is the Mono of the dedicated server, loaded as a library (`crates/sl-dotnet/src/mono.rs`). It runs in the thread of the game.
- **Copies.** The bridge has an object of the game's own class for every player, item, door and so on, made from the prefabs in the game's files.
  In every frame, and before every event, the server tells what is new about them (`plugins/lab.rs`, `dotnet/Bridge/Game/Copies.cs`).
- **Acts.** What a plugin does to a copy becomes a call of Patina, or one of the acts in `plugins/lab/acts.rs` if Patina has none for it. Changes happen at
  once when the game is not in the middle of something. Otherwise they wait in the queue Patina has for this.
- **Events** are Patina's and a few more. `dotnet/Bridge/Events` makes LabAPI's out of them.
- **Patches.** Harmony changes methods of the game. If the server has its own code for one, the bridge notices the patch
  (`Game/Patched.cs`), and the server asks when it gets to that point: the points are in `plugins/lab/points.rs`.
- **Tests.** Every test of `sl-game` can run with real plugins that listen: `tools/labapi-tests.sh`.

## Protocol reference

### LiteNetLib

- `ProtocolId` is 13.
- The first header byte holds the packet property in bits 0–4, the connection number in bits 5–6
  and the fragmented flag in bit 7.
- Mirror channels map to LiteNetLib delivery methods as configured on the `Loader` prefab
  (`data/network_manager.json`). There are six channels:

  | Channel | Delivery method |
  |--:|---|
  | 0 | ReliableOrdered |
  | 1 | Unreliable |
  | 2 | Sequenced |
  | 3 | ReliableSequenced |
  | 4 | ReliableUnordered |
  | 5 | ReliableOrdered |

  The LiteNetLib channel ID is `channelNumber * 4 + deliveryMethod`.
- Transport settings from the prefab:

  | Setting | Value |
  |---|--:|
  | Port | 7777 |
  | `updateTime` | 5 ms |
  | `pingInterval` | 1000 ms |
  | `disconnectTimeout` | 5000 ms |
  | `reconnectDelay` | 1200 ms |
  | `maxConnectAttempts` | 22 |

- LiteNetLib `NetDataWriter` strings are a `u16` of byte length + 1, with 0 meaning empty.

### Mirror

- **Connection ID:** the LiteNetLib peer ID + 1.
- **Message ID:** `(ushort) GetStableHashCode(typeof(T).FullName)`. The hash is
  `h = 23; for each UTF-16 char c: h = h * 31 + c`, with `i32` wrapping arithmetic.
- **Batches:** an `f64` little-endian timestamp, then repeated `[VarUInt length][message]`. Each
  message is a `u16` ID followed by its payload.
- **Strings:** a `u16` of byte length + 1, with 0 meaning `null`.
- **Byte arrays** (`WriteBytesAndSize`): a `u32` of count + 1, with 0 meaning `null`.
- **Player prefab:** asset ID `3816198336`, with 24 `NetworkBehaviour`s (see
  `data/prefabs.json`).

### Authentication

- The version check expects major 15, minor 0, revision 0 (`GameCore/Version.cs`).
- Preauth tokens are signed with SHA-256 with ECDSA, over the UTF-8 string
  `"{userId};{flags};{region};{expiration}"`. They are verified with the central server's
  public key (PEM).
