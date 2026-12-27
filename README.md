<p align="center"><img src="docs/icon.png" width="128" alt="The program's icon: a Dwemer gear assembly"></p>

# Tool Runner

Runs the generators of a Mod Organizer 2 setup for Skyrim Special Edition / Anniversary Edition in the right order, unattended, then puts the profile back as it was.

Shader caches, DynDOLOD's clean save, Synthesis, Landscape Fixer, PGPatcher, xLODGen with ACMOS roads, the grass cache, TreeLODGen, TexGen, DynDOLOD or AnvilLOD, EasyLod in the place of all of these LOD tools, Pandora or Nemesis, and a final save at the end.

- **Download:** the Nexus page (the zip holds the program, its fonts, its readme, its changelog, the license, the credit term and the notices).
- **The full guide:** [the wiki](https://github.com/izzybinbizzy/Tool-Runner/wiki).

## What it does

- **The right order.** The default order comes from the tools' instructions (dyndolod.info and the Landscape Fixer and PGPatcher pages). Steps can be reordered; a move that breaks one of those rules shows a warning with the reason.
- **No tool reads old output.** Every output is off before the first tool and back on once its tool has rebuilt it.
- **The profile comes back.** The load order and mod list are put back byte for byte after every step, also after a failed tool, a Stop, a crash or a power cut.
- **Steps can be hidden.** A step that is never used is hidden from the list and every run, and shown again any time.
- **A failed step loses nothing.** Its old output comes back, so nothing is left empty or half made.
- **Problems are found first.** Every tool and setting, the PC and the room needed on each disk are checked before anything changes. Whatever stops a start says what to do.
- **A dry run.** One press goes through everything a start would meet and do, with nothing started or changed.
- **Hands off.** A finished or stuck tool is noticed within 2 minutes. An unknown question stops the step and is shown; no window is ever brought to the front.
- **Each tool keeps its settings.** **Tools** (on the left) opens each tool of the setup, FasterNGIO included, through the open Mod Organizer; set it up and close it, and every run uses those settings. The runner never copies another author's window.
- **In-game steps.** With DevBench the clean save and the final save run by themselves; without it both are guided step by step. For a new character, tick **New game** beside START and both are left out.
- **A summary at the end:** what finished, what it built and how big, what to do next.
- **Nothing goes on the network.** No update check and no download: a new version of the program or of a tool is downloaded by hand from its page. A Mod Page opens in the browser only on a click; DevBench is reached on this PC only.
- **Also:**
  - the mods LOD is built from, each with its Mod Page
  - what changed in Mod Organizer since a step last ran (mods added, removed, ticked, unticked or moved)
  - undo the last run
  - themes, light and dark
  - the window in thirteen languages
  - an AI assistant connection (MCP), off until a setup allows it in Settings > Advanced: it can check, dry-run, start and stop runs of that setup only, and its status shows whatever run is going, of any setup

## The steps

| key | step | what it does |
|---|---|---|
| `shaders` | Shader caches | The game builds the shader mod's cache at the main menu (Community Shaders, Open Shaders, Bottled Shaders), only when that shader mod, the features its settings switch off, a shader file of any ticked mod or the game changed. |
| `cleansave` | Clean save | DynDOLOD's clean save, done in game. Off in a new setup. |
| `synthesis` | Synthesis | The saved Synthesis pipeline. |
| `landscapefixer` | Landscape Fixer | Snow and blend fixes for the landscape, in one plugin. |
| `pgpatcher` | PGPatcher | Parallax, complex material and PBR patching. |
| `xlodgen` | xLODGen | Terrain LOD for every worldspace. |
| `acmos` | ACMOS Road Generator | Roads painted into the new terrain LOD. |
| `grass` | Grass cache | The grass precache (Faster NGIO, or the game itself). |
| `treelodgen` | TreeLODGen | 3D tree LOD models for DynDOLOD. |
| `texgen` | TexGen | Billboards and LOD textures. |
| `dyndolod` | DynDOLOD | Object, tree and grass LOD. |
| `anvillod` | AnvilLOD | Object, tree and grass LOD in place of DynDOLOD. |
| `easylod` | EasyLod | Object, tree and terrain LOD in place of xLODGen, TexGen and DynDOLOD. It goes on from its last build, so only what changed is built again. A new setup finds it by its Mod Organizer plugin (`plugins\lodlite`), and builds into the mod that plugin looks after. |
| `pandora` | Pandora Behaviour Engine+ | Behaviour files for animation mods. |
| `nemesis` | Nemesis | Behaviour files for animation mods, in Pandora's place (one of the two). A behaviour file another mod holds is kept and put back, so only the output mod changes. |
| `playsave` | Final save | The clean save loaded with every new output on, the player taken back to the saved spot, saved. Off in a new setup. |

## Requirements

- Windows 10 or 11
- Skyrim SE / AE (Steam or GOG); not Skyrim VR
- Mod Organizer 2.5
- [.NET Desktop Runtime 10](https://dotnet.microsoft.com/download/dotnet/10.0) or a newer one
- SKSE, for the steps that start the game
- Each tool to run, in Mod Organizer's Executables list
- Optional: [DevBench](https://www.nexusmods.com/skyrimspecialedition/mods/181326), so the in-game steps run by themselves

## Quick start

1. Unpack the zip anywhere outside the game folder and outside Mod Organizer.
2. Start `Tool Runner.exe` by itself, not from Mod Organizer; it closes and starts Mod Organizer by itself.
3. **New setup** (Ctrl+N): pick `ModOrganizer.exe`, its instance and a profile. The steps come from the Executables list.
4. **Tools** (on the left): **Set it up** beside each tool, or **Set up each in turn**.
5. **Check** (F5), **Dry run** (Ctrl+D), then **Start** (Ctrl+Enter).

## Command line

`--setup <file>` takes a setup by its name (`--setup "My Setup"`) or by its file.

```
"Tool Runner.exe" run --setup <file> [--only <step> | [--from <step>] [--until <step>]]
"Tool Runner.exe" retry --setup <file>
"Tool Runner.exe" check --setup <file>
"Tool Runner.exe" preview --setup <file> [--only <step> | [--from <step>] [--until <step>]]
"Tool Runner.exe" dryrun --setup <file> [--only <step> | [--from <step>] [--until <step>]]
"Tool Runner.exe" status [--setup <file>]
"Tool Runner.exe" restore [--setup <file>] [--late-start-settled]
"Tool Runner.exe" undo --setup <file>
"Tool Runner.exe" stop | stop-after
"Tool Runner.exe" help | version
```

`--json` after `run`, `retry`, `check`, `preview`, `dryrun`, `status`, `catalog`, `changes` or `tools` prints one JSON object for a script to read. `--late-start-settled` after `restore` says that a Mod Organizer start Windows never answered has settled (the window asks this too). The wiki lists every command.

| exit code | meaning |
|---|---|
| 0 | finished / clean / would start / nothing running |
| 1 | failed / refused / a run was cut off |
| 2 | stopped |
| 3 | wrong arguments (also an unknown option, or one missing its value: nothing runs) |
| 5 | (`status`) a run is going |

## Building from source

Windows, .NET 10 SDK, and Python 3 for the offline tests (they run the Mod Organizer companion's own Python code). Python 3 is found on the PATH (a Python 2 there is passed by), else where python.org's installers put it (`%LOCALAPPDATA%\Python\pythoncore-*`, `%LOCALAPPDATA%\Programs\Python\Python3*`, `%ProgramFiles%\Python3*`); the environment variable `ToolRunnerPython` names the one to use and comes before all of these.

```
dotnet build "src/Tool Runner.slnx" -c Release
dotnet run --project src/Runner.Tests -c Release
```

- `src/Runner.Core` - the engine: setups, the run and its record, the steps, Mod Organizer and the game (no window).
- `src/Runner.App` - the window and the command line (`Tool Runner.exe`).
- `src/Runner.Tests` - the offline tests, against a fake Mod Organizer folder in a scratch directory, with no MO2 and no game needed.
- `src/AddOn.Tests` - the same for the entry it can add to Mod Organizer's Tools menu (`python src/AddOn.Tests/test_plugin.py`, any Python 3.10 or newer).

The release is one framework-dependent, single-file exe and the `Fonts` folder beside it (the fonts Settings offers, each with its license): `dotnet publish src/Runner.App -c Release`.

## Credits

The tools it runs belong to their authors. Tool Runner only starts the installed copy and presses its buttons; none of their files are in this repository or the download.

- DynDOLOD, TexGen and xLODGen - sheson
- PGPatcher - hakasapl and contributors
- Landscape Fixer and TreeLODGen - Cl3mus
- ACMOS Road Generator - DoubleYou
- Faster NGIO Grass Cache - hanotak
- AnvilLOD - Julio005
- EasyLod (lodlite) - Mentally0Unstable (GPL-3.0)
- Synthesis - Noggog and the Mutagen team
- Pandora Behaviour Engine Plus - the Pandora team
- Nemesis Unlimited Behavior Engine - ShikyoKira and its contributors (GPL-3.0)
- DevBench - alandtse
- Mod Organizer 2 - the Mod Organizer 2 team

The source of Landscape Fixer, Nemesis, EasyLod, xEdit, ACMOS Road Generator, PGPatcher, Pandora, Synthesis, TreeLODGen, Faster NGIO Grass Cache, No Grass In Objects, DevBench, Community Shaders and Mod Organizer 2 was read to learn how each works; none of their code is here.

The fonts (SIL Open Font License 1.1, each with its license beside it in `src/Runner.App/Fonts`):

- Almendra - Ana Sanfelippo
- Cinzel - The Cinzel Project Authors
- Cinzel Decorative - Natanael Gama
- Cormorant Garamond - the Cormorant Project Authors
- EB Garamond - The EB Garamond Project Authors
- IM Fell English - Igino Marini
- Jost - The Jost Project Authors
- MedievalSharp - wmk69
- Uncial Antiqua - Brian J. Bonislawsky (Astigmatic)
- UnifrakturMaguntia - j. 'mach' wust, Peter Wiegel

Built on Microsoft .NET (MIT). The window's accent colors come from WPF's Fluent theme files (MIT, Copyright (c) .NET Foundation and Contributors).

## License

GPL-3.0-or-later, with one additional term (section 7(b) of that license): whoever uses this code, or a part of it, keeps the credit

> Tool Runner by izzydoingit - https://github.com/izzybinbizzy/Tool-Runner

in the source and in the notices the work shows. In full: [CREDIT.txt](CREDIT.txt).
