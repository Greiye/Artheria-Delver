## Headless test of addons/verlet_ropes: the sim alone, ropes with loads in a real physics world, and the dog's tail.
## Run: godot --headless --fixed-fps 60 --path . res://tests/rope_test.tscn
extends Node3D

const DT := 1.0 / 60.0
const DOG := "res://demo/chapter1/company/dog.glb"

var _failures := 0
var _checks := 0


func _ready() -> void:
	_sim()
	_snap()
	_cost()
	await _load_falls()
	await _swings()
	await _too_heavy()
	await _pulled_apart()
	await _tail()
	print("%s: %d checks, %d failed" % ["PASS" if _failures == 0 else "FAIL", _checks, _failures])
	get_tree().quit(mini(_failures, 1))


func _check(what: String, good: bool, seen := "") -> void:
	_checks += 1
	if not good:
		_failures += 1
	print("%s %s %s" % ["ok  " if good else "FAIL", what, "(%s)" % seen if seen else ""])


func _frames(n: int) -> void:
	for i in n:
		await get_tree().physics_frame


func _finite(sim: RopeSim) -> bool:
	for p in sim.points:
		if not p.is_finite():
			return false
	return true


func _sim() -> void:
	var top := Vector3(0, 5, 0)
	var sim := RopeSim.new(top, top + Vector3.RIGHT * 3.0, 12, 3.0)
	sim.pin(0, top)
	var longest := 0.0
	var held := true
	for i in 600:
		sim.step(DT)
		held = held and sim.points[0] == top
		longest = maxf(longest, sim.piece_length(0, 12))
	_check("A pinned point stays put", held)
	_check("A rope let go sideways stays within 5% of its length", longest < 3.15, "%.3f of 3 m" % longest)
	_check("and hangs straight down in the end", sim.points[12].distance_to(Vector3(0, 2, 0)) < 0.1, str(sim.points[12]))
	for i in 1200:
		sim.step(DT)
	_check("It comes to rest and sleeps", sim.still())

	# An end thrown about, across the map too
	sim.pin(12, sim.points[12])
	var worst := 0.0
	for i in 600:
		var away := Vector3(sin(i * 0.06) * 1.5, -1.5 + 0.5 * cos(i * 0.14), cos(i * 0.08))  # up to 7 m/s
		sim.pin(12, top + away + (Vector3.RIGHT * 500.0 if i % 200 == 199 else Vector3.ZERO))
		sim.step(DT)
		if i % 200 > 60 and i % 200 != 199:
			worst = maxf(worst, sim.piece_length(0, 12))
	_check("Positions stay finite with an end thrown 500 m", _finite(sim))
	_check("and at 7 m/s it stays within 10% of its length", worst < 3.3, "%.3f of 3 m" % worst)
	sim.step(0.0)
	_check("A tick of no time changes nothing", _finite(sim))

	sim.free_point(12)
	_check("A cut takes", sim.cut(6) and not sim.joined(0, 12) and sim.joined(0, 6))
	_check("and can't be made twice, or outside the rope", not sim.cut(6) and not sim.cut(-1) and not sim.cut(12))
	sim.floor_y = 0.0
	for i in 300:
		sim.step(DT)
	_check("The cut stays cut", sim.whole[6] == 0)
	_check("The top piece hangs on, the lower one lies on the floor", sim.points[6].y > 3.0 and sim.points[7].y < 0.01 and sim.points[12].y < 0.01, "%.2f, %.2f" % [sim.points[6].y, sim.points[7].y])


func _snap() -> void:
	var sim := RopeSim.new(Vector3.ZERO, Vector3.RIGHT * 2.0, 8, 2.0)
	sim.snap_ratio = 1.4
	var broken := 0
	var first := -1.0
	for i in 240:
		sim.pin(0, Vector3.ZERO)
		sim.pin(8, Vector3.RIGHT * (2.0 + i * 0.01))
		if sim.step(DT) >= 0:
			broken += 1
			if first < 0.0:
				first = 2.0 + i * 0.01
	_check("Pulled slowly apart it snaps in one place, past its threshold", broken == 1 and first > 2.2 and first < 2.9, "%d at %.2f m" % [broken, first])


func _cost() -> void:
	var sim := RopeSim.new(Vector3.ZERO, Vector3.RIGHT * 3.0, 12, 3.0)
	sim.pin(0, Vector3.ZERO)
	var start := Time.get_ticks_usec()
	for i in 500:
		sim.wake()
		sim.step(DT)
	var awake := (Time.get_ticks_usec() - start) / 500.0
	while not sim.still():
		sim.step(DT)
	start = Time.get_ticks_usec()
	for i in 500:
		sim.step(DT)
	var asleep := (Time.get_ticks_usec() - start) / 500.0
	_check("A rope of 12 links costs under a millisecond, and next to nothing asleep", awake < 1000.0 and asleep < awake * 0.1, "%.0f us awake, %.2f us asleep" % [awake, asleep])


func _floor() -> void:
	var ground := StaticBody3D.new()
	var shape := CollisionShape3D.new()
	shape.shape = WorldBoundaryShape3D.new()
	ground.add_child(shape)
	add_child(ground)


func _crate(at: Vector3, mass := 20.0) -> RigidBody3D:
	var body := RigidBody3D.new()
	var shape := CollisionShape3D.new()
	shape.shape = BoxShape3D.new()
	shape.shape.size = Vector3.ONE * 0.6
	body.mass = mass
	body.add_child(shape)
	add_child(body)
	body.global_position = at
	return body


func _rope(at: Vector3, tied: RigidBody3D, long: float) -> Rope3D:
	var rope := Rope3D.new()
	rope.length = long
	rope.load = tied
	rope.load_point = Vector3.UP * 0.3
	rope.position = at
	add_child(rope)
	return rope


func _load_falls() -> void:
	_floor()
	var crate := _crate(Vector3(0, 3, 0))
	var rope := _rope(Vector3(0, 6.3, 0), crate, 3.0)
	var said := []
	rope.broke.connect(func(link: int) -> void: said.append(link))
	var start := Time.get_ticks_usec()
	for i in 200:
		rope._draw_links()
	print("     drawing 12 links: %.0f us" % ((Time.get_ticks_usec() - start) / 200.0))
	await _frames(180)
	_check("A crate hangs from its rope", absf(crate.position.y - 3.0) < 0.05 and rope.is_holding(), "y %.3f" % crate.position.y)
	_check("and the rope carries its weight", absf(rope.tension - 196.0) < 10.0, "%.0f N of 196" % rope.tension)
	_check("A blade that goes by leaves it", not rope.cut_along(Vector3(1, 4, -1), Vector3(1, 4, 1)))
	_check("One that goes through cuts it", rope.cut_along(Vector3(-1, 4, 0), Vector3(1, 4, 0)) and said.size() == 1 and not rope.is_holding(), str(said))
	await _frames(90)
	_check("The load falls after the cut", absf(crate.position.y - 0.3) < 0.05, "y %.3f" % crate.position.y)
	_check("The top piece still hangs, the other end is on the crate", rope.sim.points[2].y > 4.5 and rope.sim.points[12].distance_to(crate.to_global(rope.load_point)) < 0.05)
	await _frames(300)
	crate.queue_free()
	await _frames(5)
	_check("A load that is freed is let go of", is_instance_valid(rope) and rope.load == null and _finite(rope.sim))
	rope.queue_free()


func _swings() -> void:
	var crate := _crate(Vector3(20, 6, 3))
	var top := Vector3(20, 6.3, 0)
	var rope := _rope(top, crate, 3.0)
	var longest := 0.0
	var low := 9.0
	var across := 9.0
	for i in 240:
		await _frames(1)
		longest = maxf(longest, top.distance_to(crate.to_global(rope.load_point)))
		low = minf(low, crate.position.y)
		across = minf(across, crate.position.z)
	_check("A swinging load stays on its rope", longest < 3.1, "%.3f of 3 m" % longest)
	_check("and swings through to the other side", low < 3.4 and across < -1.5, "low %.2f, across %.2f" % [low, across])
	crate.queue_free()
	rope.queue_free()


func _too_heavy() -> void:
	var crate := _crate(Vector3(40, 3, 0), 100.0)
	var rope := _rope(Vector3(40, 6.3, 0), crate, 3.0)
	rope.strength = 1500.0
	await _frames(120)
	_check("A rope strong enough holds 100 kg", rope.is_holding())
	rope.strength = 500.0
	crate.apply_central_impulse(Vector3.RIGHT * 10.0)  # awake
	await _frames(90)
	_check("Too weak a rope snaps and drops it", not rope.is_holding() and crate.position.y < 0.5, "y %.2f" % crate.position.y)
	crate.queue_free()
	rope.queue_free()


func _pulled_apart() -> void:
	var post := Node3D.new()
	add_child(post)
	post.position = Vector3(62, 3, 0)
	var rope := Rope3D.new()
	rope.length = 3.0
	rope.far_end = post
	rope.chain = true
	rope.snap_ratio = 1.4
	rope.position = Vector3(60, 3, 0)
	add_child(rope)
	await _frames(240)
	_check("A chain between two posts sags", rope.sim.points[6].y < 2.3 and rope.is_holding(), "y %.2f" % rope.sim.points[6].y)
	for i in 180:
		post.position.x += 0.02
		await _frames(1)
	_check("and snaps when they are pulled apart", not rope.is_holding())
	rope.queue_free()
	post.queue_free()


func _tail() -> void:
	_check("A model without a tail is left alone", TailChain.grow(self, {"tail_1": Vector3.ONE}) == null)
	var dog: Node3D = load(DOG).instantiate()
	dog.scale = Vector3.ONE * 0.36
	add_child(dog)
	var anim: AnimationPlayer = dog.find_children("*", "AnimationPlayer", true, false)[0]
	anim.get_animation("idle").loop_mode = Animation.LOOP_LINEAR
	anim.play("idle")
	var tail := TailChain.grow(dog, {"tail_1": Vector3(6, 0.35, 0), "ear_1_l": Vector3(16, 0.4, 0), "no_such_bone": Vector3.ONE})
	var skeleton: Skeleton3D = tail.get_parent()
	_check("Tail and ear swing, a missing bone is passed over", tail.setting_count == 2)
	var tip := skeleton.find_bone("tail_tip")
	var root := skeleton.find_bone("tail_1")
	var seen: Array[Vector3] = []
	var spans: Array[float] = []
	# The pose is only the final one while the skeleton is being updated
	skeleton.skeleton_updated.connect(func() -> void:
		var end := skeleton.global_transform * skeleton.get_bone_global_pose(tip).origin
		seen.append(dog.global_transform.affine_inverse() * end)
		spans.append(end.distance_to(skeleton.global_transform * skeleton.get_bone_global_pose(root).origin)))
	await _frames(150)
	var wag := seen.slice(-90).map(func(p: Vector3) -> float: return p.x)
	_check("Standing still, the clip's wag still shows", wag.max() - wag.min() > 0.15, "%.3f" % (wag.max() - wag.min()))
	var rest: float = (wag.max() + wag.min()) * 0.5
	for i in 40:
		dog.rotate_y(4.0 * DT)
		await _frames(1)
	var lag: float = seen[-1].x - rest
	_check("Turning left, the tail trails to one side", lag > 0.2, "%.3f" % lag)
	for i in 40:
		dog.rotate_y(-4.0 * DT)
		await _frames(1)
	_check("and turning right to the other", seen[-1].x - rest < -0.2, "%.3f" % (seen[-1].x - rest))
	await _frames(120)
	dog.position += Vector3(80, 0, 0)
	await _frames(3)
	_check("Put across the map, it doesn't stream after the dog", absf(seen[-1].x - rest) < 0.25, "%.3f" % (seen[-1].x - rest))
	_check("The tail keeps its length", spans.max() < spans.min() * 1.15, "%.3f..%.3f" % [spans.min(), spans.max()])
	dog.queue_free()
