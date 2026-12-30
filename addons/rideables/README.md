# rideables

One way on and off anything that carries people. Engine only: copy the folder into any Godot 4 C# project.

`IRideable`: `CanEnter`, `Enter`, `Drive(input, delta)`, `TryExit(out spot)`, `Leave`, `Seat`, `Pose`, `PoseAt`, `Going`. While somebody is on it, it owns the movement; the host puts the rider on `Seat`, plays the clip named `Pose` and calls `Drive` each physics step. `TryExit` finds clear, level ground beside it and is false where there is none. `Leave` asks nothing, for a death or a cutscene.

| Class | What it is | Values |
| --- | --- | --- |
| `Horse` | Goes where the stick points, in three paces | walk 1.8, trot 4.5, gallop 11 m/s; gains 4.5, stops 9 m/s²; turns 2.6 rad/s slow, 1.05 at a gallop; refuses a drop over 1.2 m and whatever `Shuns` names |
| `Rowboat` | Forward and back row, left and right turn it. Stays in water over 0.3 m deep | top 2.6 m/s, pull 1.1 m/s², drag 0.35 /s, turn 0.55 rad/s |
| `Bench` | A seat on something that goes by itself | seat 0.48 m |
| `PathTransit` | A deck along a `Path3D` from `Stop` to `Stop` and back, or round a closed one. People stand and walk on it. Waits for anyone in its way | speed, easing and wait per ride; 0.5 m kept clear |

A new ride: derive from `Mount` for a body of its own, or implement `IRideable`.

Depends on: nothing. Must not reference another addon or `demo/`.
Tests: `tests/rideables_test.tscn`, `tests/path_transit_test.tscn`.
