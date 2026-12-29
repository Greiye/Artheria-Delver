# building_module — module contract

Reader for buildings exported by the separate BuildingModule sandbox repo
(`.building.json`, same files Iron Sparrow uses). Stands alone: needs no
other addon. The sandbox is the source of truth for building data and the
dungeon-prop table; this module only loads and stands buildings up.
Graph rules: [../../MODULES.md](../../MODULES.md).

## Entry points (host-facing)

- `Building` (Node3D): `AddChild(new Building { File = "res://….building.json" })`
  or `Load(path)`. Origin is footprint centre at ground level, door side
  toward -Z. `Data` holds size, solids, markers (entrance/loot/stations);
  `Cables` gives zip-line ends for the host to hang `ZipLine`s on.
- `BuildingMachines` (`Building.Machines`, null when the file has none): runs the
  file's machine parts through `addons/machines`. The host says who is about with
  `Bodies`, works levers with `Use(id)` (`Parts` lists them) and decides what a trap
  does in `Hurt`. The demo does this in `demo/TrapHarm.cs`.
- `BuildingFile`: parsing (blocks, walls, fittings, prop decor).
- `DeltaTextures`: Delta-style atlas materials (512x512, 32 texels/m,
  world-space shader, cached). Building pieces + placeholder props are
  textured by default; `DELTA_TEXTURES=0` = flat paint. Atlas loads from
  `addons/building_module/textures/delta_atlas.png` if present, else the
  host demo copy at `demo/textures/delta_atlas.png`. Spec:
  `../../docs/delta-texture-style.md`.
- `BuildingProps` / `BuildingPropDef`: the prop table mirrored from
  BuildingModule's `core/props.js` — model file, footprint, height,
  scale 0.5. `PropModels` flag off = placeholder boxes, same collision;
  a missing model also falls back to a box with a warning, never a crash.

## Dependencies

- May reference: **no other addon**, except that `BuildingMachines` loads the
  GDScript in `addons/machines`. Godot + BCL only.
- Forbidden: every other addon namespace and any `demo/` type. The demo's
  building yard wires zip lines and stations; the reader stays ignorant
  of parkour. Export note: add `*.json` to the export filter or building
  files are left behind.

## Test

```sh
godot --headless --fixed-fps 60 --path . res://tests/building_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/machines_test.tscn
```

## Changing this module

Format changes start in the BuildingModule repo (the exporter), then the
reader here follows in the same change window — never fork the format.
Prop-table edits must match `core/props.js` exactly; if the two disagree,
the sandbox wins and this table is the bug.
