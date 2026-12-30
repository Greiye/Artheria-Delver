## Structures a shaft moves: a winch that raises portcullises, a drawbridge, a lift, and
## the bearing and piston that carry whatever blocks were attached to them.
## Turning one way moves them out, the other way back; a standing shaft holds them where
## they are and costs one comparison a frame. No scene nodes.
class_name Movers

const Kind := RotationParts.Kind
const GATE_LIFT := 2.6  ## metres a portcullis rises
const MAX_ROPE := 10.0
const DECK := Vector3(2.5, 0.1, 4.0)  ## width, thickness, length of a drawbridge
const PLATFORM := Vector3(2.5, 0.06, 2.0)  ## low enough to step on
const RISES: Array[float] = [2.0, 3.0, 4.0, 5.0, 6.0, 7.0, 8.0, 10.0]
const STROKES: Array[float] = [0.5, 1.0, 1.5, 2.0, 3.0, 4.0, 6.0, 8.0, 10.0]  ## metres, piston
const ARCS: Array[float] = [90.0, -90.0, 180.0, -180.0, 360.0]  ## degrees, bearing; below 0 to the other side, 360 goes on and on
const PER_TURN := {Kind.WINCH: 1.0, Kind.BRIDGE: 1 / 3.0, Kind.LIFT: 1.5, Kind.BEARING: 0.25, Kind.PISTON: 1.0}
const UPRIGHT := 1.54  ## radians


class Mover:
	var id: int
	var shape: RotationParts.Shape
	var rotor: int
	var way: float  ## 1, or -1 when set to go the other way
	## Winch: metres of rope wound up. Bridge: 0 down to 1 up. Lift: metres up.
	## Bearing: turns. Piston: metres out.
	var pos := 0.0
	var reach := 1.0
	var gates: Array[int] = []
	var under: Array[AABB] = []  ## where nobody may stand when a gate comes down
	var held := false  ## someone is in the way
	var side := 1.0  ## a bearing: which way it turns from rest, right-handed about its face
	var load: MovingLoad  ## what a bearing or piston carries, or null
	var moving := false  ## a load is under way


var movers: Array[Mover] = []
## Whoever stood on a load that just moved, by place in the list of bodies: where their feet go.
var riding: Dictionary[int, Vector3] = {}
## Goes up each time a load comes to rest somewhere else: ways through may have changed.
var rests := 0
var _turning: RotationSim
var _site: MachineSite


static func is_mover(kind: int) -> bool:
	return kind in [Kind.WINCH, Kind.BRIDGE, Kind.LIFT, Kind.BEARING, Kind.PISTON]


static func is_carrier(kind: int) -> bool:
	return kind == Kind.BEARING or kind == Kind.PISTON


## world: null = nothing overhead.
func _init(turning: RotationSim, decor: Array = [], links: Array = [], world: MachineSite = null, previous: Movers = null) -> void:
	_turning = turning
	_site = world
	var by_id := {}
	for d: Variant in decor:
		by_id[PartShape.id_of(d)] = d
	var before := {}
	if previous != null:
		rests = previous.rests
		for m in previous.movers:
			before[m.id] = m
	for part in turning.ids.size():
		var s := turning.shapes[part]
		if not is_mover(s.kind):
			continue
		var m := Mover.new()
		m.id = turning.ids[part]
		m.shape = s
		m.rotor = turning.first[part]
		m.way = -1.0 if LogicSim._flag(by_id[m.id], "inv") else 1.0
		match s.kind:
			Kind.WINCH: m.reach = GATE_LIFT
			Kind.BEARING:
				var arc := arc_of(by_id[m.id])
				m.reach = absf(arc) / 360
				m.side = signf(arc)
			Kind.PISTON: m.reach = stroke_of(by_id[m.id])
			Kind.LIFT: m.reach = world.reaches[m.id] if world != null and world.reaches.has(m.id) \
					else _headroom(world, s, rise_of(by_id[m.id]))
		for l: MachineSite.LogicLink in links:
			if l.port == "rope" and l.from == m.id and by_id.has(l.to):
				var box := PartShape.saved_bounds(by_id[l.to])
				m.gates.append(l.to)
				m.under.append(AABB(box.position - Vector3(0.3, 0.2, 0.3), box.size + Vector3(0.6, 0.2, 0.6)))
		var was: Mover = before.get(m.id)
		if is_carrier(s.kind) and world != null:
			m.load = world.load_of(m.id)
		if was != null and was.shape.kind == s.kind and was.load == m.load:
			m.pos = minf(was.pos, m.reach)
		movers.append(m)


## Metres a lift is set to rise.
static func rise_of(decor: Dictionary) -> float:
	var rise := JsonText.num(decor.get("rise"))
	return clampf(rise, RISES[0], RISES[-1]) if rise > 0 else 3.0


static func stroke_of(decor: Dictionary) -> float:
	var stroke := JsonText.num(decor.get("rise"))
	return clampf(stroke, STROKES[0], STROKES[-1]) if stroke > 0 else 2.0


static func arc_of(decor: Dictionary) -> float:
	var arc := JsonText.num(decor.get("arc"))
	return arc if arc in ARCS else ARCS[0]


## Takes what a bearing or piston carries from where it was attached to where it is.
static func pose(m: Mover, pos := m.pos) -> Transform3D:
	if m.shape.kind == Kind.PISTON:
		return Transform3D(Basis.IDENTITY, m.shape.dir * pos)
	var hub := m.shape.centre
	var turn := Basis(m.shape.dir, pos * m.side * TAU)
	return Transform3D(turn, hub - turn * hub)


## A lift stops where someone standing on it would touch what is above.
static func _headroom(world: MachineSite, s: RotationParts.Shape, most: float) -> float:
	if world == null:
		return most
	const STEP := 0.25
	var room := platform_box(s, 0).grow(-0.05)
	room.position.y += 0.2
	room.size.y = 1.7
	var free := 0.0
	while free < most:
		room.position.y += STEP
		if world.touches_anything(room):
			break
		free += STEP
	return minf(free, most)


## Which way a drawbridge or lift lies from its axle.
static func out(s: RotationParts.Shape) -> Vector3:
	return s.dir.cross(Vector3.UP).round()


## The edge a drawbridge turns about: at its top, on the side it is hinged to.
static func hinge(s: RotationParts.Shape) -> Vector3:
	return s.centre - out(s) * 0.25 + Vector3.UP * 0.25


static func angle_of(m: Mover) -> float:
	return m.pos * UPRIGHT


static func platform_box(s: RotationParts.Shape, up: float) -> AABB:
	var at := s.centre + out(s) * (0.25 + PLATFORM.z / 2) + Vector3.UP * (up - 0.25 + PLATFORM.y / 2)
	var half := (s.dir.abs() * PLATFORM.x + out(s).abs() * PLATFORM.z + Vector3.UP * PLATFORM.y) / 2
	return AABB(at - half, half * 2)


## The box a drawbridge or lift fills at rest, to show before it is placed. NONE for
## any other part.
static func rest_box(s: RotationParts.Shape) -> AABB:
	if s.kind == Kind.LIFT:
		return platform_box(s, 0)
	if s.kind != Kind.BRIDGE:
		return PartShape.NONE
	var at := hinge(s) + out(s) * DECK.z / 2 + Vector3.DOWN * DECK.y / 2
	var half := (s.dir.abs() * DECK.x + out(s).abs() * DECK.z + Vector3.UP * DECK.y) / 2
	return AABB(at - half, half * 2)


## Does someone with their feet here stand on this lift?
static func carries(m: Mover, feet: Vector3) -> bool:
	if m.shape.kind != Kind.LIFT:
		return false
	var box := platform_box(m.shape, m.pos)
	return absf(feet.y - box.end.y) < 0.15 and _over(box, feet, 0)


static func _over(box: AABB, feet: Vector3, margin: float) -> bool:
	return feet.x > box.position.x - margin and feet.x < box.end.x + margin \
			and feet.z > box.position.z - margin and feet.z < box.end.z + margin


## bodies: the feet of everyone about. logic: gets how far each gate on a rope is up.
func update(dt: float, bodies: Array[Vector3] = [], logic: LogicSim = null) -> void:
	riding.clear()
	for m in movers:
		var rpm := _turning.rpm[m.rotor]
		m.held = false
		if is_carrier(m.shape.kind):
			_carry(m, rpm, dt, bodies)
			continue
		if rpm != 0:
			var step: float = rpm * m.shape.dir[m.shape.axis] * m.way / 60 * PER_TURN[m.shape.kind] * dt
			var next := clampf(m.pos + step, 0, m.reach)
			if next != m.pos:
				for feet in bodies:
					m.held = m.held or _in_way(m, next, feet)
				if not m.held:
					m.pos = next
	if logic == null:
		return
	var up := {}
	for m in movers:
		for gate in m.gates:  # the winch that pulls most holds it
			up[gate] = maxf(up.get(gate, 0.0), m.pos / m.reach)
	for gate: int in up:
		logic.set_driven(gate, up[gate])


func _carry(m: Mover, rpm: float, dt: float, bodies: Array[Vector3]) -> void:
	var next := m.pos
	if rpm != 0:
		next += rpm * m.shape.dir[m.shape.axis] * m.way * m.side / 60 * PER_TURN[m.shape.kind] * dt
		next = fposmod(next, 1) if m.shape.kind == Kind.BEARING and m.reach == 1 else clampf(next, 0, m.reach)
	if next != m.pos and m.load != null and not bodies.is_empty():
		m.held = not _take_along(m, next, bodies)
	if next == m.pos or m.held:
		if m.moving:
			m.moving = false
			rests += 1
		return
	m.pos = next
	m.moving = m.load != null


## Moves whoever stands on the load with it. False when someone is in its way.
func _take_along(m: Mover, next: float, bodies: Array[Vector3]) -> bool:
	var now := pose(m).affine_inverse()
	var then := pose(m, next)
	var back := then.affine_inverse()
	var level := m.shape.kind == Kind.PISTON or m.shape.axis == 1
	var on: Dictionary[int, Vector3] = {}
	for i in bodies.size():
		var feet := bodies[i]
		if level and m.load.carries(now * feet):
			var to := then * (now * feet)
			if _site != null and _bumps(to) and not _bumps(feet):
				return false
			on[i] = to
			continue
		var gap := m.load.gap(back, feet)
		if gap < MovingLoad.RADIUS and gap < m.load.gap(now, feet) - 1e-6:
			return false
	riding.merge(on)
	return true


## Would a body here be inside something of the building?
func _bumps(feet: Vector3) -> bool:
	const R := Traps.BODY_RADIUS - 0.08
	return _site.touches_anything(AABB(feet + Vector3(-R, 0.25, -R), Vector3(2 * R, Traps.BODY_HEIGHT - 0.25, 2 * R)))


func _in_way(m: Mover, next: float, feet: Vector3) -> bool:
	match m.shape.kind:
		Kind.WINCH:
			return next < m.pos and m.under.any(func(box: AABB) -> bool: return box.has_point(feet))
		Kind.LIFT:
			if next > m.pos:
				return false
			var box := platform_box(m.shape, next)
			return _over(box, feet, Traps.BODY_RADIUS) and feet.y < box.position.y - 0.1 \
					and feet.y + Traps.BODY_HEIGHT > box.position.y
	# A bridge waits for whoever is on it or would be under it.
	var from := feet - hinge(m.shape)
	var far := from.dot(out(m.shape))
	if absf(from.dot(m.shape.dir)) > DECK.x / 2 + Traps.BODY_RADIUS or far < 0.1 \
			or far > DECK.z * cos(angle_of(m)) + Traps.BODY_RADIUS:
		return false
	var deck := far * tan(angle_of(m))
	return from.y < deck + 0.3 and from.y + Traps.BODY_HEIGHT > (far * tan(next * UPRIGHT)) - 0.1


func find(id: int) -> Mover:
	for m in movers:
		if m.id == id:
			return m
	return null


## What the Use tool says about it.
func describe(id: int) -> String:
	var m := find(id)
	if m == null:
		return ""
	var wait := " Waiting for someone to move." if m.held else ""
	match m.shape.kind:
		Kind.WINCH:
			return "No rope yet: Link it to a portcullis." if m.gates.is_empty() else "Gate %d%% up.%s" % [roundi(m.pos / m.reach * 100), wait]
		Kind.BRIDGE: return "%d%% up.%s" % [roundi(m.pos * 100), wait]
		Kind.BEARING, Kind.PISTON:
			if m.load == null:
				return "Carries nothing yet: Attach blocks to it."
			if m.shape.kind == Kind.PISTON:
				return "%s of %s m out.%s" % [String.num(m.pos, 1), String.num(m.reach, 1), wait]
			return "Turned %d of %d degrees.%s" % [roundi(m.pos * 360), roundi(m.reach * 360), wait]
	return "At %s of %s m.%s" % [String.num(m.pos, 1), String.num(m.reach, 1), wait]


## Why a rope can't run from a winch to this part; "" when it can.
static func rope_problem(a: Dictionary, b: Dictionary) -> String:
	if b.type != "mech_portcullis":
		return "A winch's rope goes to a portcullis"
	if RotationParts.shape_of(a).centre.distance_to(rope_end(b)) > MAX_ROPE:
		return "A rope reaches %d m at most" % int(MAX_ROPE)
	return ""


## Where a rope holds a portcullis that is down.
static func rope_end(gate: Dictionary) -> Vector3:
	var box := PartShape.saved_bounds(gate)
	return Vector3(box.get_center().x, box.end.y, box.get_center().z)
