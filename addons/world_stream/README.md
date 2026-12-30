# world_stream

Hand-made scenes that come and go by distance, so a large place needs no loading screen. Engine only: copy the folder into any Godot 4 C# project.

Purpose: keep the cells near whoever is followed in the tree, and the rest as one low-detail mesh each.

| Entry point | What it does |
| --- | --- |
| `new CellStreamer { Folder, FarFolder, Follow, Hold }` | Scenes `cell_<x>_<z>.tscn`, each with its corner at its origin; stand-ins `far_<x>_<z>.res` |
| `Follow`, `Hold` | Where the player is; everyone else the ground must stay under (mounts, companions, fights) |
| `Settle(at)` | Everything round a place at once, for arriving behind a black screen |
| `Entered`, `Leaving` | A cell is all in, or about to go. Tune its drawing on `Entered` |
| `ICellState` | On a cell's child, or one below it: what it saves is given back when the cell returns |
| `Export()`, `Import(kept)` | All of that, for a save file |

| Value | |
| --- | --- |
| `CellSize` | 64 m |
| `LoadWithin`, `UnloadBeyond` | 96 m and 128 m to the cell's nearest edge. The gap keeps a border from flickering |
| `MustStand` | 20 m: closer than this the ground is put in at once, whatever the frame costs |
| `FrameBudget` | 1.5 ms a frame for putting things in and taking them out |

Direct children of a cell go in a few per frame, those in the group `ground` first. So give floors and slopes that group, and keep a child small.
Mounts, ferries and anything else that moves between cells belong to the world, not to a cell.

Depends on: nothing. Must not reference another addon or `demo/`.
Tests: `tests/world_stream_test.tscn`. The stand-ins are made by `tools/open_world/far_meshes.gd`.
Design after [Cellblock](https://github.com/liamhendricks/cellblock) (MIT), see `THIRD_PARTY.md`.
