# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## What this is

vgstation14: a remake of vgstation13 (BYOND/DM) on Space Station 14's Robust Toolbox engine (C#). The repo started as upstream SS14 content and is being turned into a port of vgstation13. A read-only reference checkout of vgstation13 lives at `../vgstation13` (`code/`, `icons/`, `sound/`, `maps/`, `config-example/`).

## Environment

The .NET 10 SDK (see `global.json`) is installed in `~/.dotnet` and is not on PATH by default:

```
export PATH=$HOME/.dotnet:$PATH DOTNET_ROOT=$HOME/.dotnet MSBUILDDISABLENODEREUSE=1
```

`MSBUILDDISABLENODEREUSE=1` stops idle MSBuild worker nodes from piling up between builds and eating RAM; run `dotnet build-server shutdown` after a batch of builds.

`RobustToolbox/` is the engine (git submodule). After a fresh clone, run `python3 RUN_THIS.py` to init submodules.

## Commands

- Build (one project per `dotnet build`; it rejects several): `dotnet build Content.Server`, `dotnet build Content.Client`
- Run: `./runserver.sh` and `./runclient.sh` (connects to localhost:1212). For playtesting use `Tools/_VG/playtest.ps1` (`-NoBuild`, `-Server`): it builds the Tools configuration, which loads the development preset (no lobby, Box, Captain), and starts both. Release builds skip that preset and come up in the lobby.
- YAML/prototype linter (~2 min): `dotnet run --project Content.YAMLLinter`
- Unit tests: `dotnet test Content.Tests`
- Integration tests (slow; each test spins up a server+client pair): `dotnet build Content.IntegrationTests && dotnet test Content.IntegrationTests --no-build --filter "FullyQualifiedName~_VG" -- NUnit.NumberOfTestWorkers=1`. Keep one worker: this machine has 7 GB of RAM, and parallel pairs get the test host OOM-killed ("Test host process crashed"). Even with one worker, runs of more than ~150 tests can run out of memory, so split broad regression runs into batches. Map tests (`PostMapInitTest`, `VgConvertedMapTest`) check only Box and its shuttles; set `VG_ALL_MAPS=1` to check every map. `InteractionTest` subclasses drive real client input, which exercises prediction; test maps are vacuum unless you call `AddAtmosphere()`, so barotrauma adds damage.
- CI builds `DebugOpt` with `/p:WarningsAsErrors=nullable` and maps NUnit warnings to failures.
- RSI validation: `python3 RobustToolbox/Schemas/validate_rsis.py Resources/` (needs `pillow` and `jsonschema`)
- Convert vg13 icons: `python3 Tools/_VG/dmi2rsi.py ../vgstation13/icons/obj/foo.dmi Resources/Textures/_VG/obj/foo.rsi [--states a b]`, or `--batch <dir> <outdir>`. Converted sprites mirror vg13's `icons/` layout under `Resources/Textures/_VG/`.

## Architecture

- **Content.Shared / Content.Server / Content.Client:** standard SS14 ECS. Components hold data; `EntitySystem`s hold logic and communicate through directed events. Shared systems are often `Shared*System` with concrete server/client subclasses. Entities, reagents, damage types and so on are YAML prototypes in `Resources/Prototypes`; strings are Fluent `.ftl` in `Resources/Locale/en-US`.
- **Access analyzer:** `[Access(...)]` on a component makes writes, and even method calls on its fields, from other systems a compile error (RA0002). Copy a field into a local before calling methods on it.
- **Networked state:** components use `[AutoGenerateComponentState]`/`[AutoNetworkedField]`. Collections are shallow-copied, so a predicted component holding mutable classes must deep-copy them in `AfterAutoHandleStateEvent` (see `SharedVgBodySystem.OnHandleState`), or prediction writes into the server state the client rolls back to.
- **No prediction for anything spatial (user decision, 2026-12-01):** tile movement and everything that moves things on the map (walking, pulling, pushing, grabs, swaps, throws, drift, vehicles, conveyors) is server-authoritative and not predicted, as in BYOND: the client draws what the server did, with vg13 glides, everyone on one timeline. Input lag is accepted, as in an RTS or MOBA. A tile game's misprediction is a whole-tile snap, and pixel-movement prediction doesn't fit it. Code that moves things runs on the server only, facing included. The one exception (2026-12-03) is draw-only: the client draws its own mob's steps ahead of the server (`VgStepPredictionSystem`, `vg.step_prediction`), guessing from the shared step checks, and glides back if the server disagrees; the transform stays the server's. For SS14 code that would move things on the client (Q drop, placing on tables, starting/stopping pulls, buckling), a `// VG` gate asks `VgTileMovementSystem.ServerOnly(actor)` and leaves it to the server; throwing and moving what you pull were already server-only.
- **No prediction for combat either (user decision, 2026-12-01):** attacks, disarms, grabs (and their upgrades and escapes), kicks, bites and shooting run on the server only (a vg13 shooter's client sends one `RequestShootEvent` a click as a plain network event; the server's gunshot, empty click, muzzle flash and camera kick reach the shooter too). The attacking client only says whether vg handles the click (so SS14's hand interaction doesn't run instead) and plays the swing at once (`SharedMeleeWeaponSystem.VgSwingFeedback`); every result, sound and message comes from the server to everyone, the attacker included, so combat code passes no predicting user (`VgPredictingUser` for SS14's melee sounds and hit flash). Predicted combat rolled its tick-seeded outcome on a different tick than the server and showed a different result.
- **Client prediction elsewhere:** prediction stays only where it's cheap and rarely wrong: UI, HUD selectors (intent, zone, gun mode), examine. For new non-spatial vg code, predict it when it fits that description; otherwise run it on the server. Gameplay logic still goes in Shared systems, with server/client subclasses for what is server- or client-only. In this engine version, bloodstream and chat emotes are server-only, and there's no predicted spawn or delete, so guard those with `INetManager.IsServer`. Use `PopupClient`/`PopupPredicted` and `PlayPredicted` with the predicting user, so the server leaves that player out and nobody sees a popup or hears a sound twice. Never use `IRobustRandom` for predicted rolls. Seed a `System.Random` from the tick and `NetEntity` (not `HashCode.Combine`, which is seeded per process). Skip handlers while `IGameTiming.ApplyingState`. CVars the client reads must be `CVar.REPLICATED`.

## vgstation13 port conventions

- New and ported code goes in `_VG` folders: `Content.*/_VG/`, `Resources/Prototypes/_VG/`, `Resources/Locale/en-US/_VG/`, `Resources/Textures/_VG/`, `Resources/Audio/_VG/`, `Tools/_VG/`. Namespaces are `Content.Shared._VG.*` etc.
- `_VG` code is AGPLv3 (`LICENSE-AGPLv3.txt`). Upstream SS14 files stay MIT.
- We keep merging upstream SS14, so keep edits to upstream files minimal and mark each one with a `// VG` comment (`# VG:` in YAML). Partial classes and serialization hooks in `_VG` files are preferred over editing upstream files.
- vg13's items and sprites are the default (the user, 2026-12-07); SS14's only where vg13 has no such thing or the user says so (so far: the syringe keeps SS14's sprite). When a feature or a map needs an item vg13 has, port vg13's item with its name, description and sprites rather than using SS14's counterpart: SS14's id becomes a hidden alias (`parent:` the vg item, `HideSpawnMenu`) and the original is kept dormant as `SS14<id>`. Some SS14 texture paths hold SS13-style art from an old upstream commit; compare with the `wizden` remote when SS14's look is wanted.
- Copied vg13 assets are CC-BY-SA-3.0. RSI `meta.json` and audio `attributions.yml` must credit vgstation13 at the reference commit.
- Values and lists go in data, behaviour goes in code (the user, 2026-12-10). YAML holds numbers, names, sprites, contents, recipes and tables generated from vg13; anything with a condition, an order or a loop is C# in a `_VG` system, not logic built from typed YAML objects as SS14 does (construction graphs, HTN, entity effects, destruction thresholds, triggers). A number is a `DataField` only when entity types need different values or it is meant to be tuned; a rule that is the same for everything stays a constant beside the code.
- Keep SS14's ceremony out of vg code (the user, 2026-12-10):
  - A system that predicts nothing is one server-side file. No `Shared…System` base with empty server and client subclasses; only what the client reads (networked components, events, UI messages) goes in Shared.
  - A timed action is one call with a callback, as vg13's `do_after`: `VgDoAfterSystem.Start(user, seconds, target, () => ..., used: item)` (server; vg13's checks by default: nobody moves, same item in hand). No new `DoAfterEvent` class per action, and no new `…AttemptEvent` where a plain check will do. The callback runs on a later tick, so look components up again inside it. Older vg code still has an event class per action; convert it when you next touch it (`VgBodySystem.Yank.cs` is the example).
  - Fail loudly. When a component, prototype or entity that must be there isn't, log an error (`Log.Error`, or `DebugTools.Assert` in debug builds) instead of returning silently. A silent `TryComp`/`Resolve` early-out is only for cases where absence is normal.
- vg13 gameplay numbers default to the values in `../vgstation13/config-example/game_options.txt`. Configurable ones are CVars in `Content.Shared/_VG/CCVar/VgCCVars.cs` (`vg.*`).

### Damage model (`Content.Shared/_VG/Damage/`)

- Mob health uses vg13's damage types: **Brute, Burn, Toxin, Oxygen, Clone**.
- Upstream type names (Blunt, Slash, Heat, …) remain valid in YAML and C#. `VgDamageTranslation` converts them when prototypes load, via `ISerializationHooks` on `DamageSpecifier`/`DamageModifierSet`, and again in `DamageableSystem.TryChangeDamage` for specifiers built at runtime.
- Slash/Piercing set vg13 `VgSharpness`/`VgEdge` on the `DamageSpecifier`.
- `VgZone` aims damage at a limb. Use `damage.WithVgZone("l_arm")` rather than mutating shared prototype specifiers.
- Damage groups (Brute/Burn/Airloss/Toxin/Genetic) point at the vg types.
- Code that reads damage dictionaries must use the vg type names.

### Controls (`Content.Shared/_VG/Combat/`, `Content.Client/_VG/Combat/`)

- `VgIntentComponent` (intent + selected zone) replaces SS14 combat mode on humanoids: combat mode stays off and its toggle action is removed. Hotkeys are `VgKeyFunctions` (vg13 defaults in `keybinds.yml`); the HUD selectors are added to the hotbar row by `VgCombatUIController`.
- Clicks go through SS14's `SharedInteractionSystem.UserInteraction` (combat itself runs on the server only), with two `// VG` hooks: `VgCombatSystem.TryUnarmed` (empty hand on a mob: disarm, grab, punch by intent; help falls through to SS14's hand interaction) and `ItemFallback` (an item no interaction handled hits a mob on any intent, other things on harm). `SharedMeleeWeaponSystem` calls `TryAimMelee` before a light attack lands (zone, vg13 miss chances, vg13 punch damage). Melee and gun "in combat mode" checks also accept intent users; the client gun loop asks `ShouldFireGun`, then only requests the shot.

### Guns (`Content.Shared/_VG/Guns/`, `Tools/_VG/guns/`)

- vg13's guns, magazines, rounds and projectiles are generated from the DM by `gen_vg_guns.py` (`guns_table.py` lists which, and what the DM can't say) onto SS14's gun components: `VgGun…`, `VgAmmo…`, `VgCasing…`, `VgProjectile…`, with a `vgGun`/`vgProjectile` row each for the vg13 numbers. Don't edit the generated YAML.
- `VgFirearmComponent` and `SharedGunSystem.VgFirearm.cs` (server-side, like shooting) are vg13's handling and icon states: use in hand takes the magazine out, unloads, pumps or switches an energy gun's mode. Hooks in SS14's gun code are `// VG` one-liners.
- SS14 guns with a vg13 counterpart are aliases (`Tools/_VG/items/aliases.yml`); the rest are off the station (`disable_ss14_guns.py`). The generator also writes the guns into `Tools/_VG/items/items.yml` for the map, locker and outfit tools.

### Stuns, pain and treatment

- `VgStatusSystem` is vg13's stun model: `Stun`/`Knockdown`/`Paralyse` take vg13 Life() ticks and set SS14's predicted status effects (stun, knocked down, forced sleep) to the longer of old and new. `VgStatusComponent` holds halloss and traumatic shock, processed on the Life() tick with pain messages. Stamina damage on these mobs is converted in a `// VG` hook at the top of `StaminaSystem.TakeStaminaDamage` (halloss, or a vg13 baton stun via `VgStunOnHit`).
- `VgGrabSystem`: vg13 grabs ride on an SS14 pull; `VgGrabberComponent`/`VgGrabbedComponent` hold the state and the `VgGrab` item in hand is the grab. Aggressive+ grabs cancel the victim's `UpdateCanMoveEvent`; escape rolls happen on their `MoveInputEvent`.
- `vgClothing` prototypes (`VgClothingSystem.Get`) hold vg13 armor, coverage and slowdown per entity id, inherited through parents; generated by `Tools/_VG/clothing/`. `VgArmorSystem` applies the armor. Damage carries `VgArmor` (category), `VgArmorPenetration` and `VgArmorAbsorb` on `DamageSpecifier`; set them with `WithVgAttack`. Damage without a category ignores armor.
- `VgMovementSystem` (on `VgMovementComponent`): vg13 move delay (run/walk tally + slowdowns, × multipliers, quantized to vg13's tick) turned into SS14 base speeds and modifiers. SS14 clothing speed modifiers, `SlowOnDamage` and leg-based base speed are skipped for these mobs.
- `VgPopupSystem.Visible`/`Self` are vg13's `visible_message`/`to_chat` for predicted code; pass the predicting user.
- `VgMedicalSystem`: vg13 medical stacks act on the aimed limb from `AfterInteractEvent`. SS14's `Brutepack`/`Gauze`/`Ointment` ids are aliases of the vg items.

### Jobs and access

- A `vgJob` prototype (same id as the job; `Tools/_VG/jobs/gen_jobs.py`) holds vg13's outfit, alternative titles and access lists. `VgJobSystem` equips the outfit in place of SS14's loadouts and starting gear; `SharedAccessSystem.SetAccessToJob` gives its `minimalAccess` (or `access` with `vg.jobs_minimal_access` off).
- Access levels are vg13's: SS14's level where `Tools/_VG/access/access.yml` names one, otherwise a generated `Vg…` level. dmm2map copies door access from the map; gen_closets copies locker access from vg13's types. Use `vg_access.load(vg13)` for anything else that needs a vg13 access number or constant.

### Areas and the holomap

- `VgAreaMapComponent` on a converted map's grid holds vg13's areas (name, holomap settings) and the area of each tile, written by `Tools/_VG/dmm2map`. `VgAreaSystem.GetArea(uid)` is vg13's get_area(); `Turf` gives the vg13 turf coordinates of a grid tile. Server-only.
- `VgHolomapSystem` (server) makes a grid's station holomap once and shows it to a mob (`VgHolomapWatcherComponent`) from a wall `VgStationMap` or the PDA's map application; the client's `VgHolomapSystem` keeps the pictures and `VgHolomapUIController` draws them on the vg HUD layout.

### Cameras and photos

- `VgPhotoSystem` (server): a photo's picture is a copy of the scene, not an image. `Capture` copies the tiles in view and a stand-in for each thing on them (same prototype, look copied, not map-initialized; people keep clothes and held items) onto a hidden paused map and returns the scene's number; `Send` subscribes a viewer to it. The client's `VgPhotoView` (also the NanoUI `<photo>` tag) draws the scene. Nothing a client sends is ever shown to another player.

### Body (`Content.Shared/_VG/Body/`, in progress)

- `VgBodyComponent` holds vg13 limbs (`VgLimb`: wounds, fractures, internal bleeding, robotic/peg status), laid out by a `vgBody` prototype. Wound kinds are `vgWound` prototypes.
- `DamageableComponent` stays the source of *totals*. `SharedVgBodySystem` (predicted; the server subclass only adds blood loss and screams) subscribes to `DamageChangedEvent` (ordered before `MobThresholdSystem`), routes the brute/burn difference onto limbs with vg13's `apply_damage`/`take_overall_damage`/`heal_overall_damage` rules, then writes back the sum of organic, existing limbs.
- `VgBodyComponent.Organs` holds vg13 internal organs (`VgOrgan`, laid out by the `vgBody` prototype's `organs`), processed on the Life() tick in `SharedVgBodySystem.Organs.cs`; `BrainLoss` is vg13's mob-level brain damage.
- Blood (`Content.Server/_VG/Body/VgBodySystem.Blood.cs`) and breathing (`Content.Server/_VG/Breathing/`, on `VgBreathingComponent`) are server-side, since SS14's bloodstream and atmos are. SS14's `BloodstreamSystem` and `RespiratorSystem` skip vg13 bodies.
- `VgLifeSystem` (Shared) raises `VgLifeTickEvent` every 2 s (vg13's mob `Life()` rate). The client predicts only its own mob's tick. Per-tick organ, wound and blood processing hangs off it.
- SS14's body system is still present during the transition. A severed vg limb loses its hand (hands come from vg limbs) and leaves the sprite: the server hides its humanoid layers with `PREVENTEQUIP` standing for "limb gone", and the client's `VgLimbLayersSystem` lets those layers hide (SS14 only lets marking layers hide). The plan is to replace SS14's body, metabolism, breathing and digestion with vg13's versions entirely.

## Working with the user on the port

Keep working through the plan without stopping between steps (implement, test, commit, push to the fork, next step); only stop when a decision is needed or you are blocked. The user wants to be asked before any big design decision or large gameplay change. That includes every system that exists in both vg13 and SS14, and whether to keep SS14-only content. Decisions so far, and what's done versus planned, are in `docs/_VG/port-decisions.md`. Update it whenever a new decision is made.

Push to the user's fork: in this clone that is the `origin` remote (https://github.com/surgeryp0st/vgstation14). vgstation-coders is the `upstream` remote and is read-only for this account.
