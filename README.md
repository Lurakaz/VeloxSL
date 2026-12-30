# VeloxSL

<p align="left">
  <a href="https://github.com/Lurakaz/VeloxSL/releases/latest"><img alt="Download" src="https://img.shields.io/github/v/release/Lurakaz/VeloxSL?label=download&color=7c3aed&style=for-the-badge"></a>
  <img alt="Game" src="https://img.shields.io/badge/SCP%3A%20Secret%20Laboratory-14.2.9%20%7C%2015.0%20beta-ef4444?style=for-the-badge">
  <img alt="Runs on" src="https://img.shields.io/badge/runs%20on-Windows%20%7C%20Linux-0ea5e9?style=for-the-badge">
  <a href="docs/LABAPI.md"><img alt="Plugins" src="https://img.shields.io/badge/plugins-LabAPI-f59e0b?style=for-the-badge"></a>
  <a href="https://github.com/rustsl-labs/rust-sl"><img alt="Built on" src="https://img.shields.io/badge/built%20on-rust--sl%201.6.0-64748b?style=for-the-badge"></a>
  <a href="LICENSE"><img alt="License" src="https://img.shields.io/badge/license-CC%20BY--NC--SA%204.0-16a34a?style=for-the-badge"></a>
</p>

**VeloxSL is a dedicated server for SCP: Secret Laboratory, rebuilt to be fast,** for **14.2.9** and for the **15.0 public beta**. It takes the
place of the official server's program, speaks the same language as the game, and runs the plugins you already have: those made for LabAPI.

> ✅ **Measured against rust-sl 1.6.0, the server it is built on,** with 100 players connected over the network: VeloxSL needs **11.5% of one
> processor core instead of 29%**. Others see you move **after 18 milliseconds instead of 24** in the worst of a hundred cases. When
> players respawn, the longest frame is **18 milliseconds instead of 67**. A normal one takes 17.

> 🧩 **Plugins made for LabAPI run on it as they are,** also CedMod, and also those that change the game's code. rust-sl cannot load them.
> [Which ones work, and what they cost](docs/LABAPI.md)

> 🧪 **All numbers here are from test runs with simulated players as of 12/30/2026**, not from a real server with real players.
>
> **VeloxSL is vibecoded:** what is new in it was written with AI (Claude).

**It is built on [rust-sl](https://github.com/rustsl-labs/rust-sl) by [TryPr0x](https://trypr0x.lol).** The rules of the game, the maps, the
items and the protocol are rust-sl's work. VeloxSL replaces the machinery underneath: how players move through the map, how the server works out who
sees whom, how it talks to the network, and how the program is compiled. It adds the plugins and the server for 14.2.9, and fixes exploits and bugs.

<p align="center">
  <img alt="Three charts, rust-sl and VeloxSL: the work for the server and the delay until others see you move, both with 1 to 200 players, and the longest stop while players respawn" src="docs/results.png" width="860"><br>
  <sub>Both servers on the same machine, in turns. Less is better everywhere.</sub>
</p>

## Before you use it

- **Nobody has played on it with the real game yet.** For 15.0 it sends what rust-sl sends, which was checked message by message. For 14.2.9 the game's own
  code has read everything it sends. Neither is the same as playing.
- **The server for 14.2.9 is the newer of the two.** rust-sl has none for that version, so there was nothing to compare it with.
  [How it was checked](docs/CHANGES.md#the-server-for-1429)
- **Plugins for EXILED do not run on it.** Those for LabAPI do, if they are made for the version of your server.
- **Plugins were tried with a .NET runtime built from Unity's public source,** because the one that comes with the game's server was not at hand.
- **It can be in the public server list if Northwood agrees.** You ask for that [the same way as with rust-sl](https://github.com/rustsl-labs/rust-sl#public-server-list).
  Nobody has tried it with VeloxSL. Until then, players join with *Direct Connect*.
- **Only for SCP:SL 14.2.9 and 15.0** (public beta).
- **For non-commercial use only**, like rust-sl.

## Results

**Players over the network.** Each of them is a client of its own that joins, walks through the facility and tells the server its position 60 times
a second.

| Players | Processor time, % of one core | | Until others see you move, worst 1 of 100 | |
|--:|--:|--:|--:|--:|
| | rust-sl | **VeloxSL** | rust-sl | **VeloxSL** |
| 1 | 4.7 | **2.0** |  |  |
| 20 | 9.3 | **3.9** | 21 ms | **14 ms** |
| 50 | 15.2 | **6.5** | 22 ms | **15 ms** |
| 100 | 29.2 | **11.5** | 24 ms | **18 ms** |
| 200 | 50.4 | **22.9** | 28 ms | **20 ms** |

**Respawns.** 100 of these players, and every two seconds ten of them get a new role. rust-sl stops for 67 milliseconds, and five times in 20 seconds
for longer than 25. VeloxSL's longest frame takes 18 milliseconds, where 17 are normal.

**rust-sl's own benchmark.** Dummies walk, shoot, use items and use abilities, without a network.

| Dummies | Processor time, % of one core | | Frames per second | |
|--:|--:|--:|--:|--:|
| | rust-sl | **VeloxSL** | rust-sl | **VeloxSL** |
| 10 | 8.4 | **5.3** | 60 | **60** |
| 25 | 11.2 | **5.9** | 60 | **60** |
| 50 | 20.0 | **9.5** | 60 | **60** |
| 100 | 30.3 | **15.6** | 60 | **60** |

**With LabAPI plugins** there is the .NET runtime and what the plugins themselves do. rust-sl has nothing to compare that with.

| Players | VeloxSL without a plugin, % of one core | with a plugin that does next to nothing | with CedMod |
|--:|--:|--:|--:|
| 20 | 3.9 | 6.2 | 14.2 |
| 50 | 6.5 | 12.0 | 29.5 |
| 100 | 11.5 | 15.2 | 40.0 |

**The server for 14.2.9** needs about as much as the one for 15.0: 14.1 and 12.7% of a core with 100 players, 24.0 and 24.4% with 200, measured in
turns. It takes 40 MB less memory. rust-sl has none for that version, so there is nothing else to compare it with.

**What does not get better:** both start in 0.2 seconds, and VeloxSL takes about 30 MB more memory (248 instead of 221 MB with 100 players), because
it prepares the whole map at the start.

<sub>How it was measured: both servers on the same virtual machine with two cores, in turns, three times each, and the numbers are medians.
The machine is shared, so the processor time varies by up to a half between rounds, but in all 18 pairs of runs with network players rust-sl needed
at least 1.7 times as much. The clients ran on the same machine, so there was no internet in between.
[Every single run](tools/compare/RESULTS.md).</sub>

## Install

1. **Get the dedicated server** from Steam (*SCP: Secret Laboratory Dedicated Server*, for 15.0 its public beta branch). VeloxSL needs its
   configuration files, and its .NET files if you have plugins for LabAPI.
2. **Download the package for your system** from [Releases](https://github.com/Lurakaz/VeloxSL/releases/latest) and copy the three programs in it into the folder of the dedicated server:

   | Your server | Package |
   |---|---|
   | **Windows** | `VeloxSL-1.0.0-windows.zip` |
   | **Linux** | `VeloxSL-1.0.0-linux.tar.gz` |
   | A processor without AVX2 (Intel before 2013, AMD before 2015) | the same with `-older-processors` |

   If you take the wrong one, it says so when it starts. Linux needs glibc 2.35 or newer (Ubuntu 22.04, Debian 12).
3. **Start `overseer`** in that folder and give it the port, usually `7777`. It sees which version of the game the folder has, starts the server
   for it, shows its console, and starts it again if it crashes. On Linux: `./overseer 7777`.

It uses the configuration and the plugins of the official server, in the same place (`%AppData%\SCP Secret Laboratory` on Windows,
`~/.config/SCP Secret Laboratory` on Linux). To go back, start LocalAdmin as before. Nothing of the official server is changed.

`sl-server -port7777` starts the server without the launcher, and `sl-server-14.2.9 -port7777` the one for that version. Their other arguments are those of
rust-sl: [quick start](https://github.com/rustsl-labs/rust-sl#quick-start).

## Plugins

| Made for | Runs |
|---|---|
| **LabAPI**, also with Harmony | Yes, those for the version of your server. They stay in `LabAPI/plugins`, with their settings. [Which ones were tried, and what does not work](docs/LABAPI.md) |
| **CedMod** | Yes. It was tried against a stand-in for its panel. |
| **rust-sl**, in Rust or C# | Yes, [like there](docs/PLUGINS.md), on both versions |
| **EXILED** | No |

If there is no plugin for LabAPI, .NET is not even started, and the server is as fast and as small as in the tables above.

## What makes it faster

| Part | What is different |
|---|---|
| **Walking** | The server moves every player through the map with PhysX, like the game, sixty times a second. VeloxSL finds the walls and floors around a player once instead of anew in every step, and only tests those he can reach. |
| **Who sees whom** | 100 players are 9,900 pairs in every frame. VeloxSL compares one player with the whole crowd at once, and packs what others see of him once instead of 99 times. |
| **Things at rest** | Items, bodies, doors and lockers that nobody touches cost nothing. |
| **Network** | Everything that happens in a frame leaves together. Players get 62 packets a second instead of about 105, with the same content, and get it earlier. |
| **No stops** | The whole map is prepared at the start, and a player who respawns no longer holds up the server. |
| **The program itself** | The compiler knew from a recorded round what matters, and there is a build for newer processors. |

Everything in detail: **[docs/CHANGES.md](docs/CHANGES.md)**.

## Exploits and bugs

VeloxSL was tested with garbage, with sensible messages at the wrong time, and with far too many of both. Somebody with a changed game could stop
rust-sl, double items, or keep others from picking something up. That is fixed, and so are some things that rust-sl does differently from the official
server. [The list](docs/CHANGES.md#exploits)

## Is it still the same game?

Yes, and that was checked, not assumed. The same 23 rounds were played on rust-sl 1.6.0 and on VeloxSL, with up to 100 clients who walk, talk and open
doors, with dummies who shoot, and with clients who send garbage. Every message to every client and the place of every object were the same, bit by
bit, in all 18,700 frames, once rust-sl had the same six bugs fixed. How that works, and where the last digit can still differ:
[docs/CHANGES.md](docs/CHANGES.md#why-the-game-stays-the-same).

For 14.2.9 there is no such server to compare with. Its maps, items and roles come from the files of that version, and the rules from its code: every
class of the two versions was compared, and where they differ, the server does what 14.2.9 does. Its map was held against real servers, which had measured
one in 427 test runs of [another tool](https://github.com/Lurakaz/scpsl-auto-tune): the same doors, windows and lifts, the same places to stand, and as
many items.

## Questions

**How does it compare with the official server?** That was not measured: the official server does not run on the test machine. TryPr0x has
[measured rust-sl against it](https://github.com/rustsl-labs/rust-sl#performance) on a small rented server: with 25 dummies the official one was down
to 22.6 of 60 frames a second and rust-sl held 60, and with 100 they were at 3.4 and 55.8. In that same benchmark VeloxSL needs half of rust-sl's
processor time.

**Does it use more threads?** No. A frame takes so little that spreading it would cost more than it saves. The server mostly sleeps.

**Do players have to install anything?** No.

**Something is broken?** If it also happens on rust-sl, TryPr0x wants to know [there](https://github.com/rustsl-labs/rust-sl/issues). Otherwise open an
issue here. Not at Northwood, and not at the author of a plugin: they cannot fix it.

## Measure it yourself

Everything that made the numbers above is in [`tools/compare`](tools/compare), with the clients and the results of every single run.

## Building from source

Needs Rust 1.98 or newer and clang. (Rust 1.97 works as well with `--ignore-rust-version`, which only a library asks for.) The simple way gives a program that
is a little slower than the packages:

```sh
cargo build --release -p sl-server -p sl-overseer          # 15.0
cargo build --release -p sl-server --features v14          # 14.2.9
```

Both servers are called `sl-server` then. The launcher looks for the second one as `sl-server-14.2.9`.

[`tools/release`](tools/release) has the way the packages were made, and [`dotnet/build.sh`](dotnet/build.sh) makes the two .NET files for LabAPI's plugins,
which are in the repository as well, for both versions. rust-sl's documents still hold: [architecture](docs/ARCHITECTURE.md), [what is implemented](docs/STATUS.md),
[movement](docs/FPC.md), [plugins](docs/PLUGINS.md).

## Credits

**TryPr0x** for rust-sl, without which there would be nothing to make faster, and **Unbistrackted**, who gave him the idea. VeloxSL's changes:
**Lunar**.

SCP: Secret Laboratory and LabAPI are made by **Northwood Studios**, the game after Hubert Moszka's original. VeloxSL is not affiliated with or endorsed
by Northwood Studios, rust-sl, or the authors of any plugin.

## License

VeloxSL is a modified version of rust-sl, Copyright © 2026 [TryPr0x](https://trypr0x.lol), and like it under
[CC BY-NC-SA 4.0](LICENSE): use, change and share it for non-commercial purposes, name both, and keep the license. The plugin API in
`crates/sl-plugin`, the C# SDK in `sdk` and the plugin in `plugins/example` are under 0BSD, and `vendor/physx-sys` and `vendor/cecil` have licenses of their own.

As with rust-sl, that does not cover what comes from the game. The files in `data/` were extracted from the dedicated server, and most of them are
under [CC BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/). The code of the original server is Copyright © Hubert Moszka Northwood, all
rights reserved: rust-sl follows its logic, and nothing here grants rights to it. For LabAPI's plugins, VeloxSL uses the .NET files of the dedicated
server on your computer. They are not part of it.
