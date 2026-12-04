<p align="center"> <img alt="Space Station 14" width="880" height="300" src="https://raw.githubusercontent.com/space-wizards/asset-dump/de329a7898bb716b9d5ba9a0cd07f38e61f1ed05/github-logo.svg" /></p>

# /vg/station14 (work-in-progress port)

A fork of [vgstation-coders/vgstation14](https://github.com/vgstation-coders/vgstation14) where [/vg/station13](https://github.com/vgstation-coders/vgstation13) (BYOND) is being ported to [Robust Toolbox](https://github.com/space-wizards/RobustToolbox), the C# engine of Space Station 14. The goal is for the game to play like /vg/station13: its rules, numbers, sprites and interface, on top of SS14's codebase.

**It is not finished or ready to host a server.**

## Status

Under way (much of it still partial):

- Health, damage and combat: limbs, organs, blood, pain, grabs, guns, surgery, implants
- Medical equipment: health analyzer, body scanner, sleeper, cryo cell, defibrillator, IV drip
- Chemistry, metabolism, atmospherics (including air control consoles and airlock cycling), fire and body temperature
- Species, tile-based movement (with optional prediction of your own steps), slipping, reach and view
- Power (APC area channels, vg13 numbers)
- Kitchen and hydroponics: food, recipes, custom dishes, cooking machines, trays, seeds and plant chemicals
- vg13's HUD: inventory, hands, combat controls and bag storage
- Chat, examine, lobby and character options
- /vg/station13's Box station as the default map, with arrivals, converted with its walls, doors, furniture, closets and many of its objects

Not started or barely started: most departments (research, mining, virology, genetics, robotics, cargo and others) and antagonists.

What was decided for each system, and what is done or planned, is in [docs/_VG/port-decisions.md](docs/_VG/port-decisions.md).

## How the code is organised

Ported and new code lives in `_VG` folders. Upstream SS14 files are edited as little as possible, with each change marked `// VG` (`# VG:` in YAML), so upstream can still be merged.

## Building and running

You need the .NET 10 SDK (see `global.json`). After cloning this repository, from its folder:

```
python3 RUN_THIS.py
dotnet build Content.Server
dotnet build Content.Client
./runserver.sh
./runclient.sh
```

The client connects to `localhost:1212`. For a quick playtest on Windows, `Tools/_VG/playtest.ps1` builds and starts both, skipping the lobby (Box, as Captain). More on the engine and setup is in the [SS14 documentation](https://docs.spacestation14.com/en/general-development/setup.html).

## /vg/station

[Website](https://ss13.moe/) | [Wiki](https://ss13.moe/wiki/index.php?title=Main_Page) | [Discord](https://discord.gg/RYnQZvxrmH)

## License

Code inherited from upstream Space Station 14 is licensed under [MIT](LICENSE.TXT).

Code in `_VG` folders (anything ported from [vgstation13](https://github.com/vgstation-coders/vgstation13) or written for vgstation14) is licensed under the [GNU AGPL v3](LICENSE-AGPLv3.txt), as is the project as a whole when distributed.

Most assets are licensed under [CC-BY-SA 3.0](https://creativecommons.org/licenses/by-sa/3.0/) unless stated otherwise. Assets have their license and the copyright in the metadata file. [Example](Resources/Textures/Objects/Tools/crowbar.rsi/meta.json).

Note that some assets are licensed under the non-commercial [CC-BY-NC-SA 3.0](https://creativecommons.org/licenses/by-nc-sa/3.0/) or similar non-commercial licenses and will need to be removed if you wish to use this project commercially.
