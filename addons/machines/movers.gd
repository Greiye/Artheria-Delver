## Structures a shaft moves: a winch that raises portcullises, a drawbridge and a lift.
## Turning one way moves them out, the other way back; a standing shaft holds them where
## they are and costs one comparison a frame. No scene nodes.
class_name Movers

const Kind := RotationParts.Kind
const GATE_LIFT := 2.6  ## metres a portcullis rises
const MAX_ROPE := 10.0
const DECK := Vector3(2.5, 0.1, 4.0)  ## width, thickness, length of a drawbridge
const PLATFORM := Vector3(2.5, 0.06, 2.0)  ## low enough to step on
const RISES: Array[float] = [2.0, 3.0, 4.0, 5.0, 6.0, 7.0, 8.0, 10.0]
const PER_TURN := {Kind.WINCH: 1.0, Kind.BRIDGE: 1 / 3.0, Kind.LIFT: 1.5}
const UPRIGHT := 1.54  ## radians


class Mover:
	var id: int
	var shape: RotationParts.Shape
	var rotor: int
	var way: float  ## 1, or -1 when set to go the other way
	## Winch: metres of rope wound up. Bridge: 0 down to 1 up. Lift: metres up.
	var pos := 0.0
	var reach := 1.0
	var gates: Array[int] = []
	var under: Array[AABB] = []  ## where nobody may stand when a gate comes down
	var held := false  ## someone is in the way


var movers: Array[Mover] = []
var _turning: RotationSim


static func is_mover(kind: int) -> bool:
	return kind in [Kind.WINCH, Kind.BRIDGE, Kind.LIFT]


## world: null = nothing overhead.
func _init(turning: RotationSim, decor: Array = [], links: Array = [], world: MachineSite = null, previous: Movers = null) -> void:
	_turning = turning
	var by_id := {}
	for d: Variant in decor:
		by_id[PartShape.id_of(d)] = d
	var before := {}
	if previous != null:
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
			Kind.LIFT: m.reach = world.reaches[m.id] if world != null and world.reaches.has(m.id) \
					else _headroom(world, s, rise_of(by_id[m.id]))
		for l: MachineSite.LogicLink in links:
			if l.port == "rope" and l.from == m.id and by_id.has(l.to):
				var box := PartShape.saved_bounds(by_id[l.to])
				m.gates.append(l.to)
				m.under.append(AABB(box.position - Vector3(0.3, 0.2, 0.3), box.size + Vector3(0.6, 0.2, 0.6)))
		var was: Mover = before.get(m.id)
		if was != null and was.shape.kind == s.kind:
			m.pos = minf(was.pos, m.reach)
		movers.append(m)


## Metres a lift is set to rise.
static func rise_of(decor: Dictionary) -> float:
	var rise := JsonText.num(decor.get("rise"))
	return clampf(rise, RISES[0], RISES[-1]) if rise > 0 else 3.0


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
	for m in movers:
		var rpm := _turning.rpm[m.rotor]
		m.held = false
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
