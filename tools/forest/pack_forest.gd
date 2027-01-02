extends SceneTree
# What build_forest.py made, as meshes with their own levels of detail, and the cell they stand in. See there for how to run it.
#   ... -- /tmp/forest          the meshes alone
#   ... -- /tmp/forest cell     and cell_0_0.tscn laid out afresh, flat: anything moved by hand in it is lost, and the ground has to be put under it
#                               again with tools/open_world/ground.gd -- <heights> flat=0_0
const OUT := "res://demo/open_world/forest"
const CELL := "res://demo/open_world/cells/cell_0_0.tscn"
# How far off, in metres on a 1080-line screen, each level gives way to the next
const TURNS := [26.0, 70.0]
const TRUNK := { tree_tall = 0.32, tree_broad = 0.32, tree_low = 0.26, tree_pine = 0.28 }
var paints := {}

func _init() -> void:
	var from: String = OS.get_cmdline_user_args()[0]
	paint("leaves", "leaves.gdshader", { sheet = load(OUT + "/leaves.png"), skin = load(OUT + "/bark.png"), mossy = 0.55 })
	paint("bark", "solid.gdshader", { skin = load(OUT + "/bark.png"), mossy = 0.55 })
	paint("stone", "solid.gdshader", { skin = load(OUT + "/stone.png"), mossy = 0.9 })
	var where := { ground = load(OUT + "/ground.png"), corner = Vector3(1400, 0, 0) }
	paint("blades", "grass.gdshader", where.merged({ tufts = load(OUT + "/tufts.png"), rise = load("res://demo/open_world/ground/rise_0_0.res") }))
	paint("floor", "floor.gdshader", where.merged({ grass = load("res://demo/open_world/ground/grass_px.png"), earth = load("res://demo/textures/earth_px.png"), rock = load(OUT + "/stone.png"),
		cobbles = load("res://demo/textures/cobble_px.png"), noise = load("res://demo/textures/ground_noise.png") }))
	for file in DirAccess.get_files_at(from): if file != "layout.json": model(file.get_basename(), JSON.parse_string(FileAccess.get_file_as_string(from.path_join(file))))
	var layout: Dictionary = JSON.parse_string(FileAccess.get_file_as_string(from.path_join("layout.json")))
	grass(layout.grass)
	if "cell" in OS.get_cmdline_user_args(): cell(layout)
	quit()

func paint(name: String, shader: String, values: Dictionary) -> void:
	var made := ShaderMaterial.new()
	made.shader = load(OUT.path_join(shader))
	for key in values: made.set_shader_parameter(key, values[key])
	var path := OUT.path_join(name + ".tres")
	ResourceSaver.save(made, path)
	made.take_over_path(path)
	paints[name] = made

func keep(what: Resource, name: String) -> void:
	var path := OUT.path_join(name + ".res")
	print(path, " ", error_string(ResourceSaver.save(what, path, ResourceSaver.FLAG_COMPRESS)))
	what.take_over_path(path)

func model(name: String, surfaces: Dictionary) -> void:
	var mesh := ArrayMesh.new()
	# The bark goes in with the leaves, told apart by alpha: one surface to a tree
	var joined := surfaces.has("leaves") and surfaces.has("bark")
	if joined:
		var leaves: Dictionary = surfaces.leaves; var bark: Dictionary = surfaces.bark
		var first: int = leaves.v.size() / 3
		leaves.wood = first
		for key in ["v", "n", "uv", "c"]: leaves[key] = leaves[key] + bark[key]
		for i in leaves.lods.size(): leaves.lods[i] = leaves.lods[i] + bark.lods[mini(i, bark.lods.size() - 1)].map(func(at): return at + first)
		surfaces.erase("bark")
	for key in surfaces:
		var s: Dictionary = surfaces[key]
		var arrays := []
		arrays.resize(Mesh.ARRAY_MAX)
		var v := PackedVector3Array(); var n := PackedVector3Array(); var uv := PackedVector2Array(); var c := PackedColorArray()
		for i in s.v.size() / 3:
			v.append(Vector3(s.v[i * 3], s.v[i * 3 + 1], s.v[i * 3 + 2])); n.append(Vector3(s.n[i * 3], s.n[i * 3 + 1], s.n[i * 3 + 2]).normalized())
			uv.append(Vector2(s.uv[i * 2], s.uv[i * 2 + 1])); c.append(Color(minf(s.c[i * 3], 1.0), s.c[i * 3 + 1], s.c[i * 3 + 2], 0.0 if joined and i >= s.wood else 1.0))
		arrays[Mesh.ARRAY_VERTEX] = v; arrays[Mesh.ARRAY_NORMAL] = n; arrays[Mesh.ARRAY_TEX_UV] = uv; arrays[Mesh.ARRAY_COLOR] = c
		arrays[Mesh.ARRAY_INDEX] = PackedInt32Array(s.lods[0])
		var lods := {}
		for i in range(1, s.lods.size()): lods[edge(TURNS[i - 1])] = PackedInt32Array(s.lods[i])
		mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays, [], lods)
		mesh.surface_set_material(mesh.get_surface_count() - 1, paints[key])
	keep(mesh, name)
	if not joined: return
	# What throws the tree's shadow: its middle level, drawn in groups
	var s: Dictionary = surfaces.leaves
	var shade := SurfaceTool.new()
	shade.begin(Mesh.PRIMITIVE_TRIANGLES)
	for at in s.lods[1]:
		var i := int(at)
		shade.set_normal(Vector3(s.n[i * 3], s.n[i * 3 + 1], s.n[i * 3 + 2]).normalized()); shade.set_uv(Vector2(s.uv[i * 2], s.uv[i * 2 + 1]))
		shade.set_color(Color(1, s.c[i * 3 + 1], s.c[i * 3 + 2], 0.0 if i >= s.wood else 1.0)); shade.add_vertex(Vector3(s.v[i * 3], s.v[i * 3 + 1], s.v[i * 3 + 2]))
	shade.index()
	shade.set_material(paints.leaves)
	keep(shade.commit(), name + "_shade")

# The engine goes to a level once its error is under a pixel. This is the error that comes to one pixel at that distance, by the game's lens
func edge(metres: float) -> float: return metres * 2.0 * tan(deg_to_rad(65.0) / 2.0) / 1080.0

func grass(clumps: Array) -> void:
	var tool := SurfaceTool.new()
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	for turn in [0.0, PI / 2]:		# two crossed cards to a tuft
		var side := Vector3.RIGHT.rotated(Vector3.UP, turn) * 0.32
		for point in [[-side, 0.0, 0.0], [Vector3.UP * 0.54 - side, 0.0, 1.0], [Vector3.UP * 0.54 + side, 1.0, 1.0], [-side, 0.0, 0.0], [Vector3.UP * 0.54 + side, 1.0, 1.0], [side, 1.0, 0.0]]:
			tool.set_uv(Vector2(point[1], 1.0 - point[2])); tool.set_normal(Vector3.UP); tool.add_vertex(point[0])
	tool.set_material(paints.blades)
	var many := MultiMesh.new()
	many.transform_format = MultiMesh.TRANSFORM_3D
	many.mesh = tool.commit()
	many.instance_count = clumps.size()
	for i in clumps.size(): many.set_instance_transform(i, Transform3D(Basis(Vector3.UP, clumps[i][2]).scaled(Vector3.ONE * clumps[i][3]), Vector3(clumps[i][0], 0, clumps[i][1])))
	many.custom_aabb = AABB(Vector3(-8.5, 0, -8.5), Vector3(17, 1, 17))
	keep(many, "grass_patch")

func cell(layout: Dictionary) -> void:
	var root: Node3D = load(CELL).instantiate()
	for node in root.get_children():
		if node.name.begins_with("Ground"): (node.get_node("Mesh") as MeshInstance3D).material_override = paints.floor
		else: root.remove_child(node); node.free()
	var count := {}
	var shapes := {}
	var groups := {}
	for thing in layout.things:
		var kind: String = thing.kind
		count[kind] = count.get(kind, 0) + 1
		var name: String = kind.to_pascal_case() + "_" + str(int(count[kind]))
		var at := Transform3D(Basis(Vector3.UP, thing.yaw), Vector3(thing.x, 0, thing.z))
		var mesh := MeshInstance3D.new()
		mesh.mesh = load(OUT.path_join(kind + ".res"))
		mesh.scale = Vector3.ONE * thing.scale
		var wild := not (kind in TRUNK or kind.begins_with("boulder") or kind == "lookout")
		if wild or kind in TRUNK:
			var group := "%s%s_%d_%d" % ["" if wild else "Shade", kind.to_pascal_case(), int(thing.x / 32), int(thing.z / 32)]
			if not groups.has(group): groups[group] = [mesh.mesh if wild else load(OUT.path_join(kind + "_shade.res")), []]
			groups[group][1].append(at * mesh.transform)
			mesh.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		if wild: mesh.free(); continue
		var body := StaticBody3D.new()
		body.transform = at
		body.set_meta("surface", "stone" if kind.begins_with("boulder") else "wood")
		put(root, root, body, name)
		put(root, body, mesh, "Mesh")
		if kind == "lookout": lookout(root, body, layout); continue
		var key := kind + str(snappedf(thing.scale, 0.1))
		if not shapes.has(key):
			if kind in TRUNK: shapes[key] = CylinderShape3D.new(); shapes[key].height = 5.0; shapes[key].radius = TRUNK[kind] * thing.scale
			else: shapes[key] = mesh.mesh.create_convex_shape(true, true); shapes[key].points = Array(shapes[key].points).map(func(p): return p * snappedf(thing.scale, 0.1))
		var shape := CollisionShape3D.new()
		shape.shape = shapes[key]
		if kind in TRUNK: shape.position.y = 2.5
		put(root, body, shape, "Shape")
	# One draw for each kind in a quarter of the cell: undergrowth without shadows, and the shadows of the trees. It is not in the stand-in for the cell
	for group in groups:
		var many := MultiMesh.new()
		many.transform_format = MultiMesh.TRANSFORM_3D
		many.mesh = groups[group][0]
		many.instance_count = groups[group][1].size()
		for i in many.instance_count: many.set_instance_transform(i, groups[group][1][i])
		var plants := MultiMeshInstance3D.new()
		plants.multimesh = many
		var shade: bool = group.begins_with("Shade")
		plants.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_SHADOWS_ONLY if shade else GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		plants.visibility_range_end = 90.0 if shade or group.begins_with("Bush") else 56.0
		put(root, root, plants, group)
	for x in 4: for z in 4:
		var patch := MultiMeshInstance3D.new()
		patch.multimesh = load(OUT + "/grass_patch.res")
		patch.transform = Transform3D(Basis(Vector3.UP, ((x * 3 + z) % 4) * PI / 2), Vector3(x * 16 + 8, 0, z * 16 + 8))
		patch.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		patch.visibility_range_end = 38.0		# the middle of it: its blades are gone at 28
		put(root, root, patch, "Grass_%d_%d" % [x, z])
	var packed := PackedScene.new()
	packed.pack(root)
	print(CELL, " ", error_string(ResourceSaver.save(packed, CELL)), " ", count)
	root.free()

# Thin timber: no shadow, and not seen from far
func slight(mesh: MeshInstance3D) -> void:
	mesh.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	mesh.visibility_range_end = 45.0

func put(root: Node, parent: Node, node: Node, name: String) -> void:
	node.name = name
	parent.add_child(node)
	node.owner = root

# A dead trunk to climb by its holds, level at the top with the boards behind it
func lookout(root: Node, body: StaticBody3D, layout: Dictionary) -> void:
	body.add_to_group("climb_tree", true)
	var high: float = layout.high; var front: float = layout.front
	var boards := Vector3(2.2, 0.16, 2.3)
	var beam: Material = load("res://demo/open_world/textures/beam.tres")
	for part in [["Trunk", Vector3(0.96, high, front * 2), Vector3(0, high / 2, 0), null], ["Boards", boards, Vector3(0, high - 0.08, front - boards.z / 2), load("res://demo/open_world/textures/planks.tres")],
			["Rail", Vector3(2.2, 0.1, 0.1), Vector3(0, high + 0.95, front - boards.z + 0.05), beam], ["PostL", Vector3(0.12, 1.0, 0.12), Vector3(-1.04, high + 0.5, front - boards.z + 0.06), beam], ["PostR", Vector3(0.12, 1.0, 0.12), Vector3(1.04, high + 0.5, front - boards.z + 0.06), beam]]:
		if part[0] in ["Trunk", "Boards", "Rail"]:
			var shape := CollisionShape3D.new()
			shape.shape = BoxShape3D.new(); shape.shape.size = part[1]; shape.position = part[2]
			put(root, body, shape, part[0])
		if part[3] == null: continue
		var mesh := MeshInstance3D.new()
		mesh.mesh = load("res://demo/open_world/meshes/cube.res"); mesh.material_override = part[3]
		mesh.transform = Transform3D(Basis.from_scale(part[1]), part[2])
		if part[0] != "Boards": slight(mesh)
		put(root, body, mesh, part[0] + "Mesh")
	for side in [-1, 1]:		# struts
		var strut := MeshInstance3D.new()
		strut.mesh = load("res://demo/open_world/meshes/cube.res"); strut.material_override = beam
		strut.transform = Transform3D(Basis(Vector3.RIGHT, -0.75) * Basis.from_scale(Vector3(0.12, 2.1, 0.12)), Vector3(side * 0.55, high - 0.85, -1.0))
		slight(strut)
		put(root, body, strut, "Strut" + ("L" if side < 0 else "R"))
	var i := 0
	for hold in layout.holds:
		var mark := Marker3D.new()
		mark.position = Vector3(hold[0], hold[1], front + 0.02)
		mark.set_meta("quality", 0.9)
		mark.add_to_group("climb_hold", true)
		i += 1
		put(root, body, mark, "Hold_%d" % i)
