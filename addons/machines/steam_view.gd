## How boilers and fireboxes look: the water gauge, the glow of the fire, puffs of steam,
## and what is left after a burst.
class_name SteamView

const COPPER := Color(0.72, 0.42, 0.26)
const SOOT := Color(0.13, 0.11, 0.10)
const GAUGE := 0.6  ## metres the water rises in it
const PUFFS := {
	Steam.State.RUNNING: [10, 0.7],  # how many, how fast
	Steam.State.DRY: [28, 3.0],
}

static var _puff: Mesh
static var _glow: StandardMaterial3D

var works: MachineWorks
var engines := EngineView.new()
var _drums := {}  # id of a boiler: [drum, water in its gauge, place in its stack, its mesh while whole]
var _levels := {}  # id of a boiler: version of the water its gauge shows
var _fires := {}  # id of a firebox: glow
var _puffs := {}  # Boiler: CPUParticles3D
var _states := {}  # Boiler: state shown


func _init(p_works: MachineWorks) -> void:
	works = p_works


func clear() -> void:
	engines.clear()
	for known: Dictionary in [_drums, _levels, _fires, _puffs, _states]:
		known.clear()


func build(root: Node3D, id: int, d: Dictionary) -> void:
	var tall := PartShape.saved_bounds(d).size.y
	var body := MachineWorks._leaf(Vector3(0.94, tall, 0.94), Vector3(0, tall / 2, 0))
	root.add_child(body)
	var mesh := MeshInstance3D.new()
	mesh.material_override = Surfaces.material
	body.add_child(mesh)
	if d.type == Steam.FIREBOX:
		mesh.mesh = RotationView.mesh_of("firebox")
		var glow := MeshInstance3D.new()
		glow.mesh = BoxMesh.new()
		glow.mesh.size = Vector3(0.86, 0.2, 0.86)
		glow.position.y = 0.2
		glow.material_override = _glowing()
		glow.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
		root.add_child(glow)
		_fires[id] = glow
		return
	var boiler := works.steam.boiler_of(id)
	var top := id == boiler.ids[-1]
	mesh.mesh = RotationView.mesh_of("boiler" if top else "boiler_mid")
	var water := MachineWorks._block(root, Vector3(0.05, 1, 0.05), Vector3.ZERO, FlowSim.KINDS.water.color, Surfaces.Tile.FLAT)
	_drums[id] = [mesh, water, boiler.ids.find(id)]
	if not top:
		return
	var puff := CPUParticles3D.new()
	puff.mesh = _puff_mesh()
	puff.position = Vector3(0.22, 1.0, -0.22)
	puff.direction = Vector3.UP
	puff.spread = 14
	puff.gravity = Vector3(0.1, 0.35, 0)
	puff.lifetime = 1.8
	puff.scale_amount_min = 0.25
	puff.scale_amount_max = 0.45
	puff.scale_amount_curve = _grows()
	puff.color_ramp = _fades()
	puff.cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF
	puff.emitting = false
	root.add_child(puff)
	_puffs[boiler] = puff


## Call once a frame, after the sims.
func refresh() -> void:
	engines.refresh(works.turning)
	for id: int in _fires:
		var lit := works.flow.intake(id)[0].volume > 0
		if _fires[id].visible != lit:
			_fires[id].visible = lit
	for id: int in _drums:
		var boiler := works.steam.boiler_of(id)
		var row: Array = _drums[id]
		if _levels.get(id, -1) == boiler.water.version and boiler.state != Steam.State.BURST:
			continue
		_levels[id] = boiler.water.version
		var full := clampf(boiler.water.volume / boiler.water.capacity * boiler.ids.size() - row[2], 0, 1)
		row[1].visible = full > 0 and boiler.state != Steam.State.BURST
		row[1].scale.y = maxf(full * GAUGE, 0.001)
		row[1].position = Vector3(0.345, 0.2 + full * GAUGE / 2, 0.345)
	for boiler: Steam.Boiler in _puffs:
		if not _states.has(boiler):  # by now it has its paint
			for id in boiler.ids:
				if _drums[id].size() == 3:
					_drums[id].append(_drums[id][0].mesh)
		if _states.get(boiler, -1) != boiler.state:
			_states[boiler] = boiler.state
			_show(boiler)


func _show(boiler: Steam.Boiler) -> void:
	var gone := boiler.state == Steam.State.BURST
	for id in boiler.ids:
		_drums[id][0].mesh = RotationView.mesh_of("boiler_burst") if gone else _drums[id][3]
		_drums[id][0].visible = not gone or id == boiler.ids[0]
	var puff: CPUParticles3D = _puffs[boiler]
	if PUFFS.has(boiler.state):
		puff.amount = PUFFS[boiler.state][0]
		puff.initial_velocity_min = PUFFS[boiler.state][1]
		puff.initial_velocity_max = PUFFS[boiler.state][1] * 1.4
	if puff.is_inside_tree():
		puff.emitting = PUFFS.has(boiler.state)
	else:  # particles can't start yet, so look again next time
		_states.erase(boiler)


func burst(boiler: Steam.Boiler) -> void:
	_states[boiler] = boiler.state
	_show(boiler)
	var puff: CPUParticles3D = _puffs[boiler]
	puff.one_shot = true
	puff.explosiveness = 1
	puff.amount = 60
	puff.spread = 180
	puff.initial_velocity_min = 1.5
	puff.initial_velocity_max = 4
	puff.scale_amount_max = 1.2
	puff.position = Vector3(0, 0.5, 0)
	puff.emitting = puff.is_inside_tree()


# ---------- looks ----------
static func _glowing() -> StandardMaterial3D:
	if _glow == null:
		_glow = StandardMaterial3D.new()
		_glow.albedo_color = Color(1, 0.42, 0.1)
		_glow.emission_enabled = true
		_glow.emission = Color(1, 0.35, 0.06)
		_glow.emission_energy_multiplier = 1.8
	return _glow


static func _puff_mesh() -> Mesh:
	if _puff == null:
		var soft := GradientTexture2D.new()
		soft.width = 32
		soft.height = 32
		soft.fill = GradientTexture2D.FILL_RADIAL
		soft.fill_from = Vector2(0.5, 0.5)
		soft.fill_to = Vector2(0.5, 0)
		soft.gradient = Gradient.new()
		soft.gradient.set_color(0, Color.WHITE)
		soft.gradient.set_color(1, Color(1, 1, 1, 0))
		var mat := StandardMaterial3D.new()
		mat.albedo_texture = soft
		mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
		mat.transparency = BaseMaterial3D.TRANSPARENCY_ALPHA
		mat.billboard_mode = BaseMaterial3D.BILLBOARD_PARTICLES
		mat.billboard_keep_scale = true
		mat.vertex_color_use_as_albedo = true
		_puff = QuadMesh.new()
		_puff.material = mat
	return _puff


static func _grows() -> Curve:
	var curve := Curve.new()
	curve.add_point(Vector2(0, 0.3))
	curve.add_point(Vector2(1, 1))
	return curve


static func _fades() -> Gradient:
	var ramp := Gradient.new()
	ramp.set_color(0, Color(0.95, 0.95, 0.95, 0.65))
	ramp.set_color(1, Color(0.9, 0.9, 0.92, 0))
	return ramp


## Boilers and fireboxes, for RotationView.mesh_of. Foot at the origin.
static func build_mesh(m: RotationView.Maker, piece: String) -> void:
	const IRON := RotationView.IRON
	match piece:
		"firebox":
			var stone := RotationView.STONE
			m.box(Vector3(0.98, 0.1, 0.98), Vector3(0, 0.05, 0), stone, false)
			m.box(Vector3(0.98, 0.1, 0.98), Vector3(0, 0.45, 0), stone, false)
			for x: float in [-0.39, 0.39]:
				for z: float in [-0.39, 0.39]:
					m.box(Vector3(0.2, 0.3, 0.2), Vector3(x, 0.25, z), stone, false)
			for i in 4:
				var turn := Basis(Vector3.UP, i * PI / 2)
				for x: float in [-0.18, -0.06, 0.06, 0.18]:
					var bar := BoxMesh.new()
					bar.size = Vector3(0.03, 0.3, 0.03)
					m.add(bar, Transform3D(turn, turn * Vector3(x, 0.25, 0.46)), IRON, false)
		"boiler", "boiler_mid", "boiler_burst":
			var burst := piece == "boiler_burst"
			var high := 0.38 if burst else 0.86 if piece == "boiler" else 1.0
			_drum(m, 0.45, high, high / 2, SOOT if burst else COPPER)
			for y: float in ([0.08] if burst else [0.05, high - 0.05]):
				_drum(m, 0.47, 0.07, y, IRON)
			if burst:  # torn plates
				for i in 9:
					var turn := Basis(Vector3.UP, TAU * i / 9) * Basis(Vector3.RIGHT, 0.25 + 0.5 * (i % 3))
					var plate := BoxMesh.new()
					plate.size = Vector3(0.24, 0.3 + 0.1 * (i % 2), 0.03)
					m.add(plate, Transform3D(turn, Basis(Vector3.UP, TAU * i / 9) * Vector3(0, 0.45, 0.45)), SOOT if i % 2 else COPPER, false)
				return
			for i in 12:  # rivets
				var at := Basis(Vector3.UP, TAU * i / 12) * Vector3(0, high - 0.05, 0.475)
				m.box(Vector3(0.035, 0.035, 0.035), at, RotationView.BRASS, false)
			var plate := BoxMesh.new()  # behind the gauge
			plate.size = Vector3(0.13, 0.7, 0.05)
			m.add(plate, Transform3D(Basis(Vector3.UP, PI / 4), Vector3(0.32, 0.5, 0.32)), RotationView.BRASS, false)
			if piece == "boiler":
				var dome := CylinderMesh.new()
				dome.top_radius = 0.26
				dome.bottom_radius = 0.44
				dome.height = 0.1
				dome.radial_segments = 20
				m.add(dome, Transform3D(Basis.IDENTITY, Vector3(0, 0.91, 0)), COPPER, false)
				m.box(Vector3(0.09, 0.12, 0.09), Vector3(0.22, 0.94, -0.22), RotationView.BRASS, false)


static func _drum(m: RotationView.Maker, radius: float, high: float, y: float, color: Color) -> void:
	var drum := CylinderMesh.new()
	drum.top_radius = radius
	drum.bottom_radius = radius
	drum.height = high
	drum.radial_segments = 20
	drum.rings = 0
	m.add(drum, Transform3D(Basis.IDENTITY, Vector3(0, y, 0)), color, false)
