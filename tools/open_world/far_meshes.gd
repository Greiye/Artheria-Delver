extends SceneTree
# One low-detail mesh for each cell of a streamed world, shown while the cell itself isn't there. Run it again after changing a cell:
#   godot --headless --path . -s tools/open_world/far_meshes.gd
const CELLS := "res://demo/open_world/cells"
const FAR := "res://demo/open_world/far"
const LEAST := 2.2      # metres: anything smaller is not seen from that far

func _init() -> void:
	DirAccess.make_dir_recursive_absolute(FAR)
	for file in ResourceLoader.list_directory(CELLS):
		if file.get_extension() != "tscn": continue
		var cell: Node3D = load(CELLS.path_join(file)).instantiate()
		var tools := {}
		var triangles := 0
		for mesh: MeshInstance3D in cell.find_children("*", "MeshInstance3D", true, false):
			var at := Transform3D.IDENTITY
			var up: Node = mesh
			while up != cell:
				at = up.transform * at
				up = up.get_parent()
			var size := (at * mesh.get_aabb()).size
			if mesh.has_meta("near") or maxf(size.x, maxf(size.y, size.z)) < LEAST: continue
			for i in mesh.mesh.get_surface_count():
				var paint: Material = mesh.material_override if mesh.material_override else mesh.mesh.surface_get_material(i)
				if not tools.has(paint):
					tools[paint] = SurfaceTool.new()
					tools[paint].begin(Mesh.PRIMITIVE_TRIANGLES)
				triangles += add(tools[paint], mesh.mesh, i, at)
		var far := ArrayMesh.new()
		for paint in tools:
			tools[paint].index()
			far = tools[paint].commit(far)
			far.surface_set_material(far.get_surface_count() - 1, paint)
		var to := FAR.path_join(file.get_basename().replace("cell_", "far_") + ".res")
		print(to, " ", triangles, " triangles, ", far.get_surface_count(), " materials, ", error_string(ResourceSaver.save(far, to, ResourceSaver.FLAG_COMPRESS)))
		cell.free()
	quit()

# The coarsest version of it there is, without tangents or anything else the paints here don't use
func add(to: SurfaceTool, mesh: Mesh, surface: int, at: Transform3D) -> int:
	var made := ImporterMesh.from_mesh(mesh)
	var arrays := mesh.surface_get_arrays(surface)
	var lods := made.get_surface_lod_count(surface)
	var use: PackedInt32Array = made.get_surface_lod_indices(surface, lods - 1) if lods > 0 else (arrays[Mesh.ARRAY_INDEX] if arrays[Mesh.ARRAY_INDEX] else PackedInt32Array(range(arrays[Mesh.ARRAY_VERTEX].size())))
	var uvs = arrays[Mesh.ARRAY_TEX_UV]
	var colours = arrays[Mesh.ARRAY_COLOR]
	var turned := at.basis.inverse().transposed()
	var colors = arrays[Mesh.ARRAY_COLOR] if at_paint(mesh, surface) else null
	for i in use:
		if colors: to.set_color(colors[i])
		to.set_normal((turned * arrays[Mesh.ARRAY_NORMAL][i]).normalized())
		to.set_uv(uvs[i] if uvs else Vector2.ZERO)
		if colours: to.set_color(colours[i])
		to.add_vertex(at * arrays[Mesh.ARRAY_VERTEX][i])
	return use.size() / 3

# The houses in demo/town have their paint in the corners' colour
func at_paint(mesh: Mesh, surface: int) -> bool: return mesh.surface_get_material(surface) is ShaderMaterial
