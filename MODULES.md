# Modules

**Modules separate, repos few.** One repo per game, many modules inside it.
A module gets its own repo only when all three hold: (1) a second game
actually consumes it, (2) its interface is stable (a file format or small
API, not daily-changing code), (3) a different runtime or release cadence.
BuildingModule and Module-Language-Learning meet that bar and live in their
own repos; everything in `addons/` here does not — yet. Extract on second
use, not first: build it in-repo, split it out when another game pulls it
in anger.

Why: cross-module features land as one atomic PR with one test run, an LLM
(or human) can grep every caller before changing an interface, and there is
no version skew or copy-sync between repos.

## Dependency graph

Arrows point from a module to what it may reference. Anything not listed is
forbidden. `demo/` may reference every addon; addons must never reference
`demo/`.

| Module | Namespace | May reference | Owns |
|---|---|---|---|
| `addons/agent_ai` | `AgentAi` | — (plain C#, no Godot) | game-agnostic AI minds |
| `addons/building_module` | `BuildingModule` | machines (by path) | BuildingModule `.building.json` reader |
| `addons/machines` | — (GDScript) | — | machines and traps of buildings, copied from Artheria-Architect |
| `addons/capture_tool` | `CaptureTool` | — | photo / clip capture |
| `addons/pixel_style` | — (shader) | — | 9-slice pixel rims for boxes and posts, see `YardModel.Rim`; and for finished models through `nine_model.tres` and `sheet.png`, measured by `tools/nine_slice.mjs` |
| `addons/parkour_movement` | `ParkourMovement` | — | agility-rated parkour motor |
| `addons/parkour_weapons` | `ParkourWeapons` | parkour_movement | carried weapons, familiarity |
| `addons/weapon_crafting` | `WeaponCrafting` | parkour_weapons (`WeaponFamiliarity` only) | crafting bench + pure core |
| `addons/parkour_dialogue` | `ParkourDialogue` | — (vendored Dialogue Manager v4.3.0 only) | dialogue service/state/balloon/Talkable |
| `addons/parkour_classes` | `ParkourClasses` | parkour_movement, parkour_weapons, agent_ai | classes, combat, enemies/allies |
| `addons/parkour_sports` | `ParkourSports` | parkour_classes, parkour_movement, parkour_weapons | basketball: ball, hoop, player class, passer |
| `addons/area_sound` | `AreaSound` | parkour_movement (`AudioBuses`, `Walls` only) | what each place sounds like: beds, music now and then, fires and rivers, echo |
| `addons/scene_tuning` | `SceneTuning` | — (engine only) | occluders, distance culling, shadow reach, sparse crowd animation; graphics settings with presets and costs, and the director that applies them to any scene |
| `addons/world_stream` | `WorldStream` | — (engine only) | hand-made cells that load and unload by distance |
| `addons/rideables` | `Rideables` | — (engine only) | horse, rowboat, benches, ferries and lifts |
| `addons/paper_journal` | `PaperJournal` | — (engine only) | a blank book to draw in |
| `addons/field_book` | `FieldBook` | — (engine only) | a menu that is a parchment book held in first person: tabs, turning pages, pages made of rows; nothing is redrawn while it lies still |
| `addons/swimming` | `Swimming` | — (engine only) | where there is water, breath, moving in three directions, the look and sound under water, tail and fish motion |
| `addons/steam_motorcycle` | `SteamMotorcycles` | rideables, steam_power | steam motorcycle: two-wheel driving, falling, its model |
| `addons/steam_power` | `SteamPower` | — (engine only) | boiler, steam engine, smoke, steam and their sounds, for any vehicle |
| `addons/steam_wagon` | `SteamWagon` | steam_power, rideables (`IRideable`, `StandingRoom`) | the steam wagon: springs, tyres, drive and model |
| `addons/steam_jeep` | `SteamJeep` | steam_wagon, steam_garage, steam_power, rideables | the steam jeep: the wagon's physics with other numbers, four-wheel drive, a winch, its model and its 29 parts |
| `addons/steam_garage` | `SteamGarage` | steam_wagon (`Wagon`, `WagonModel`), steam_power (`Boiler`) | X-ray, wear and repair of the steam wagon, part by part |

Enforced by `tools/check_boundaries.py` (stdlib Python, scans
`addons/**/*.cs` for cross-module namespace and demo references):

```sh
python3 tools/check_boundaries.py   # exit 1 + file:line list on violation
```

Run it before pushing any PR that touches more than one addon. Wiring it
into CI is part of the CI PR; until then it is a manual gate.

Each module's contract — purpose, entry points, allowed/forbidden
dependencies, test commands — is in its folder's `README.md`. Read the
contract before changing a module; it is written for LLM builders first.

## Adding a module

1. Write `addons/<name>/README.md` (the contract) before the code:
   purpose, entry points, allowed dependencies, test commands.
2. One namespace per module, matching the folder's PascalCase name.
3. Add the module to the graph table above and to `NAMESPACES`/`ALLOWED`
   in `tools/check_boundaries.py` in the same PR.
4. Depend only downward in the graph. If you need something from a module
   above you, move the shared type down or invert with an event/interface
   owned by the lower module — do not add an upward reference.
5. Ship a headless test scene under `tests/` and name it in the contract.

## Changing across modules

Interface-first, in one PR, reviewable in order:

1. Shared types, enums, and events in the lower module.
2. Implementations in each module that consumes them.
3. Demo wiring last.

Never skip or disable a test to land a cross-module change; if a test
encodes the old interface, update its assertions to the new one and say so
in the PR. List old -> new values for any tuning numbers changed.
