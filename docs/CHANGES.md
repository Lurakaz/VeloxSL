# What VeloxSL changes

VeloxSL 1.0.0 is [rust-sl 1.6.0](https://github.com/rustsl-labs/rust-sl) (commit `21f20d2`) by TryPr0x with the parts below
rebuilt or added. The rules of the game, the data, the protocol, the console, the configuration and the plugin API Patina are rust-sl's. The history of
this repository has rust-sl 1.4.2 and 1.6.0 as they were, so `git diff` against them shows every change.

- [Rebuilt to be fast](#rebuilt-to-be-fast)
- [Plugins made for LabAPI](#plugins-made-for-labapi)
- [Exploits](#exploits)
- [Bugs](#bugs)
- [Why the game stays the same](#why-the-game-stays-the-same)
- [What is different after all](#what-is-different-after-all)

## Rebuilt to be fast

| Part | rust-sl | VeloxSL |
|---|---|---|
| **Walking through the map**<br>`crates/sl-physics`, `vendor/physx-sys` | Whenever anything in the scene moves, and in a round some door always does, PhysX collects the triangles of the map around every player anew. Every step is tested against all of them, and looking for the floor searches the scene once more. | Every player knows what changed near him, and nothing else counts. The triangles around him are found once. A step first works out how soon each of them could be hit at the earliest, and only looks at those that can come first. The floor is looked for in what is known already. |
| **Players who are moved**<br>`crates/sl-game/src/layout/geometry.rs` | After a respawn or a teleport the server checks a long way at once, against everything in the box around it. It stops for up to 70 milliseconds then, with ten players at a time. | Only what the way itself touches, piece by piece. |
| **Position updates**<br>`crates/sl-game/src/movement.rs` | For every pair of players, one after the other: who sees whom, and what is new? With 100 players that is 9,900 pairs in every frame. | One player against the whole crowd at once, from lists made for the processor's vector instructions. What a player looks like from outside is packed once instead of 99 times. |
| **Objects**<br>`crates/sl-core` | Search trees for objects, components and connections, and a look at every object in every frame. | Direct maps, and only the objects that changed. |
| **Things at rest**<br>`crates/sl-game/src/touched.rs`, `sleepers.rs` | Items on the ground, bodies, doors and lockers are gone through in every frame. | They cost nothing until something happens to them. |
| **Animation for the hit boxes**<br>`movement/animator.rs`, `layout/rigs.rs` | Parameters are looked up by name and every blend is worked out anew. | Places instead of names, and nothing is worked out again that did not change. |
| **Where is who**<br>`layout.rs`, `layout/elevators.rs`, `pocket.rs`, `hazards.rs` | Nearest waypoint, elevators, pocket dimension and dangerous zones: a search for every player and every question. | The last answer, for as long as it certainly holds. |
| **Network**<br>`crates/sl-netlib` | A task of its own that sends what has gathered every 5 ms, with one call to the system per datagram. | The messages of a frame leave together at its end, 64 datagrams per call on Linux. When the network is slower than the server, datagrams wait instead of being thrown away. |
| **Preparing the map**<br>`crates/sl-physics`, `crates/sl-game/src/world.rs` | The shape of a door, an item or a body is prepared when a player first comes near one, and the frame waits for it. | All of it in the background right after the start. |
| **Memory**<br>`crates/sl-server` | The allocator of the system. | [mimalloc](https://github.com/microsoft/mimalloc). |
| **The build**<br>`tools/release` | The usual release build. | The compiler gets to know from a recorded round which code runs how often, for Rust and for PhysX. There is a build for processors with AVX2 and one for all others. |

`vendor/physx-sys/RUST-SL.md` lists what changed inside PhysX.

## Plugins made for LabAPI

New, and in no way part of rust-sl: [LABAPI.md](LABAPI.md) says what works and how. The Rust side is `crates/sl-dotnet` and
`crates/sl-game/src/plugins/lab`, the .NET side is `dotnet`. Without such a plugin none of it is loaded.

## Exploits

VeloxSL was attacked for days: by clients that send garbage, sensible messages at the wrong time and too many of both, and by plugins that call
everything with everything. What came out of that is fixed, and has a test:

| Somebody with a changed game could | Now |
|---|---|
| stop the server for everybody, or for long enough to be noticed | There is a limit to what one message and one client can cost. |
| use up its memory, or fill its log | Unfinished messages, lists and lines in the log have a limit. |
| double items, block those of others from afar, or hit somebody several times with one blow | Every request is checked against what the player has and where he is, and counts once. |
| learn where players are whom he cannot see | What the server says about them does not hold their place. |
| search and pick things up faster than others | There is a limit to that, too. |
| try passwords of the Remote Admin panel without end | After some wrong ones it takes a while, however often he connects again. |
| write reports that look different to the staff than they are | Reports are plain text. |

Besides, somebody without the password could keep the port for remote queries busy, a plugin's command had more rights than the player who used it, and the
commands for the server list (those with `!`) did not ask for the permission to use the console.

How any of this worked is not written down here on purpose.

## Bugs

These came up while VeloxSL was compared with the code of the official server for LabAPI's events. Now it does what that does.

| | What rust-sl 1.6.0 does |
|---|---|
| **Effects** | Bleeding, hemorrhage, asphyxiation, barbed wire and decontamination hurt nobody if an admin gives them. Exhaustion takes no stamina at first, and anomalous regeneration does not fill the shield. |
| **Phones** | Players do not learn that one rings. |
| **Jailbirds** | One that lies on the floor is sent in a way the game cannot read. |
| **Roles** | Admins can make flamingos outside of Christmas, when the game has none. Whoever gets a role of the MTF from an admin belongs to the first unit instead of the latest. |
| **Joining** | If many join at the same moment, more get in than there are places. |
| **Hints** | Those that the game itself translates do not appear. |
| **Reloading** | What the games of the players know of the settings, like the reasons for bans in the panel, stays as it was after `reload config`. |
| **C.A.S.S.I.E.** | A long text with many glitches gets larger than a message may be. |
| **Console** | Messages of PhysX go past the log, with paths from the computer it was built on. |
| **Its own plugins** | Some events do not come: for candies, for looking at SCP-1509, for what somebody keeps when he escapes, and for the last victim of SCP-106. |

## Why the game stays the same

**Rounds that can be repeated, bit by bit.** `crates/sl-game/src/golden.rs` and `golden/garbage.rs` play rounds in which nothing is left to chance. In
two of them up to 100 clients walk recorded paths, talk, open doors, pick things up and drop them, while dummies shoot and use abilities and an
admin starts waves, the warhead and decontamination. In the other 21 clients send all kinds of messages, sensible ones and garbage. In every frame the
test writes down every message to every client and the place of every object. With six of the things above fixed in rust-sl 1.6.0 as well, it and
VeloxSL give the same in all 23 rounds: 18,700 frames and 1,066 MB of messages, and not one bit differs. [`tools/compare`](../tools/compare) has
what it takes to repeat that.

**The last digit.** For that comparison (`LITERAL=1`) VeloxSL looks at a player's surroundings at the same moments as PhysX does by itself. In
the programs you download it does so less often. That changes the order in which numbers are added up, and with it the last digits of a position.
So a second check (`CHECK=1`) works out every step twice, VeloxSL's way and PhysX's own way. Of 330,592 steps, 51 ended more than a millimeter
apart, or with another contact. In 48 of those the player stands exactly on an edge, where PhysX itself gives the other result if he stands a few
hundredths of a millimeter to the side. That leaves 3. For comparison: rust-sl ends up more than a centimeter from the original server in 0.05% of the
steps, which is about 165 of as many.

**The tests.** All 803 tests of rust-sl and of the new parts pass on Linux, and 800 on Windows (under Wine, without the three
examples of the documentation).

## What is different after all

- Positions can differ in the last digits, as described above.
- The messages are the same apart from the fixed bugs, but there are fewer datagrams, and they leave at the end of a frame.
- VeloxSL takes about 30 MB more memory than rust-sl, because everything is prepared at the start.
- The log has one more line at the start, with the version of VeloxSL.
- The crates keep the version of rust-sl, 1.6.0, because plugins check it. Plugins made for rust-sl 1.6.0 work as they are.
