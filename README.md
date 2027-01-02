# Artheria: Delver

[![GitHub repository](https://img.shields.io/badge/GitHub-Greiye%2FArtheria--Delver-181717?logo=github)](https://github.com/Greiye/Artheria-Delver)

Artheria: Delver is a Godot 3D action game project built around an agility-driven parkour motor, class-based combat, and a growing set of reusable game modules. The project includes a playable demo with a start menu, traversal areas, class and combat tests, and a first tavern campaign encounter.

The project began as a parkour module and has grown into a game. Its main movement system remains usable as a standalone addon; other systems are layered around it rather than built into the motor.

## Key systems

- **Movement and parkour:** `parkour_movement` handles ordinary locomotion and climbing alongside vaults, ledges, bars, poles, zip lines, slides, wall runs, flips, balance, and ragdoll recovery. The motor reports events for the host game to connect to animation, sound, and camera behavior.
- **Agility:** A rating from 1 to 20 drives movement speed, maneuver timing, air control, grip, and maneuver unlocks. Rating 8 is the module's normal baseline. The source of truth is [`AgilityTable.cs`](addons/parkour_movement/AgilityTable.cs); see [Maneuver timing](docs/timing-cadence.md) for how the speed curve works.
- **Magic and air dash:** Magic is optional and off by default. With it enabled, the motor can extend human-scale moves, including additional air dashes and wall runs. The first air dash is an ordinary burst; later dashes in the same airtime are treated as magic. See the [movement module contract](addons/parkour_movement/README.md) for configuration and integration details.
- **Classes and combat:** `parkour_classes` layers distinct fighting styles, skills, enemies, allies, and combat on top of the movement motor. The demo includes a tavern encounter with enemy waves and a boss.
- **Weapons and crafting:** `parkour_weapons` handles carried and thrown weapons and weapon familiarity. `weapon_crafting` provides a hands-on workshop for shaping and assembling weapons, including bows.

## Project structure

| Path | Purpose |
| --- | --- |
| `demo/` | Start menu, playable scenes, campaign content, characters, and demo wiring |
| `addons/parkour_movement/` | Reusable agility-rated movement, climbing, parkour, freerunning, and magic |
| `addons/parkour_classes/` | Classes, combat, enemies, and allies |
| `addons/parkour_weapons/` and `addons/weapon_crafting/` | Weapon use, familiarity, and crafting |
| `addons/agent_ai/` | Game-agnostic AI core used by the enemy adapter |
| `addons/building_module/` | Loader for `.building.json` building data |
| `addons/machines/` | Machines and traps in buildings, copied from Artheria-Architect |
| `addons/parkour_dialogue/` | Dialogue service and game integration |
| `addons/capture_tool/` | Reusable screenshot and clip capture |
| `addons/parkour_sim/` | Early simulation-core spike |
| `tests/` | Headless Godot test scenes |
| `docs/` | Design and implementation notes |

The addon dependency rules and module contracts are documented in [MODULES.md](MODULES.md). The vendored Dialogue Manager dependency lives in `addons/dialogue_manager/`.

## Getting started

The project targets **Godot 4.8 .NET** and **.NET 10**. Install the Godot .NET build and .NET 10 SDK, then open `project.godot` in Godot. The configured main scene is `demo/start_menu.tscn`; run the project from the editor to launch the demo.

From a terminal at the repository root, build the C# project and run the headless smoke test:

```sh
dotnet build --nologo
godot --headless --fixed-fps 60 --path . res://tests/smoke_test.tscn
```

The smoke test exercises movement and several connected game systems. Other focused test scenes are in `tests/`; CI runs the broader test matrix. To export the Windows build, install the matching Godot export templates and use the `Artheria Project Delver Windows Desktop` preset in `export_presets.cfg`. For the browser build that itch.io plays, run `tools/web/build.sh out.zip` on Linux; Godot has no C# web export of its own, so it uses a community engine build.

## Controls

Traversal controls documented by the class module use an Xbox-style gamepad layout:

| Input | Traversal action |
| --- | --- |
| Left stick | Move |
| A | Jump, vault, or climb |
| X | Dash |
| Y | Free-running |
| B | Slide, crouch, or drop |
| RB | Flip |
| L3 | Sprint |

Controls change by class and combat stance; see [the class control reference](addons/parkour_classes/README.md#gamepad-layout). The movement addon also supports host-configurable input action names.

## Contributing and development

Before changing an addon, read its `README.md` contract and the dependency rules in [MODULES.md](MODULES.md). Keep addon dependencies within the documented graph, and add or update the relevant headless test when changing behavior. For changes that touch more than one addon, run the boundary check:

```sh
python3 tools/check_boundaries.py
```

The project CI builds the .NET project, imports the Godot project, runs the headless test suites, and checks performance budgets. Module-specific test commands and host integration guidance are in each addon's README.
