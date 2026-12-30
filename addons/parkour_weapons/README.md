# parkour_weapons — module contract

Carried weapons for the parkour motor: pistol/knife/hammer/sword handling,
throwing, carry slots, hit sounds, and weapon familiarity (practice makes
a specific weapon handle better). Graph rules:
[../../MODULES.md](../../MODULES.md).

## Entry points (host-facing)

- `ParkourWeapons` (Node3D): the weapons node on the character; draw,
  put away, attack/aim input, `InfiniteKnives`.
- `Weapon` / `WeaponFamily` enums, `WeaponItem`, `MadeWeapon` (a crafted
  weapon's shape + numbers, set by weapon_crafting), `WeaponModels`. The
  models are `models/*.marmor`; `node tools/gen_weapon_models.mjs` makes the
  `.glb` files from them.
- `CarrySlots` (Node): where each weapon sits on the body when put away.
- `WeaponFamiliarity`: per-weapon practice score and gain rates. This is
  the one type `weapon_crafting` may reference.
- `ThrownKnife`, `HitSounds`, `AimCircle`, `IDamageable`.
- `LongWeapon` / `LongMove` (`ParkourWeapons.Long.cs`): a staff, spear or long
  club held in both hands. Attack goes through its moves, aim and attack
  thrusts or swings the hardest, crouched it sweeps the legs. Its length is its
  reach; its weight sets the damage and the pace.
- `MadeBow` (`ParkourWeapons.Bow.cs`): a bow that owns its draw, damage, speed,
  sway and string. Aim draws and attack looses; attack alone is a quick shot.
  Aim and next weapon picks the other arrow (`OtherArrow`; a host with
  `HostStepsThrough` calls it itself).
- Both go on the back (`OnBack`) for climbing, hanging, vaults, rolls and lying
  down, and come back to hand after.

## Dependencies

- May reference: **parkour_movement** only.
- Forbidden: `ParkourClasses`, `WeaponCrafting`, `BuildingModule`,
  `CaptureTool`, `AgentAi`, any `demo/` type. Classes decide *when* a
  weapon acts; this module owns *how* the weapon behaves. New class
  behavior goes in parkour_classes, not here.

## Test

```sh
godot --headless --fixed-fps 60 --path . res://tests/familiarity_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/familiarity_play_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/staff_bow_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/smoke_test.tscn
```

## Changing this module

Interface-first: a new weapon kind starts as a `Weapon`/`WeaponFamily`
value + `WeaponItem` numbers, then handling in `ParkourWeapons`, then
class/demo wiring. Changing `WeaponFamiliarity`'s API also touches
weapon_crafting — update both in the same PR.
