## Traps driven by a shaft: where their moving heads are and whether they hurt right
## now. Reads speeds from a RotationSim; a trap whose shaft stands still costs one
## comparison a frame. No scene nodes.
class_name MechTraps

const Kind := RotationParts.Kind
const SWING := 1.2  ## radians a blade swings to each side, given the room
const SAW_RPM := 4.0  ## slower than this a saw is harmless
const RAM_PER_TURN := 0.5  ## metres
const HAUL_PER_TURN := 2.0  ## metres a boulder is pulled back
const ROLL_SPEED := 5.0  ## metres a second
const BOULDER_RADIUS := 0.65
const BLADE := Vector3(0.9, 0.45, 0.1)  ## across the swing, up, along the axle
const PRESS := 1.4  ## width of a crusher's head
const SLAB := 2.4  ## width and height of a closing wall


class Trap:
	var id: int
	var type: String
	var shape: RotationParts.Shape
	var rotor: int
	var reach: float  ## metres the head can go; a blade's arm
	var swing := SWING
	var blocked: bool  ## something solid is at the end of the reach
	## Blade: angle. Crusher: 0 up to 1 down. Wall and boulder: metres out.
	var pos := 0.0
	var armed := false
	var rolling := false
	var strikes := 0
	var danger := PartShape.NONE  ## where it hurts at this moment


var traps: Array[Trap] = []
var _turning: RotationSim


static func is_trap(kind: int) -> bool:
	return kind in [Kind.SAW, Kind.BLADE, Kind.CRUSHER, Kind.RAM, Kind.BOULDER]


## world: what stops the heads; null = nothing does.
func _init(turning: RotationSim, world: MachineSite = null, previous: MechTraps = null) -> void:
	_turning = turning
	var before := {}
	if previous != null:
		for t in previous.traps:
			before[t.id] = t
	for part in turning.ids.size():
		var s := turning.shapes[part]
		if not is_trap(s.kind):
			continue
		var t := Trap.new()
		t.id = turning.ids[part]
		t.type = s.type
		t.shape = s
		t.rotor = turning.first[part]
		var most: float = Traps.MECHANICAL[s.type].get("reach", 0.0)
		t.reach = most if world == null else world.reaches[t.id] if world.reaches.has(t.id) else _reach(world, s, most)
		if s.kind == Kind.BLADE and world != null:
			t.swing = world.swings[t.id] if world.swings.has(t.id) else _room(world, s, t.reach)
		t.blocked = t.reach < most - 0.01
		var was: Trap = before.get(t.id)
		if was != null and was.type == t.type:
			t.pos = was.pos if s.kind in [Kind.BLADE, Kind.CRUSHER] else minf(was.pos, t.reach)
			t.armed = was.armed
			t.rolling = was.rolling
			t.strikes = was.strikes
		traps.append(t)
	_meet(traps.filter(func(t: Trap) -> bool: return t.shape.kind == Kind.RAM))


static func _reach(world: MachineSite, s: RotationParts.Shape, most: float) -> float:
	match s.kind:
		Kind.BLADE:
			return clampf(_down(world, s.centre + Vector3.DOWN * 0.3, most + 1) - 0.25, 1, most)
		Kind.CRUSHER:
			return _down(world, s.centre + Vector3.DOWN * 0.55, most) + 0.05
		Kind.RAM, Kind.BOULDER:
			var side := Vector3(s.dir.z, 0, s.dir.x)
			var spread := 1.0 if s.kind == Kind.RAM else 0.5
			var ahead := 0.3 if s.kind == Kind.RAM else BOULDER_RADIUS + 0.12
			var least := most
			for k: float in [-spread, 0, spread]:
				least = minf(least, world.clear_way(s.centre + s.dir * ahead + side * k, s.dir, most))
			return least
	return 0.0


## How far a blade can swing before its head meets a wall.
static func _room(world: MachineSite, s: RotationParts.Shape, arm: float) -> float:
	var least := INF
	for side: Vector3 in [across(s), -across(s)]:
		least = minf(least, world.clear_way(s.centre + Vector3.DOWN * arm * 0.6, side, arm))
	return clampf(asin(clampf((least - 0.45) / arm, 0, 1)), 0.2, SWING) if least < arm - 0.01 else SWING


## The way down to a floor or the ground.
static func _down(world: MachineSite, from: Vector3, most: float) -> float:
	return minf(world.clear_way(from, Vector3.DOWN, most), maxf(0, from.y - world.ground_at(from.x, from.z)))


## Two walls that face each other meet in the middle.
static func _meet(rams: Array) -> void:
	for a: Trap in rams:
		for b: Trap in rams:
			var way := b.shape.centre - a.shape.centre
			var ahead := way.dot(a.shape.dir)
			if a.shape.dir.dot(b.shape.dir) < -0.9 and ahead > 0 and (way - a.shape.dir * ahead).length() < 1.5 \
					and ahead / 2 - 0.25 < a.reach:
				a.reach = maxf(0, ahead / 2 - 0.25)
				a.blocked = true


func update(dt: float) -> void:
	for t in traps:
		var rpm := _turning.rpm[t.rotor]
		if rpm == 0 and not t.armed and not t.rolling:
			t.danger = PartShape.NONE
			continue
		match t.shape.kind:
			Kind.SAW: t.danger = Traps.mech_zone(t.shape, 0) if absf(rpm) >= SAW_RPM else PartShape.NONE
			Kind.BLADE: _swing(t)
			Kind.CRUSHER: _press(t)
			Kind.RAM: _push(t, rpm, dt)
			Kind.BOULDER: _roll(t, rpm, dt)


func _swing(t: Trap) -> void:
	var angle := _turning.angle(t.rotor)
	var now := t.swing * sin(angle)
	if signf(now) != signf(t.pos):
		t.strikes += 1  # one a pass
	t.pos = now
	var at := head_of(t)
	var side := across(t.shape)
	var half := (side * BLADE.x + Vector3.UP * BLADE.y + RotationParts.axis_vector(t.shape.axis) * BLADE.z) / 2
	t.danger = AABB(at - half, half * 2) if absf(cos(angle)) > 0.3 else PartShape.NONE  # not at the turn


## Down fast, a moment on the floor, up slowly.
static func press_at(angle: float) -> float:
	var u := fposmod(angle, TAU) / TAU
	return u / 0.1 if u < 0.1 else 1.0 if u < 0.25 else 1 - (u - 0.25) / 0.75


func _press(t: Trap) -> void:
	var way := signf(_turning.rpm[t.rotor])
	if way == 0:
		t.danger = PartShape.NONE
		return
	var now := press_at(_turning.angle(t.rotor) * way)  # the same whichever way it is driven
	var falling := now > t.pos
	if falling and t.danger == PartShape.NONE:
		t.strikes += 1
	t.pos = now
	var at := head_of(t)
	t.danger = AABB(at - Vector3(PRESS / 2, 0, PRESS / 2), Vector3(PRESS, 0.3, PRESS)) if falling else PartShape.NONE


## Out while its shaft turns clockwise seen from behind, back when it is reversed.
func _push(t: Trap, rpm: float, dt: float) -> void:
	var step := rpm * t.shape.dir[t.shape.axis] / 60 * RAM_PER_TURN * dt
	t.pos = clampf(t.pos + step, 0, t.reach)
	t.danger = PartShape.NONE
	if step > 0 and t.blocked and t.reach - t.pos < 2 * Traps.BODY_RADIUS + 0.1:
		var face := head_of(t)
		var half := (across(t.shape) + Vector3.UP) * SLAB / 2
		t.danger = AABB(face - half, half * 2).expand(face + t.shape.dir * maxf(0.1, t.reach - t.pos))


## Hauled back and held while its shaft turns; let go when the shaft stops.
func _roll(t: Trap, rpm: float, dt: float) -> void:
	t.danger = PartShape.NONE
	if rpm != 0:
		t.rolling = false
		t.pos = maxf(0, t.pos - absf(rpm) / 60 * HAUL_PER_TURN * dt)
		t.armed = t.pos == 0
		return
	if t.armed:
		t.armed = false
		t.rolling = true
		t.strikes += 1
	t.pos = minf(t.reach, t.pos + ROLL_SPEED * dt)
	t.danger = AABB(head_of(t) - Vector3.ONE * BOULDER_RADIUS, Vector3.ONE * BOULDER_RADIUS * 2)
	if t.pos == t.reach:
		t.rolling = false


## Horizontal, at right angles to the axle.
static func across(s: RotationParts.Shape) -> Vector3:
	return RotationParts.axis_vector(2 - s.axis)


## Middle of a blade, underside of a crusher's head, front of a closing wall, middle
## of a boulder.
static func head_of(t: Trap) -> Vector3:
	var s := t.shape
	match s.kind:
		Kind.BLADE: return s.centre + (across(s) * sin(t.pos) + Vector3.DOWN * cos(t.pos)) * t.reach
		Kind.CRUSHER: return s.centre + Vector3.DOWN * (0.5 + t.pos * t.reach)
		Kind.RAM: return s.centre + s.dir * (0.25 + t.pos)
		Kind.BOULDER: return s.centre + s.dir * t.pos + Vector3.DOWN * 0.1
	return s.centre


## All a trap can ever reach, for showing and exporting.
static func swept(t: Trap) -> AABB:
	return Traps.mech_zone(t.shape, t.reach, t.swing)
