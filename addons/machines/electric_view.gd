## How electrical parts look and move: cables, battery gauges, lamps that burn while
## there is power, sparks on shock floors, and turrets that aim and shoot.
class_name ElectricView
extends Node3D

const COPPER := Color(0.62, 0.36, 0.20)
const GLASS := Color(0.55, 0.75, 0.72)
const RUBBER := Color(0.07, 0.07, 0.08)
const CABLE_BITS := 8

var works: MachineWorks
var _parts: Dictionary[int, String] = {}
var _lamps: Dictionary[int, MeshInstance3D] = {}
var _gauges: Dictionary[int, MeshInstance3D] = {}
var _sparks: Dictionary[int, MeshInstance3D] = {}
var _zones: Dictionary[int, AABB] = {}
var _turrets: Dictionary[int, Turret] = {}
var _heads: Dictionary[int, Node3D] = {}
var _cables := MultiMeshInstance3D.new()
var _shown := -1
var _flicker := 0.0

static var _spark_meshes: Array[ArrayMesh] = []


func _init(p_works: MachineWorks) -> void:
	works = p_works
	var tube := CylinderMesh.new()
	tube.top_radius = 1
	tube.bottom_radius = 1
	tube.height = 1
	tube.radial_segments = 5
	tube.rings = 0
	_cables.multimesh = MultiMesh.new()
	_cables.multimesh.transform_format = MultiMesh.TRANSFORM_3D
	_cables.multimesh.mesh = tube
	var black := StandardMaterial3D.new()
	black.albedo_color = RUBBER
	_cables.material_override = black
	add_child(_cables)


func clear() -> void:
	for known: Dictionary in [_parts, _lamps, _gauges, _sparks, _zones, _turrets, _heads]:
		known.clear()
	_shown = -1


static func _block(parent: Node3D, size: Vector3, at: Vector3, color: Color, tile := Surfaces.of(color)) -> MeshInstance3D:
	return MachineWorks._block(parent, size, at, color, tile)


func build(root: Node3D, id: int, def: MachineCatalog.MachineDef, d: Dictionary) -> void:
	var s := def.size
	_parts[id] = d.type
	var lamp := Vector3(0, s.y - 0.05, s.z / 2 + 0.01)
	match d.type:
		"mech_dynamo":  # RotationView draws the rest
			lamp = Vector3(0, 0.5, 0)
		"elec_battery":
			_block(root, Vector3(s.x, s.y * 0.85, s.z), Vector3(0, s.y * 0.425, 0), MachineWorks.WOOD)
			for x: float in [-0.14, 0.14]:
				_block(root, Vector3(0.07, 0.09, 0.07), Vector3(x, s.y * 0.92, 0), COPPER)
			_block(root, Vector3(0.12, 0.4, 0.02), Vector3(0, 0.25, s.z / 2), RUBBER)
			_gauges[id] = _block(root, Vector3(0.08, 0.36, 0.02), Vector3(0, 0.25, s.z / 2 + 0.01), MachineWorks.ACCENT)
			match MachineCatalog.face_of(d):  # it stays upright, or it would leak
				"wall":
					_block(root, Vector3(s.x + 0.04, 0.05, s.z), Vector3(0, 0.025, 0.01), MachineWorks.IRON)
				"ceiling":
					for x: float in [-0.2, 0.2]:
						_block(root, Vector3(0.05, s.y, s.z + 0.03), Vector3(x, s.y / 2, 0), MachineWorks.IRON)
		"elec_relay":
			_block(root, s, Vector3(0, s.y / 2, 0), MachineWorks.SLATE)
			_block(root, Vector3(0.22, 0.22, 0.03), Vector3(0, s.y * 0.45, s.z / 2), COPPER.lightened(0.4), Surfaces.Tile.BOLT)
		"elec_insulator":
			_block(root, Vector3(0.05, s.y, 0.05), Vector3(0, s.y / 2, 0), MachineWorks.IRON)
			for y: float in [0.08, 0.15]:
				_block(root, Vector3(s.x, 0.04, s.z), Vector3(0, y, 0), GLASS)
			return
		"trap_shock":
			_block(root, Vector3(s.x, 0.02, s.z), Vector3(0, 0.01, 0), RUBBER)
			for i in 5:
				_block(root, Vector3(s.x - 0.06, s.y, 0.1), Vector3(0, s.y / 2, i * 0.2 - 0.4), COPPER)
			var spark := MeshInstance3D.new()
			spark.mesh = _spark_mesh(0)
			spark.material_override = _spark_material()
			spark.position.y = 0.05
			spark.visible = false
			root.add_child(spark)
			_sparks[id] = spark
			_zones[id] = Traps.electric_zone(d)
			lamp = Vector3(0, s.y, s.z * 0.48)
		"trap_turret":
			if MachineCatalog.face_of(d) == "wall":  # on an arm
				_block(root, Vector3(s.x * 0.8, 0.4, 0.08), Vector3(0, Turret.MUZZLE - 0.08, 0.04 - s.z / 2), MachineWorks.SLATE, Surfaces.Tile.METAL)
				_block(root, Vector3(0.12, 0.12, s.z / 2), Vector3(0, Turret.MUZZLE - 0.16, -s.z / 4), MachineWorks.IRON)
			else:
				_block(root, Vector3(s.x, 0.12, s.z), Vector3(0, 0.06, 0), MachineWorks.SLATE, Surfaces.Tile.METAL)
				_block(root, Vector3(0.16, 0.25, 0.16), Vector3(0, 0.24, 0), MachineWorks.IRON)
			var head := Node3D.new()
			head.position.y = Turret.MUZZLE
			_block(head, Vector3(0.3, 0.24, 0.34), Vector3.ZERO, MachineWorks.SLATE, Surfaces.Tile.METAL)
			_block(head, Vector3(0.09, 0.09, 0.4), Vector3(0, 0, 0.3), MachineWorks.IRON)
			_block(head, Vector3(0.1, 0.05, 0.02), Vector3(0, 0.08, 0.175), COPPER)
			root.add_child(head)
			_heads[id] = head
			_turrets[id] = Turret.new(d)
			lamp = Vector3(0, 0.08, s.z / 2 + 0.01) if MachineCatalog.face_of(d) != "wall" \
					else Vector3(0, Turret.MUZZLE + 0.08, 0.09 - s.z / 2)
	_lamps[id] = _block(root, Vector3(0.07, 0.05, 0.03), lamp, MachineWorks.IRON)


## Every cable as a few straight bits of a sagging line.
func finish() -> void:
	var ends := []
	for l: MachineSite.LogicLink in works.site.links:
		if l.port == "cable":
			ends.append([ElectricSim.terminal(works.site.part(l.from)), ElectricSim.terminal(works.site.part(l.to))])
	_cables.multimesh.instance_count = ends.size() * CABLE_BITS
	for i in ends.size():
		var a: Vector3 = ends[i][0]
		var b: Vector3 = ends[i][1]
		var sag := minf(a.distance_to(b) * 0.05, maxf(0, minf(a.y, b.y) - 0.05))
		var last := a
		for k in CABLE_BITS:
			var u := (k + 1.0) / CABLE_BITS
			var next := a.lerp(b, u) + Vector3.DOWN * sag * 4 * u * (1 - u)
			_cables.multimesh.set_instance_transform(i * CABLE_BITS + k, MachineWorks.between(last, next, 0.018))
			last = next


static func _spark_material() -> StandardMaterial3D:
	var mat := StandardMaterial3D.new()
	mat.shading_mode = BaseMaterial3D.SHADING_MODE_UNSHADED
	mat.albedo_color = Color(0.7, 0.9, 1)
	return mat


## A few jagged arcs over a shock floor, in four versions to flick between.
static func _spark_mesh(which: int) -> ArrayMesh:
	if _spark_meshes.is_empty():
		var rng := RandomNumberGenerator.new()
		rng.seed = 7
		for version in 4:
			var tool := SurfaceTool.new()
			var box := BoxMesh.new()
			box.size = Vector3(0.012, 1, 0.012)
			for arc in 4:
				var at := Vector3(rng.randf_range(-0.45, 0.1), 0, rng.randf_range(-0.42, 0.42))
				for bit in 4:
					var next := at + Vector3(rng.randf_range(0.05, 0.12), 0, rng.randf_range(-0.1, 0.1))
					next.y = rng.randf_range(0.02, 0.12) if bit < 3 else 0.0
					var way := MachineWorks.between(at, next, 1)
					tool.append_from(box, 0, way)
					at = next
			_spark_meshes.append(tool.commit())
	return _spark_meshes[which]


# ---------- every frame ----------
## After the sim.
func refresh(delta: float) -> void:
	var sim := works.power
	if _parts.is_empty():
		return
	if _shown != sim.version:
		_shown = sim.version
		for id in _lamps:
			_lamps[id].material_override = works._lamp_on if sim.live(id) else works._lamp_off
		for id in _sparks:
			_sparks[id].visible = sim.live(id)
			works.drone(id, "shock", sim.live(id), _sparks[id])
	for id in _gauges:
		var full := maxf(0.01, sim.fullness(id))
		if absf(_gauges[id].scale.y - full) > 0.005:
			_gauges[id].scale.y = full
			_gauges[id].position.y = 0.07 + 0.18 * full
	_flicker += delta
	var next := _flicker > 0.07
	if next:
		_flicker = 0
	for id in _sparks:
		if not _sparks[id].visible:
			continue
		if next:
			_sparks[id].mesh = _spark_mesh(randi() % 4)
		works.traps.hurt_in(_zones[id], id, 0, delta)
	for id in _turrets:
		_aim(id, delta, works.feet.size() > works.safe and sim.live(id))


func _aim(id: int, delta: float, awake: bool) -> void:
	if not awake:
		return
	var gun := _turrets[id]
	var way := Vector3.ZERO  # to the nearest it sees
	var victim := -1
	for i in range(works.safe, works.feet.size()):
		var to := gun.sight(works.site, works.feet[i])
		if to != Vector3.ZERO and (victim < 0 or to.length() < way.length()):
			way = to
			victim = i
	var fired := gun.update(delta, way)
	var foot: Basis = _heads[id].get_parent().basis
	var hangs := foot.y.y < 0
	_heads[id].basis = foot.inverse() * Basis.from_euler(Vector3(-gun.pitch, gun.yaw, 0)) \
			* (MachineCatalog.HANGS if hangs else Basis.IDENTITY)
	if not fired:
		return
	works.say(id, "shot", gun.at)
	works.traps.hurt(id, works.bodies[victim], gun.shots, delta)
	var bolt := MeshInstance3D.new()
	bolt.mesh = BoxMesh.new()
	bolt.mesh.size = Vector3(0.04, 0.04, 0.5)
	bolt.material_override = _spark_material()
	add_child(bolt)
	bolt.transform = Transform3D(Basis.from_euler(Vector3(-gun.pitch, gun.yaw, 0)), gun.at + way.normalized() * 0.6)
	var fly := bolt.create_tween()
	fly.tween_property(bolt, "position", gun.at + way, way.length() / 40)
	fly.tween_callback(bolt.queue_free)


func set_cut(y: float) -> void:
	_cables.visible = y > 2.9  # they mostly run high
