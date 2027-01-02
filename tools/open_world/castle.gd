extends SceneTree
# The castle on its hill, the ledges up to it from the town and the four cells they stand in, laid out afresh: anything moved by hand there is
# lost. ground.gd puts the land under it afterwards:
#   godot --headless --path . -s tools/open_world/castle.gd -- /tmp/heights.bin && xvfb-run godot --path . -s tools/open_world/ground.gd -- /tmp/heights.bin flat=castle
const CELLS := "res://demo/open_world/cells"
const MIDDLE := Vector3(92, 40, -52)        # heights.py levels the hill there
const STONE := Color(0.86, 0.79, 0.68); const SLATE := Color(0.3, 0.42, 0.62); const TIMBER := Color(0.42, 0.3, 0.2)
var h: PackedFloat32Array
var tool := SurfaceTool.new()
var solids := []

func _init() -> void:
	h = FileAccess.get_file_as_bytes(OS.get_cmdline_user_args()[0]).to_float32_array()
	build()
	var cells := {}
	for x in 2: for z in [-1, -2]:
		var root := Node3D.new(); root.name = "Cell_%d_%d" % [x, z]; cells[Vector2i(x, z)] = root
	var home: Node3D = cells[Vector2i(1, -1)]
	var castle := StaticBody3D.new(); castle.position = MIDDLE - Vector3(64, 0, -64); castle.set_meta("surface", "stone"); put(home, home, castle, "Castle")
	for solid in solids:
		var shape := CollisionShape3D.new(); shape.shape = solid[0]; shape.position = solid[1]; put(home, castle, shape, "Shape%d" % castle.get_child_count())
	var seen := MeshInstance3D.new(); seen.mesh = load("res://demo/open_world/meshes/castle.res"); put(home, castle, seen, "Mesh")
	ledges(home)
	trees(cells)
	for at: Vector2i in cells:
		var packed := PackedScene.new(); packed.pack(cells[at])
		print(at, " ", error_string(ResourceSaver.save(packed, CELLS.path_join("cell_%d_%d.tscn" % [at.x, at.y])))); cells[at].free()
	quit()

func put(root: Node, parent: Node, node: Node, name: String) -> void: node.name = name; parent.add_child(node); node.owner = root
func high(x: float, z: float) -> float:
	var u := (x + 512) / 2; var v := (z + 512) / 2; var i := int(u); var j := int(v); u -= i; v -= j
	return lerpf(lerpf(h[(j * 641 + i) * 3], h[(j * 641 + i + 1) * 3], u), lerpf(h[((j + 1) * 641 + i) * 3], h[((j + 1) * 641 + i + 1) * 3], u), v)

# ---------- the castle: boxes and tubes of eight sides, one mesh ----------
func part(mesh: PrimitiveMesh, at: Vector3, colour: Color) -> void:
	var arrays := mesh.get_mesh_arrays()
	for i in arrays[Mesh.ARRAY_INDEX]: tool.set_normal(arrays[Mesh.ARRAY_NORMAL][i]); tool.set_color(colour); tool.add_vertex(arrays[Mesh.ARRAY_VERTEX][i] + at)
func box(at: Vector3, size: Vector3, colour := STONE, solid := true) -> void:       # at: the middle of its foot
	var mesh := BoxMesh.new(); mesh.size = size; part(mesh, at + Vector3.UP * size.y / 2, colour)
	if solid: var shape := BoxShape3D.new(); shape.size = size; solids.append([shape, at + Vector3.UP * size.y / 2])
func tower(at: Vector3, wide: float, tall: float) -> void:
	var mesh := CylinderMesh.new(); mesh.top_radius = wide; mesh.bottom_radius = wide * 1.06; mesh.height = tall + 1; mesh.radial_segments = 8; mesh.rings = 0; mesh.cap_bottom = false; part(mesh, at + Vector3.UP * (tall - 1) / 2, STONE)
	var roof := CylinderMesh.new(); roof.top_radius = 0.0; roof.bottom_radius = wide * 1.3; roof.height = wide * 3.2; roof.radial_segments = 8; roof.rings = 0; part(roof, at + Vector3.UP * (tall + wide * 1.6), SLATE)
	var shape := CylinderShape3D.new(); shape.radius = wide; shape.height = tall; solids.append([shape, at + Vector3.UP * tall / 2])

func build() -> void:
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	for side in [-1, 1]:
		box(Vector3(side * 21, -1, 0), Vector3(2, 9, 42))
		for end in [-1, 1]:
			box(Vector3(end * 12.25, -1, side * 21), Vector3(19.5, 9, 2)); tower(Vector3(end * 21, 0, side * 21), 3.0, 13)     # a gate 5 m wide in the south and in the north
			tower(Vector3(end * 4.4, 0, side * 21), 1.9, 11.5)
		box(Vector3(0, 5, side * 21), Vector3(7, 3, 2))
		for i in 15: box(Vector3(side * 21.6, 8, -16.8 + i * 2.4), Vector3(0.8, 0.9, 1.2), STONE, false)
		for i in 16: if absf(i - 7.5) > 2: box(Vector3(-18 + i * 2.4, 8, side * 21.6), Vector3(1.2, 0.9, 0.8), STONE, false)
	# The keep and the towers that are seen from the market
	box(Vector3(0, -1, -3), Vector3(16, 17, 13)); box(Vector3(-3, 16, -6), Vector3(9, 11, 7)); box(Vector3(0, -1, 3.6), Vector3(3, 4.5, 0.5), TIMBER, false)
	for at in [[-8, -9, 2.3, 25], [8, -9, 2.6, 30], [8, 3, 2.1, 22], [-8, 3, 2.1, 20], [-3, -7, 3.0, 40], [3.5, -3, 1.6, 27]]: tower(Vector3(at[0], 0, at[1]), at[2], at[3])
	box(Vector3(-15, 0, 10), Vector3(6, 3.4, 9), STONE); box(Vector3(-15, 3.4, 10), Vector3(6.8, 0.5, 9.8), SLATE); box(Vector3(14, 0, 12), Vector3(7, 3, 6), STONE); box(Vector3(14, 3, 12), Vector3(7.8, 0.5, 6.8), SLATE)
	tool.index(); tool.set_material(load("res://demo/open_world/ground/castle.tres"))
	var mesh := tool.commit(); print("castle: ", mesh.surface_get_array_index_len(0) / 3, " triangles, ", error_string(ResourceSaver.save(mesh, "res://demo/open_world/meshes/castle.res", ResourceSaver.FLAG_COMPRESS)))
	mesh.take_over_path("res://demo/open_world/meshes/castle.res")

# Rock to climb by, straight up from the end of the street: each 1.9 m above the last
func ledges(home: Node3D) -> void:
	# From the top down, each at least 1.6 m out from the one over it: room to stand
	var out := -24.0
	for i in range(14, 0, -1):
		var top := minf(14.6 + 1.9 * (i - 1), MIDDLE.y + 0.1); var x := 92.0 + (0.6 if i % 2 else -0.6); var z := 5.0
		while z > -24.0 and high(x, z) < minf(top, MIDDLE.y - 0.1): z -= 0.1
		z = maxf(z, out); out = z + 1.6
		var body := StaticBody3D.new(); body.set_meta("surface", "stone"); body.position = Vector3(x - 64, top - 2.0, z + 1.5 - 2.0 + 64); put(home, home, body, "Ledge_%d" % i)
		var shape := CollisionShape3D.new(); shape.shape = BoxShape3D.new(); shape.shape.size = Vector3(5, 4, 4); put(home, body, shape, "Shape")
		var mesh := MeshInstance3D.new(); mesh.mesh = load("res://demo/open_world/meshes/cube.res"); mesh.scale = Vector3(5, 4, 4); mesh.material_override = load("res://demo/open_world/textures/rock.tres"); put(home, body, mesh, "Mesh")

func trees(cells: Dictionary) -> void:
	var dice := RandomNumberGenerator.new(); dice.seed = 5
	var stem := CylinderShape3D.new(); stem.height = 5.0; stem.radius = 0.28
	var stood: Array[Vector2] = []; var tries := 0
	while stood.size() < 46 and tries < 4000:
		tries += 1
		var p := Vector2(dice.randf_range(4, 124), dice.randf_range(-124, -3)); var k := (int((p.y + 512) / 2) * 641 + int((p.x + 512) / 2)) * 3
		if h[k + 1] > 0.02 or absf(high(p.x + 2, p.y) - high(p.x - 2, p.y)) + absf(high(p.x, p.y + 2) - high(p.x, p.y - 2)) > 3.6 or p.distance_to(Vector2(92, -52)) < 42 or p.y > -24 and absf(p.x - 92) < 14 or stood.any(func(q: Vector2) -> bool: return q.distance_to(p) < 5): continue
		stood.append(p)
		var at := Vector2i(int(p.x >= 64), -1 if p.y >= -64 else -2); var root: Node3D = cells[at]
		var body := StaticBody3D.new(); body.set_meta("surface", "wood"); body.position = Vector3(p.x - at.x * 64, 0, p.y - at.y * 64); body.rotation.y = dice.randf() * TAU; put(root, root, body, "Tree_%d" % stood.size())
		var shape := CollisionShape3D.new(); shape.shape = stem; shape.position.y = 2.5; put(root, body, shape, "Shape")
		var mesh := MeshInstance3D.new(); mesh.mesh = load("res://demo/open_world/forest/%s.res" % ["tree_pine", "tree_pine", "tree_tall", "tree_low"][dice.randi_range(0, 3)]); put(root, body, mesh, "Mesh")
