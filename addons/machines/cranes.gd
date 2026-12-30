## Cranes and the crates they lift. One axle of a crane winds its rope, the other swings
## its boom; tongs at the end of the rope hold the crate. Crates rest, hang or fall, there
## is no physics. A crane at rest costs two comparisons a frame. No scene nodes.
class_name Cranes

const Kind := RotationParts.Kind
const BOOMS: Array[float] = [2.0, 3.0, 4.0, 5.0]
const TOP := 4.25  ## height of the boom above the crane's foot
const PER_TURN := 1.0  ## metres of rope a turn
const SWING := TAU / 12  ## radians a turn
const SHORTEST := 0.8  ## metres of rope and tongs when wound up
const LONGEST := 12.0
const SIZE := 1.0  ## of a crate
const RING := 0.05  ## the tongs close this far above a crate
const AIM := 0.45  ## how far off its middle they can still grab it
const REARM := 0.3  ## metres of rope to wind in before tongs without a link act again


class Crate:
	var id: int
	var home: Vector3  ## the middle of its underside, as placed
	var home_yaw: float
	var pos: Vector3
	var yaw: float
	var speed := -1.0  ## of its fall; -1 = it doesn't
	var held := false

	func box() -> AABB:
		return AABB(pos - Vector3(SIZE / 2, 0, SIZE / 2), Vector3.ONE * SIZE)

	func place() -> Transform3D:
		return Transform3D(Basis(Vector3.UP, yaw), pos)

	## Do these feet stand on it, when it is at this place?
	func carries(at: Transform3D, feet: Vector3) -> bool:
		var p := at.affine_inverse() * feet
		return absf(p.y - SIZE) < 0.15 and maxf(absf(p.x), absf(p.z)) < SIZE / 2 + 0.1


class Crane:
	var id: int
	var shape: RotationParts.Shape
	var rope: int  ## rotors
	var swing: int
	var foot: Vector3
	var boom: float
	var linked: bool
	var turn := 0.0
	var drop := SHORTEST
	var load: Crate
	var off := Vector2.ZERO  ## of the crate from under the tongs, as the boom turns
	var ready := true  ## tongs without a link may act
	var acted := 0.0  ## the drop when they last did
	var landed := false
	var why := ""  ## what it waits for

	func out(at := turn) -> Vector3:
		return shape.dir.rotated(Vector3.UP, at)

	## The end of the tongs.
	func tip(at := turn) -> Vector3:
		return foot + out(at) * boom + Vector3.UP * (TOP - drop)

	func load_pos(at := turn) -> Vector3:
		return tip(at) + Vector3(off.x, -SIZE - RING, off.y).rotated(Vector3.UP, at)


var cranes: Array[Crane] = []
var crates: Array[Crate] = []
## Goes up whenever a crate moved.
var version := 0
## Whoever stood on a crate that a crane just moved, by place in the list of bodies: where their feet go.
var riding: Dictionary[int, Vector3] = {}
var _turning: RotationSim
var _site: MachineSite


## site: null = level ground and nothing else.
func _init(turning: RotationSim, decor: Array = [], links: Array = [], site: MachineSite = null, previous: Cranes = null) -> void:
	_turning = turning
	_site = site if site != null else MachineSite.new()
	var before := {}
	if previous != null:
		for crate in previous.crates:
			before[crate.id] = crate
		for crane in previous.cranes:
			before[crane.id] = crane
	for d: Variant in decor:
		if PartShape.type_of(d) != "mech_crate":
			continue
		var crate := Crate.new()
		crate.id = PartShape.id_of(d)
		crate.home = PartShape.pos_of(d)
		crate.home_yaw = PartShape.yaw_of(d)
		crate.pos = crate.home
		crate.yaw = crate.home_yaw
		var was := before.get(crate.id) as Crate
		if was != null and was.home == crate.home and was.home_yaw == crate.home_yaw and was.pos != was.home:
			crate.pos = was.pos
			crate.yaw = was.yaw
			crate.speed = maxf(was.speed, 0)  # its floor may be gone
		crates.append(crate)
	for part in turning.ids.size():
		var s := turning.shapes[part]
		if s.kind != Kind.CRANE:
			continue
		var c := Crane.new()
		c.id = turning.ids[part]
		c.shape = s
		c.rope = turning.first[part]
		c.swing = c.rope + 1
		c.foot = s.centre - Vector3(0, s.size.y / 2, 0)
		for d: Variant in decor:
			if PartShape.id_of(d) == c.id:
				c.boom = boom_of(d)
		c.linked = links.any(func(l: MachineSite.LogicLink) -> bool: return l.to == c.id and l.port == "")
		var was := before.get(c.id) as Crane
		if was != null and was.foot == c.foot and was.shape.dir == s.dir and was.boom == c.boom:
			c.turn = was.turn
			c.drop = was.drop
			c.off = was.off
			c.ready = was.ready
			c.acted = was.acted
			if was.load != null:
				c.load = crate_of(was.load.id)
				if c.load != null and c.load.pos != was.load.pos:
					c.load = null
				if c.load != null:
					c.load.held = true
					c.load.speed = -1
		cranes.append(c)


static func boom_of(decor: Dictionary) -> float:
	var boom := JsonText.num(decor.get("boom"))
	return clampf(boom, BOOMS[0], BOOMS[-1]) if boom > 0 else 3.0


func crate_of(id: int) -> Crate:
	for crate in crates:
		if crate.id == id:
			return crate
	return null


func find(id: int) -> Crane:
	for c in cranes:
		if c.id == id:
			return c
	return null


## Everything back where it was built.
func reset() -> void:
	for c in cranes:
		c.turn = 0
		c.drop = SHORTEST
		c.load = null
		c.ready = true
		c.landed = false
	for crate in crates:
		_send_home(crate)


func _send_home(crate: Crate) -> void:
	crate.pos = crate.home
	crate.yaw = crate.home_yaw
	crate.speed = -1
	crate.held = false
	version += 1


# ---------- every frame ----------
## bodies: the feet of everyone about.
func update(dt: float, bodies: Array[Vector3] = [], logic: Object = null) -> void:
	riding.clear()
	for c in cranes:
		var wind := _turning.rpm[c.rope] * c.shape.dir[c.shape.axis] / 60 * PER_TURN * dt
		var swing := _turning.rpm[c.swing] * Vector3.UP.cross(c.shape.dir)[2 - c.shape.axis] / 60 * SWING * dt
		if wind != 0 or swing != 0:
			c.why = ""
			c.landed = false
			var before := c.load.place() if c.load != null else Transform3D.IDENTITY
			if wind > 0:
				_raise(c, wind, bodies)
			elif wind < 0:
				_lower(c, -wind, bodies)
			if swing != 0:
				_swing(c, swing, bodies)
			if c.load != null:
				c.off = c.off.move_toward(Vector2.ZERO, dt * 0.3) if not c.landed else c.off
				c.load.pos = c.load_pos()
				version += 1
				for i in bodies.size():
					if c.load.carries(before, bodies[i]):
						riding[i] = c.load.place() * (before.affine_inverse() * bodies[i])
			if c.drop < c.acted - REARM:
				c.ready = true
		_grip(c, bodies, logic)
	for crate in crates:
		if crate.speed >= 0:
			_fall(crate, dt)


func _raise(c: Crane, step: float, bodies: Array[Vector3]) -> void:
	step = minf(step, c.drop - SHORTEST)
	if c.load != null and _someone(AABB(c.load.box().position + Vector3(0, SIZE - 0.1, 0), Vector3(SIZE, 0.2, SIZE)), bodies):
		c.why = "someone on the crate"
	# From inside the crate: a game's ray would meet its lid, but never sees the body it starts in.
	elif c.load != null and step > 0 and _site.clear_way(c.load.box().get_center(), Vector3.UP, SIZE / 2 + step + 0.02) < SIZE / 2 + step:
		c.why = "something above the crate"
	else:
		c.drop -= step


func _lower(c: Crane, step: float, bodies: Array[Vector3]) -> void:
	step = minf(step, LONGEST - c.drop)
	var free := _fall_from(c.load.pos if c.load != null else c.tip() - Vector3(0, RING, 0), c.load, step)
	var under := c.load.box() if c.load != null else AABB(c.tip() - Vector3(0.1, 0, 0.1), Vector3(0.2, 0.1, 0.2))
	under.position.y -= step + 0.05
	if free > 0 and _someone(under, bodies):
		c.why = "someone below"
		return
	c.landed = free < step - 1e-6
	c.drop += free


func _swing(c: Crane, step: float, bodies: Array[Vector3]) -> void:
	var next := c.turn + step
	var side := Vector3.UP.cross(c.out()) * signf(step)
	var half := SIZE / 2 if c.load != null else 0.15
	var middle := c.load.box().get_center() if c.load != null else c.tip() + Vector3(0, 0.2, 0)
	var ahead := half + c.boom * absf(step) + 0.02
	if _site.clear_way(middle, side, ahead) < ahead - 0.02:
		c.why = "something beside the crate" if c.load != null else "something beside the tongs"
		return
	var top := c.foot + Vector3.UP * TOP
	if _site.clear_way(top, c.out(next), c.boom) < c.boom and _site.clear_way(top, c.out(), c.boom) >= c.boom:
		c.why = "something beside the boom"
		return
	if c.load != null:
		var box := AABB(c.load_pos(next) - Vector3(half, 0, half), Vector3.ONE * SIZE)
		if _someone(box, bodies):
			c.why = "someone in the way"
			return
		var there := Transform3D(Basis(Vector3.UP, c.load.yaw + step), c.load_pos(next)) * c.load.place().affine_inverse()
		for feet in bodies:
			if c.load.carries(c.load.place(), feet) and _bumps(there * feet) and not _bumps(feet):
				c.why = "something beside whoever is on the crate"
				return
		var now := c.load.box().grow(-0.02)
		for crate in crates:
			if crate != c.load and box.grow(-0.02).intersects(crate.box()) and not now.intersects(crate.box()):
				c.why = "another crate"
				return
		c.load.yaw = wrapf(c.load.yaw + step, -PI, PI)
	c.turn = wrapf(next, -PI, PI)


## Tongs with a link hold while its signal is on. Others grab the crate they come down
## on, and let it go where it lands.
func _grip(c: Crane, bodies: Array[Vector3], logic: Object) -> void:
	var on: bool = c.linked and logic != null and logic.signal_of(c.id)
	if c.load == null:
		if not (on if c.linked else c.ready):
			return
		var crate := _under_tongs(c)
		if crate != null:
			c.load = crate
			crate.held = true
			var to := (crate.pos - c.tip()).rotated(Vector3.UP, -c.turn)
			c.off = Vector2(to.x, to.z)
			_acted(c)
	elif not on if c.linked else c.ready and c.landed:
		var drop := _fall_from(c.load.pos, c.load, LONGEST)
		var below := c.load.box()
		below.position.y -= drop
		below.size.y = drop
		if drop > 0.05 and _someone(below, bodies):
			c.why = "someone below"
			return
		c.why = ""
		c.load.held = false
		c.load.speed = 0
		c.load = null
		_acted(c)


func _acted(c: Crane) -> void:
	c.ready = false
	c.acted = c.drop


func _under_tongs(c: Crane) -> Crate:
	var tip := c.tip()
	for crate in crates:
		var top := crate.pos + Vector3(0, SIZE + RING, 0)
		if crate.held or crate.speed >= 0 or absf(top.y - tip.y) > 0.06 or Vector2(top.x - tip.x, top.z - tip.z).length() > AIM:
			continue
		var on_top := crate.box().grow(-0.02)
		on_top.position.y += 0.1
		if not crates.any(func(other: Crate) -> bool: return other != crate and other.box().intersects(on_top)):
			return crate
	return null


func _fall(crate: Crate, dt: float) -> void:
	crate.speed += 9.8 * dt
	var step := crate.speed * dt
	var free := _fall_from(crate.pos, crate, step)
	crate.pos.y -= free
	version += 1
	if free < step - 1e-6:
		crate.speed = -1
	elif crate.pos.y < crate.home.y - 60:
		_send_home(crate)


## How far a crate can go down from here, up to reach. No crate: the tongs.
func _fall_from(at: Vector3, crate: Crate, reach: float) -> float:
	const LIFT := 0.02  # start a little inside it, not on what it stands on
	var free := reach
	var half := SIZE / 2 - 0.06 if crate != null else 0.0
	for corner: Vector2 in [Vector2.ZERO, Vector2(-half, -half), Vector2(half, -half), Vector2(-half, half), Vector2(half, half)]:
		free = minf(free, _site.fall(at + Vector3(corner.x, LIFT, corner.y), reach + LIFT) - LIFT)
		if crate == null:
			break
	half = SIZE - 0.04 if crate != null else SIZE / 2
	for other in crates:
		var top := other.pos.y + SIZE
		if other != crate and top <= at.y + LIFT and absf(other.pos.x - at.x) < half and absf(other.pos.z - at.z) < half:
			free = minf(free, at.y - top)
	return maxf(free, 0)


## Would a body here be inside something of the building?
func _bumps(feet: Vector3) -> bool:
	const R := Traps.BODY_RADIUS - 0.08
	return _site.touches_anything(AABB(feet + Vector3(-R, 0.25, -R), Vector3(2 * R, Traps.BODY_HEIGHT - 0.25, 2 * R)))


static func _someone(box: AABB, bodies: Array[Vector3]) -> bool:
	for feet in bodies:
		if feet.y < box.end.y - 0.02 and feet.y + Traps.BODY_HEIGHT > box.position.y \
				and absf(feet.x - box.get_center().x) < box.size.x / 2 + Traps.BODY_RADIUS \
				and absf(feet.z - box.get_center().z) < box.size.z / 2 + Traps.BODY_RADIUS:
			return true
	return false


## What the Use tool says about it.
func describe(id: int) -> String:
	var c := find(id)
	if c == null:
		return ""
	return "%s, %s m of rope out.%s" % ["Holds a crate" if c.load != null else "Tongs empty", String.num(c.drop, 1),
			" Waiting: %s." % c.why if c.why != "" else ""]
