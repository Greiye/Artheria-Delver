# steam_power

A boiler, an engine, and what is seen and heard of them, for anything driven by steam. Engine only: copy the folder into any Godot 4 C# project.

| Class | What it is |
| --- | --- |
| `Boiler` | Fire, water, pressure. Heat in and steam out decide the pressure. `Step(dt, drawn, blast)`; a fireman stokes and feeds it unless `Stokes` is off. No node |
| `SteamEngine` | Cylinders on a crank, joined to the wheels without gears. Set `Regulator` (0..1) and `Reverser` (-1..1), call `Turn(dt, spin)` for the torque as often as the drive is worked out, and `Settle(dt)` once a physics step. No node |
| `SteamEffects` | A node: chimney smoke, exhaust puffs, safety valve and whistle, with their sounds, all made in code. Say where the openings are |
| `ISteamDriven` | `Engine` and `RoadSpeed`: enough for a host to show gauges and pull the whistle (`Engine.Whistling`) |
| `BoilerTuning`, `EngineTuning` | Every size. `Scaled(0.2f)` is the same thing a fifth as big |

`Tightness`, `Draws` (boiler) and `Health` (engine) are 1 when sound; wear and damage lower them. Under 15% water the plug over the fire melts and puts it out; `Light()` works again once there is water and coal. `Save()` and `Load()` keep a boiler's state.

Not real, on purpose: coal and water go `Appetite` (2) times too fast, and a cold boiler raises steam `Kindles` (5) times too fast.

Depends on: nothing. Must not reference another addon or `demo/`.
Tests: `tests/steam_wagon_test.tscn` (its first part).
