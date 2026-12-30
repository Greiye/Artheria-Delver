## A film of what addons/verlet_ropes adds: the dog's tail through sharp turns, then loads on a rope and a chain that are cut.
## Without the addon the same stage plays with nothing swinging and the loads just dropped. Needs a window (xvfb-run and Vulkan).
##   godot --path . --fixed-fps 30 --write-movie /tmp/ropes.avi --resolution 960x540 res://tests/rope_shots.tscn
extends Node3D

const DOG := "res://demo/chapter1/company/dog.glb"
const TAIL := "res://addons/verlet_ropes/tail_chain.gd"
const ROPE := "res://addons/verlet_ropes/rope_3d.gd"
const LOOP := 10.0  ## seconds the dog is filmed
const CUTS := {13.0: 0, 14.5: 1}

var _dog: Node3D
var _anim: AnimationPlayer
var _camera: Camera3D
var _time := 0.0
var _ropes: Array = [null, null]
var _loads: Array[RigidBody3D] = []


func _ready() -> void:
	var sky := WorldEnvironment.new()
	sky.environment = Environment.new()
	sky.environment.background_mode = Environment.BG_COLOR
	sky.environment.background_color = Color(0.62, 0.7, 0.78)
	sky.environment.ambient_light_source = Environment.AMBIENT_SOURCE_COLOR
	sky.environment.ambient_light_color = Color(0.75, 0.8, 0.9)
	sky.environment.ambient_light_energy = 0.6
	add_child(sky)
	var sun := DirectionalLight3D.new()
	sun.rotation_degrees = Vector3(-50, 40, 0)
	sun.shadow_enabled = true
	add_child(sun)
	_box(Vector3(0, -0.1, 0), Vector3(80, 0.2, 80), Color(0.42, 0.47, 0.4))
	for x in 21:
		_box(Vector3(x - 10.0, 0.002, 0), Vector3(0.03, 0.01, 80), Color(0.36, 0.41, 0.35))
		_box(Vector3(0, 0.002, x - 10.0), Vector3(80, 0.01, 0.03), Color(0.36, 0.41, 0.35))
	_dog = Node3D.new()
	add_child(_dog)
	var model: Node3D = load(DOG).instantiate()
	model.rotation_degrees.y = 180.0
	model.scale = Vector3.ONE * 0.36
	_dog.add_child(model)
	if ResourceLoader.exists(TAIL):
		load(TAIL).call("grow", model, {"tail_1": Vector3(6, 0.35, 0), "ear_1_l": Vector3(16, 0.4, 0), "ear_1_r": Vector3(16, 0.4, 0)})
	_anim = model.find_children("*", "AnimationPlayer", true, false)[0]
	for clip in ["idle", "trot", "run"]:
		_anim.get_animation(clip).loop_mode = Animation.LOOP_LINEAR
	# The gallows: a beam with a crate on a rope and a weight on a chain
	_box(Vector3(20, 4.1, 0), Vector3(5, 0.2, 0.3), Color(0.4, 0.28, 0.17))
	_box(Vector3(17.6, 2, 0), Vector3(0.25, 4, 0.25), Color(0.4, 0.28, 0.17))
	_box(Vector3(22.4, 2, 0), Vector3(0.25, 4, 0.25), Color(0.4, 0.28, 0.17))
	_camera = Camera3D.new()
	_camera.fov = 45.0
	add_child(_camera)
	_camera.make_current()


func _box(at: Vector3, size: Vector3, color: Color, body: PhysicsBody3D = null) -> PhysicsBody3D:
	if body == null:
		body = StaticBody3D.new()
	var shape := CollisionShape3D.new()
	shape.shape = BoxShape3D.new()
	shape.shape.size = size
	var look := MeshInstance3D.new()
	look.mesh = BoxMesh.new()
	look.mesh.size = size
	look.mesh.material = StandardMaterial3D.new()
	look.mesh.material.albedo_color = color
	body.add_child(shape)
	body.add_child(look)
	add_child(body)
	body.position = at
	return body


func _hang() -> void:
	for i in 2:
		var x := 19.0 + i * 2.0
		var body: RigidBody3D = _box(Vector3(x, 1.6, 0), Vector3.ONE * (0.7 if i == 0 else 0.5), Color(0.6, 0.42, 0.22) if i == 0 else Color(0.3, 0.3, 0.33), RigidBody3D.new())
		body.mass = 20.0
		_loads.append(body)
		if ResourceLoader.exists(ROPE):
			var rope: Node3D = load(ROPE).new()
			var top := 0.35 if i == 0 else 0.25
			rope.set("load", body)
			rope.set("load_point", Vector3.UP * top)
			rope.set("length", 4.0 - 1.6 - top)
			rope.set("chain", i == 1)
			rope.set("radius", 0.03 if i == 0 else 0.045)
			rope.set("links", 14 if i == 0 else 22)
			rope.position = Vector3(x, 4.0, 0)
			add_child(rope)
			_ropes[i] = rope
			body.linear_velocity = Vector3(0.0, 0.0, 2.2)


func _physics_process(delta: float) -> void:
	var was := _time
	_time += delta
	if _time < LOOP:
		# Stand, trot a figure of eight, then run one
		var pace := 0.0 if _time < 2.0 else 2.6 if _time < 6.0 else 5.0
		var clip := "idle" if pace == 0.0 else "trot" if pace < 4.0 else "run"
		if _anim.current_animation != clip:
			_anim.play(clip, 0.2)
		if pace > 0.0:
			_dog.rotation.y += (3.4 if fmod(_time, 2.0) < 1.0 else -3.4) * delta
			_dog.position -= _dog.basis.z * pace * delta
		var eye := _dog.position + Vector3(0.0, 1.5, 2.3) if _time < 2.0 else _dog.position + _dog.basis * Vector3(0.7, 1.3, 2.0)
		_camera.position = eye if was == 0.0 else _camera.position.lerp(eye, 1.0 - exp(-4.0 * delta))
		_camera.look_at(_dog.position + Vector3.UP * 0.35)
		return
	if was < LOOP:
		_hang()
		_camera.look_at_from_position(Vector3(17.5, 2.4, 7.0), Vector3(20, 2.0, 0))
	for at: float in CUTS:
		if was < at and _time >= at and _ropes[CUTS[at]]:
			_ropes[CUTS[at]].call("cut", 5)
	if _time > 17.0:
		get_tree().quit()
