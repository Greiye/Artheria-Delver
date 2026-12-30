# scene_tuning

Cheaper drawing for a scene that is already built. Engine only: copy the folder into any Godot 4 C# project.

| Call | What it does | Use it when |
| --- | --- | --- |
| `SceneTuner.Occlude(root)` | An occluder in every big box of the plain static bodies under `root`, and occlusion culling on while `root` is in the tree | Rooms and streets with much behind the walls. It costs the CPU a little each frame, so measure |
| `SceneTuner.HideSmall(root)` | Small meshes stop being drawn once they are about 5 pixels high | Props, bottles, lamps |
| `SceneTuner.Sun(sun)` | 2 shadow splits over 60 m, from 4 over 100 m | One sun, action within 60 m |
| `SceneTuner.Box(size, material)` | A box from one shared cube, so equal materials can be drawn together | Materials laid on by world position |
| `new SparseAnimation { Player, Body }` | Bystanders animate less often far off, and not at all unseen | Crowds. Not fighters: their hits are timed by clips |

`SceneTuner.Enabled = false` before the scene is built gives the old behaviour, to compare.
Not occluded: bodies with a script (doors, breakable things). Never call `Occlude` on see-through boxes.

Tests: `tests/scene_tuning_test.tscn`. Costs per view: `tests/render_bench.tscn` (`-- only=street tuned=0`), needs a window.
