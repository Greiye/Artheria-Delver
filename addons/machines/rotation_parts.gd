class_name RotationParts
extends RefCounted
## Rotating machine parts: what they are, where their shaft ends sit and how
## they snap together. Pure data and geometry, no scene nodes.
##
## Parts are ordinary decor entries ({type, id, pos, yaw, bounds}) plus
## "up": true when the axle stands upright. They live on the 0.5 m grid.
## Local +z is the front; a shaft lies along it. Everything is worked out from
## yaw, up and bounds, so blueprints can turn parts without knowing about them.

enum Kind { CRANK, TREADWHEEL, WINDMILL, SHAFT, COG, LARGE_COG, GEARBOX, PULLEY,
		CLUTCH, GEARSHIFT, SENSOR, MILLSTONE,
		SAW, BLADE, CRUSHER, RAM, BOULDER, DYNAMO,
		WINCH, BRIDGE, LIFT }

const CELL := 0.5
const MAX_BELT := 10.0
const CRANK_SECONDS := 4.0
const SENSOR_STEPS: Array[float] = [0.0, 8.0, 16.0, 32.0, 64.0]

## w: size across the axle, d: size along it, in metres.
## rpm and power: a source's speed, and the power it gives at that speed.
## load: power a machine needs per rpm, so twice the speed costs twice the power.
const PARTS := {
	"mech_crank": {"kind": Kind.CRANK, "name": "Hand crank", "w": 0.5, "d": 0.5, "price": 15,
		"rpm": 24.0, "power": 24.0, "hint": "Use it to turn the network for a few seconds."},
	"mech_treadwheel": {"kind": Kind.TREADWHEEL, "name": "Treadwheel", "w": 2.5, "d": 1.0, "price": 120,
		"rpm": 8.0, "power": 48.0, "hint": "Turns while someone walks inside it."},
	"mech_windmill": {"kind": Kind.WINDMILL, "name": "Windmill", "w": 5.0, "d": 0.5, "price": 200,
		"rpm": 12.0, "power": 96.0, "hint": "Always turns. Its axle goes through the wall behind it."},
	"mech_shaft": {"kind": Kind.SHAFT, "name": "Shaft", "w": 0.5, "d": 0.5, "price": 4,
		"hint": "Carries rotation in a straight line. Drag its end in the Edit tab to make it longer."},
	"mech_cog": {"kind": Kind.COG, "name": "Small cog", "w": 0.5, "d": 0.5, "price": 8,
		"hint": "Meshes with cogs beside it, which turn the other way."},
	"mech_large_cog": {"kind": Kind.LARGE_COG, "name": "Large cog", "w": 1.0, "d": 0.5, "price": 14,
		"hint": "Drives a small cog at twice its speed."},
	"mech_gearbox": {"kind": Kind.GEARBOX, "name": "Gearbox", "w": 0.5, "d": 0.5, "price": 20,
		"hint": "Turns rotation through 90 degrees. The far side turns the other way."},
	"mech_pulley": {"kind": Kind.PULLEY, "name": "Pulley", "w": 0.5, "d": 0.5, "price": 10,
		"hint": "Link two pulleys to stretch a belt between them."},
	"mech_clutch": {"kind": Kind.CLUTCH, "name": "Clutch", "w": 0.5, "d": 0.5, "price": 25,
		"hint": "Disconnects its two ends while its signal is on."},
	"mech_gearshift": {"kind": Kind.GEARSHIFT, "name": "Gearshift", "w": 0.5, "d": 0.5, "price": 25,
		"hint": "Reverses rotation while its signal is on."},
	"mech_sensor": {"kind": Kind.SENSOR, "name": "Speed sensor", "w": 0.5, "d": 0.5, "price": 25,
		"hint": "Sends a signal while its shaft turns. Adjust sets the lowest speed."},
	"mech_millstone": {"kind": Kind.MILLSTONE, "name": "Millstone", "w": 1.5, "d": 1.0, "price": 60,
		"load": 4.0, "hint": "Grinds grain. Drive it from above."},
	"mech_saw": {"kind": Kind.SAW, "name": "Saw", "w": 1.0, "d": 0.5, "price": 60,
		"load": 0.4, "hint": "Cuts whoever touches it while it turns."},
	"mech_blade": {"kind": Kind.BLADE, "name": "Swinging blade", "w": 0.5, "d": 0.5, "price": 80,
		"load": 1.0, "hint": "Hangs from a level axle and swings across it, down to just above the floor."},
	"mech_crusher": {"kind": Kind.CRUSHER, "name": "Crusher", "w": 1.5, "d": 1.0, "price": 120,
		"load": 1.0, "hint": "Slams down up to 3 m once a turn. Hang it up and drive it from above."},
	"mech_ram": {"kind": Kind.RAM, "name": "Closing wall", "w": 2.5, "d": 0.5, "price": 150,
		"load": 1.0, "hint": "Creeps out up to 3 m while its shaft turns, back when reversed. Two can face each other."},
	"mech_boulder": {"kind": Kind.BOULDER, "name": "Boulder", "w": 1.5, "d": 1.5, "price": 120,
		"load": 1.0, "hint": "Held back while its shaft turns. Rolls when the shaft stops, so put a clutch before it."},
	"mech_dynamo": {"kind": Kind.DYNAMO, "name": "Dynamo", "w": 0.5, "d": 0.5, "price": 70,
		"load": 1.0, "hint": "Makes electric power, more the faster it turns. Link cables to it."},
	"mech_winch": {"kind": Kind.WINCH, "name": "Winch", "w": 0.5, "d": 0.5, "price": 60,
		"load": 1.0, "hint": "Raises a portcullis when turned one way, lowers it the other way. Link its rope to the portcullis."},
	"mech_bridge": {"kind": Kind.BRIDGE, "name": "Drawbridge", "w": 0.5, "d": 0.5, "price": 150,
		"load": 2.0, "hint": "A 2.5 x 4 m deck. Click the side of a bank, just under its top. Turning its shaft raises or lowers it."},
	"mech_lift": {"kind": Kind.LIFT, "name": "Lift", "w": 0.5, "d": 0.5, "price": 150,
		"load": 2.0, "hint": "A 2.5 x 2 m platform that carries you up or down as its shaft turns. Adjust sets how high."},
}


## A placed part, worked out from its decor entry.
class Shape:
	var type: String
	var kind: Kind
	var centre: Vector3
	var dir: Vector3       # the front, along the axle
	var axis: int          # 0 x, 1 y, 2 z
	var size: Vector3
	var ends: Array = []   # [point, axis, side, factor]: end speed = factor * speed of that side


static func is_part(type: Variant) -> bool:
	return type is String and PARTS.has(type)


static func takes_signal(kind: int) -> bool:
	return kind == Kind.CLUTCH or kind == Kind.GEARSHIFT


static func is_source(kind: int) -> bool:
	return kind == Kind.CRANK or kind == Kind.TREADWHEEL or kind == Kind.WINDMILL


static func is_cog(kind: int) -> bool:
	return kind == Kind.COG or kind == Kind.LARGE_COG


static func axis_vector(axis: int) -> Vector3:
	return Vector3.RIGHT if axis == 0 else Vector3.UP if axis == 1 else Vector3.BACK


## Basis whose z is the world axis and whose turn is right-handed.
static func axis_basis(axis: int) -> Basis:
	match axis:
		0: return Basis(Vector3.UP, Vector3.BACK, Vector3.RIGHT)
		1: return Basis(Vector3.BACK, Vector3.RIGHT, Vector3.UP)
	return Basis.IDENTITY


static func bounds_of(decor: Dictionary) -> AABB:
	return PartShape.saved_bounds(decor)


static func shape_of(decor: Dictionary) -> Shape:
	var s := Shape.new()
	s.type = decor.type
	var def: Dictionary = PARTS[s.type]
	s.kind = def.kind
	var box := bounds_of(decor)
	s.centre = box.get_center()
	s.size = box.size
	var yaw := PartShape.yaw_of(decor)
	s.dir = Vector3.UP if decor.get("up", false) else Vector3(roundf(sin(yaw)), 0, roundf(cos(yaw)))
	s.axis = 1 if s.dir.y != 0 else 0 if s.dir.x != 0 else 2
	var a := axis_vector(s.axis)
	match s.kind:
		Kind.CRANK: s.ends = [[s.centre - s.dir * 0.25, s.axis, 0, 1.0]]
		Kind.TREADWHEEL: s.ends = [[s.centre - s.dir * 0.5, s.axis, 0, 1.0]]
		Kind.WINDMILL: s.ends = [[s.centre - s.dir * 0.75, s.axis, 0, 1.0]]
		Kind.RAM, Kind.DYNAMO: s.ends = [[s.centre - s.dir * 0.25, s.axis, 0, 1.0]]
		Kind.BOULDER: s.ends = [[s.centre - s.dir * 0.75, s.axis, 0, 1.0]]
		Kind.MILLSTONE, Kind.CRUSHER: s.ends = [[s.centre + s.dir * 0.5, s.axis, 0, 1.0]]
		Kind.CLUTCH, Kind.GEARSHIFT:
			s.ends = [[s.centre - a * 0.25, s.axis, 0, 1.0], [s.centre + a * 0.25, s.axis, 1, 1.0]]
		Kind.GEARBOX:
			# Four bevel gears: neighbours turn opposite ways, seen from outside each.
			for k in 2:
				var across := (s.axis + 1 + k) % 3
				var f := 1.0 if k == 0 else -1.0
				s.ends.append([s.centre + axis_vector(across) * 0.25, across, 0, f])
				s.ends.append([s.centre - axis_vector(across) * 0.25, across, 0, -f])
		_:  # only a shaft is ever longer than its cell
			var half := s.size[s.axis] / 2
			s.ends = [[s.centre - a * half, s.axis, 0, 1.0], [s.centre + a * half, s.axis, 0, 1.0]]
	return s


# ---------- placing ----------
static func json(type: String, centre: Vector3, dir: Vector3) -> Dictionary:
	var def: Dictionary = PARTS[type]
	var up := dir.y != 0
	var half: Vector3 = Vector3.ONE * def.w / 2.0
	half[1 if up else 0 if dir.x != 0 else 2] = def.d / 2.0
	var d := {
		"type": type, "r": 0,
		"pos": JsonText.xyz(centre - Vector3(0, half.y, 0)),
		"yaw": 0.0 if up else atan2(dir.x, dir.z),
		"occ": [], "host": {"cells": []},
		"bounds": {"minx": JsonText.r4(centre.x - half.x), "maxx": JsonText.r4(centre.x + half.x),
			"minz": JsonText.r4(centre.z - half.z), "maxz": JsonText.r4(centre.z + half.z),
			"top": JsonText.r4(centre.y + half.y)},
	}
	if up: d.up = true
	return d


## Where a part goes when you click a face. point and normal: the face;
## turn: how often R was pressed; on: the rotating part clicked, or empty.
## Empty result: this part can't go on that face.
static func place(type: String, point: Vector3, normal: Vector3, turn := 0, on := {}) -> Dictionary:
	var kind: Kind = PARTS[type].kind
	var n_axis := normal.abs().max_axis_index()
	var n := axis_vector(n_axis) * signf(normal[n_axis])
	var target: Shape = shape_of(on) if not on.is_empty() else null
	var dir: Vector3
	var click := point
	var end: Variant = null # the axle end this face carries on
	if target:
		# Clicks land on the part itself; build from the edge of the space it takes.
		var space := hold_box(on)
		point[n_axis] = space.end[n_axis] if normal[n_axis] > 0 else space.position[n_axis]
		for e: Array in target.ends:
			if e[1] == n_axis and (e[0] - target.centre).dot(n) > 0.0: end = e[0]
		if end != null: point = end
	match kind:
		Kind.MILLSTONE, Kind.CRUSHER: dir = Vector3.UP
		Kind.TREADWHEEL, Kind.WINDMILL, Kind.CRANK, Kind.RAM, Kind.BOULDER, Kind.DYNAMO:
			if n.y == 0 or (kind == Kind.CRANK and target and n.y > 0): dir = n
			elif kind == Kind.WINDMILL or (n.y < 0 and not kind in [Kind.CRANK, Kind.DYNAMO]): return {}
			else: dir = [Vector3.BACK, Vector3.RIGHT, Vector3.FORWARD, Vector3.LEFT][posmod(turn, 4)]
		Kind.BRIDGE, Kind.LIFT:  # away from the wall clicked, else by R
			if end != null: dir = n * (1.0 if turn % 2 == 0 else -1.0)
			elif n.y == 0: dir = Vector3.UP.cross(n)
			else: dir = [Vector3.RIGHT, Vector3.FORWARD, Vector3.LEFT, Vector3.BACK][posmod(turn, 4)]
		_:
			dir = [Vector3.RIGHT, Vector3.BACK, Vector3.UP][posmod(turn, 3)]
			if target and kind != Kind.GEARBOX:
				# Off the end of an axle, carry it on. Off the rim of a cog, mesh with it.
				if end != null:
					dir = axis_vector(n_axis)
				elif is_cog(kind) and is_cog(target.kind):
					dir = axis_vector(target.axis)
	if kind in [Kind.BLADE, Kind.WINCH, Kind.BRIDGE, Kind.LIFT] and dir.y != 0: return {}
	var axis := dir.abs().max_axis_index()
	if target and is_cog(kind) and is_cog(target.kind) and n_axis != axis and target.axis == axis:
		var c := target.centre
		if kind == target.kind: c += n * (0.5 if kind == Kind.COG else 1.0)
		else: # large and small mesh on the diagonal, on the side nearest the click
			var side := axis_vector(3 - axis - n_axis)
			c += (n + side * (1.0 if (click - c).dot(side) >= 0 else -1.0)) * 0.5
		return json(type, c, dir)
	var half := reach(kind, axis)
	var centre := Vector3.ZERO
	for i in 3:
		var p := point[i] + n[i] * 0.05
		var cell := floorf(p / CELL + 1e-4)
		if n[i] > 0: centre[i] = cell * CELL + half[i]
		elif n[i] < 0: centre[i] = (cell + 1) * CELL - half[i]
		elif int(roundf(half[i] * 4)) % 2 == 1: centre[i] = (cell + 0.5) * CELL
		else: centre[i] = roundf(p / CELL) * CELL
	if kind == Kind.WINDMILL: centre += Vector3.ZERO if target == null else n * CELL
	return json(type, centre, dir)


## Half the space a part claims on the grid. A windmill only counts its hub.
static func reach(kind: Kind, axis: int) -> Vector3:
	var across := 0.25
	var along := 0.25
	match kind:
		Kind.LARGE_COG, Kind.SAW: across = 0.75
		Kind.RAM: across = 1.25
		Kind.BOULDER:
			across = 0.75
			along = 0.75
		Kind.TREADWHEEL:
			across = 1.25
			along = 0.5
		Kind.MILLSTONE, Kind.CRUSHER:
			across = 0.75
			along = 0.5
	var r := Vector3.ONE * across
	r[axis] = along
	return r


## The box that must touch the building, the ground or another held part.
static func hold_box(decor: Dictionary) -> AABB:
	var s := shape_of(decor)
	var r := reach(s.kind, s.axis)
	if s.kind == Kind.SHAFT: r[s.axis] = s.size[s.axis] / 2
	var box := AABB(s.centre - r, r * 2)
	if s.kind == Kind.WINDMILL: box = box.merge(AABB(s.centre - s.dir * 0.5 - r, r * 2))
	return box


## The boxes a part fills, for clicking and for keeping others out.
static func boxes(decor: Dictionary) -> Array[AABB]:
	return _solids(shape_of(decor))


static func _solids(s: Shape) -> Array[AABB]:
	var at := func(centre: Vector3, half: Vector3) -> AABB: return AABB(centre - half, half * 2)
	var thin := Vector3.ONE * 0.1
	thin[s.axis] = 0.25
	match s.kind:
		Kind.SHAFT:
			thin[s.axis] = s.size[s.axis] / 2
			return [at.call(s.centre, thin)]
		Kind.WINDMILL: return [at.call(s.centre, s.size / 2), at.call(s.centre - s.dir * 0.5, thin)]
		Kind.LARGE_COG: # a cross: the corners of its box are free for small cogs
			var boxes: Array[AABB] = []
			for k in 2:
				var half := Vector3.ONE * 0.25
				half[(s.axis + 1 + k) % 3] = 0.5
				boxes.append(at.call(s.centre, half))
			return boxes
	return [at.call(s.centre, s.size / 2)]


## At least one of the two is a rotating part.
static func clash(a: Dictionary, b: Dictionary) -> bool:
	if not is_part(a.type): return clash(b, a)
	var other := is_part(b.type)
	var sa := shape_of(a)
	var sb: Shape = shape_of(b) if other else null
	if other and is_cog(sa.kind) and is_cog(sb.kind) and sa.axis == sb.axis \
			and absf(sa.centre[sa.axis] - sb.centre[sa.axis]) < 0.1:
		var radii := (0.25 if sa.kind == Kind.COG else 0.5) + (0.25 if sb.kind == Kind.COG else 0.5)
		return sa.centre.distance_to(sb.centre) < radii - 0.1
	var theirs: Array[AABB] = []
	if other:
		theirs = _solids(sb)
	else:
		theirs.append(PartShape.saved_bounds(b))
	for p in _solids(sa):
		for q in theirs:
			if p.grow(-0.01).intersects(q.grow(-0.01)): return true
	return false


## Length over the usual one, for its price.
static func share(decor: Dictionary) -> float:
	return bounds_of(decor).get_longest_axis_size() / CELL if decor.type == "mech_shaft" else 1.0


## Why two parts can't share a belt; "" when they can.
static func belt_problem(a: Dictionary, b: Dictionary) -> String:
	if a.type != "mech_pulley" or b.type != "mech_pulley": return "A belt runs between two pulleys"
	var p := shape_of(a)
	var q := shape_of(b)
	if p.axis != q.axis: return "The pulleys must face the same way"
	if absf(p.centre[p.axis] - q.centre[p.axis]) > 0.05: return "The pulleys must be in line"
	var far := p.centre.distance_to(q.centre)
	if far > MAX_BELT: return "A belt reaches %d m at most" % int(MAX_BELT)
	if far < 0.9: return "The pulleys are too close"
	return ""


## Where someone's feet must be to work a treadwheel.
static func worker_zone(decor: Dictionary) -> AABB:
	var b := bounds_of(decor)
	var c := b.get_center()
	return AABB(Vector3(c.x - 0.6, b.position.y - 0.2, c.z - 0.6), Vector3(1.2, 1.0, 1.2))
