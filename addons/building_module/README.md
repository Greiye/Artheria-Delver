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
  `Rooms` reads only part of a longer building, front to back in metres.
- Block health (`Building.Damage.cs`): every block, wall cell, piece and
  prop has its own, by material (`BuildingStrength`). `Hit(point, way,
  damage, blow)` is one blow, `Damage(point, damage, radius)` a blast; both
  in world space. `BlocksBroken` / static `AnyBroke` say what went,
  `HealthAt` and `IsSolidAt` answer for a point, `Repair()` makes it whole.
  `Building.Rules` turns it off or tougher. Set `MakeBody` before loading to
  give the collision bodies the host's own type, so weapons can tell a wall.
  Nothing is stored per block until it is hit. What a building stands by takes
  5 times (`BuildingStrength.Bearing`) what furniture, props and swing bars do.
  Baked furniture (`fittings`) can't be broken, only fall with its floor. A
  machine part goes when the last block it touched does (`BuildingMachines.Fell`).
- Collapse (`Building.Collapse.cs`, `BuildingFrame.cs`): blocks come down when
  nothing holds them up, and pillars are crushed when what others lose is too
  much for them. A part may be 4 m sideways from support, or 2 m further than as
  built; it carries what its material and section can, or 1.4 times what it did
  as built. So a building never falls for its own design, and what was built in
  the air stays there. The frame is worked out once, on another thread, at the
  first blow; a break then only revisits what stood on it. Each lump falls as
  one node without collision (`FallingBlocks`) and shatters where it lands.
  Static `AnyFalling` tells the host each frame, so it can hurt whoever is under
  it. `BrokenBlock.Fell` marks these blocks. `Rules.Collapse` turns it off, and
  `LoadAt` shows the tonnes on a block.
- `BuildingMachines` (`Building.Machines`, null when the file has none): runs the
  file's machine parts through `addons/machines`. The host says who is about with
  `Bodies`, works levers with `Use(id)` (`Parts` lists them) and decides what a trap
  does in `Hurt`, and what a boulder does to the wall it runs into in `Rammed`.
  `Repair()` makes them anew, so wire them again on `Building.Repaired`. The demo does this in `demo/TrapHarm.cs`.
  `Heard` and `Droned` say what makes a noise and where; `demo/TrapSounds.cs` plays it.
- `MachineTable`: machine parts laid out in code, for places that are no building
  file (Chapter 1's floors). `BuildingMachines.Of(table, …)` runs it.
- `BuildingLiquids` (`Building.Liquids`, null when the file has none): the still water,
  lava and acid of `world.liquids`. `BuildingLiquids.Touching(feet, height)` says what
  someone is in and how deep, in any building; the host decides what that does. The
  demo's `demo/LiquidHarm.cs` slows, floats and hurts people, and tells enemies what to
  go round. Liquids have no body, hold nothing up, can't be broken and don't flow: when
  a basin breaks, its water stays. The skins are `SKINS` of Artheria-Architect's
  `core/liquids.gd`; if they disagree, Architect wins. `liquids/*.gdshader` are its
  shaders without the cutaway.
- `BuildingFile`: parsing (blocks, walls, fittings, prop decor). Pieces of
  several boxes (Artheria: Architect's ruins) carry their boxes and solid
  shape in the file, so new ones need no change here. A host may read a file
  and draw it itself, as `demo/chapter1` does with its temple.
- `DeltaTextures`: Delta-style atlas materials (512x512, 32 texels/m,
  world-space shader, cached). Building pieces + placeholder props are
  textured by default; `DELTA_TEXTURES=0` = flat paint. Atlas loads from
  `addons/building_module/textures/delta_atlas.png` if present, else the
  host demo copy at `demo/textures/delta_atlas.png`. Spec:
  `../../docs/delta-texture-style.md`.
- `BuildingProps` / `BuildingPropDef`: every furnishing of Artheria-Architect, from
  `props/props.json`: model, footprint, real size, what of it is solid, and the post
  or bracket it has on another surface. Files of the old web version have their
  furniture baked into `fittings`; of those only the `prop...` rows are drawn.
  `PropModels` off = placeholder boxes, same collision; a missing model also falls
  back to a box with a warning, never a crash. Lamps and fires give no light yet.
- `PropCopies`: draws equal meshes together, one MultiMesh for each in every 16 m
  square. A copy can be hidden by itself, which is how a broken prop goes.

## Dependencies

- May reference: **no other addon**, except that `BuildingMachines` loads the
  GDScript in `addons/machines` and `BuildingProps` its sheet of surfaces. `props.json`
  also names models in `demo/`: without them those pieces are boxes. Godot + BCL only.
- Forbidden: every other addon namespace and any `demo/` type. The demo's
  building yard wires zip lines and stations; the reader stays ignorant
  of parkour. Export note: add `*.json` to the export filter or building
  files are left behind.

## Test

```sh
godot --headless --fixed-fps 60 --path . res://tests/building_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/block_hp_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/collapse_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/machines_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/liquids_test.tscn
```

## Changing this module

Format changes start in the BuildingModule repo (the exporter), then the
reader here follows in the same change window — never fork the format.
The prop table is never edited by hand: `python3 tools/building_props.py
<Artheria-Architect>` writes it and copies in the models that aren't here yet. One
that is, in any folder, is pointed at instead.
