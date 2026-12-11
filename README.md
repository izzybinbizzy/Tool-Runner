<p align="center"><img src="docs/icon.png" width="128" alt="The program's icon: a Dwemer gear assembly"></p>

# Tool Runner

Runs the generators of a Mod Organizer 2 setup for Skyrim Special Edition / Anniversary Edition in the right order, unattended, and puts your profile back exactly as it was.

Shader caches, DynDOLOD's clean save, Synthesis, Landscape Fixer, PGPatcher, xLODGen with ACMOS roads, the grass cache, TreeLODGen, TexGen, DynDOLOD or AnvilLOD, Pandora or Nemesis, and a final save at the end.

- **Download:** the Nexus page (the zip holds the program, its readme, its changelog and the licence).
- **The full guide:** [the wiki](https://github.com/izzybinbizzy/Tool-Runner/wiki).

## What it does

- **The right order.** The default order comes from the tools' own instructions (dyndolod.info and the Landscape Fixer and PGPatcher pages). You can reorder the steps; a move that breaks one of those rules opens a warning that says why.
- **No tool reads old output.** Every output is switched off before the first tool, and each is switched on again right after the tool that makes it rebuilt it.
- **Your profile comes back.** The load order and mod list are put back byte for byte after every step. That also holds when a tool fails, when you press Stop, and after a crash or a power cut.
- **Steps can be hidden.** A step that is never used is hidden from the list and every run, and shown again any time.
- **A failed step loses nothing.** It gets its old output back, so nothing is left empty or half made.
- **Problems are found first.** Before anything changes it checks every tool and setting, the PC, and the room the run takes on each disk. Whatever stops a start says what to do about it.
- **A dry run.** One press goes through everything a start would meet and then do, with nothing started and nothing changed.
- **Hands off.** It notices a finished or stuck tool within 2 minutes. It stops on a question it does not know and shows it to you, and it never brings a window to the front.
- **Each tool keeps your settings.** **Tools** (on the left) opens each tool of the setup, FasterNGIO included, through the Mod Organizer you have open; you set it up and close it, and every run uses those settings. The runner never copies another author's window.
- **In-game steps.** With DevBench the clean save and the final save run by themselves. Without it they are guided step by step. Starting a new character? Tick **New game** beside START and both are left out.
- **A summary when it ends:** what finished, what it built and how big, what to do next.
- **Also:**
  - tool update checks (Nexus and GitHub)
  - the mods your LOD is built from, with each one's Mod Page
  - what changed in your Mod Organizer since a step last ran (mods added, removed, ticked, unticked or moved)
  - undo the last run
  - themes, light and dark
  - the window in thirteen languages
  - an AI assistant connection (MCP), off until a setup allows it in Settings > Advanced: it can check, dry-run, start and stop runs of that setup only, and its status shows whatever run is going, of any setup

## The steps

| key | step | what it does |
|---|---|---|
| `shaders` | Shader caches | The game builds the cache of the shader mod your profile runs at its main menu (Community Shaders, Open Shaders, Bottled Shaders), only when that shader mod, its settings or the game changed. |
| `cleansave` | Clean save | DynDOLOD's clean save, done in game. Off in a new setup. |
| `synthesis` | Synthesis | Your saved Synthesis pipeline. |
| `landscapefixer` | Landscape Fixer | Snow and blend fixes for the game's landscape meshes, in one plugin. |
| `pgpatcher` | PGPatcher | Parallax, complex material and PBR patching. |
| `xlodgen` | xLODGen | Terrain LOD for every worldspace. |
| `acmos` | ACMOS Road Generator | Roads painted into the fresh terrain LOD. |
| `grass` | Grass cache | The grass precache (Faster NGIO, or the game itself). |
| `treelodgen` | TreeLODGen | 3D tree LOD models for DynDOLOD. |
| `texgen` | TexGen | Billboards and LOD textures. |
| `dyndolod` | DynDOLOD | Object, tree and grass LOD. |
| `anvillod` | AnvilLOD | Object, tree and grass LOD in place of DynDOLOD. |
| `pandora` | Pandora Behaviour Engine+ | Behaviour files for animation mods. |
| `nemesis` | Nemesis | Behaviour files for animation mods, in Pandora's place (one of the two). A behaviour file another mod holds is kept and put back, so only the output mod changes. |
| `playsave` | Final save | The clean save loaded with every new output on, you taken back to where you stood, saved. Off in a new setup. |

## Requirements

- Windows 10 or 11
- Skyrim SE / AE (Steam or GOG); not Skyrim VR
- Mod Organizer 2.5
- [.NET Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0)
- SKSE, for the steps that start the game
- Each tool you want it to run, in Mod Organizer's Executables list
- Optional: [DevBench](https://www.nexusmods.com/skyrimspecialedition/mods/181326), so the in-game steps run by themselves

## Quick start

1. Unpack the zip anywhere outside the game folder and outside Mod Organizer.
2. Start `Tool Runner.exe` by itself, not from Mod Organizer. It closes and starts Mod Organizer itself.
3. **New setup** (Ctrl+N): pick `ModOrganizer.exe`, its instance and a profile. The steps are found from your Executables list.
4. **Tools** (on the left): **Set it up** beside each tool, or **Set up each in turn**.
5. **Check** (F5), **Dry run** (Ctrl+D), then **Start** (Ctrl+Enter).

## Command line

```
"Tool Runner.exe" run --setup <file> [--only <step> | --from <step> | --until <step>]
"Tool Runner.exe" retry --setup <file>
"Tool Runner.exe" check --setup <file>
"Tool Runner.exe" preview --setup <file> [--only <step> | --from <step> | --until <step>]
"Tool Runner.exe" dryrun --setup <file> [--only <step> | --from <step> | --until <step>]
"Tool Runner.exe" status [--setup <file>]
"Tool Runner.exe" restore [--setup <file>] [--late-start-settled]
"Tool Runner.exe" undo --setup <file>
"Tool Runner.exe" stop | stop-after
```

`--json` after `run`, `retry`, `check`, `preview`, `dryrun`, `status`, `catalog`, `updates`, `changes` or `tools` prints one JSON object for a script to read. `--late-start-settled` after `restore` says that a start of Mod Organizer Windows never answered has settled (the window asks this itself). The wiki lists every command.

| exit code | meaning |
|---|---|
| 0 | finished / clean / would start / nothing going |
| 1 | failed / refused / a run was cut off |
| 2 | stopped |
| 3 | wrong arguments (also an option the command does not have, or one typed without what it names: nothing runs) |
| 4 | (`updates`) a tool has a newer version |
| 5 | (`status`) a run is going |

## Building from source

Windows, .NET 10 SDK.

```
dotnet build "src/Tool Runner.slnx" -c Release
dotnet run --project src/Runner.Tests -c Release
```

- `src/Runner.Core` - the engine: setups, the run and its record, the steps, Mod Organizer and the game (no window).
- `src/Runner.App` - the window and the command line (`Tool Runner.exe`).
- `src/Runner.Tests` - the offline tests, against a fake Mod Organizer folder in a scratch directory. They need no MO2 and no game.

The release is one framework-dependent, single-file exe: `dotnet publish src/Runner.App -c Release`.

## Credits

The tools it runs belong to their authors. Tool Runner only starts the copy the player downloaded and presses its buttons; none of their files are in this repository or the download.

- DynDOLOD, TexGen and xLODGen - sheson
- PGPatcher - hakasapl and its contributors
- Landscape Fixer and TreeLODGen - Cl3mus
- ACMOS Road Generator - DoubleYou
- Faster NGIO Grass Cache - hanotak
- AnvilLOD - Julio005
- Synthesis - Noggog and the Mutagen team
- Pandora Behaviour Engine Plus - the Pandora team
- Nemesis Unlimited Behavior Engine - ShikyoKira and its contributors (GPL-3.0)
- DevBench - alandtse
- Mod Organizer 2 - the Mod Organizer 2 team

Built on Microsoft .NET (MIT).

## License

GPL-3.0-or-later.
