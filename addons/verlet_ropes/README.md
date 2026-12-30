# verlet_ropes: module contract

Ropes and chains that sag, swing, snap and can be cut, and tails and ears that swing behind the body. GDScript, engine
only: copy the folder into any Godot 4.4+ project. C# hosts load the scripts by path.

| Script | What it is | Entry points |
| --- | --- | --- |
| `rope_sim.gd` (`RopeSim`) | Points joined by links, no nodes | `pin`, `free_point`, `step`, `cut`, `link_near`, `piece_length`, `still` |
| `rope_3d.gd` (`Rope3D`) | A rope hung from where the node is, to nothing, to `far_end` or to a `load` | `cut`, `cut_along(from, to)`, `is_holding`, `tension`, signal `broke(link)` |
| `tail_chain.gd` (`TailChain`) | Swings bone chains of a skeleton | `TailChain.grow(model, roots, stiffness, drag, gravity)` |

- A `load` stays an ordinary `RigidBody3D`: the rope only keeps it from going further than its length. Any cut or snap lets
  it go and emits `broke`. `strength` is the pull in newtons that snaps the rope, `snap_ratio` how far a link stretches first;
  0 is never.
- Blades and shots call `cut_along` with the way they went this tick. Nothing in the game does yet.
- A rope at rest costs a comparison a tick: it sleeps until an end or its load moves, or `wake()`.
- Ropes don't collide with the world. A piece cut loose lies on the floor below it, found by one ray.
- `TailChain` sets up Godot's own `SpringBoneSimulator3D`, which runs in the engine and follows the played clip, so a wag
  still shows. It returns null when no bone has one of the names.

Depends on: nothing. Must not reference another addon or `demo/`.
Test: `godot --headless --fixed-fps 60 --path . res://tests/rope_test.tscn`
