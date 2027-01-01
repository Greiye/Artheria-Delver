# steam_garage

Looks into a [steam wagon](../steam_wagon/README.md) and works on it. Adapted from the X-ray garage of [car-sim](https://github.com/Greiye/car-sim), with steam parts.

- **`WagonCondition`**, a child of the `Wagon`: how each of its 24 parts is, how driving and crashes wear them, and what that does. Works without the garage. `Save()` and `Load()` for a save file, `DamageAt()` for blows and blasts, `Charge` to take payment (unset, work is free), `WearScale` and `CrashScale` 0 to turn them off.
- **Other vehicles:** subclass `WagonCondition` with its own `All`, `Needed`, `Pulling` and `Find()`, and put it in the vehicle. The garage reads its parts from there. [steam_jeep](../steam_jeep/README.md) does.
- **`Garage`**, anywhere in the scene: `Open(wagon)` on one that stands still and empty, `Close()`. It takes the camera and the mouse; the host holds its player still meanwhile. `Close()` refuses while a wheel, a brake or the steering is off; `Close(true)` puts them on first. It also closes itself when the wagon is freed.
- **`WagonXray`**: three views, as it is, through the body, and through boiler, cylinders and tank as well. Green is sound, amber worn, red bad, blue missing.

| Worn | Does |
| --- | --- |
| Boiler, tubes, firebox, safety valve | leak: the pressure won't stay up. Missing: no steam and no fire |
| Chimney, smokebox, grate | dull fire, steam comes back slowly |
| Cylinders, pistons, valves, crank, chain | less pull for more steam |
| Pump, tank | less water; without it the boiler runs dry, which burns the tubes |
| Wheels, brakes, steering | less grip, weak brakes, slow steering |

Each part is of one of three tiers, `PartTier.All`, picked in the garage when a new one is made (`Garage.Choose`, `WagonCondition.Replace(id, tier)`; `Make(id, tier)` sets one without work):

| Tier | Wears and breaks | Gains | Price |
| --- | --- | --- | --- |
| Iron | as before | none | 1x |
| Steel | 40% slower | half of the best | 2.5x |
| Masterwork | 65% slower | the best | 6x |

The best is 3 to 15% more pull a part, 5 to 15% more heat from the fire, 10% more grip, 30% more braking, 50% more water carried (`WagonParts.Gains`). Boiler shell, firebox and safety valve only last longer.

Parts work fully down to 80%. Mending is for parts on the bench and tops out 8% lower each time; a new one is sound. Any steam that was up is raised again on leaving, if the boiler is whole.

Parts, their order and their texts: `WagonParts.cs`. What the wagon alone doesn't show is `models/wagon-insides.marmor`, made into the `.glb` by `node tools/gen_vehicle_models.mjs wagon-insides`.

Depends on: `steam_power`, `steam_wagon`. Must not reference `demo/`.
Tests: `tests/steam_garage_test.tscn`.
