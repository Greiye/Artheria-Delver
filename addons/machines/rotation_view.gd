class_name RotationView
extends Node3D
## Draws the rotating parts of a RotationSim: one MultiMesh, so one draw call,
## per kind of piece. The GPU spins them from each rotor's speed and angle, so a
## frame costs one uniform however many parts turn.
##
## In the meshes, vertex colour alpha says whether a vertex turns (1) or is part
## of the housing (0). Meshes turn about their local z.

const SHADER := """
shader_type spatial;
uniform float clock;
uniform float marks : hint_range(0, 1) = 1.0;
uniform float cut_y = 1000000.0;
varying flat float state;
varying float height;
void vertex() {
	// custom: speed in rad/s, angle at clock 0, 0 fine / 1 overloaded / 2 jammed / 3 to blame
	float a = (INSTANCE_CUSTOM.x * clock + INSTANCE_CUSTOM.y) * step(0.5, COLOR.a);
	mat2 turn = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a)));
	VERTEX.xy = turn * VERTEX.xy;
	NORMAL.xy = turn * NORMAL.xy;
	state = INSTANCE_CUSTOM.z;
	height = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
	if (height > cut_y) discard;
	vec3 warn = state < 1.5 ? vec3(1.0, 0.45, 0.05) : vec3(1.0, 0.05, 0.03);
	float much = state < 0.5 ? 0.0 : state < 2.5 ? 0.35 : 0.9;
	vec3 c = mix(COLOR.rgb, warn, much * marks);
	ALBEDO = OUTPUT_IS_SRGB ? c : pow(c, vec3(2.2)); // the Compatibility renderer lights in sRGB
	EMISSION = warn * much * marks * 0.5;
	ROUGHNESS = 0.85;
}
"""
const BELT_SHADER := """
shader_type spatial;
uniform float clock;
uniform float cut_y = 1000000.0;
varying flat float speed;
varying float along;
varying float height;
void vertex() {
	// custom: belt speed in m/s, offset in m at clock 0, length in m
	along = VERTEX.y * INSTANCE_CUSTOM.z - INSTANCE_CUSTOM.x * clock - INSTANCE_CUSTOM.y;
	height = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}
void fragment() {
	if (height > cut_y) discard;
	vec3 c = mix(vec3(0.16, 0.10, 0.06), vec3(0.30, 0.20, 0.12), step(0.12, abs(fract(along / 0.4) - 0.5)));
	ALBEDO = OUTPUT_IS_SRGB ? c : pow(c, vec3(2.2));
	ROUGHNESS = 0.95;
}
"""
const PULLEY_RADIUS := 0.2

const WOOD := Color(0.48, 0.34, 0.21)
const DARK := Color(0.33, 0.23, 0.15)
const IRON := Color(0.32, 0.33, 0.36)
const BRASS := Color(0.70, 0.55, 0.28)
const STONE := Color(0.52, 0.51, 0.48)
const CLOTH := Color(0.76, 0.71, 0.60)

static var _meshes := {}

var sim: RotationSim
var marks := true: # tint overloaded and jammed parts
	set(v):
		marks = v
		_material.set_shader_parameter("marks", 1.0 if v else 0.0)
var _material := _shader(SHADER)
var _belt_material := _shader(BELT_SHADER)
var _batches := {}       # piece name -> MultiMeshInstance3D
var _slots: Array = []   # rotor -> [[MultiMesh, index, factor]]
var _belts: Array = []   # [MultiMesh, index, rotor, sign, length]
var _shown := -1


static func _shader(code: String) -> ShaderMaterial:
	var m := ShaderMaterial.new()
	m.shader = Shader.new()
	m.shader.code = code
	return m


func set_cut(y: float) -> void:
	_material.set_shader_parameter("cut_y", y)
	_belt_material.set_shader_parameter("cut_y", y)


## Lay out every piece again, after an edit.
func rebuild(new_sim: RotationSim, decor: Array, links: Array) -> void:
	sim = new_sim
	for b: MultiMeshInstance3D in _batches.values(): b.queue_free()
	_batches.clear()
	_belts.clear()
	_slots.clear()
	_slots.resize(sim.rpm.size())
	for r in _slots.size(): _slots[r] = []
	var wanted := {}  # piece -> [[transform, rotor, factor]]
	for part in sim.ids.size():
		_pieces(sim.shapes[part], sim.first[part], wanted)
	var by_id := {}
	for d: Variant in decor:
		if d is Dictionary and d.get("type") == "mech_pulley": by_id[int(d.id)] = d
	var belts: Array = []
	for l: MachineSite.LogicLink in links:
		if l.port == "belt" and by_id.has(l.from) and by_id.has(l.to):
			belts.append([RotationParts.shape_of(by_id[l.from]), RotationParts.shape_of(by_id[l.to]),
				sim.first[sim._index[l.from]]])
	for piece: String in wanted:
		var list: Array = wanted[piece]
		var mm := _batch(piece, mesh_of(piece), _material, list.size())
		for i in list.size():
			mm.set_instance_transform(i, list[i][0])
			_slots[list[i][1]].append([mm, i, list[i][2]])
	if not belts.is_empty():
		var box := BoxMesh.new()
		var mm := _batch("belt", box, _belt_material, belts.size() * 2)
		for i in belts.size():
			for side in 2: _lay_belt(mm, i * 2 + side, belts[i], -1.0 if side else 1.0)
	_shown = -1
	refresh(true)


func _batch(piece: String, mesh: Mesh, material: Material, count: int) -> MultiMesh:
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
	return tool.commit()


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
		K.MILLSTONE: put.call("millstone", here, rotor, 1.0)
		K.SAW: put.call("saw", here, rotor, 1.0)
		K.BLADE: put.call("blade", here, rotor, 1.0)
		K.CRUSHER: put.call("crusher", here, rotor, 1.0)
		K.RAM: put.call("ram", here, rotor, facing)
		K.BOULDER: put.call("boulder", here, rotor, facing)
		K.DYNAMO: put.call("dynamo", here, rotor, facing)
		K.WINCH: put.call("winch", here, rotor, facing)
		K.BRIDGE, K.LIFT: put.call("jack", here, rotor, facing)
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


# ---------- meshes ----------
static func mesh_of(piece: String) -> ArrayMesh:
	if not _meshes.has(piece): _meshes[piece] = _build(piece)
	return _meshes[piece]


## Collects boxes and cylinders into one mesh with vertex colours.
class Maker:
	var vertices := PackedVector3Array()
	var normals := PackedVector3Array()
	var colours := PackedColorArray()
	var indices := PackedInt32Array()

	func add(mesh: PrimitiveMesh, at: Transform3D, colour: Color, turns := true) -> void:
		var a := mesh.get_mesh_arrays()
		var base := vertices.size()
		for v: Vector3 in a[Mesh.ARRAY_VERTEX]: vertices.append(at * v)
		for n: Vector3 in a[Mesh.ARRAY_NORMAL]: normals.append((at.basis * n).normalized())
		for i: int in a[Mesh.ARRAY_INDEX]: indices.append(base + i)
		var c := Color(colour, 1.0 if turns else 0.0)
		for i in vertices.size() - base: colours.append(c)

	func box(size: Vector3, centre: Vector3, colour: Color, turns := true, spin := 0.0) -> void:
		var m := BoxMesh.new()
		m.size = size
		add(m, Transform3D(Basis(Vector3.BACK, spin), Vector3.ZERO) * Transform3D(Basis.IDENTITY, centre), colour, turns)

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
		"windmill":
			m.box(Vector3(0.16, 0.16, 1.0), Vector3(0, 0, -0.25), WOOD)
			m.rod(0.28, 0.3, 0.05, DARK, true, 12)
			m.rod(0.12, 0.42, 0.05, IRON, true, 10)
			for i in 4:
				var spin := TAU * i / 4
				m.box(Vector3(0.1, 2.35, 0.08), Vector3(0, 1.3, 0.1), DARK, true, spin)
				m.box(Vector3(0.6, 1.75, 0.02), Vector3(0.33, 1.55, 0.12), CLOTH, true, spin)
				for k in 5: m.box(Vector3(0.68, 0.04, 0.05), Vector3(0.3, 0.7 + k * 0.43, 0.09), DARK, true, spin)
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
			m.rod(0.6, 0.26, 0.11, STONE.lightened(0.12), true, 24)
			for i in 3: m.box(Vector3(0.05, 1.12, 0.02), Vector3(0, 0, 0.245), STONE.darkened(0.35), true, TAU * i / 6)
			m.box(Vector3(0.12, 0.12, 0.3), Vector3(0, 0, 0.35), WOOD)
			m.box(Vector3(0.3, 0.3, 0.12), Vector3(0.62, 0, -0.24), WOOD, false)
		"saw":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.rod(0.43, 0.035, 0, IRON.lightened(0.35), true, 24)
			m.rod(0.14, 0.12, 0, IRON, true, 12)
			for i in 16: m.box(Vector3(0.09, 0.09, 0.03), Vector3(0.44, 0, 0), IRON.lightened(0.45), true, TAU * i / 16)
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
			m.rod(0.15, 0.24, 0.06, Color(0.62, 0.36, 0.20), true, 12)
			for i in 6: m.box(Vector3(0.03, 0.05, 0.26), Vector3(0.155, 0, 0.06), IRON, true, TAU * i / 6)
			for x in [-0.2, 0.2]: m.box(Vector3(0.05, 0.36, 0.28), Vector3(x, 0, 0.06), Color(0.6, 0.16, 0.12), false)
		"winch":
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.rod(0.13, 0.3, 0, DARK, true, 12)
			for z in [-0.09, -0.03, 0.03, 0.09]: m.rod(0.15, 0.045, z, Color(0.62, 0.52, 0.36), true, 12)
			for z in [-0.17, 0.17]: m.rod(0.2, 0.03, z, IRON, true, 16)
			for z in [-0.22, 0.22]: m.box(Vector3(0.4, 0.4, 0.05), Vector3(0, 0, z), WOOD, false)
		"jack": # turns a drawbridge or lift, which MoverView draws
			m.box(Vector3(0.12, 0.12, 0.5), Vector3.ZERO, WOOD)
			m.box(Vector3(0.3, 0.3, 0.36), Vector3.ZERO, IRON, false)
			for z in [-0.18, 0.18]: m.rod(0.18, 0.05, z, BRASS, true, 8)
		"boulder":
			m.box(Vector3(1.4, 0.1, 1.4), Vector3(0, -0.7, 0), DARK, false)
			m.box(Vector3(1.3, 1.3, 0.1), Vector3(0, -0.05, -0.66), WOOD, false)
			for x in [-0.7, 0.7]: m.box(Vector3(0.08, 0.5, 1.4), Vector3(x, -0.45, 0), DARK, false)
			m.box(Vector3(0.12, 0.12, 0.12), Vector3(0, 0, -0.7), WOOD)
	return m.done()


static func _bar(radius: float, length: float) -> CylinderMesh:
	var c := CylinderMesh.new()
	c.top_radius = radius
	c.bottom_radius = radius
	c.height = length
	c.radial_segments = 8
	c.rings = 0
	return c
