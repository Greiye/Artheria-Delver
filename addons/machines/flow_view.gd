## How pipes, valves and casks look: all pipes are three MultiMeshes, a cask shows what
## is in it, and a mouth that pours has a stream under it.
class_name FlowView
extends Node3D

const WOOD := RotationView.WOOD
const DARK := RotationView.DARK
const IRON := RotationView.IRON

const MOST_HOSE := 20.0

static var _meshes := {}
static var _streams := {}  # kind: material

var works: MachineWorks
var _material := RotationView._shader(preload("pipe.gdshader"))
var _batches: Array[Node3D] = []
var _casks := {}  # id: [surface, version shown]
var _handles := {}  # id: Node3D
var _pouring: Array[MeshInstance3D] = []  # one for each mouth
var _shown := -1


func _init(p_works: MachineWorks) -> void:
	works = p_works


func set_cut(y: float) -> void:
	_material.set_shader_parameter("cut_y", y)


func set_textures(on: bool) -> void:
	_material.set_shader_parameter("textured", float(on))


func clear() -> void:
	for node in _batches + (_pouring as Array):
		node.queue_free()
	_batches.clear()
	_pouring.clear()
	_casks.clear()
	_handles.clear()
	_shown = -1


## Casks and valve handles; the pipes themselves come in finish.
func build(root: Node3D, id: int, d: Dictionary) -> void:
	match d.type:
		"flow_cask":
			var body := MachineWorks._leaf(Vector3(0.94, 0.96, 0.94), Vector3(0, 0.48, 0))
			var staves := MeshInstance3D.new()
			staves.mesh = mesh_of("cask")
			staves.material_override = Surfaces.material
			body.add_child(staves)
			root.add_child(body)
			var surface := MeshInstance3D.new()
			surface.mesh = CylinderMesh.new()
			surface.mesh.top_radius = 0.42
			surface.mesh.bottom_radius = 0.42
			surface.mesh.height = 0.02
			surface.mesh.radial_segments = 14
			surface.mesh.rings = 0
			root.add_child(surface)
			_casks[id] = [surface, -1]
		"flow_valve":
			var handle := Node3D.new()
			handle.position.y = 0.45
			MachineWorks._block(handle, Vector3(0.05, 0.1, 0.05), Vector3.ZERO, IRON)
			MachineWorks._block(handle, Vector3(0.36, 0.05, 0.07), Vector3(0, 0.05, 0), RotationView.BRASS)
			root.add_child(handle)
			_handles[id] = handle


func finish() -> void:
	var sim := works.flow
	var wanted := {}  # [piece, paint] -> transforms
	for node in sim.ids.size():
		if not FlowParts.is_store(sim.types[node]):
			var own := {}
			_pieces(sim, node, own)
			var paint := Surfaces.paint_of(works.site.part(sim.ids[node]))
			for piece: String in own:
				wanted.get_or_add([piece, paint], []).append_array(own[piece])
	for piece: Array in wanted:
		var mesh := mesh_of(piece[0])
		if piece[1].a > 0:
			mesh = Surfaces.repaint(mesh, piece[1], Surfaces.unpainted([mesh]))
		var many := MultiMeshInstance3D.new()
		many.multimesh = MultiMesh.new()
		many.multimesh.transform_format = MultiMesh.TRANSFORM_3D
		many.multimesh.use_colors = true  # without it the Compatibility renderer turns vertex colours black
		many.multimesh.mesh = mesh
		many.multimesh.instance_count = wanted[piece].size()
		for i: int in wanted[piece].size():
			many.multimesh.set_instance_transform(i, wanted[piece][i])
			many.multimesh.set_instance_color(i, Color.WHITE)
		many.material_override = _material
		add_child(many)
		_batches.append(many)
	for pump in sim.pumps:
		if pump.hose != null:
			_hang(pump)
	for mouth in sim.mouths:
		var stream := MeshInstance3D.new()
		stream.mesh = mesh_of("stream")
		stream.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		stream.visible = false
		add_child(stream)
		_pouring.append(stream)
	refresh()


## A hose, down to the first thing under it.
func _hang(pump: FlowSim.Pump) -> void:
	var top := FlowParts.middle(pump.cell) + Vector3.DOWN * 0.2
	var ground := works.site.ground_at(top.x, top.z)
	var most := top.y - ground if top.y > ground else 0.0
	var length := maxf(0.3, works.site.clear_way(top, Vector3.DOWN, minf(most, MOST_HOSE) if most > 0 else MOST_HOSE) - 0.05)
	var hose := MeshInstance3D.new()
	hose.mesh = mesh_of("hose")
	hose.material_override = _material
	hose.transform = Transform3D(Basis.from_scale(Vector3(1, length, 1)), top)
	add_child(hose)
	_batches.append(hose)


## An arm to each side it joins and out of an open end; a hub where it bends or forks.
static func _pieces(sim: FlowSim, node: int, into: Dictionary) -> void:
	var at := FlowParts.middle(sim.cells[node])
	var sides := Array(sim.joins[node])
	if sides.size() == 1 and sim.types[node] == "flow_pipe":
		sides.append(sides[0] ^ 1)  # DIRS come in opposite pairs
	if sides.is_empty():
		sides = [0, 1]
	for side: int in sides:
		into.get_or_add("arm", []).append(Transform3D(_towards(FlowParts.DIRS[side]), at))
	if sim.types[node] == "flow_valve":
		into.get_or_add("valve", []).append(Transform3D(Basis.IDENTITY, at))
	elif sides.size() != 2 or sides[0] != sides[1] ^ 1:
		into.get_or_add("hub", []).append(Transform3D(Basis.IDENTITY, at))


static func _towards(dir: Vector3i) -> Basis:
	var z := Vector3(dir)
	var x := Vector3.RIGHT if dir.x == 0 else Vector3.BACK
	return Basis(x, z.cross(x), z)


## One part alone, for ghosts.
static func still_mesh(part: Dictionary) -> ArrayMesh:
	var tool := SurfaceTool.new()
	var box := PartShape.saved_bounds(part)
	if part.type == "flow_cask":
		tool.append_from(mesh_of("cask"), 0, Transform3D(Basis.IDENTITY, Vector3(box.get_center().x, box.position.y, box.get_center().z)))
	else:
		var pieces := {}
		_pieces(FlowSim.new([part]), 0, pieces)
		for piece: String in pieces:
			for at: Transform3D in pieces[piece]:
				tool.append_from(mesh_of(piece), 0, at)
	return tool.commit()


static func mesh_of(piece: String) -> ArrayMesh:
	if _meshes.has(piece):
		return _meshes[piece]
	var m := RotationView.Maker.new()
	match piece:
		"arm":  # a bored log, along +z from the middle
			m.rod(0.13, 0.25, 0.125, WOOD)
			m.rod(0.15, 0.05, 0.225, IRON)
			m.rod(0.095, 0.004, 0.2505, TrapView.HOLE)
		"hub":
			m.box(Vector3.ONE * 0.31, Vector3.ZERO, DARK)
		"valve":
			m.box(Vector3.ONE * 0.36, Vector3.ZERO, IRON)
		"cask":
			for i in 16:
				var turn := Basis(Vector3.UP, TAU * i / 16)
				var stave := BoxMesh.new()
				stave.size = Vector3(0.2, 0.96, 0.04)
				m.add(stave, Transform3D(turn, turn * Vector3(0, 0.48, 0.45)), WOOD if i % 2 else DARK)
				var band := BoxMesh.new()
				band.size = Vector3(0.205, 0.06, 0.02)
				for y: float in [0.16, 0.8]:
					m.add(band, Transform3D(turn, turn * Vector3(0, y, 0.475)), IRON)
			var base := CylinderMesh.new()
			base.top_radius = 0.44
			base.bottom_radius = 0.44
			base.height = 0.05
			m.add(base, Transform3D(Basis.IDENTITY, Vector3(0, 0.03, 0)), DARK)
		"hose":  # 1 m, hanging from its top
			var tube := CylinderMesh.new()
			tube.top_radius = 0.07
			tube.bottom_radius = 0.07
			tube.height = 1
			tube.radial_segments = 8
			tube.rings = 0
			m.add(tube, Transform3D(Basis.IDENTITY, Vector3(0, -0.5, 0)), Color(0.36, 0.25, 0.16), false, Surfaces.Tile.LEATHER)
		"stream":  # 1 m, hanging from its top
			var fall := CylinderMesh.new()
			fall.top_radius = 0.09
			fall.bottom_radius = 0.06
			fall.height = 1
			fall.radial_segments = 8
			fall.rings = 0
			m.add(fall, Transform3D(Basis.IDENTITY, Vector3(0, -0.5, 0)), Color.WHITE)
	_meshes[piece] = m.done()
	return _meshes[piece]


static func _stuff(kind: String) -> StandardMaterial3D:
	if not _streams.has(kind):
		var mat := StandardMaterial3D.new()
		mat.albedo_color = FlowSim.KINDS[kind].color
		mat.roughness = 0.9 if FlowSim.KINDS[kind].goods else 0.2
		if kind == "lava":
			mat.emission_enabled = true
			mat.emission = mat.albedo_color
		_streams[kind] = mat
	return _streams[kind]


## Call once a frame, after the sim.
func refresh() -> void:
	var sim := works.flow
	for id: int in _casks:
		var cask := sim.cask(id)
		if _casks[id][1] == cask.version:
			continue
		_casks[id][1] = cask.version
		var surface: MeshInstance3D = _casks[id][0]
		surface.visible = cask.volume > 0
		if surface.visible:
			surface.position.y = 0.06 + 0.85 * cask.volume / cask.capacity
			surface.material_override = _stuff(cask.kind)
	if _shown != sim.version:
		_shown = sim.version
		for id: int in _handles:
			_handles[id].rotation.y = 0.0 if sim.is_open(id) else PI / 2
	for i in _pouring.size():
		var mouth := sim.mouths[i]
		var stream := _pouring[i]
		stream.visible = mouth.end != null and mouth.end.rate > 0
		if not stream.visible:
			continue
		var at := FlowParts.middle(sim.cells[mouth.pipe]) + Vector3(mouth.dir) * (0.33 if mouth.dir.y == 0 else 0.25)
		var land := mouth.land if mouth.end.vessel == null else maxf(mouth.land, mouth.end.vessel.level())
		if at.y - land < 0.02:
			stream.visible = false
			continue
		stream.transform = Transform3D(Basis.from_scale(Vector3(1, at.y - land, 1)), at)
		stream.material_override = _stuff(mouth.end.kind)
