# Comparing servers

Measures two or more servers for SCP:SL that take the arguments of rust-sl, on one machine and in turns. The results in the
[README](../../README.md#results) come from here, and [`RESULTS.md`](RESULTS.md) has all of them.

| Test | What happens | What is measured |
|---|---|---|
| `players` | 1 to 200 clients join over the network like the game does. They walk through the whole facility, with every door open, and tell the server their position 60 times a second. Everyone gets the positions of those he can see. | Processor time, length of the frames, memory. At the clients: how many datagrams and bytes arrive, and how old a position is by then. |
| `respawns` | 100 of these clients, with a ping of 50 ms. Every two seconds ten of them get a new role and a new place while they walk. | The longest frames |
| `dummies` | The benchmark of rust-sl in [`tools/bench`](../bench), unchanged: dummies walk, shoot, use items and use abilities, without a network. | Processor time, length of the frames, memory |
| `start` | The server starts, and nobody joins. | Time until it waits for players, and memory ten seconds later |

`run.py` runs every test for each server, one after the other, turns the order around in the next round, and `report.py` shows the
medians. Whatever else slows the machine down then does so for all of them.

What it does not say: the clients are on the same machine, so there is no internet in between. They walk, but only the dummies shoot.
The frames are counted with a probe of the kernel, which costs both servers the same few microseconds.

## Running it

You need Linux, root, Rust, Python 3, `binutils`, `iproute2`, a folder of the dedicated server (only its `ConfigTemplates` are used) and a
machine that has nothing else to do.

```sh
cd tools/compare
cargo build --release --manifest-path swarm/Cargo.toml
mkdir -p work
# The ways the clients walk: recorded with the game's own movement and collisions. Takes some minutes, once.
PATHS=$PWD/work/paths.bin PLAYERS=250 cargo test --release -p sl-game record_paths -- --ignored

export SL_INSTALL="<SCP Secret Laboratory Dedicated Server>"
python3 run.py work/results /path/to/rust-sl /path/to/veloxsl --rounds 5
python3 report.py work/results
```

The names of the two programs are what the tables call them. A single test, here with a network that is slower than usual:

```sh
unshare -n python3 players.py /path/to/veloxsl 100 work/one.json --link 50mbit
```

`swarm` is the clients. It only talks to a server on the same machine, and only to one with `online_mode: false`. With `SL_GAME=14.2.9`
they are clients of that version. Its map is another one, so record the ways with `--features v14`, too.

## Comparing the game itself

`crates/sl-game/src/golden.rs` and `golden/garbage.rs` play rounds that are the same every time, and write a line for every frame with a hash of
everything that every client was sent and of the place of every object. Two versions of the server that behave the same give the same files.

`rust-sl-1.6.0.patch` adds these tests to rust-sl 1.6.0. It also fixes six of its bugs the way VeloxSL does, because one step that is
different changes everything after it: what phones say, how a Jailbird lies on the floor, flamingos outside of Christmas, what is sent about players
somebody cannot see, requests for things out of reach, and effects that hurt.

```sh
git worktree add --detach /tmp/before "$(git log --format=%h --grep '^rust-sl 1.6.0 (21f20d2) unchanged')"
git -C /tmp/before apply "$PWD/rust-sl-1.6.0.patch"
(cd /tmp/before && cargo test --release -p sl-game --no-run)     # says where the test program is
cargo test --release -p sl-game --no-run
./rounds.sh <that test program> /tmp/one work/paths.bin
./rounds.sh <this test program> /tmp/two work/paths.bin
diff -r /tmp/one /tmp/two && echo the same
```

[`docs/CHANGES.md`](../../docs/CHANGES.md#why-the-game-stays-the-same) says what `LITERAL` in there is for. With `CHECK=1` in its place, the tests compare
every step of every player with PhysX's own way.
