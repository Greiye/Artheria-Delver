# steam_wagon

A lorry driven by steam. `Wagon` is a `RigidBody3D` on four sprung wheels and an `IRideable`: the host puts the rider on `Seat`, plays the clip `drive_wagon` and calls `Drive` each physics step. Adapted from the simulation car of [car-sim](https://github.com/Greiye/car-sim).

| Stick | Does |
| --- | --- |
| Forward | steam on, up to `Cruise`; with fast (sprint) up to `Top` |
| Back | brakes, then reverses |
| Left, right | steers |

For anything else that drives it, set `Pull`, `Steer` and `Fast` and leave `Drive` alone.

- **Origin:** on the ground between the axles, facing -Z. About 6 x 2 x 2.8 m.
- **Left alone** it brakes, and is fixed to the ground once still: nobody can push it, and it doesn't fall when streamed ground unloads.
- **`Shuns`** names ground it won't be driven onto, `People` the layer it stops for. Keep people out of its collision mask: a body moved into it would throw it about.
- **`Fallen`, `SetUpright()`, `PutAt()`** get it back on its wheels, or home. **`Bumped`** tells a crash and where.
- **Another vehicle** on the same physics: subclass it. `Made()` gives the numbers, `MakeModel()` the model, `Solids` the collision boxes, `SeatAt` and `Sides` the rider's places, `Drawn()` any other pull on it. [steam_jeep](../steam_jeep/README.md) is one.
- **Numbers:** `WagonTuning`. Handling was tuned by test, not from a real wagon's records.
- **Model:** `models/steam-wagon.marmor`, made into the `.glb` by `node tools/gen_vehicle_models.mjs steam-wagon`. A node is a part; `WagonModel` puts what moves on its pivot, and `WagonModel.Parts` has them by name.

Depends on: `steam_power`, `rideables` (`IRideable`, `StandingRoom`, `DriveInput`). Must not reference `demo/`.
Tests: `tests/steam_wagon_test.tscn`. Run it on Godot Physics and on Jolt: they differ where bodies overlap.
