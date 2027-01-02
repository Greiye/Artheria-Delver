extends SceneTree
# The heights of heights.py as the ground of each cell, and everything that stands in the cells moved up or down with it. Can be run again and
# again: what stands is moved by as much as its ground. Needs a screen or xvfb (without one MultiMeshes are saved empty):
#   godot --path . -s tools/open_world/ground.gd -- /tmp/heights.bin [flat=0_0: this cell has just been laid out at height 0; flat=castle: those of castle.gd]
const TO := "res://demo/open_world/ground"
const CELLS := "res://demo/open_world/cells"
const N := 641; const S := 2.0; const O := -512.0       # as in heights.py
const SIDE := 64.0; const DEEP := 4.0                   # a cell, and how far its skirt hangs down so that no crack shows between fine and coarse
const LOW := Vector2i(0, -128); const SIZE := Vector2i(129, 193)        # the part the game asks about, from that corner, every 2 m
const STAYS := ["Water", "Dock", "Jetty", "Bridge", "Rail", "Post", "Lily", "Castle", "Ledge"]
const GOES := ["Ground", "Road", "Square", "Turf", "Slope", "Crag"]
# Out of the way of a new road: x and z in the world
const MOVED := {"Stones_1": Vector2(50, 215), "Wall_2": Vector2(53, 235), "TreeA_48": Vector2(183, 188), "TreeA_55": Vector2(195.5, 206), "StoneFence_3": Vector2(90.5, 209.2)}
const LEANS := ["Fence", "StoneFence", "Wall"]
var h: PackedFloat32Array
var was: Image
var paint: Material

func _init() -> void:
	var args := OS.get_cmdline_user_args()
	h = FileAccess.get_file_as_bytes(args[0]).to_float32_array()
	paint = load(TO + "/ground.tres")
	if ResourceLoader.exists(TO + "/heights.res"): was = load(TO + "/heights.res")
	var rise := Image.create(33, 33, false, Image.FORMAT_RH)        # for the blades of the wood, which find their own feet
	for z in 33: for x in 33: rise.set_pixel(x, z, Color(high(x, z), 0, 0))
	save(ImageTexture.create_from_image(rise), "rise_0_0")
	var flat := ""
	for arg in args: if arg.begins_with("flat="): flat = arg.trim_prefix("flat=")
	for file in DirAccess.get_files_at(CELLS):
		if file.get_extension() != "tscn": continue
		var at := file.get_basename().split("_")
		cell(CELLS.path_join(file), int(at[1]), int(at[2]), flat == "%s_%s" % [at[1], at[2]] or flat == "castle" and int(at[2]) < 0)
	beyond()
	var all := PackedFloat32Array()
	for z in SIZE.y: for x in SIZE.x:
		var k := point(LOW.x / 2 + x, LOW.y / 2 + z)
		all.append_array([h[k], h[k + 1], h[k + 2]])
	save(Image.create_from_data(SIZE.x, SIZE.y, false, Image.FORMAT_RGBF, all.to_byte_array()), "heights")
	quit()

func save(what: Resource, name: String) -> void:
	var error := ResourceSaver.save(what, TO.path_join(name + ".res"), ResourceSaver.FLAG_COMPRESS)
	if error: printerr(name, " ", error_string(error))

# By steps of 2 m from the world's corner
func point(x: int, z: int) -> int: return ((z - int(O / S)) * N + x - int(O / S)) * 3
func high(x: int, z: int) -> float: return h[point(x, z)]
func lie(x: float, z: float) -> float:
	var i := floori(x / S); var j := floori(z / S); var u := x / S - i; var v := z / S - j
	return high(i, j) + (u * (high(i + 1, j) - high(i, j)) + v * (high(i + 1, j + 1) - high(i + 1, j)) if u > v else v * (high(i, j + 1) - high(i, j)) + u * (high(i + 1, j + 1) - high(i, j + 1)))
func level(x: float, z: float) -> float: return maxf(lie(x, z), 0.0)        # over the river: its banks
func before(x: float, z: float, y: float) -> float:
	if was == null: return 14.0 if y > 12.9 and x > 208.0 and z > 64.0 and z < 192.0 else 0.0
	var u := clampf((x - LOW.x) / S, 0, SIZE.x - 1.001); var v := clampf((z - LOW.y) / S, 0, SIZE.y - 1.001); var i := int(u); var j := int(v); u -= i; v -= j
	var g := func(a: int, b: int) -> float: return was.get_pixel(i + a, j + b).r
	return maxf(g.call(0, 0) + (u * (g.call(1, 0) - g.call(0, 0)) + v * (g.call(1, 1) - g.call(1, 0)) if u > v else v * (g.call(0, 1) - g.call(0, 0)) + u * (g.call(1, 1) - g.call(0, 1))), 0.0)

# A square of ground, a corner every `step` times 2 m, cut as HeightMapShape3D cuts it, with a skirt
func sheet(from: Vector2i, many: int, step: int, origin: Vector3, to: SurfaceTool) -> void:
	var row := many + 1
	var base: int = to.get_meta("count", 0)
	var add := func(x: int, z: int, down: float) -> void:
		var k := point(from.x + x * step, from.y + z * step); var i := from.x + x * step; var j := from.y + z * step
		var far := i <= -256 or j <= -256 or i >= 384 or j >= 384
		to.set_normal(Vector3.UP if far else Vector3(high(i - step, j) - high(i + step, j), 2 * S * step, high(i, j - step) - high(i, j + step)).normalized())
		to.set_color(Color(h[k + 1], h[k + 2], 0)); to.add_vertex(Vector3(i * S, h[k] - down, j * S) - origin)
	for z in row: for x in row: add.call(x, z, 0.0)
	for z in many: for x in many:
		var a := base + z * row + x
		for i in [a, a + 1, a + row, a + 1, a + row + 1, a + row]: to.add_index(i)
	var edge := base + row * row
	for side in 4:
		for i in row: add.call([i, many, many - i, 0][side], [0, i, many, many - i][side], DEEP * step)
		for i in many:
			var a: int = base + [i, (i + 1) * row - 1 , many * row + many - i, (many - i) * row][side]; var b: int = base + [i + 1, (i + 2) * row - 1, many * row + many - i - 1, (many - i - 1) * row][side]
			var c := edge + side * row + i
			for k in [a, c, b, b, c, c + 1]: to.add_index(k)
	to.set_meta("count", edge + 4 * row)

func start() -> SurfaceTool:
	var tool := SurfaceTool.new(); tool.begin(Mesh.PRIMITIVE_TRIANGLES); return tool

func cell(path: String, cx: int, cz: int, flat: bool) -> void:
	var kept := was
	if flat: was = null
	var root: Node3D = load(path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
	var corner := Vector3(cx, 0, cz) * SIDE
	var name := "%d_%d" % [cx, cz]
	var look := paint
	for node in root.get_children():
		if GOES.any(func(n: String) -> bool: return node.name.begins_with(n)):
			if node.name.begins_with("Ground") and cx == 0 and cz == 0: look = load("res://demo/open_world/forest/floor.tres")
			root.remove_child(node); node.free()
		elif node is MultiMeshInstance3D: plants(node, corner)
		elif node is Node3D: stand(node, corner)
	was = kept
	# The ground: 2 m near by, 4 m for the stand-in far off (far_meshes.gd takes it from the meta), and the same corners to stand on
	var near := start(); sheet(Vector2i(cx, cz) * 32, 32, 1, corner, near); var mesh := near.commit()
	var far := start(); sheet(Vector2i(cx, cz) * 32, 16, 2, corner, far)
	mesh.set_meta("far", far.commit())
	save(mesh, "ground_" + name); mesh.take_over_path(TO + "/ground_%s.res" % name)
	var shape := HeightMapShape3D.new(); shape.map_width = 33; shape.map_depth = 33
	var data := PackedFloat32Array()
	for z in 33: for x in 33: data.append(high(cx * 32 + x, cz * 32 + z) / S)        # the whole of it is drawn out by 2
	shape.map_data = data
	save(shape, "shape_" + name); shape.take_over_path(TO + "/shape_%s.res" % name)
	var body := StaticBody3D.new(); body.add_to_group("ground", true); body.set_meta("surface", "grass_dirt")
	put(root, root, body, "Ground"); root.move_child(body, 0)
	var solid := CollisionShape3D.new(); solid.shape = shape; solid.transform = Transform3D(Basis.from_scale(Vector3.ONE * S), Vector3(SIDE / 2, 0, SIDE / 2)); put(root, body, solid, "Shape")
	var seen := MeshInstance3D.new(); seen.mesh = mesh; seen.material_override = look; seen.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF; put(root, body, seen, "Mesh")
	var packed := PackedScene.new(); packed.pack(root)
	print(path, " ", error_string(ResourceSaver.save(packed, path)))
	root.free()

func put(root: Node, parent: Node, node: Node, name: String) -> void:
	node.name = name; parent.add_child(node); node.owner = root

func stand(node: Node3D, corner: Vector3) -> void:
	if STAYS.any(func(n: String) -> bool: return node.name.begins_with(n)): return
	var x := node.position.x + corner.x; var z := node.position.z + corner.z
	var lies := before(x, z, node.position.y)
	if MOVED.has(str(node.name)): x = MOVED[str(node.name)].x; z = MOVED[str(node.name)].y; node.position.x = x - corner.x; node.position.z = z - corner.z
	node.position.y += level(x, z) - lies
	if not LEANS.any(func(n: String) -> bool: return node.name.begins_with(n)): return
	var shape: CollisionShape3D = node.find_children("*", "CollisionShape3D", true, false).front()
	var size: Vector3 = shape.shape.get_debug_mesh().get_aabb().size; var middle := node.position + node.basis * shape.position + corner
	var along := (node.basis * (Vector3.RIGHT if size.x > size.z else Vector3.BACK) * Vector3(1, 0, 1)).normalized(); var half := maxf(size.x, size.z) / 2
	var from := middle - along * half; var to := middle + along * half
	var a := level(from.x, from.z); var b := level(to.x, to.z)
	var yaw := Vector3(node.basis.x.x, 0, node.basis.x.z).normalized(); var straight := Basis(yaw, Vector3.UP, yaw.cross(Vector3.UP)); var turn := Basis(along.cross(Vector3.UP).normalized(), atan2(b - a, half * 2))
	var up := node.position.y - level(x, z)
	node.basis = turn * straight
	var off := node.basis * shape.position
	node.position.y = (a + b) / 2 + up + shape.position.y - off.y

func plants(node: MultiMeshInstance3D, corner: Vector3) -> void:
	if node.name.begins_with("Grass"):
		var least := 1e9; var most := -1e9
		for x in range(-8, 9, 2): for z in range(-8, 9, 2):
			var y := level(node.position.x + x + corner.x, node.position.z + z + corner.z); least = minf(least, y); most = maxf(most, y)
		node.custom_aabb = AABB(Vector3(-8.5, least - 0.2, -8.5), Vector3(17, most - least + 1.4, 17))
		return
	var many := node.multimesh
	for i in many.instance_count:
		var at := many.get_instance_transform(i); at.origin.y += level(at.origin.x + corner.x, at.origin.z + corner.z) - before(at.origin.x + corner.x, at.origin.z + corner.z, 0.0); many.set_instance_transform(i, at)

# The country round about: 4 m next to the world, 16 m further off, in sixteen pieces. Woods on it, and the river's water
func beyond() -> void:
	var path := "res://demo/open_world/surround.tscn"
	var root: Node3D = load(path).instantiate(PackedScene.GEN_EDIT_STATE_MAIN)
	for node in root.get_children():
		if node.name.begins_with("Beyond") or node.name.begins_with("Mountain") or node.name.begins_with("TreeB") or node.name.begins_with("Woods") or node.name.begins_with("Edge"): root.remove_child(node); node.free()
	for px in 4: for pz in 4:
		var tool := start(); var middle := Vector3(-512 + px * 320 + 160, 0, -512 + pz * 320 + 160)
		for tx in 5: for tz in 5:
			var cx := -8 + px * 5 + tx; var cz := -8 + pz * 5 + tz
			if inside(cx, cz): continue
			var by := false
			for a in [-1, 0, 1]: for b in [-1, 0, 1]: by = by or inside(cx + a, cz + b)
			sheet(Vector2i(cx, cz) * 32, 16 if by else 4, 2 if by else 8, middle, tool)
		var mesh := tool.commit(); var name := "beyond_%d_%d" % [px, pz]
		save(mesh, name); mesh.take_over_path(TO + "/%s.res" % name)
		var seen := MeshInstance3D.new(); seen.mesh = mesh; seen.position = middle; seen.material_override = paint; seen.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		put(root, root, seen, "Beyond_%d_%d" % [px, pz])
	for part in [["BeyondWaterN", -512.0, 0.0], ["BeyondWaterS", 256.0, 768.0]]:
		var water := MeshInstance3D.new(); water.mesh = load("res://demo/open_world/meshes/cube.res"); water.material_override = load("res://demo/open_world/textures/water.tres"); water.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		water.transform = Transform3D(Basis.from_scale(Vector3(150, 0.03, part[2] - part[1])), Vector3(140, -0.625, (part[1] + part[2]) / 2)); put(root, root, water, part[0])
	# Nobody leaves: walls round the world and round the castle hill
	var edge := StaticBody3D.new(); put(root, root, edge, "Edge")
	for wall in [[-0.5, 64, 1, 386], [256.5, 128, 1, 258], [128, 256.5, 258, 1], [192.5, -0.5, 129, 1], [128.5, -64, 1, 129], [64, -128.5, 130, 1]]:
		var solid := CollisionShape3D.new(); solid.shape = BoxShape3D.new(); solid.shape.size = Vector3(wall[2], 100, wall[3]); solid.position = Vector3(wall[0], 40, wall[1]); put(root, edge, solid, "Wall%d" % edge.get_child_count())
	woods(root)
	var packed := PackedScene.new(); packed.pack(root)
	print(path, " ", error_string(ResourceSaver.save(packed, path)))
	root.free()

func inside(cx: int, cz: int) -> bool: return cx >= 0 and cx < 4 and cz >= 0 and cz < 4 or (cx == 0 or cx == 1) and (cz == -1 or cz == -2)

# Trees on the hills round about, where they aren't steep, in clumps. The coarsest level of the wood's own trees: nobody gets near them
func woods(root: Node3D) -> void:
	var clumps := FastNoiseLite.new(); clumps.seed = 4; clumps.frequency = 0.012
	var dice := RandomNumberGenerator.new(); dice.seed = 11
	var spots := {}
	for i in 5200:
		var x := dice.randf_range(-190, 446); var z := dice.randf_range(-300, 446); var turn := dice.randf() * TAU; var tall := dice.randf_range(0.8, 1.25); var kind := dice.randi_range(0, 3)
		if inside(floori(x / SIDE), floori(z / SIDE)) or clumps.get_noise_2d(x, z) < 0.05: continue
		var y := lie(x, z)
		if y < 0.4 or absf(lie(x + 2, z) - lie(x - 2, z)) + absf(lie(x, z + 2) - lie(x, z - 2)) > 4.5: continue
		var key := "%d_%d_%d" % [3 if y > 30.0 else kind, floori((x + 512) / 320), floori((z + 512) / 320)]
		if not spots.has(key): spots[key] = []
		spots[key].append(Transform3D(Basis(Vector3.UP, turn).scaled(Vector3.ONE * tall), Vector3(x, y - 0.2, z)))
	var all := 0
	for key: String in spots:
		var mesh: Mesh = load("res://demo/open_world/forest/%s.res" % ["tree_broad", "tree_low", "tree_tall", "tree_pine"][int(key[0])])
		var made := ImporterMesh.from_mesh(mesh); var arrays := mesh.surface_get_arrays(0); arrays[Mesh.ARRAY_INDEX] = made.get_surface_lod_indices(0, made.get_surface_lod_count(0) - 1)
		var coarse := ArrayMesh.new(); coarse.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays); coarse.surface_set_material(0, mesh.surface_get_material(0))
		var many := MultiMesh.new(); many.transform_format = MultiMesh.TRANSFORM_3D; many.mesh = coarse; many.instance_count = spots[key].size()
		for i in many.instance_count: many.set_instance_transform(i, spots[key][i])
		all += many.instance_count * arrays[Mesh.ARRAY_INDEX].size() / 3
		save(many, "woods_" + key); many.take_over_path(TO + "/woods_%s.res" % key)
		var seen := MultiMeshInstance3D.new(); seen.multimesh = many; seen.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF; put(root, root, seen, "Woods_" + key)
	print("woods: ", all, " triangles")
