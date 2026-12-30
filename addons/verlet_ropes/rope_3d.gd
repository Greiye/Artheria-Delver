## A rope or chain hung from this node: loose, to another node, or holding up a RigidBody3D until it is cut or snaps.
class_name Rope3D
extends Node3D

signal broke(link: int)

@export_range(0.1, 50.0) var length := 3.0
@export_range(1, 64) var links := 12
@export_range(0.005, 0.5) var radius := 0.03
@export var chain := false  ## links of iron in place of cord
@export var far_end: Node3D  ## where the other end is tied; may move
@export var load: RigidBody3D  ## what hangs on the other end, in place of far_end
@export var load_point := Vector3.ZERO  ## where on the load it is tied, in the load's own space
@export var strength := 0.0  ## newtons that snap it; 0 is never
@export var snap_ratio := 0.0  ## how far a link stretches before it snaps, 1.5 is half again; 0 is never
@export var material: Material

var sim: RopeSim
var tension := 0.0  ## newtons on the load's end
var _drawn: MultiMeshInstance3D
var _buffer := PackedFloat32Array()


func _ready() -> void:
	var end := global_position + Vector3.DOWN * length
	if load:
		end = load.to_global(load_point)
	elif far_end:
		end = far_end.global_position
	sim = RopeSim.new(global_position, end, links, length)
	sim.gravity = ProjectSettings.get_setting("physics/3d/default_gravity") * Vector3.DOWN
	sim.snap_ratio = snap_ratio
	_drawn = MultiMeshInstance3D.new()
	_drawn.top_level = true  # the points are in world space
	_drawn.multimesh = MultiMesh.new()
	_drawn.multimesh.transform_format = MultiMesh.TRANSFORM_3D
	_drawn.multimesh.mesh = _link_mesh()
	_drawn.multimesh.instance_count = links
	_buffer.resize(links * 12)
	add_child(_drawn)
	_drawn.global_transform = Transform3D.IDENTITY
	_pin_ends()
	_draw_links()


## Does it still hold from one end to the other?
func is_holding() -> bool:
	return sim.joined(0, links)


## Cuts one link; the middle one when none is named. False if it was cut already.
func cut(link := -1) -> bool:
	if link < 0:
		link = links >> 1
	if not sim.cut(link):
		return false
	_parted(link)
	return true


## Cuts the link that a blade or shot crossed on its way, if it came within reach.
func cut_along(from: Vector3, to: Vector3, reach := 0.1) -> bool:
	var link := sim.link_near(from, to, reach + radius)
	return link >= 0 and cut(link)


func wake() -> void:
	sim.wake()


func _physics_process(delta: float) -> void:
	if load:
		if not is_instance_valid(load):
			load = null
			sim.free_point(links)
		elif is_holding():
			_hold(delta)
	_pin_ends()
	if sim.still():
		return
	var snapped := sim.step(delta)
	_draw_links()
	if snapped >= 0:
		_parted(snapped)


func _pin_ends() -> void:
	sim.pin(0, global_position)
	if load:
		sim.pin(links, load.to_global(load_point))
	elif is_instance_valid(far_end):
		sim.pin(links, far_end.global_position)


# Takes off the speed that would carry the load past the end of the rope. Along the rope only, so it still swings and turns
func _hold(dt: float) -> void:
	if load.sleeping or load.freeze:
		return
	tension *= 0.7  # spread over a few ticks, as a rope gives a little: one tick's correction is no pull
	var tied := load.to_global(load_point)
	var way := tied - global_position
	var far := way.length()
	if far < 0.0001:
		return
	way /= far
	var arm := tied - load.to_global(load.center_of_mass)
	var out := (load.linear_velocity + load.angular_velocity.cross(arm) + load.get_gravity() * load.gravity_scale * dt).dot(way)
	out += (far - length) / dt * (0.2 if far > length else 1.0)  # slack may be used up; too far comes back over a few ticks
	if out <= 0.0:
		return
	var turn := (load.get_inverse_inertia_tensor() * arm.cross(way)).cross(arm)
	var push := out / (1.0 / load.mass + turn.dot(way))
	tension += push / dt * 0.3
	if strength > 0.0 and tension > strength:
		cut(0)
		return
	load.apply_impulse(way * -push, load.global_basis * load_point)


func _parted(link: int) -> void:
	if load:
		load.sleeping = false
		tension = 0.0
	_find_floor()
	_draw_links()
	broke.emit(link)


func _find_floor() -> void:
	var from := sim.points[links]
	var ray := PhysicsRayQueryParameters3D.create(from, from + Vector3.DOWN * 50.0)
	if load:
		ray.exclude = [load.get_rid()]
	var hit := get_world_3d().direct_space_state.intersect_ray(ray)
	if hit:
		sim.floor_y = hit.position.y + radius


func _link_mesh() -> Mesh:
	var made: PrimitiveMesh
	if chain:
		var ring := TorusMesh.new()
		ring.inner_radius = 0.28
		ring.outer_radius = 0.6
		ring.rings = 8
		ring.ring_segments = 5
		made = ring
	else:
		var cord := CylinderMesh.new()
		cord.top_radius = 1.0
		cord.bottom_radius = 1.0
		cord.height = 1.08  # overlaps at the bends
		cord.radial_segments = 6
		cord.rings = 0
		made = cord
	if material:
		made.material = material
	else:
		var plain := StandardMaterial3D.new()
		plain.albedo_color = Color(0.32, 0.33, 0.36) if chain else Color(0.55, 0.42, 0.26)
		plain.metallic = 0.7 if chain else 0.0
		plain.roughness = 0.5 if chain else 0.95
		made.material = plain
	return made


# One transform a link, sent at once. A link that is gone has no size
func _draw_links() -> void:
	for i in links:
		var at := i * 12
		var a := sim.points[i]
		var way := sim.points[i + 1] - a
		var x := Vector3.ZERO
		var y := Vector3.ZERO
		var z := Vector3.ZERO
		if sim.whole[i] == 1 and way.length_squared() > 0.0000001:
			x = way.cross(Vector3.RIGHT if absf(way.x) < absf(way.y) + absf(way.z) else Vector3.UP).normalized()
			z = x.cross(way).normalized()
			if chain:  # each ring stands across the one before
				var tall := way
				y = z * radius * 2.0 if i % 2 == 0 else x * radius * 2.0
				x = x * radius * 2.0 if i % 2 == 0 else z * radius * 2.0
				z = tall
			else:
				x *= radius
				z *= radius
				y = way
		var mid := a + way * 0.5
		_buffer[at] = x.x
		_buffer[at + 1] = y.x
		_buffer[at + 2] = z.x
		_buffer[at + 3] = mid.x
		_buffer[at + 4] = x.y
		_buffer[at + 5] = y.y
		_buffer[at + 6] = z.y
		_buffer[at + 7] = mid.y
		_buffer[at + 8] = x.z
		_buffer[at + 9] = y.z
		_buffer[at + 10] = z.z
		_buffer[at + 11] = mid.z
	_drawn.multimesh.buffer = _buffer
