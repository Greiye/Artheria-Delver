class_name RotationView
extends Node3D
## Draws the rotating parts of a RotationSim: one MultiMesh, so one draw call,
## per kind of piece. The GPU spins them from each rotor's speed and angle, so a
## frame costs one uniform however many parts turn.
##
## In the meshes, vertex colour alpha holds the texture tile (see Surfaces) and whether
## a vertex turns or is part of the housing. Meshes turn about their local z.

const PULLEY_RADIUS := 0.2

const WOOD := Color(0.48, 0.34, 0.21)
const DARK := Color(0.33, 0.23, 0.15)
const IRON := Color(0.32, 0.33, 0.36)
const BRASS := Color(0.70, 0.55, 0.28)
const STONE := Color(0.52, 0.51, 0.48)
const CLOTH := Color(0.76, 0.71, 0.60)
const STEEL := Color(0.66, 0.68, 0.72)
const GROOVE := Color(0.34, 0.33, 0.31)
const PAINTED := Color(0.6, 0.16, 0.12)

static var _meshes := {}

var sim: RotationSim
var marks := true: # tint overloaded and jammed parts
	set(v):
		marks = v
		_material.set_shader_parameter("marks", 1.0 if v else 0.0)
var _material := _shader(preload("rotor.gdshader"))
var _belt_material := _shader(preload("belt.gdshader"))
var _batches := {}       # piece name -> MultiMeshInstance3D
var _slots: Array = []   # rotor -> [[MultiMesh, index, factor]]
var _belts: Array = []   # [MultiMesh, index, rotor, sign, length]
var _dials: Array = []   # [MultiMesh, index, rotor, shows load, Label3D]
var _cut := INF
var _shown := -1


static func _shader(shader: Shader) -> ShaderMaterial:
	var m := ShaderMaterial.new()
	m.shader = shader
	m.set_shader_parameter("surfaces", Surfaces.SHEET)
	m.set_shader_parameter("textured", float(Surfaces.textured))
	return m


func set_textures(on: bool) -> void:
	for m: ShaderMaterial in [_material, _belt_material]:
		m.set_shader_parameter("textured", float(on))


func set_cut(y: float) -> void:
	_material.set_shader_parameter("cut_y", y)
	_belt_material.set_shader_parameter("cut_y", y)
	_cut = y
	for dial: Array in _dials: dial[4].visible = dial[4].position.y <= y


## Lay out every piece again, after an edit.
func rebuild(new_sim: RotationSim, decor: Array, links: Array) -> void:
	sim = new_sim
	for b: MultiMeshInstance3D in _batches.values(): b.queue_free()
	_batches.clear()
	_belts.clear()
	for dial: Array in _dials: dial[4].queue_free()
	_dials.clear()
	_slots.clear()
	_slots.resize(sim.rpm.size())
	for r in _slots.size(): _slots[r] = []
	var paints := {}
	for d: Variant in decor:
		var paint := Surfaces.paint_of(d)
		if paint.a > 0: paints[PartShape.id_of(d)] = paint
	var wanted := {}  # piece, or [piece, paint] -> [[transform, rotor, factor]]
	for part in sim.ids.size():
		if not paints.has(sim.ids[part]):
			_pieces(sim.shapes[part], sim.first[part], wanted)
			continue
		var own := {}
		_pieces(sim.shapes[part], sim.first[part], own)
		for piece: String in own:
			wanted.get_or_add([piece, paints[sim.ids[part]]], []).append_array(own[piece])
	var by_id := {}
	for d: Variant in decor:
		if d is Dictionary and d.get("type") == "mech_pulley": by_id[int(d.id)] = d
	var belts: Array = []
	for l: MachineSite.LogicLink in links:
		if l.port == "belt" and by_id.has(l.from) and by_id.has(l.to):
			belts.append([RotationParts.shape_of(by_id[l.from]), RotationParts.shape_of(by_id[l.to]),
				sim.first[sim._index[l.from]]])
	for piece: Variant in wanted:
		var list: Array = wanted[piece]
		var name: String = piece if piece is String else piece[0]
		var mesh := mesh_of(name)
		if piece is Array: mesh = Surfaces.repaint(mesh, piece[1], Surfaces.unpainted([mesh]))
		var mm := _batch(piece, mesh, _material, list.size())
		for i in list.size():
			mm.set_instance_transform(i, list[i][0])
			if name in ["speed_needle", "load_needle"]:
				_dials.append([mm, i, list[i][1], name == "load_needle", _number(list[i][0])])
			else:
				_slots[list[i][1]].append([mm, i, list[i][2]])
	if not belts.is_empty():
		var box := BoxMesh.new()
		var mm := _batch("belt", box, _belt_material, belts.size() * 2)
		for i in belts.size():
			for side in 2: _lay_belt(mm, i * 2 + side, belts[i], -1.0 if side else 1.0)
	var rows := Conveyors.rows_of(sim.shapes)
	if not rows.is_empty():
		var mm := _batch("canvas", BoxMesh.new(), _belt_material, rows.size() * 2)
		for i in rows.size():
			for side in 2: _lay_canvas(mm, i * 2 + side, rows[i], 1.0 if side else -1.0)
	_shown = -1
	refresh(true)


## The figure under a needle.
func _number(at: Transform3D) -> Label3D:
	var label := Label3D.new()
	label.font_size = 32
	label.pixel_size = 0.0017
	label.outline_size = 0
	label.modulate = Color(0.12, 0.09, 0.07)
	label.double_sided = false
	label.transform = at * Transform3D(Basis.IDENTITY, Vector3(0, -0.09, 0.016))
	label.visible = at.origin.y <= _cut
	add_child(label)
	return label


func _batch(piece: Variant, mesh: Mesh, material: Material, count: int) -> MultiMesh:
	var mm := MultiMesh.new()
	mm.transform_format = MultiMesh.TRANSFORM_3D
	mm.use_colors = true # without it the Compatibility renderer turns vertex colours black
	mm.use_custom_data = true
	mm.mesh = mesh
	mm.instance_count = count
	for i in count: mm.set_instance_color(i, Color.WHITE)
	var node := MultiMeshInstance3D.new()
	node.multimesh = mm
	node.material_override = material
	add_child(node)
	_batches[piece] = node
	return mm


## One part as a single still mesh, in world space, for ghosts.
static func still_mesh(part: Dictionary) -> ArrayMesh:
	var pieces := {}
	_pieces(RotationParts.shape_of(part), 0, pieces)
	var tool := SurfaceTool.new()
	for piece: String in pieces:
		for p: Array in pieces[piece]: tool.append_from(mesh_of(piece), 0, p[0])
	var rest := Movers.rest_box(RotationParts.shape_of(part))
	if PartShape.has_bounds(rest):
		var box := BoxMesh.new()
		box.size = rest.size
		tool.append_from(box, 0, Transform3D(Basis.IDENTITY, rest.get_center()))
	var s := RotationParts.shape_of(part)
	match s.kind:
		RotationParts.Kind.WORKER, RotationParts.Kind.WALKER:
			tool.append_from(WorkerView.body_mesh(s.kind == RotationParts.Kind.WALKER), 0, WorkerView._place(s))
		RotationParts.Kind.CRANE:
			tool.append_from(CraneView.boom_mesh(Cranes.boom_of(part)), 0, _upright(s).translated(Vector3(0, -s.size.y / 2, 0)))
	return tool.commit()


## Like RotationParts.axis_basis for a level axle, but with y up, for frames that stand.
static func level_basis(axis: int) -> Basis:
	return Basis(Vector3.FORWARD, Vector3.UP, Vector3.RIGHT) if axis == 0 else Basis.IDENTITY


## Where a worker's crank sits: its handle turns about local z.
static func crank_place(s: RotationParts.Shape) -> Transform3D:
	var basis := RotationParts.axis_basis(s.axis)
	return Transform3D(basis if s.dir[s.axis] > 0 else basis * Basis(Vector3.RIGHT, PI), RotationParts.axle(s))


## A part with a top, looking along its front.
static func _upright(s: RotationParts.Shape) -> Transform3D:
	return Transform3D(Basis(Vector3.UP, atan2(s.dir.x, s.dir.z)), s.centre)


## Which pieces a part is drawn with: [transform, rotor, speed factor] each.
static func _pieces(s: RotationParts.Shape, rotor: int, into: Dictionary) -> void:
	var K := RotationParts.Kind
	var put := func(piece: String, at: Transform3D, r: int, f: float) -> void:
		if not into.has(piece): into[piece] = []
		into[piece].append([at, r, f])
	var basis := RotationParts.axis_basis(s.axis)
	var here := Transform3D(basis, s.centre)
	# One-sided parts are modelled facing +z; when they look the other way the
	# mesh is turned round, and so is its spin.
	var facing := s.dir[s.axis]
	if facing < 0: here.basis = basis * Basis(Vector3.RIGHT, PI)
	match s.kind:
		K.SHAFT:  # one length of the mesh per cell
			var n := roundi(s.size[s.axis] / RotationParts.CELL)
			for i in n:
				put.call("shaft", here.translated(RotationParts.axis_vector(s.axis) * (i - (n - 1) / 2.0) * RotationParts.CELL), rotor, 1.0)
		K.COG: put.call("cog", here, rotor, 1.0)
		K.LARGE_COG: put.call("large_cog", here, rotor, 1.0)
		K.PULLEY: put.call("pulley", here, rotor, 1.0)
		K.SENSOR: put.call("sensor", here, rotor, 1.0)
		K.CRANK: put.call("crank", here, rotor, facing)
		K.TREADWHEEL: put.call("treadwheel", here, rotor, facing)
		K.WINDMILL: put.call("windmill", here, rotor, facing)
		K.HUB:
			put.call("hub", here, rotor, facing)
			# Arms count from the top, however the hub is turned.
			var top := Vector3.UP * here.basis
			for i in s.sails.size():
				var arm := Basis(Vector3.BACK, atan2(-top.x, top.y) - RotationParts.ARM_ORDER[i] * TAU / 8)
				for k in s.sails[i]: put.call("sail%d" % k, here * Transform3D(arm, Vector3.ZERO), rotor, facing)
		K.SAIL: put.call("sail0", here, rotor, 1.0)
		K.WATER_WHEEL: put.call("water_wheel", here, rotor, facing)
		K.LARGE_WATER_WHEEL: put.call("large_water_wheel", here, rotor, facing)
		K.SPEED_GAUGE, K.LOAD_GAUGE:
			var what := "speed" if s.kind == K.SPEED_GAUGE else "load"
			put.call("gauge", here, rotor, 1.0)
			for out: Vector3 in [Vector3.RIGHT, Vector3.LEFT, Vector3.BACK, Vector3.FORWARD]:
				if out[s.axis] != 0: continue
				var face := Transform3D(Basis(Vector3.UP.cross(out), Vector3.UP, out), s.centre + out * 0.23)
				put.call(what + "_dial", face, rotor, 0.0)
				put.call(what + "_needle", face, rotor, 0.0)
		K.MILLSTONE: put.call("millstone", here, rotor, 1.0)
		K.SAWMILL: put.call("sawmill", Transform3D(level_basis(s.axis), s.centre), rotor, 1.0)
		K.PRESS: put.call("press", here, rotor, 1.0)
		K.MIXER: put.call("mixer", here, rotor, 1.0)
		K.SAW: put.call("saw", here, rotor, 1.0)
		K.BLADE: put.call("blade", here, rotor, 1.0)
		K.CRUSHER: put.call("crusher", here, rotor, 1.0)
		K.RAM: put.call("ram", here, rotor, facing)
		K.BOULDER: put.call("boulder", here, rotor, facing)
		K.DYNAMO: put.call("dynamo", here, rotor, facing)
		K.WINCH: put.call("winch", here, rotor, facing)
		K.BEARING: put.call("bearing", here, rotor, facing)
		K.PISTON: put.call("piston", here, rotor, facing)
		K.BRIDGE, K.LIFT: put.call("jack", here, rotor, facing)
		K.WORKER: put.call("worker_crank", crank_place(s), rotor, facing)
		K.CRANE:
			put.call("crane", _upright(s), rotor, 1.0)
			for side in 2:
				put.call("crane_axle", Transform3D(RotationParts.axis_basis(s.ends[side][1]), RotationParts.axle(s)), rotor + side, 1.0)
		K.ENGINE: put.call("engine", Transform3D(EngineView.frame(s), s.centre), rotor, -facing)  # EngineView has its piston
		K.PUMP:
			put.call("pump", here, rotor, 1.0)
			put.call("pump_spout", Transform3D(Basis.IDENTITY, s.centre), rotor, 0.0)
		K.HOSE:
			put.call("winch", here, rotor, 1.0)
			put.call("pump_spout", Transform3D(Basis.IDENTITY, s.centre), rotor, 0.0)
		K.CONVEYOR: put.call("conveyor", here, rotor, 1.0)
		K.CLUTCH, K.GEARSHIFT:
			put.call("housing" if s.kind == K.CLUTCH else "gearshift", here, rotor, 1.0)
			for side in 2:
				put.call("stub", Transform3D(basis, s.ends[side][0]), rotor + side, 1.0)
		K.GEARBOX:
			put.call("gearbox", here, rotor, 1.0)
			for e: Array in s.ends:
				put.call("stub", Transform3D(RotationParts.axis_basis(e[1]), e[0]), rotor, e[3])


func _lay_belt(mm: MultiMesh, i: int, belt: Array, side: float) -> void:
	var a: RotationParts.Shape = belt[0]
	var b: RotationParts.Shape = belt[1]
	var axle := RotationParts.axis_vector(a.axis)
	var run := b.centre - a.centre
	var length := run.length()
	var out := axle.cross(run / length) * side
	mm.set_instance_transform(i, Transform3D(Basis(out * 0.03, run, out.cross(run / length) * 0.14),
		(a.centre + b.centre) / 2 + out * (PULLEY_RADIUS + 0.015)))
	# The rim moves at axle x radius: along the run on one side, back on the other.
	_belts.append([mm, i, belt[2], signf(axle.cross(out).dot(run)) * PULLEY_RADIUS, length])


## The canvas of a row of carrying belts: what moves on top, and back underneath.
func _lay_canvas(mm: MultiMesh, i: int, row: PackedInt32Array, side: float) -> void:
	var a := sim.shapes[row[0]]
	var b := sim.shapes[row[-1]]
	var along := Conveyors.along(a)
	var length := (b.centre - a.centre).length() + 0.46
	mm.set_instance_transform(i, Transform3D(Basis(Vector3.UP * 0.02, along * length, Vector3.UP.cross(along) * 0.38),
		(a.centre + b.centre) / 2 + Vector3.UP * side * (PULLEY_RADIUS + 0.01)))
	_belts.append([mm, i, sim.first[row[0]], side * Conveyors.PER_TURN / TAU, length])


## Call once a frame, after sim.update.
func refresh(all := false) -> void:
	if sim == null: return
	_material.set_shader_parameter("clock", sim.time)
	_belt_material.set_shader_parameter("clock", sim.time)
	if _shown == sim.version and not all: return
	_shown = sim.version
	var rotors: Variant = range(sim.rpm.size()) if all else sim.changed
	for r: int in rotors:
		var net := sim.nets[r]
		var state := float(net.state)
		if net.culprit == sim.ids[sim.part_of[r]]: state = 3.0
		for slot: Array in _slots[r]:
			slot[0].set_instance_custom_data(slot[1],
				Color(sim.rpm[r] * RotationSim.RATE * slot[2], sim.phase[r] * slot[2], state, 0))
	for b: Array in _belts:
		var r: int = b[2]
		b[0].set_instance_custom_data(b[1],
			Color(sim.rpm[r] * RotationSim.RATE * b[3], sim.phase[r] * b[3], b[4], 0))
	sim.changed.clear()
	for dial: Array in _dials:
		var net := sim.nets[dial[2]]
		var speed := absf(sim.rpm[dial[2]])
		dial[0].set_instance_custom_data(dial[1], Color(0, needle(load_share(net) if dial[3] else speed_share(speed)), 0, 0))
		dial[4].text = "%d / %d" % [ceili(net.load), int(net.power)] if dial[3] else "%s rpm" % String.num(speed, 1).trim_suffix(".0")


## Where a needle points, as an angle from straight up: 0 far left, 1 far right.
static func needle(share: float) -> float:
	return lerpf(0.75, -0.75, clampf(share, 0, 1)) * PI


## Slow speeds take up more of the dial than fast ones: 64 rpm is half-way.
static func speed_share(speed: float) -> float:
	return sqrt(speed / RotationSim.MAX_RPM)


## The red starts at 0.8, where all the power is in use.
static func load_share(net: RotationSim.Net) -> float:
	if net.power <= 0: return 0.0
	return minf(net.load / net.power, 1.25) * 0.8


# ---------- meshes ----------
static func mesh_of(piece: String) -> ArrayMesh:
	if not _meshes.has(piece): _meshes[piece] = _build(piece)
	return _meshes[piece]


## Collects boxes and cylinders into one mesh with vertex colours.
class Maker:
	var vertices := PackedVector3Array()
	var normals := PackedVector3Array()
	var colours := PackedColorArray()
	var uvs := PackedVector2Array()
	var indices := PackedInt32Array()

	func add(mesh: PrimitiveMesh, at: Transform3D, colour: Color, turns := true, tile := Surfaces.of(colour)) -> void:
		var a := mesh.get_mesh_arrays()
		var base := vertices.size()
		for v: Vector3 in a[Mesh.ARRAY_VERTEX]: vertices.append(at * v)
		for n: Vector3 in a[Mesh.ARRAY_NORMAL]: normals.append((at.basis * n).normalized())
		for i: int in a[Mesh.ARRAY_INDEX]: indices.append(base + i)
		uvs.append_array(Surfaces.lay(mesh, a, tile, Vector2(at.origin.x + at.origin.y, at.origin.z)))
		var c := Surfaces.code(colour, tile, turns)
		for i in vertices.size() - base: colours.append(c)

	func box(size: Vector3, centre: Vector3, colour: Color, turns := true, spin := 0.0, tile := Surfaces.of(colour)) -> void:
		var m := BoxMesh.new()
		m.size = size
		add(m, Transform3D(Basis(Vector3.BACK, spin), Vector3.ZERO) * Transform3D(Basis.IDENTITY, centre), colour, turns, tile)

	## A round bar along z.
	func rod(radius: float, length: float, z: float, colour: Color, turns := true, sides := 10) -> void:
		var m := CylinderMesh.new()
		m.top_radius = radius
		m.bottom_radius = radius
		m.height = length
		m.radial_segments = sides
		m.rings = 0
		add(m, Transform3D(Basis(Vector3.RIGHT, PI / 2), Vector3(0, 0, z)), colour, turns)

	func done() -> ArrayMesh:
		var a := []
		a.resize(Mesh.ARRAY_MAX)
		a[Mesh.ARRAY_VERTEX] = vertices
		a[Mesh.ARRAY_NORMAL] = normals
		a[Mesh.ARRAY_COLOR] = colours
		a[Mesh.ARRAY_TEX_UV] = uvs
		a[Mesh.ARRAY_INDEX] = indices
		var mesh := ArrayMesh.new()
		mesh.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, a)
		return mesh


static func _build(piece: String) -> ArrayMesh:
	var m := Maker.new()
	match piece:
		"shaft":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.box(Vector3(0.14, 0.14, 0.05), Vector3.ZERO, IRON)
		"stub": # centred on the housing face it leaves by
			m.box(Vector3(0.12, 0.12, 0.1), Vector3.ZERO, WOOD)
		"cog", "large_cog":
			var teeth := 16 if piece == "large_cog" else 8
			var pitch := 0.5 if piece == "large_cog" else 0.25
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.rod(pitch - 0.045, 0.16, 0, WOOD, true, 24)
			m.rod(pitch * 0.45, 0.2, 0, IRON, true, 12)
			# Teeth are centred on angle 0, as RotationSim expects.
			var width := TAU * pitch / teeth * 0.42
			for i in teeth: m.box(Vector3(0.1, width, 0.14), Vector3(pitch - 0.01, 0, 0), DARK, true, TAU * i / teeth)
		"pulley":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.rod(PULLEY_RADIUS, 0.16, 0, DARK, true, 20)
			for z in [-0.1, 0.1]: m.rod(PULLEY_RADIUS + 0.045, 0.03, z, IRON, true, 20)
		"housing", "gearshift", "gearbox":
			m.box(Vector3(0.4, 0.4, 0.4), Vector3.ZERO, IRON if piece == "housing" else DARK, false)
			for x in [-0.19, 0.19]:
				for y in [-0.19, 0.19]: m.box(Vector3(0.07, 0.07, 0.43), Vector3(x, y, 0), BRASS, false)
			if piece == "gearshift": m.box(Vector3(0.43, 0.43, 0.08), Vector3.ZERO, BRASS, false)
		"sensor":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.rod(0.17, 0.1, 0.1, BRASS, true, 16)
			m.box(Vector3(0.05, 0.05, 0.11), Vector3(0.13, 0, 0.1), DARK)
			m.box(Vector3(0.4, 0.4, 0.14), Vector3(0, 0, -0.08), DARK, false)
		"crank":
			m.box(Vector3(0.12, 0.12, 0.35), Vector3(0, 0, -0.075), WOOD)
			m.box(Vector3(0.07, 0.3, 0.05), Vector3(0, 0.1, 0.1), IRON)
			m.rod(0.035, 0.16, 0, BRASS)
			m.add(_bar(0.03, 0.14), Transform3D(Basis(Vector3.RIGHT, PI / 2), Vector3(0, 0.21, 0.18)), WOOD)
			m.box(Vector3(0.34, 0.34, 0.08), Vector3(0, 0, -0.1), DARK, false)
		"bearing", "piston":  # what turns or slides out is MoverView's
			m.box(Vector3(0.12, 0.12, 0.1), Vector3(0, 0, -0.22), WOOD)
			m.box(Vector3(0.46, 0.46, 0.34), Vector3(0, 0, -0.03), DARK if piece == "bearing" else WOOD, false)
			for z in [-0.18, 0.12]: m.box(Vector3(0.49, 0.49, 0.05), Vector3(0, 0, z), IRON, false)
		"worker_crank":
			m.box(Vector3(0.12, 0.12, 0.13), Vector3(0, 0, -0.19), WOOD)
			m.box(Vector3(0.07, 0.27, 0.05), Vector3(0, 0.09, -0.15), IRON)
			m.rod(0.05, 0.08, -0.15, BRASS)
			m.add(_bar(0.025, 0.36), Transform3D(Basis(Vector3.RIGHT, PI / 2), Vector3(0, 0.2, 0.03)), WOOD)
		"crane":
			for x in [-0.62, 0.62]:
				for z in [-0.62, 0.62]: m.box(Vector3(0.16, 1.4, 0.16), Vector3(x, -0.05, z), DARK, false)
			for a in [-0.62, 0.62]:
				for y in [-0.68, 0.18]:
					m.box(Vector3(1.4, 0.14, 0.14), Vector3(0, y, a), WOOD, false)
					m.box(Vector3(0.14, 0.14, 1.4), Vector3(a, y, 0), WOOD, false)
			m.box(Vector3(1.44, 0.08, 1.44), Vector3(0, 0.7, 0), WOOD, false)
			m.box(Vector3(0.3, 1.2, 0.3), Vector3(0, -0.1, 0), DARK, false)
			m.box(Vector3(0.42, 0.36, 0.42), Vector3(0, 0.5, 0), IRON, false)
		"engine":  # x towards the boiler
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			for i in 24: m.box(Vector3(0.09, 0.2, 0.1), Vector3(0.66, 0, 0.12), IRON, true, TAU * i / 24)
			for i in 3: m.box(Vector3(1.28, 0.06, 0.05), Vector3(0, 0, 0.12), IRON, true, TAU * i / 6)
			m.rod(0.1, 0.12, 0.12, BRASS, true, 12)
			m.rod(0.22, 0.05, -0.02, IRON, true, 16)
			m.add(_bar(0.03, 0.16), Transform3D(Basis(Vector3.RIGHT, PI / 2), Vector3(EngineView.PIN, 0, -0.1)), BRASS)
			# The frame: a sill, a post for the axle and one for the cylinder.
			m.box(Vector3(1.48, 0.1, 0.14), Vector3(0, -0.7, -0.17), DARK, false)
			m.box(Vector3(0.14, 0.75, 0.08), Vector3(0, -0.32, -0.21), DARK, false)
			m.box(Vector3(0.12, 0.75, 0.08), Vector3(0.5, -0.32, -0.21), DARK, false)
			m.box(Vector3(0.5, 0.1, 0.08), Vector3(0.25, -0.35, -0.21), WOOD, false)
			m.box(Vector3(0.36, 0.07, 0.07), Vector3(0.6, 0.2, -0.12), SteamView.COPPER, false)
			m.box(Vector3(0.07, 0.24, 0.07), Vector3(0.45, 0.12, -0.2), SteamView.COPPER, false)
		"engine_cylinder":  # rocks on the origin
			m.add(_bar(0.1, 0.34), Transform3D(Basis(Vector3.BACK, PI / 2), Vector3.ZERO), SteamView.COPPER, false)
			for x: float in [-0.17, 0.17]: m.add(_bar(0.12, 0.04), Transform3D(Basis(Vector3.BACK, PI / 2), Vector3(x, 0, 0)), BRASS, false)
		"engine_rod":  # from the crank pin at the origin
			m.add(_bar(0.025, 0.5), Transform3D(Basis(Vector3.BACK, PI / 2), Vector3(0.25, 0, 0)), STEEL, false)
			m.box(Vector3(0.09, 0.09, 0.06), Vector3.ZERO, BRASS, false)
		"boiler", "boiler_mid", "boiler_burst", "firebox": SteamView.build_mesh(m, piece)
		"crane_axle":
			m.box(Vector3(0.12, 0.12, 1.5), Vector3.ZERO, WOOD)
			for z in [-0.45, 0.45]: m.rod(0.16, 0.06, z, BRASS, true, 10)
		"windmill":
			m.box(Vector3(0.16, 0.16, 1.0), Vector3(0, 0, -0.25), WOOD)
			m.rod(0.28, 0.3, 0.05, DARK, true, 12)
			m.rod(0.12, 0.42, 0.05, IRON, true, 10)
			for i in 4:
				var spin := TAU * i / 4
				m.box(Vector3(0.1, 2.35, 0.08), Vector3(0, 1.3, 0.1), DARK, true, spin)
				m.box(Vector3(0.6, 1.75, 0.02), Vector3(0.33, 1.55, 0.12), CLOTH, true, spin)
				for k in 5: m.box(Vector3(0.68, 0.04, 0.05), Vector3(0.3, 0.7 + k * 0.43, 0.09), DARK, true, spin)
		"hub":
			m.box(Vector3(0.16, 0.16, 1.0), Vector3(0, 0, -0.25), WOOD)
			m.rod(0.24, 0.3, 0.05, DARK, true, 16)
			m.rod(0.12, 0.42, 0.05, IRON, true, 10)
		"sail0", "sail1", "sail2", "sail3": # points up; each starts where the one before ends
			var from := RotationParts.HUB_RADIUS + int(piece[-1])
			var spar := from if from > RotationParts.HUB_RADIUS else 0.2
			m.box(Vector3(0.08, from + 1 - spar, 0.07), Vector3(0, (from + 1 + spar) / 2, 0.1), DARK)
			m.box(Vector3(0.42, 0.94, 0.02), Vector3(0.23, from + 0.5, 0.12), CLOTH)
			for y: float in [0.05, 0.5, 0.95]: m.box(Vector3(0.5, 0.04, 0.05), Vector3(0.21, from + y, 0.09), DARK)
		"water_wheel": _water_wheel(m, 0.75, 0.5, 8)
		"large_water_wheel": _water_wheel(m, 1.75, 1.0, 16)
		"gauge":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.box(Vector3(0.44, 0.44, 0.4), Vector3.ZERO, DARK, false)
		"speed_dial", "load_dial": # faces +z
			m.rod(0.21, 0.02, 0, BRASS, false, 24)
			m.rod(0.185, 0.024, 0, Color(0.88, 0.84, 0.73), false, 24)
			for i in 11:
				var red := piece == "load_dial" and i >= 8
				m.box(Vector3(0.02 if red else 0.01, 0.045 if i % 5 == 0 else 0.03, 0.004), Vector3(0, 0.158, 0.013),
						Color(0.75, 0.12, 0.08) if red else IRON, false, needle(i / 10.0))
		"speed_needle", "load_needle":
			m.box(Vector3(0.016, 0.15, 0.006), Vector3(0, 0.055, 0.018), Color(0.6, 0.1, 0.07))
			m.rod(0.022, 0.012, 0.018, IRON, true, 10)
		"treadwheel":
			m.box(Vector3(0.14, 0.14, 0.3), Vector3(0, 0, -0.38), WOOD)
			var n := 20
			for i in n:
				var spin := TAU * i / n
				m.box(Vector3(0.06, 0.37, 0.84), Vector3(1.19, 0, 0), WOOD if i % 2 else DARK, true, spin)
				for z in [-0.42, 0.42]: m.box(Vector3(0.12, 0.4, 0.07), Vector3(1.17, 0, z), IRON, true, spin)
			for i in 4: m.box(Vector3(0.1, 2.3, 0.07), Vector3(0, 0, -0.42), DARK, true, TAU * i / 8)
		"millstone": # local z is up
			m.box(Vector3(1.4, 1.4, 0.2), Vector3(0, 0, -0.4), DARK, false)
			m.rod(0.66, 0.28, -0.17, STONE, false, 24)
			m.rod(0.6, 0.26, 0.11, STONE, true, 24)
			for i in 3: m.box(Vector3(0.05, 1.12, 0.02), Vector3(0, 0, 0.245), GROOVE, true, TAU * i / 6)
			m.box(Vector3(0.12, 0.12, 0.3), Vector3(0, 0, 0.35), WOOD)
			m.box(Vector3(0.3, 0.3, 0.12), Vector3(0.62, 0, -0.24), WOOD, false)
		# WorkView adds the timber, the press's head and what is in the vat.
		"sawmill": # local y is up
			for z in [-0.26, 0.26]: m.box(Vector3(1.46, 0.08, 0.44), Vector3(0, 0.26, z), WOOD, false)
			for x in [-0.64, 0.64]:
				for z in [-0.4, 0.4]: m.box(Vector3(0.12, 0.97, 0.12), Vector3(x, -0.265, z), DARK, false)
			for z in [-0.4, 0.4]: m.box(Vector3(1.4, 0.12, 0.08), Vector3(0, -0.12, z), DARK, false)
			m.box(Vector3(0.12, 0.12, 1.0), Vector3.ZERO, WOOD)
			m.rod(0.37, 0.03, 0, STEEL, true, 24)
			m.rod(0.12, 0.12, 0, IRON, true, 12)
			for i in 16: m.box(Vector3(0.08, 0.08, 0.026), Vector3(0.375, 0, 0), STEEL, true, TAU * i / 16)
		"press": # local z is up
			m.box(Vector3(1.46, 1.46, 0.2), Vector3(0, 0, -0.9), DARK, false)
			m.box(Vector3(0.9, 0.9, 0.45), Vector3(0, 0, -0.575), STONE, false)
			for x in [-0.64, 0.64]:
				for y in [-0.64, 0.64]: m.box(Vector3(0.14, 0.14, 1.4), Vector3(x, y, -0.1), WOOD, false)
			m.box(Vector3(1.46, 1.46, 0.3), Vector3(0, 0, 0.7), DARK, false)
			m.rod(0.3, 0.06, 0.88, IRON, true, 16)
			m.box(Vector3(0.12, 0.12, 0.12), Vector3(0, 0, 0.94), WOOD)
			m.box(Vector3(0.12, 0.12, 0.08), Vector3(0.22, 0, 0.94), BRASS)
		"mixer": # local z is up
			m.rod(0.62, 0.1, -0.7, DARK, false, 16)
			m.rod(0.58, 0.4, -0.45, CLOTH, false, 16)
			for i in 16:
				m.box(Vector3(0.07, 0.262, 0.75), Vector3(0.63, 0, -0.375), WOOD if i % 2 else DARK, false, TAU * i / 16)
				for z in [-0.58, -0.14]: m.box(Vector3(0.09, 0.27, 0.06), Vector3(0.635, 0, z), IRON, false, TAU * i / 16)
			for y in [-0.68, 0.68]: m.box(Vector3(0.14, 0.12, 1.36), Vector3(0, y, -0.07), DARK, false)
			m.box(Vector3(0.2, 1.48, 0.14), Vector3(0, 0, 0.6), DARK, false)
			m.box(Vector3(0.12, 0.12, 1.1), Vector3(0, 0, 0.2), WOOD)
			for i in 2: m.box(Vector3(1.0, 0.06, 0.09), Vector3(0, 0, -0.02 - i * 0.14), IRON, true, i * PI / 2)
			for i in 4: m.box(Vector3(0.1, 0.05, 0.36), Vector3(0.45, 0, -0.18), WOOD, true, TAU * i / 4)
		"saw":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.rod(0.43, 0.035, 0, STEEL, true, 24)
			m.rod(0.14, 0.12, 0, IRON, true, 12)
			for i in 16: m.box(Vector3(0.09, 0.09, 0.03), Vector3(0.44, 0, 0), STEEL, true, TAU * i / 16)
		# The rest are frames: TrapHeads draws and moves their heads.
		"blade":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.rod(0.15, 0.2, 0, IRON, true, 12)
		"crusher": # local z is up
			m.box(Vector3(1.46, 1.46, 0.5), Vector3(0, 0, 0.1), DARK, false)
			for x in [-0.62, 0.62]:
				for y in [-0.62, 0.62]: m.box(Vector3(0.18, 0.18, 0.6), Vector3(x, y, 0.1), IRON, false)
			m.box(Vector3(0.12, 0.12, 0.2), Vector3(0, 0, 0.4), WOOD)
		"ram":
			for x in [-1.1, 1.1]: m.box(Vector3(0.22, 2.46, 0.16), Vector3(x, 0, -0.16), DARK, false)
			for y in [-1.12, 0.0, 1.12]: m.box(Vector3(2.46, 0.22, 0.14), Vector3(0, y, -0.16), WOOD, false)
			m.box(Vector3(0.12, 0.12, 0.12), Vector3(0, 0, -0.2), WOOD)
		"dynamo":
			m.box(Vector3(0.12, 0.12, 0.2), Vector3(0, 0, -0.15), WOOD)
			m.box(Vector3(0.44, 0.44, 0.06), Vector3(0, 0, -0.1), DARK, false)
			m.box(Vector3(0.44, 0.06, 0.36), Vector3(0, -0.2, 0.06), DARK, false)
			m.rod(0.15, 0.24, 0.06, ElectricView.COPPER, true, 12)
			for i in 6: m.box(Vector3(0.03, 0.05, 0.26), Vector3(0.155, 0, 0.06), IRON, true, TAU * i / 6)
			for x in [-0.2, 0.2]: m.box(Vector3(0.05, 0.36, 0.28), Vector3(x, 0, 0.06), PAINTED, false)
		"winch":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.rod(0.13, 0.3, 0, DARK, true, 12)
			for z in [-0.09, -0.03, 0.03, 0.09]: m.rod(0.15, 0.045, z, MoverView.ROPE, true, 12)
			for z in [-0.17, 0.17]: m.rod(0.2, 0.03, z, IRON, true, 16)
			for z in [-0.22, 0.22]: m.box(Vector3(0.4, 0.4, 0.05), Vector3(0, 0, z), WOOD, false)
		"jack": # turns a drawbridge or lift, which MoverView draws
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.box(Vector3(0.3, 0.3, 0.36), Vector3.ZERO, IRON, false)
			for z in [-0.18, 0.18]: m.rod(0.18, 0.05, z, BRASS, true, 8)
		"pump":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			for z in [-0.13, 0.13]: m.box(Vector3(0.42, 0.42, 0.04), Vector3(0, 0, z), DARK, false)
			m.rod(0.15, 0.14, 0, IRON, true, 12)
			for i in 8: m.box(Vector3(0.07, 0.09, 0.16), Vector3(0.2, 0, 0), WOOD, true, TAU * i / 8)
			for z in [-0.17, 0.17]: m.rod(0.12, 0.04, z, BRASS, true, 8)
		"conveyor":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.rod(0.18, 0.38, 0, DARK, true, 12)
			for z in [-0.215, 0.215]: m.box(Vector3(0.5, 0.5, 0.03), Vector3(0, 0, z), WOOD, false)
		"pump_spout": # stands upright, whichever way the axle runs
			for y in [-0.23, 0.23]:
				m.box(Vector3(0.3, 0.06, 0.3), Vector3(0, y, 0), IRON, false)
		"boulder":
			m.box(Vector3(1.4, 0.1, 1.4), Vector3(0, -0.7, 0), DARK, false)
			m.box(Vector3(1.3, 1.3, 0.1), Vector3(0, -0.05, -0.66), WOOD, false)
			for x in [-0.7, 0.7]: m.box(Vector3(0.08, 0.5, 1.4), Vector3(x, -0.45, 0), DARK, false)
			m.box(Vector3(0.12, 0.12, 0.12), Vector3(0, 0, -0.7), WOOD)
	return m.done()


## Paddles stand out a little from two rims, on spokes from the axle.
static func _water_wheel(m: Maker, radius: float, wide: float, paddles: int) -> void:
	m.box(Vector3(0.14, 0.14, wide), Vector3.ZERO, WOOD)
	m.rod(radius * 0.16, wide * 0.7, 0, IRON, true, 12)
	var rim := radius * 0.78
	for i in paddles:
		var spin := TAU * i / paddles
		m.box(Vector3(radius * 0.34, 0.05, wide * 0.84), Vector3(radius * 0.82, 0, 0), WOOD, true, spin)
		for z: float in [-wide * 0.38, wide * 0.38]:
			m.box(Vector3(0.09, TAU * rim / paddles * 1.04, 0.05), Vector3(rim * 0.98, 0, z), DARK, true, spin + PI / paddles)
			if i % 2 == 0: m.box(Vector3(rim, 0.07, 0.05), Vector3(rim / 2, 0, z), DARK, true, spin)


static func _bar(radius: float, length: float) -> CylinderMesh:
	var c := CylinderMesh.new()
	c.top_radius = radius
	c.bottom_radius = radius
	c.height = length
	c.radial_segments = 8
	c.rings = 0
	return c
