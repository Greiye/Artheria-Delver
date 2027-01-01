extends SceneTree
# What never moves in a cell of a streamed world throws its shadow as one mesh: one draw for each split of the sun instead of one for each
# thing. Looks the same. Run it again after changing a cell (tests/scene_tuning_test.tscn says when one is out of date):
#   godot --headless --path . -s tools/open_world/shadow_meshes.gd
const CELLS := "res://demo/open_world/cells"
const TO := "res://demo/open_world/shadows"
const OFF := 2.5        # how coarse, as ImporterMesh.get_surface_lod_size gives it: an outline a few cm off

const PART := 32.0      # metres: a cell in four, so that the near split of the sun draws only what is near

func _init() -> void:
	DirAccess.make_dir_recursive_absolute(TO)
	for old in DirAccess.get_files_at(TO): DirAccess.remove_absolute(TO.path_join(old))
	for file in ResourceLoader.list_directory(CELLS):
		if file.get_extension() != "tscn": continue
		var cell: Node3D = load(CELLS.path_join(file)).instantiate()
		var parts := {}
		for mesh: MeshInstance3D in cell.find_children("*", "MeshInstance3D", true, false):
			if mesh.cast_shadow == GeometryInstance3D.SHADOW_CASTING_SETTING_OFF or not stays(mesh, cell): continue
			var at := Transform3D.IDENTITY
			var up: Node = mesh
			while up != cell:
				at = up.transform * at
				up = up.get_parent()
			var middle := (at * mesh.get_aabb()).get_center()
			var which := int(middle.x >= PART) + 2 * int(middle.z >= PART)
			if not parts.has(which): parts[which] = Part.new()
			parts[which].add(mesh.mesh, at)
			parts[which].joined.append(String(cell.get_path_to(mesh)))
		for which in parts:
			var dark: ArrayMesh = parts[which].made()
			dark.set_meta("cell", FileAccess.get_md5(CELLS.path_join(file)))
			var to := TO.path_join("%s_%d.res" % [file.get_basename().replace("cell_", "shadow_"), which])
			print(to, " ", parts[which].joined.size(), " things, ", parts[which].order.size() / 3, " triangles, ", error_string(ResourceSaver.save(dark, to, ResourceSaver.FLAG_COMPRESS)))
		cell.free()
	quit()

class Part:
	var corners := PackedVector3Array()
	var order := PackedInt32Array()
	var kept := {}
	var joined := PackedStringArray()

	func add(mesh: Mesh, at: Transform3D) -> void:
		var made := ImporterMesh.from_mesh(mesh)
		if made.get_surface_lod_count(0) == 0: made.generate_lods(60.0, 25.0, [])
		for i in made.get_surface_count():
			var arrays := made.get_surface_arrays(i)
			var use: PackedInt32Array = arrays[Mesh.ARRAY_INDEX] if arrays[Mesh.ARRAY_INDEX] else PackedInt32Array(range(arrays[Mesh.ARRAY_VERTEX].size()))
			for l in made.get_surface_lod_count(i):
				if made.get_surface_lod_size(i, l) < OFF: use = made.get_surface_lod_indices(i, l)
			for v in use:
				var p: Vector3 = (at * arrays[Mesh.ARRAY_VERTEX][v]).snappedf(0.001)
				if not kept.has(p): kept[p] = corners.size(); corners.append(p)
				order.append(kept[p])

	func made() -> ArrayMesh:
		var arrays := []
		arrays.resize(Mesh.ARRAY_MAX)
		arrays[Mesh.ARRAY_VERTEX] = corners
		arrays[Mesh.ARRAY_INDEX] = order
		var dark := ArrayMesh.new()
		dark.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
		dark.set_meta("joined", joined)
		return dark

# Nothing with a script on it or above it (doors, things to pick up), nothing see-through
func stays(mesh: MeshInstance3D, cell: Node) -> bool:
	if not mesh.visible or mesh.mesh == null: return false
	var up: Node = mesh
	while up != cell:
		if up.get_script() or up is AnimatableBody3D or up is RigidBody3D: return false
		up = up.get_parent()
	for i in mesh.mesh.get_surface_count():
		var paint: Material = mesh.material_override if mesh.material_override else mesh.mesh.surface_get_material(i)
		if paint is BaseMaterial3D and paint.transparency != BaseMaterial3D.TRANSPARENCY_DISABLED: return false
	return true
