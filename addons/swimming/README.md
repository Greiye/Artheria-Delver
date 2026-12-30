# swimming

Water one can swim in, whoever owns it. Engine only: copy the folder into any Godot 4 C# project.

| Class | What it does |
| --- | --- |
| `Waters` | The one place to ask where there is water. `Add(source)`, `Remove(source)`, `At(point)` gives the surface height, the flow, the walking speed left and whether one can dive |
| `WaterBox` | A box of water for hand-built places. Its surface may be over the roof: no air |
| `SwimMotion` | The velocity of a swimmer from where they push. Floats at the surface, sinks slowly below |
| `Breath` | Air left, and the health lost without it |
| `UnderwaterView` | A CanvasLayer that watches the camera in use: waterline, tint, fog, dull sound, vignette when short of air. `Bubbles(...)` |
| `Caustics.Over(room, surface)` | Wavering light inside a box. Forward+ only: it reads the depth and normal pictures |
| `SpineWave` | A SkeletonModifier3D that waves a row of bones: tail, fins, long hair |
| `FishSchool` | A school in one draw call that follows a closed `Curve3D` and scatters from `Scare` |
| `SwimSounds` | Splash, strokes, dart |

| Value | |
| --- | --- |
| Stroke, hard kick, dart | 2.2, 3.5, 5 m/s |
| Sinking when idle | 0.2 m/s |
| Breath | 45 s, half that at hard work, 2 s to refill; then 10 health a second |
| Dart | 2 s of breath, 0.9 s rest |
| Feet under the surface when afloat | 1.35 m |

Depends on: nothing. Must not reference another addon or `demo/`.
Tests: `tests/swimming_test.tscn`. Licences of the two adapted shaders: `LICENSE.txt`.
