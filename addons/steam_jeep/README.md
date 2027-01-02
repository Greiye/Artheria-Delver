# steam_jeep

A light wooden car driven by steam. `Jeep` is a [`Wagon`](../steam_wagon/README.md) with other numbers, its own model, all four wheels driven and a winch. Driving, getting in and out, `Shuns`, `People` and `PutAt()` are the wagon's.

- **Origin:** on the ground between the axles, facing -Z. About 4.9 x 3 x 2.8 m, 1900 kg. Cruises at 10 m/s, 17 at the most with sprint, turns in about 12 m.
- **Winch:** `Hook()` finds the nearest wall, tree or rock within `RopeLong` (18 m) ahead, `Unhook()` lets go. Driving forward winds it in, driving back pays it out. It lets go by itself when it gets there.
- **What moves:** wheels, axles, springs, crank, rods, pistons, valves, side gears, steering wheel, regulator, reverser, pressure needle, fire, coal, drum, rope and hook. Nothing is animated by itself: each follows the physics or the engine.
- **Parts:** `JeepCondition` has 29 for the [garage](../steam_garage/README.md): the wagon's 24, and hood, side gears, springs, lamps and winch. Each does something: broken gears stop it, tired springs bounce, dead lamps are dark.
- **Model:** `models/jeep.marmor`, made into `jeep.glb` by `node tools/gen_vehicle_models.mjs steam_jeep`, drawn with `addons/pixel_style/nine_model.tres`. A node is a part, with its origin where it turns.

Depends on: `steam_wagon`, `steam_garage`, `steam_power`, `rideables`. Must not reference `demo/`.
Tests: `tests/steam_jeep_test.tscn`.
