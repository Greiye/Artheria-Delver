extends SceneTree
# Joins what is small and never moves in each cell into two meshes with one material: the ground, which throws no shadow, and the things on
# it, trees and fences included. The cells stay as they are: OpenWorld hides what is in here and shows this. Run it again after changing a cell:
#   godot --headless --path . -s tools/open_world/join_cells.gd
const CELLS := "res://demo/open_world/cells"
const TO := "res://demo/open_world/joined"
const LOOK := "res://demo/open_world/cells.tres"
const SITE := Vector3(1400, 0, 0)       # OpenWorld.Site: the pictures lie by world position
const MOST := 600                       # triangles. Anything bigger is a building with its own LODs, one draw call as it is
const SHEETS := ["hexagons_medieval", "grass", "dirt", "planks", "cobble", "rock"]
const FLAT := ["Ground", "Road", "Square", "Field", "Turf"]

func _init() -> void:
	DirAccess.make_dir_recursive_absolute(TO)
	for file in ResourceLoader.list_directory(CELLS):
		if file.get_extension() != "tscn": continue
		var cell: Node3D = load(CELLS.path_join(file)).instantiate()
		var at := file.get_basename().split("_")
		var corner := SITE + Vector3(int(at[1]), 0, int(at[2])) * 64.0
		var joined := {"ground": start(), "things": start()}
		var names := PackedStringArray()
		for mesh: MeshInstance3D in cell.find_children("*", "MeshInstance3D", true, false):
			if not fits(mesh, cell): continue
			var where := Transform3D.IDENTITY
			var up: Node = mesh
			while up != cell:
				where = up.transform * where
				up = up.get_parent()
			var top: Node = mesh
			while top.get_parent() != cell: top = top.get_parent()
			var flat: bool = FLAT.any(func(n: String) -> bool: return top.name.begins_with(n)) and (where * mesh.get_aabb()).end.y < 0.25
			for i in mesh.mesh.get_surface_count(): add(joined["ground" if flat else "things"], mesh.mesh, i, paint(mesh, i), where, corner)
			names.append(str(cell.get_path_to(mesh)))
		for part: String in joined:
			var none: bool = joined[part][0].is_empty()
			if none and part != "ground": continue
			var arrays := []
			arrays.resize(Mesh.ARRAY_MAX)
			for i in [[Mesh.ARRAY_VERTEX, 0], [Mesh.ARRAY_NORMAL, 1], [Mesh.ARRAY_TEX_UV, 2], [Mesh.ARRAY_COLOR, 3], [Mesh.ARRAY_INDEX, 4]]: arrays[i[0]] = joined[part][i[1]]
			var made := ArrayMesh.new()
			if not none:
				made.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
				made.surface_set_material(0, load(LOOK))
			if part == "ground":        # every cell has one, empty where the floor has a material of its own (the woods)
				made.set_meta("joins", names)
				made.set_meta("from", FileAccess.get_file_as_string(CELLS.path_join(file)).replace("\r", "").md5_text())
			print("%s %s: %d triangles, %d things, %s" % [file, part, arrays[Mesh.ARRAY_INDEX].size() / 3, names.size(), error_string(ResourceSaver.save(made, TO.path_join("%s_%s_%s.res" % [part, at[1], at[2]]), ResourceSaver.FLAG_COMPRESS))])
		cell.free()
	quit()

func start() -> Array: return [PackedVector3Array(), PackedVector3Array(), PackedVector2Array(), PackedColorArray(), PackedInt32Array()]

func paint(mesh: MeshInstance3D, surface: int) -> Material: return mesh.material_override if mesh.material_override else mesh.get_active_material(surface)

# Fixed, small, solid and in one of the pictures. Doors, things to take and whatever else has a script stays by itself
func fits(mesh: MeshInstance3D, cell: Node) -> bool:
	if mesh.mesh == null or not mesh.visible or mesh.get_script() or mesh.cast_shadow == GeometryInstance3D.SHADOW_CASTING_SETTING_SHADOWS_ONLY: return false
	var up := mesh.get_parent()
	while up != cell:
		if up.get_script(): return false
		up = up.get_parent()
	var triangles := 0
	for i in mesh.mesh.get_surface_count():
		var look := paint(mesh, i) as StandardMaterial3D
		if look == null or look.transparency != BaseMaterial3D.TRANSPARENCY_DISABLED or look.albedo_texture == null or not SHEETS.has(look.albedo_texture.resource_path.get_file().get_basename()): return false
		triangles += order_of(mesh.mesh.surface_get_arrays(i)).size() / 3
	return triangles <= MOST

func order_of(arrays: Array) -> PackedInt32Array: return arrays[Mesh.ARRAY_INDEX] if arrays[Mesh.ARRAY_INDEX] else PackedInt32Array(range(arrays[Mesh.ARRAY_VERTEX].size()))

func add(to: Array, mesh: Mesh, surface: int, look: StandardMaterial3D, where: Transform3D, corner: Vector3) -> void:
	var arrays := mesh.surface_get_arrays(surface)
	var order := order_of(arrays)
	var turned := where.basis.inverse().transposed()
	var flip := where.basis.determinant() < 0.0
	var color := look.albedo_color.srgb_to_linear() / 4.0
	color.a = SHEETS.find(look.albedo_texture.resource_path.get_file().get_basename()) / 15.0
	var new := {}
	for i in range(0, order.size(), 3):
		for j in ([0, 2, 1] if flip else [0, 1, 2]):
			var k := order[i + j]
			if not new.has(k):
				new[k] = to[0].size()
				var at: Vector3 = where * arrays[Mesh.ARRAY_VERTEX][k]
				var up: Vector3 = (turned * arrays[Mesh.ARRAY_NORMAL][k]).normalized()
				to[0].append(at)
				to[1].append(up)
				to[2].append(laid(at, up, look.uv1_scale.x, corner) if look.uv1_triplanar else arrays[Mesh.ARRAY_TEX_UV][k])
				to[3].append(color)
			to[4].append(new[k])

# As the engine's triplanar lays it, from the side the corner looks to most. Whole turns are left out, so that the numbers stay small
func laid(at: Vector3, up: Vector3, scale: float, corner: Vector3) -> Vector2:
	var p := at * scale + (corner * scale - (corner * scale).floor())
	p.y = -p.y
	match up.abs().max_axis_index():
		Vector3.AXIS_X: return Vector2(-p.z, p.y)
		Vector3.AXIS_Y: return Vector2(p.x, p.z)
		_: return Vector2(p.x, p.y)
