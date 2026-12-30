## Draws wires: a strip from tile to tile and to every part they touch, bright while
## there is power or a signal, else copper or their paint. One draw call.
class_name WireView
extends MultiMeshInstance3D

const COPPER := Color(0.50, 0.30, 0.17, 0.0)
const LIVE := Color(0.25, 0.95, 0.9, 1.6)  # alpha: how much it glows
const WIDE := 0.07
const HIGH := 0.03

var _wires: Wires
var _tile_of := PackedInt32Array()  # by instance
var _at: Array[Transform3D] = []
var _idle: Dictionary[int, Color] = {}  # by tile: its paint
var _bits := 0
var _seen := Vector2i(-1, -1)
var _cut := INF


func _init() -> void:
	multimesh = MultiMesh.new()
	multimesh.transform_format = MultiMesh.TRANSFORM_3D
	multimesh.use_colors = true
	multimesh.mesh = BoxMesh.new()
	var shader := Shader.new()
	shader.code = "shader_type spatial;\nvoid fragment() { ALBEDO = COLOR.rgb; ROUGHNESS = 0.6; EMISSION = COLOR.rgb * COLOR.a; }"
	var look := ShaderMaterial.new()
	look.shader = shader
	material_override = look
	cast_shadow = GeometryInstance3D.SHADOW_CASTING_SETTING_OFF


func rebuild(wires: Wires, site: MachineSite) -> void:
	_wires = wires
	_tile_of.clear()
	_at.clear()
	_idle.clear()
	_seen = Vector2i(-1, -1)
	var normals: Dictionary[int, Vector3] = {}
	for d: Variant in site.decor:
		var id := PartShape.id_of(d)
		if wires.run_of.has(id):
			normals[id] = Wires.normal_of(d)
			var paint := Surfaces.paint_of(d)
			if paint.a > 0:
				_idle[id] = Color(paint.srgb_to_linear(), 0)
			_add(id, wires.boxes[id].get_center(), wires.boxes[id].get_center(), normals[id], WIDE * 1.7)
	for pair in wires.joints:
		var a := wires.boxes[pair.x].get_center()
		var up := normals[pair.x]
		if not normals.has(pair.y):  # a part: to the edge of it that is nearest
			var box := wires.boxes[pair.y]
			_add(pair.x, a, _flat(a.clamp(box.position, box.end), a, up), up)
			continue
		var b := wires.boxes[pair.y].get_center()
		var over := normals[pair.y]
		if absf(up.dot(over)) > 0.9:
			_add(pair.x, a, b, up)
		else:  # round a corner: each keeps to its own face up to the edge
			_add(pair.x, a, _flat(b, a, up), up)
			_add(pair.y, b, _flat(a, b, over), over)
	_place()


## p moved into the plane through a.
static func _flat(p: Vector3, a: Vector3, normal: Vector3) -> Vector3:
	return p - normal * normal.dot(p - a)


func _add(tile: int, a: Vector3, b: Vector3, up: Vector3, wide := WIDE) -> void:
	var way := b - a
	var along := way.normalized() if way.length() > 1e-3 else up.cross(Vector3.RIGHT if absf(up.x) < 0.9 else Vector3.UP).normalized()
	var over := (up - along * up.dot(along)).normalized()  # on a slope it tilts along
	_tile_of.append(tile)
	_at.append(Transform3D(Basis(over.cross(along) * wide, over * HIGH, along * (way.length() + wide)), (a + b) / 2))


func set_cut(y: float) -> void:
	if y != _cut:
		_cut = y
		_place()


func _place() -> void:
	multimesh.instance_count = _at.size()
	for i in _at.size():
		multimesh.set_instance_transform(i, _at[i] if _at[i].origin.y < _cut else Transform3D(Basis.from_scale(Vector3.ONE * 1e-4), _at[i].origin))
	_seen = Vector2i(-1, -1)


## After the sims. Only does something when a signal or the power changed.
func refresh(power: ElectricSim, sim: LogicSim) -> void:
	if _at.is_empty() or _seen == Vector2i(power.version, sim.version):
		return
	_seen = Vector2i(power.version, sim.version)
	var on := {}
	for run in _wires.runs:
		var lit := _wires.signal_on(run.tiles[0], sim) or power.live(run.tiles[0])
		for tile in run.tiles:
			on[tile] = lit
	for i in _tile_of.size():
		multimesh.set_instance_color(i, LIVE if on[_tile_of[i]] else _idle.get(_tile_of[i], COPPER))


func is_lit(tile: int, power: ElectricSim, sim: LogicSim) -> bool:
	return _wires.signal_on(tile, sim) or power.live(tile)
