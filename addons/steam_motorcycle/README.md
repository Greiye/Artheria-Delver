# steam_motorcycle

A motorcycle with a boiler between the knees. `SteamMotorcycle` is a `Mount` of `rideables`, so it is got on, driven and left like the horse. `MotorcycleModel` goes in its `Body` and moves the forks, wheels, pistons and rods.

It goes where the stick points and leans to get there. It turns as hard as it leans, so a fast one turns wide. It balances by itself; three things throw the rider:

| What | When |
| --- | --- |
| A knock | over 7 m/s straight into something. Along a wall it scrapes |
| A landing | over 9 m/s onto the ground, a drop of about 4 m, or leaning over 28° |
| A slide | turning and braking ask for more than the ground holds. The back steps out first; easing off catches it |

It then lies on its side until `PickUp`. Left at speed it runs on and falls. In deep water it is put back where it was last dry.

| Value | |
| --- | --- |
| Speed | 10 m/s cruising, 19.8 m/s (70 km/h) with sprint; brakes 8 m/s² |
| Lean | 42° at most, 2.2 rad/s |
| `Grip` | of the ground at a place: 1 is a dry road |
| `Sinks` | where it is lost: deep water |
| `Engine` | of `steam_power`, a fifth of the wagon's, straight on the back wheel. Cruising the fire keeps up; flat out the pressure falls |

The host handles `Threw(velocity)`: take the rider off and let the body fly. `MotorcycleModel.Dress` gives the materials for metal, wood and leather.

The model is `models/motorcycle.marmor`, made into the `.glb` by `node tools/gen_weapon_models.mjs motorcycle`.

It is `ISteamDriven`: the host shows its gauges and pulls its whistle.

Depends on: `rideables`, `steam_power`. Must not reference another addon or `demo/`.
Tests: `tests/motorcycle_test.tscn`; with the player, `tests/rideables_test.tscn`.
