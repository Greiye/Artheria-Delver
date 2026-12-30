# machines — module contract

Levers, gates, doors, shafts, electricity, lifts and traps of buildings made in
Artheria-Architect: the sims and the nodes that show them. **A copy** of that
repo's `machines/` folder (last taken at 98c605f), in GDScript, so a building does
here exactly what it did in the editor.

- Never edit it here. Change it in Artheria-Architect, whose tests cover it, then
  copy the folder over: `cp ../Artheria-Architect/machines/* addons/machines/`.
  Then remove here what is gone there.
- Runs here: signals, shafts and gears, wind and water wheels (their push is in the
  file), wire, traps, lifts and gates, workers, cranes and crates, workshop machines,
  belts, casks, pipes and pumps between them, boilers and steam engines.
- A boiler here never uses up its water or timber, so it never runs dry or bursts:
  the pools its pump would draw from don't run here (`Steam._uses`).
- Not yet: pipes that empty or fill a pool (a building's water is still here, so an
  open end only pours away), and blocks carried by a bearing or piston, which stay
  where they stand.
- Hosts use `BuildingMachines` in `addons/building_module`, not these scripts.
- References nothing outside this folder (Architect's tests check that).
- Test: `godot --headless --fixed-fps 60 --path . res://tests/machines_test.tscn`
