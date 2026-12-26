# parkour_sim — simulation core (slice 1 spike)

Contract: `core/` is plain C# (`ParkourSim`), zero Godot references, enforced
by `tests/sim_spike_test.tscn`. `godot/` (`ParkourSim.Godot`) is the only
bridge layer. No references to other addons or demo.
Locked 2026-12-26: JSON defs (`data/sim/`), 1 m cells, 20 Hz tick, DM 5th
participant, 64 Active / 256 Nearby caps, binary deltas + JSON debug (later slice).
Budget: sim total ≤2.5 ms avg; senses bucket 1.0 ms. Spike benchmarks
1,000 struct creatures vs 1,000 Node creatures; numbers in PR.
Run: `godot --headless --fixed-fps 60 --path . res://tests/sim_spike_test.tscn`
