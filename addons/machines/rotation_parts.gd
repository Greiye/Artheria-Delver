class_name RotationParts
extends RefCounted
## Rotating machine parts: what they are, where their shaft ends sit and how
## they snap together. Pure data and geometry, no scene nodes.
##
## Parts are ordinary decor entries ({type, id, pos, yaw, bounds}) plus
## "up": true when the axle stands upright, and "down": true as well when it faces down. They live on the 0.5 m grid.
## Local +z is the front; a shaft lies along it. Everything is worked out from
## yaw, up and bounds, so blueprints can turn parts without knowing about them.

enum Kind { CRANK, TREADWHEEL, WINDMILL, SHAFT, COG, LARGE_COG, GEARBOX, PULLEY,
		CLUTCH, GEARSHIFT, SENSOR, MILLSTONE,
		SAW, BLADE, CRUSHER, RAM, BOULDER, DYNAMO,
		WINCH, BRIDGE, LIFT, WORKER, WALKER, CRANE, PUMP, HOSE, CONVEYOR,
		SAWMILL, PRESS, MIXER,
		HUB, SAIL, WATER_WHEEL, LARGE_WATER_WHEEL, SPEED_GAUGE, LOAD_GAUGE,
		BEARING, PISTON, ENGINE }

const CELL := 0.5
const MAX_BELT := 10.0
const CRANK_SECONDS := 4.0
const MAX_ARMS := 8
const MAX_LENGTH := 4  # sails on one arm
const HUB_RADIUS := 0.5  # where the first sail on an arm starts; each is 1 m long
## Which of the eight directions, clockwise from the top, each new arm takes.
const ARM_ORDER: Array[int] = [0, 4, 2, 6, 1, 5, 3, 7]
const UP := Vector3.UP
const AXLE := 1.25  ## metres from the feet of a worker, or of a crane, to the axle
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
		"rpm": 12.0, "power": 96.0, "hint": "Turns faster higher up and with nothing in front. Its axle goes through the wall behind it."},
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
		"load": 4.0, "hint": "Grinds grain into flour. Drive it from above."},
	"mech_sawmill": {"kind": Kind.SAWMILL, "name": "Saw bench", "w": 1.5, "d": 1.0, "price": 90,
		"load": 1.5, "hint": "Saws timber into planks. Its shaft runs through, level, so benches can stand in a row."},
	"mech_press": {"kind": Kind.PRESS, "name": "Press", "w": 1.5, "d": 2.0, "price": 110,
		"load": 3.0, "hint": "Hammers ore into plates, one blow a turn. Drive it from above."},
	"mech_mixer": {"kind": Kind.MIXER, "name": "Mixer", "w": 1.5, "d": 1.5, "price": 80,
		"load": 2.0, "hint": "Stirs flour and water into dough. Drive it from above."},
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
	"mech_bearing": {"kind": Kind.BEARING, "name": "Bearing", "w": 0.5, "d": 0.5, "price": 80,
		"load": 2.0, "hint": "Turns the blocks you Attach to its face. Adjust sets how far: a quarter, a half, or on and on."},
	"mech_piston": {"kind": Kind.PISTON, "name": "Piston", "w": 0.5, "d": 0.5, "price": 80,
		"load": 2.0, "hint": "Pushes the blocks you Attach to its face out, and pulls them back. Adjust sets how far."},
	# A hub's power is per sail, so eight sails match the ready-made windmill.
	"mech_hub": {"kind": Kind.HUB, "name": "Windmill hub", "w": 0.5, "d": 0.5, "price": 40,
		"rpm": 12.0, "power": 12.0, "hint": "The start of your own windmill. Put it high on a wall, then add sails."},
	"mech_sail": {"kind": Kind.SAIL, "name": "Sail", "w": 0.5, "d": 0.5, "price": 20,
		"hint": "Click a windmill hub to add an arm, up to 8. Click its sails to make the arms longer, up to 4 sails. Shift+click takes one off. Each sail adds 12 power."},
	"mech_water_wheel": {"kind": Kind.WATER_WHEEL, "name": "Small water wheel", "w": 1.5, "d": 0.5, "price": 60,
		"rpm": 12.0, "power": 48.0, "hint": "Dip its lowest paddles in liquid, but not its axle. Liquid falling on one side gives twice the speed and power."},
	"mech_large_water_wheel": {"kind": Kind.LARGE_WATER_WHEEL, "name": "Large water wheel", "w": 3.5, "d": 1.0, "price": 160,
		"rpm": 8.0, "power": 128.0, "hint": "Slower and much stronger. Dip its lowest paddles in liquid, but not its axle. Liquid falling on one side gives twice the speed and power."},
	"mech_speed_gauge": {"kind": Kind.SPEED_GAUGE, "name": "Speed gauge", "w": 0.5, "d": 0.5, "price": 20,
		"hint": "Shows how fast its shaft turns."},
	"mech_load_gauge": {"kind": Kind.LOAD_GAUGE, "name": "Load gauge", "w": 0.5, "d": 0.5, "price": 20,
		"hint": "Shows how much of its network's power is in use. In the red, the network is overloaded."},
	"mech_worker": {"kind": Kind.WORKER, "name": "Worker", "w": 0.5, "d": 0.5, "price": 40,
		"rpm": 16.0, "power": 24.0, "hint": "Someone who turns a crank all day, or only while a linked signal is on. Click a treadwheel to have them walk in it."},
	"mech_engine": {"kind": Kind.ENGINE, "name": "Steam engine", "w": 1.5, "d": 0.5, "price": 250,
		"rpm": 16.0, "power": 256.0, "hint": "Click the side of a boiler. It runs while the boiler has water and something hot under it, and with a link only while that is on. One for each boiler in a stack; more share the steam."},
	# What a worker becomes on a treadwheel; not in the palette.
	"mech_walker": {"kind": Kind.WALKER, "name": "Worker in a treadwheel", "w": 0.5, "d": 0.5, "price": 40,
		"hint": "Walks in the treadwheel."},
	"mech_crane": {"kind": Kind.CRANE, "name": "Crane", "w": 1.5, "d": 1.5, "price": 180,
		"load": 1.0, "hint": "One axle winds its rope, the one across it swings the boom. The tongs grab a crate they come down on and let go where it lands, or follow a linked signal. Adjust sets the boom's length."},
	"mech_pump": {"kind": Kind.PUMP, "name": "Bucket pump", "w": 0.5, "d": 0.5, "price": 60,
		"load": 1.0, "hint": "Lifts liquids and goods from the pipe or cask under it to the one on top. Either way round, faster the faster it turns."},
	"mech_hose": {"kind": Kind.HOSE, "name": "Hose pulley", "w": 0.5, "d": 0.5, "price": 80,
		"load": 1.0, "hint": "Hangs a leather hose in the basin below. Turned one way it drains it into the pipe or cask on top, the other way it fills it."},
	"mech_conveyor": {"kind": Kind.CONVEYOR, "name": "Carrying belt", "w": 0.5, "d": 0.5, "price": 8,
		"load": 0.1, "hint": "Carries goods sideways, two metres a turn. Put several in a row: they turn as one. It takes from a cask behind it and fills one in front."},
}


## Speed of a source, or the power it gives: its own "rpm" or "power", or the table's.
static func drive_of(decor: Dictionary, what: String) -> float:
	var own := JsonText.num(decor.get(what))
	return own if own > 0 else PARTS[decor.type].get(what, 0.0)


## A placed part, worked out from its decor entry.
class Shape:
	var type: String
	var kind: Kind
	var centre: Vector3
	var dir: Vector3       # the front, along the axle
	var axis: int          # 0 x, 1 y, 2 z
	var size: Vector3
	var face: Vector3      # where a worker looks, or an engine has its boiler: across the axle
	var sails: Array[int] = []  # of a hub: how many on each arm, in ARM_ORDER
	var ends: Array = []   # [point, axis, side, factor]: end speed = factor * speed of that side


static func is_part(type: Variant) -> bool:
	return type is String and PARTS.has(type)


static func takes_signal(kind: int) -> bool:
	return kind in [Kind.CLUTCH, Kind.GEARSHIFT, Kind.WORKER, Kind.WALKER, Kind.CRANE, Kind.ENGINE]


## Sources that run by themselves until something is linked to them: then only on its signal.
static func waits_when_linked(kind: int) -> bool:
	return kind in [Kind.WORKER, Kind.WALKER, Kind.ENGINE]


## Parts with two shafts that can turn at different speeds.
static func has_two_shafts(kind: int) -> bool:
	return kind == Kind.CLUTCH or kind == Kind.GEARSHIFT or kind == Kind.CRANE


## Parts that need the floor under their feet; a shaft alone doesn't carry them.
static func stands(type: Variant) -> bool:
	return type == "mech_worker" or type == "mech_crane"


static func is_source(kind: int) -> bool:
	return kind in [Kind.CRANK, Kind.TREADWHEEL, Kind.WORKER, Kind.ENGINE] or NaturalPower.is_natural(kind)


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
	s.dir = (Vector3.DOWN if decor.get("down", false) else Vector3.UP) if decor.get("up", false) else Vector3(roundf(sin(yaw)), 0, roundf(cos(yaw)))
	s.axis = 1 if s.dir.y != 0 else 0 if s.dir.x != 0 else 2
	var a := axis_vector(s.axis)
	match s.kind:
		Kind.CRANK: s.ends = [[s.centre - s.dir * 0.25, s.axis, 0, 1.0]]
		Kind.TREADWHEEL: s.ends = [[s.centre - s.dir * 0.5, s.axis, 0, 1.0]]
		Kind.WINDMILL: s.ends = [[s.centre - s.dir * 0.75, s.axis, 0, 1.0]]
		Kind.HUB:
			s.ends = [[s.centre - s.dir * 0.75, s.axis, 0, 1.0]]
			s.sails = sails_of(decor)
		Kind.SAIL: pass
		Kind.LARGE_WATER_WHEEL:
			s.ends = [[s.centre - a * 0.5, s.axis, 0, 1.0], [s.centre + a * 0.5, s.axis, 0, 1.0]]
		Kind.RAM, Kind.DYNAMO, Kind.BEARING, Kind.PISTON: s.ends = [[s.centre - s.dir * 0.25, s.axis, 0, 1.0]]
		Kind.BOULDER: s.ends = [[s.centre - s.dir * 0.75, s.axis, 0, 1.0]]
		Kind.MILLSTONE, Kind.CRUSHER, Kind.PRESS, Kind.MIXER:
			s.ends = [[s.centre + s.dir * def.d / 2, s.axis, 0, 1.0]]
		Kind.SAWMILL:
			s.ends = [[s.centre - a * 0.5, s.axis, 0, 1.0], [s.centre + a * 0.5, s.axis, 0, 1.0]]
		Kind.WORKER:
			s.face = s.dir.cross(UP) * (-1.0 if decor.get("left", false) else 1.0)
			s.ends = [[axle(s) - s.dir * 0.25, s.axis, 0, 1.0]]
		Kind.WALKER: s.face = s.dir.cross(UP)
		Kind.ENGINE:
			s.face = s.dir.cross(UP)
			s.ends = [[s.centre - a * 0.25, s.axis, 0, 1.0], [s.centre + a * 0.25, s.axis, 0, 1.0]]
		Kind.CRANE:  # the rope's axle along the front, the boom's across it
			var side := UP.cross(s.dir)
			for way: float in [-0.75, 0.75]:
				s.ends.append([axle(s) + s.dir * way, s.axis, 0, 1.0])
				s.ends.append([axle(s) + side * way, 2 - s.axis, 1, 1.0])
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


## The middle of the axle a worker turns, or of the two in a crane.
static func axle(s: Shape) -> Vector3:
	return s.centre + UP * 0.5 if s.kind == Kind.CRANE else s.centre + UP * 0.25 + s.face * 0.25


# ---------- placing ----------
## wide: size across the axle, when it isn't the one in the table.
static func json(type: String, centre: Vector3, dir: Vector3, wide := 0.0) -> Dictionary:
	var def: Dictionary = PARTS[type]
	var up := dir.y != 0
	var half: Vector3 = Vector3.ONE * (wide if wide > 0.0 else def.w) / 2.0
	half[1 if up else 0 if dir.x != 0 else 2] = def.d / 2.0
	if def.kind == Kind.WORKER or def.kind == Kind.WALKER:
		half = dir.abs() * 0.25 + dir.cross(UP).abs() * (0.5 if def.kind == Kind.WORKER else 0.35) + UP * (1.0 if def.kind == Kind.WORKER else 0.9)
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
	if dir.y < 0: d.down = true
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
	if stands(type): return _stand(type, point, n, turn, target, end)
	match kind:
		Kind.MILLSTONE, Kind.CRUSHER, Kind.PRESS, Kind.MIXER: dir = Vector3.UP
		Kind.SAWMILL:  # always level
			if end != null: dir = n
			else: dir = Vector3.RIGHT if turn % 2 == 0 else Vector3.BACK
		Kind.ENGINE:  # its cylinder towards the wall or boiler clicked
			if end != null: dir = n * (1.0 if turn % 2 == 0 else -1.0)
			elif n.y == 0: dir = UP.cross(-n)
			elif n.y > 0: dir = [Vector3.BACK, Vector3.RIGHT, Vector3.FORWARD, Vector3.LEFT][posmod(turn, 4)]
			if dir.y != 0 or dir == Vector3.ZERO: return {}
		Kind.SAIL: return {}  # goes on a hub: with_sail
		Kind.WATER_WHEEL, Kind.LARGE_WATER_WHEEL:
			if end != null or n.y == 0: dir = n
			else: dir = [Vector3.BACK, Vector3.RIGHT][posmod(turn, 2)]
		Kind.TREADWHEEL, Kind.WINDMILL, Kind.HUB, Kind.CRANK, Kind.RAM, Kind.BOULDER, Kind.DYNAMO:
			if n.y == 0 or (kind == Kind.CRANK and target and n.y > 0): dir = n
			elif kind in [Kind.WINDMILL, Kind.HUB] or (n.y < 0 and not kind in [Kind.CRANK, Kind.DYNAMO]): return {}
			else: dir = [Vector3.BACK, Vector3.RIGHT, Vector3.FORWARD, Vector3.LEFT][posmod(turn, 4)]
		Kind.BEARING, Kind.PISTON:  # carries a shaft on, else faces the blocks clicked
			dir = n * (1.0 if (end != null) == (turn % 2 == 0) else -1.0)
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
				elif is_cog(kind) and is_cog(target.kind) or kind == Kind.CONVEYOR and target.kind == kind:
					dir = axis_vector(target.axis)
	if kind in [Kind.BLADE, Kind.WINCH, Kind.BRIDGE, Kind.LIFT, Kind.PUMP, Kind.HOSE, Kind.CONVEYOR, Kind.SAWMILL,
			Kind.WATER_WHEEL, Kind.LARGE_WATER_WHEEL] and dir.y != 0: return {}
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
	if kind in [Kind.WINDMILL, Kind.HUB]: centre += Vector3.ZERO if target == null else n * CELL
	return json(type, centre, dir)


## A worker or crane on the floor clicked, or on its floor at the end of an axle.
static func _stand(type: String, point: Vector3, n: Vector3, turn: int, target: Shape, end: Variant) -> Dictionary:
	var worker := type == "mech_worker"
	if worker and target and target.kind == Kind.TREADWHEEL:
		var feet := target.centre + Vector3.DOWN * 1.15 + target.dir * 0.08
		return json("mech_walker", feet + UP * 0.9, target.dir)
	if end != null and n.y == 0:
		if worker:
			var face := n.cross(UP) * (-1.0 if turn % 2 else 1.0)
			var at_axle := json(type, end + n * 0.25 - UP * 0.25 - face * 0.25, n)
			if turn % 2: at_axle.left = true
			return at_axle
		return json(type, end + n * 0.75 - UP * 0.5, n if turn % 2 == 0 else UP.cross(n))
	if n.y <= 0: return {}
	var dir: Vector3 = [Vector3.BACK, Vector3.RIGHT, Vector3.FORWARD, Vector3.LEFT][posmod(turn, 4)]
	var cell := Vector3(floorf(point.x / CELL), floorf((point.y + 0.05) / CELL + 1e-4), floorf(point.z / CELL)) * CELL
	var middle := cell + Vector3(0.25, 0, 0.25)
	return json(type, middle + dir.cross(UP) * 0.25 + UP, dir) if worker else json(type, middle + UP * 0.75, dir)


## Half the space a part claims on the grid. A windmill only counts its hub.
static func reach(kind: Kind, axis: int) -> Vector3:
	var across := 0.25
	var along := 0.25
	match kind:
		Kind.LARGE_COG, Kind.SAW: across = 0.75
		Kind.RAM: across = 1.25
		Kind.WATER_WHEEL, Kind.ENGINE: across = 0.75
		Kind.LARGE_WATER_WHEEL:
			across = 1.75
			along = 0.5
		Kind.BOULDER:
			across = 0.75
			along = 0.75
		Kind.TREADWHEEL:
			across = 1.25
			along = 0.5
		Kind.MILLSTONE, Kind.CRUSHER, Kind.SAWMILL:
			across = 0.75
			along = 0.5
		Kind.PRESS:
			across = 0.75
			along = 1.0
		Kind.MIXER:
			across = 0.75
			along = 0.75
	var r := Vector3.ONE * across
	r[axis] = along
	return r


## The box that must touch the building, the ground or another held part.
static func hold_box(decor: Dictionary) -> AABB:
	var s := shape_of(decor)
	var r := s.size / 2 if s.kind in [Kind.WORKER, Kind.WALKER, Kind.CRANE] else reach(s.kind, s.axis)
	if s.kind == Kind.SHAFT: r[s.axis] = s.size[s.axis] / 2
	var box := AABB(s.centre - r, r * 2)
	if s.kind in [Kind.WINDMILL, Kind.HUB]: box = box.merge(AABB(s.centre - s.dir * 0.5 - r, r * 2))
	return box


## The box that must touch the floor, for a part that stands.
static func foot_box(decor: Dictionary) -> AABB:
	var box := bounds_of(decor)
	return AABB(box.position + Vector3(0.1, 0, 0.1), Vector3(box.size.x - 0.2, 0.1, box.size.z - 0.2))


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
		Kind.HUB:
			var all := sweep(s)
			all.append(at.call(s.centre - s.dir * 0.5, thin))
			return all
		Kind.WATER_WHEEL, Kind.LARGE_WATER_WHEEL: return sweep(s)
		Kind.LARGE_COG: # a cross: the corners of its box are free for small cogs
			var boxes: Array[AABB] = []
			for k in 2:
				var half := Vector3.ONE * 0.25
				half[(s.axis + 1 + k) % 3] = 0.5
				boxes.append(at.call(s.centre, half))
			return boxes
	return [at.call(s.centre, s.size / 2)]


## The round space a wheel or set of sails turns in, as three boxes.
static func sweep(s: Shape) -> Array[AABB]:
	var out: Array[AABB] = []
	for part: Vector2 in [Vector2(1, 0.38), Vector2(0.71, 0.71), Vector2(0.38, 1)]:
		var half := s.size / 2
		half.y *= part.y
		half[2 - s.axis] *= part.x
		out.append(AABB(s.centre - half, half * 2))
	return out


# ---------- sails ----------
## How many sails each arm of a hub has, in ARM_ORDER. Never more than fit.
static func sails_of(decor: Dictionary) -> Array[int]:
	var out: Array[int] = []
	for n: Variant in JsonText.list(decor.get("sails")):
		if out.size() < MAX_ARMS and JsonText.is_num(n) and int(n) > 0: out.append(mini(int(n), MAX_LENGTH))
	return out


static func sail_count(decor: Dictionary) -> int:
	return sails_of(decor).reduce(func(sum: int, n: int) -> int: return sum + n, 0)


## The hub with one sail more: on a new arm, or on the end of its shortest arm.
## Empty when there is no room for it.
static func with_sail(hub: Dictionary, longer: bool) -> Dictionary:
	var sails := sails_of(hub)
	if longer and not sails.is_empty():
		var shortest := sails.find(sails.min())
		if sails[shortest] >= MAX_LENGTH: return {}
		sails[shortest] += 1
	elif sails.size() >= MAX_ARMS: return {}
	else: sails.append(1)
	return _rigged(hub, sails)


## The hub without the outermost sail of its longest arm. Empty when it has none.
static func without_sail(hub: Dictionary) -> Dictionary:
	var sails := sails_of(hub)
	if sails.is_empty(): return {}
	var longest := sails.rfind(sails.max())
	sails[longest] -= 1
	if sails[longest] == 0: sails.remove_at(longest)
	return _rigged(hub, sails)


static func _rigged(hub: Dictionary, sails: Array[int]) -> Dictionary:
	var s := shape_of(hub)
	var out: Dictionary = hub.duplicate(true)
	var sized := json(hub.type, s.centre, s.dir, 0.0 if sails.is_empty() else (HUB_RADIUS + sails.max()) * 2)
	out.pos = sized.pos
	out.bounds = sized.bounds
	out.sails = Array(sails)
	if sails.is_empty(): out.erase("sails")
	return out


## At least one of the two is a rotating part.
static func clash(a: Dictionary, b: Dictionary) -> bool:
	if not is_part(a.type): return clash(b, a)
	var other := is_part(b.type)
	var sa := shape_of(a)
	var sb: Shape = shape_of(b) if other else null
	if other and (sa.kind == Kind.WALKER and sb.kind == Kind.TREADWHEEL or sa.kind == Kind.TREADWHEEL and sb.kind == Kind.WALKER):
		return false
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


## The treadwheel a walker is in, or 0.
static func wheel_of(walker: Dictionary, decor: Array) -> int:
	var feet := bounds_of(walker).get_center()
	feet.y = bounds_of(walker).position.y
	for d: Variant in decor:
		if PartShape.type_of(d) == "mech_treadwheel" and worker_zone(d).has_point(feet): return PartShape.id_of(d)
	return 0


## Where someone's feet must be to work a treadwheel.
static func worker_zone(decor: Dictionary) -> AABB:
	var b := bounds_of(decor)
	var c := b.get_center()
	return AABB(Vector3(c.x - 0.6, b.position.y - 0.2, c.z - 0.6), Vector3(1.2, 1.0, 1.2))
