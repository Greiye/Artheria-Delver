# machines — module contract

Levers, gates, doors, shafts, electricity, lifts and traps of buildings made in
Artheria-Architect: the sims and the nodes that show them. **A copy** of that
repo's `machines/` folder (last taken at the merge of its surface parts and trap
sounds, without the textures), in GDScript, so a building does
here exactly what it did in the editor.

- Never edit it here. Change it in Artheria-Architect, whose tests cover it, then
  copy the folder over: `cp ../Artheria-Architect/machines/*.gd* addons/machines/`.
- Hosts use `BuildingMachines` in `addons/building_module`, not these scripts.
- References nothing outside this folder (Architect's tests check that).
- Test: `godot --headless --fixed-fps 60 --path . res://tests/machines_test.tscn`
