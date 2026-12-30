# Plugins for LabAPI

VeloxSL runs plugins made for [LabAPI](https://github.com/northwood-studios/LabAPI), the plugin system of the official server. The DLLs stay as
they are: no other version of a plugin, nothing to compile.

## Installing

1. **VeloxSL has to be in the folder of the dedicated server**, next to `SCPSL_Data`. It uses the .NET runtime, the game's DLLs and LabAPI from there.
   None of that is in the package.
2. **Plugins go where LabAPI looks for them anyway**, with their dependencies and settings:

   | | Folder in `%AppData%\SCP Secret Laboratory` (Windows) or `~/.config/SCP Secret Laboratory` (Linux) |
   |---|---|
   | Plugins | `LabAPI/plugins/<port>` or `LabAPI/plugins/global` |
   | Dependencies | `LabAPI/dependencies/<port>` or `LabAPI/dependencies/global` |
   | Settings | `LabAPI/configs/<port>/<plugin>` |

   Whoever has plugins on the official server already has nothing to do.
3. **The first start takes some seconds longer.** The server makes a copy of the game's DLLs in which the parts it does itself are connected to it. The copy
   is in the folder `VeloxSL`, and there is a new one after an update of the game. The files of the official server are never changed.

Without a LabAPI plugin nothing of this starts, and the server is as fast as without it. Plugins of rust-sl ([PLUGINS.md](PLUGINS.md)) and of LabAPI can run
at the same time.

**Is the plugin for your version of the game?** 15.0 has moved some of the game's classes, so most plugins made for 14.2 do not load on a server for 15.0, and
the other way round. That is the same on the official server. Many are still only out for 14.2: those are for the server for 14.2.9.

## Which plugins work

These were tried on VeloxSL, most of them with players who are connected over the network. If only a version for 14.2 is out, its source was
compiled for 15.0, with the names changed that the game has changed.

| | |
|---|---|
| **Work** | **CedMod** 3.4.35, **Tribunal**, **FeatherLab**, **RueI**, **HintServiceMeow**, **UncomplicatedCustomItems**, **UncomplicatedCustomRoles**, **ProjectMER**, **AutoEvent**, **RespawnTimer**, **SecretLabNAudio**, **AudioPlayerApi**, **slocLoader**, HUDInfo, MvpSystem, Lobby, FairScpSelection, HelpSense, SCP-1162, SCP-066, SCP-999, RoleAPI, InventoryControl, VPNGuard, ScpSwap, UsefulAdditions, CustomRespawnWaves, SerpentsHand, StatsSystem, ScpProximityChat, UncomplicatedCustomEscapeZones, and the examples of Northwood |
| **Work in part** | **Scripted Events Reloaded**: its commands and scripts do. Scripts that wait for an event do not, on no server for 15.0, because the plugin still looks for LabAPI's events where they were in 14.2. |
| **Do not work** | **EXILED** and every plugin made for it: it is a different system that rebuilds the official server itself |

FeatherLab switches most of its parts off, because the code they speed up does not run here. Its console notes say which.

**On the server for 14.2.9** these were tried, compiled from their source for that version: **CedMod** 3.4.33, **FeatherLab** 1.2.0, **RueI**,
**HintServiceMeow** 5.5.0, **UncomplicatedCustomItems** 4.1.0, **UncomplicatedCustomRoles** 9.7.1, **ProjectMER** 2025.11.2.1 and **AutoEvent** 10.3.0. All of them
start and run, also together and with players. The table above is from 15.0. Both servers do the same for plugins, so there is no known reason why the others
should not run in their versions for 14.2, but nobody has tried them there, and that includes Tribunal.

CedMod was tried against a stand-in for its panel, because the test machine cannot reach the real one: joining, bans, mutes, groups with badges, commands
from the panel, reports, voices, and its checks for doors and pickups. On 14.2.9 that was joining, bans, kicks, mutes, groups with badges and commands,
through whole rounds in which players left and came back.

## What works

- **Events.** LabAPI has 417 for 15.0 and 377 for 14.2.9. Almost all of them come when they come in the game, and plugins can change or stop what they are about.
  They also hear of what somebody tries in vain, as on the official server: a door that is locked, or the key for noclip without the right to use it.
  The events of the game's own classes that plugins use besides come as well.
- **Players, items, doors, rooms and everything else.** What a plugin reads is what the server knows at that moment, and what it changes happens on the
  server. That includes the numbers custom items are made of: damage, range, magazines, armor, how long a grenade burns, how a Jailbird wears.
- **Commands** for the console, the Remote Admin panel and players, with LabAPI's permissions.
- **Patches with Harmony.** Popular plugins change the game's code in more than a hundred places. The server asks these patches when it gets there: who may
  do what, how much damage something does, who sees or hears whom, what is in the lists of the admin panel, what the game says over its speakers…
- **Hints, broadcasts, voices, settings pages, toys, rays, collisions and coroutines**, and the web for plugins that need it.
- **DisplayKit** of 15.0. What a plugin draws with it appears, changes and goes, also for whoever joins later. Nothing has to be added for that.
- **Doors, lockers and workstations that a plugin adds to the map,** as ProjectMER does. They are as large as the plugin wants, open for whoever has the
  rights for them, and hold what the plugin put in.
- **Errors of plugins** are in the console. The official server writes many of them to a file instead. One that comes again and again is shown once a
  minute, with how often it came.

## What does not

- **Patches in places nobody has thought of yet.** The console says so once when the round starts: `<plugin> patches <method>. The server has its own code for
  this, so this patch only does something where plugins call the method.` The rest of the plugin works. If something is missing because of it, open an issue.
- **New bodies for the physics engine.** Something a plugin builds out of parts of Unity does not fall, and players walk through it. Zones that do
  something with whoever walks into them work, and toys and pickups are as solid as ever.
- **Generators that a plugin adds to the map** can be seen, but not used. Those of the map can be changed in any way.
- **A few lockers in rooms nobody has opened yet,** like the cafeteria, are not in LabAPI's lists before the door opens. On the official server they are.
  Items behind such doors, as in the armories, are in the lists from the start, and so is what lies in all other lockers.
- **Some numbers of SCPs' abilities** that a plugin writes into the game's own classes, such as how far one reaches. The console says so when one tries. Cooldowns,
  what an SCP is doing right now, and what LabAPI has for them work.
- **Animations out of files.** A schematic of ProjectMER that is moved by an animator appears with all its parts, but stands still. What a plugin moves itself
  moves. Pictures and effects in asset bundles do nothing, and no client would see those of a server.

## What it costs

.NET and the copies of the game's objects take 210 to 300 MB of memory. The processor time depends on the plugins:

| Players | VeloxSL without a plugin, % of one core | with a plugin that does next to nothing | with CedMod |
|--:|--:|--:|--:|
| 20 | 3.9 | 6.2 | 14.2 |
| 50 | 6.5 | 12.0 | 29.5 |
| 100 | 11.5 | 15.2 | 40.0 |

CedMod compares every player with every other one, as it does on the official server. That is most of what it costs with many players.

## How it works

The server is still the one in Rust. Beside it runs the .NET runtime of the dedicated server with LabAPI, the plugins and the game's own classes. The doors,
players and items there are copies: they show what the server knows, and whatever a plugin does to them is handed to the server. The game's own code
hardly runs. Before the first start a small tool, [`dotnet/Weaver`](../dotnet/Weaver), connects about a thousand of the game's methods to
[`dotnet/Bridge`](../dotnet/Bridge), which speaks with the server.

For authors: nothing has to be done for VeloxSL. If a plugin wants to know whether it runs on it, it can look for a loaded assembly
with the name `VeloxSL.Bridge`.
