## Machine parts: levers, gates, timers and the doors they drive. Placed parts are
## ordinary decor entries, so ids, undo and export already work; the "logic_",
## "mech_", "elec_", "flow_", "steam_" and "trap_" prefixes keep them clear of the web version's electrical decor ids.
class_name MachineCatalog

enum Kind {
	LEVER, BUTTON, PLATE, NIGHT_SENSOR,  # inputs: a player, a pawn or the clock
	AND, OR, XOR, NOT,  # gates: any number of inputs
	LATCH, TOGGLE, DELAY, PULSE,  # memory and time
	DOOR, PORTCULLIS,  # outputs that move
	ROTATING,  # shafts, cogs and what they drive: see RotationParts
	TRIPWIRE, CHEST,  # hidden triggers
	TRAPDOOR,  # a floor that moves
	TRAP,  # strikes on a signal: see Traps
	ELECTRIC,  # joined by cables: see ElectricSim
	FLOW,  # pipes, valves and casks: see FlowSim
	LOAD,  # what a crane lifts: see Cranes
}

const TIME_STEPS: Array[float] = [0.25, 0.5, 1, 2, 5, 10]


# The saved field "face" says which surface a part turned to: "floor", "wall" or
# "ceiling". Without it a part stands upright, as in files from before it existed.
const TURNS_FLAT := Basis(Vector3.RIGHT, Vector3.FORWARD, Vector3.UP)  # front up
const TURNS_DOWN := Basis(Vector3.RIGHT, Vector3.BACK, Vector3.DOWN)  # front down
const STICKS_OUT := TURNS_DOWN  # foot on the wall behind it
const HANGS := Basis(Vector3.LEFT, Vector3.DOWN, Vector3.BACK)  # foot up, front as it was
## Made to stand on their foot; the other parts are made to hang with their back on a wall.
const STANDING: Array[String] = ["elec_battery", "elec_insulator", "elec_wire", "trap_turret", "trap_spikes", "trap_shock"]


## Local +z is the front. Wall-mounted parts sit with their back on the wall.
class MachineDef:
	var name: String
	var kind: Kind
	var size: Vector3
	var price: int
	var hint: String
	## Default seconds of a timed part; 0 = not timed.
	var time := 0.0
	## Seconds from shut to open.
	var travel := 0.0
	var has_input: bool
	var has_output: bool
	var moves: bool
	## Worked by hand.
	var usable: bool
	## Floor-only parts; everything else also goes on walls and ceilings.
	var floor_only: bool
	## State kept in the save (decor "on").
	var stored: bool
	var timed: bool


static var parts: Dictionary[String, MachineDef] = _parts()


static func _m(name: String, kind: Kind, w: float, h: float, d: float, price: int, hint: String,
		time := 0.0, travel := 0.0) -> MachineDef:
	var m := MachineDef.new()
	m.name = name
	m.kind = kind
	m.size = Vector3(w, h, d)
	m.price = price
	m.hint = hint
	m.time = time
	m.travel = travel
	m.has_input = not kind in [Kind.LEVER, Kind.BUTTON, Kind.PLATE, Kind.NIGHT_SENSOR, Kind.TRIPWIRE, Kind.CHEST, Kind.LOAD]
	m.moves = kind in [Kind.DOOR, Kind.PORTCULLIS, Kind.TRAPDOOR]
	m.has_output = not m.moves and not kind in [Kind.TRAP, Kind.ELECTRIC, Kind.LOAD]
	m.usable = kind in [Kind.LEVER, Kind.BUTTON, Kind.CHEST]
	m.floor_only = m.moves or kind in [Kind.PLATE, Kind.CHEST, Kind.LOAD]
	m.stored = kind in [Kind.LEVER, Kind.CHEST, Kind.LATCH, Kind.TOGGLE]
	m.timed = time > 0
	return m


## The rotating parts carry their own table; here they only say how they meet signals.
static func _rotating(type: String) -> MachineDef:
	var row: Dictionary = RotationParts.PARTS[type]
	var m := _m(row.name, Kind.ROTATING, row.w, row.w, row.d, row.price, row.hint)
	m.has_input = RotationParts.takes_signal(row.kind)
	m.has_output = row.kind == RotationParts.Kind.SENSOR
	m.usable = row.kind == RotationParts.Kind.CRANK
	return m


static func _parts() -> Dictionary[String, MachineDef]:
	var all: Dictionary[String, MachineDef] = {
		"logic_lever": _m("Lever", Kind.LEVER, 0.3, 0.4, 0.2, 10, "Stays where you put it."),
		"logic_button": _m("Button", Kind.BUTTON, 0.25, 0.25, 0.1, 10,
				"On for its set time after each press.", 1),
		"logic_plate": _m("Pressure plate", Kind.PLATE, 0.9, 0.06, 0.9, 15, "On while someone stands on it."),
		"logic_night": _m("Night sensor", Kind.NIGHT_SENSOR, 0.35, 0.35, 0.12, 25,
				"On at night. Invert it for day."),
		"logic_and": _m("AND gate", Kind.AND, 0.45, 0.35, 0.12, 15, "On when every input is on."),
		"logic_or": _m("OR gate", Kind.OR, 0.45, 0.35, 0.12, 15, "On when any input is on."),
		"logic_xor": _m("XOR gate", Kind.XOR, 0.45, 0.35, 0.12, 15, "On when an odd number of inputs is on."),
		"logic_not": _m("NOT gate", Kind.NOT, 0.45, 0.35, 0.12, 15, "On when no input is on."),
		"logic_latch": _m("Latch", Kind.LATCH, 0.45, 0.35, 0.12, 20,
				"Set turns it on, reset turns it off. Reset wins."),
		"logic_toggle": _m("Toggle", Kind.TOGGLE, 0.45, 0.35, 0.12, 20, "Flips each time its input turns on."),
		"logic_delay": _m("Delay", Kind.DELAY, 0.45, 0.35, 0.12, 20,
				"Follows its input once that has held for the set time.", 1),
		"logic_pulse": _m("Pulse", Kind.PULSE, 0.45, 0.35, 0.12, 20,
				"On for the set time each time its input turns on.", 1),
		"mech_door": _m("Swing door", Kind.DOOR, 1, 2, 0.1, 40, "Open while its input is on. Fits a 1 m gap.", 0, 0.6),
		"mech_portcullis": _m("Portcullis", Kind.PORTCULLIS, 2, 3, 0.12, 120,
				"Raised while its input is on. Fits a 2 m gap.", 0, 1.8),
		"logic_tripwire": _m("Tripwire", Kind.TRIPWIRE, 0.12, 0.12, 0.12, 15,
				"On while someone crosses its wire, which runs to the wall opposite, up to 6 m."),
		"logic_hidden_plate": _m("Hidden plate", Kind.PLATE, 0.9, 0.02, 0.9, 25,
				"A pressure plate that looks like the floor around it."),
		"logic_chest": _m("Rigged chest", Kind.CHEST, 0.8, 0.6, 0.5, 40, "On while its lid is open."),
		"trap_spikes": _m("Spikes", Kind.TRAP, 1, 0.02, 1, 60, "Spikes shoot out of a floor, wall or ceiling on a signal.", 2),
		"trap_darts": _m("Dart launcher", Kind.TRAP, 0.3, 0.3, 0.2, 50,
				"Shoots a dart up to 12 m on a signal.", 1),
		"trap_flame": _m("Flame jet", Kind.TRAP, 0.3, 0.3, 0.25, 80, "Breathes fire up to 3 m on a signal.", 5),
		"trap_trapdoor": _m("Trapdoor", Kind.TRAPDOOR, 1, 0.1, 1, 60,
				"Drops open while its input is on. Takes the place of the floor it is put on.", 0, 0.3),
		"mech_crate": _m("Crate", Kind.LOAD, 1, 1, 1, 15, "A crane can lift, carry and stack it."),
		"elec_battery": _m("Battery", Kind.ELECTRIC, 0.5, 0.6, 0.4, 80,
				"Stores what a dynamo makes and nobody uses. Starts full."),
		"elec_relay": _m("Relay", Kind.ELECTRIC, 0.35, 0.35, 0.15, 30,
				"Lets power through while its signal is on. Invert it to cut power on a signal."),
		"elec_insulator": _m("Insulator", Kind.ELECTRIC, 0.14, 0.2, 0.14, 5, "Leads cables round corners."),
		"elec_wire": _m("Wire", Kind.ELECTRIC, 0.5, 0.03, 0.5, 2,
				"Drag along a floor, wall or ceiling. Joins every part it touches: power between electrical parts, signals from levers and sensors to doors, traps and lights."),
		"trap_shock": _m("Shock plate", Kind.ELECTRIC, 1, 0.03, 1, 90,
				"Hurts whoever touches it while it has power. With a link, only while that is on too."),
		"trap_turret": _m("Turret", Kind.ELECTRIC, 0.5, 0.6, 0.5, 150,
				"Shoots what it sees in front of it, up to 9 m, while it has power. A link can switch it."),
	}
	all["flow_pipe"] = _m("Pipe", Kind.FLOW, 0.5, 0.5, 0.5, 4,
			"Joins on to pipes, casks and pumps beside it. Carries liquids and goods; an open end takes from a pool or pours out.")
	all["flow_valve"] = _m("Valve", Kind.FLOW, 0.5, 0.5, 0.5, 15,
			"Open until a link shuts it: then it is open only while its signal is on. Also caps a pipe.")
	all["flow_cask"] = _m("Cask", Kind.FLOW, 1, 1, 1, 30,
			"Holds 1,000 litres of a liquid or goods. Adjust picks what it starts with. Sends a signal while full.")
	all["steam_boiler"] = _m("Boiler", Kind.FLOW, 1, 1, 1, 120,
			"Makes steam for engines on its sides. Put it on a firebox or over lava, and pipe water in. Stack up to 3: each runs one more engine. If it boils dry in Play, it bursts 10 seconds later.")
	all["steam_firebox"] = _m("Firebox", Kind.FLOW, 1, 0.5, 1, 60,
			"Heats the boiler on top of it. Burns timber, which a carrying belt or pipe can bring.")
	for type: String in ["elec_battery", "elec_insulator", "elec_wire", "flow_pipe", "flow_cask", "steam_boiler", "steam_firebox"]:
		all[type].has_input = false
	for type: String in ["flow_pipe", "flow_valve", "steam_boiler", "steam_firebox"]:
		all[type].has_output = false
	for type: String in RotationParts.PARTS:
		all[type] = _rotating(type)
	return all


## Ordinary decor that a link can switch (always lit without one).
static func is_light(type: String) -> bool:
	return type == "torch" or type == "lantern"


static func next_time(t: float) -> float:
	for s in TIME_STEPS:
		if s > t + 1e-6:
			return s
	return TIME_STEPS[0]


## Takes links on a second, reset port.
static func has_reset(kind: Kind) -> bool:
	return kind == Kind.LATCH or kind == Kind.TRAP


## Null when the decor is not a machine part.
static func def_of(decor: Variant) -> MachineDef:
	return parts.get(PartShape.type_of(decor))


## Decor entry for a part. on_wall: pos is the point on the wall face and the part
## stands out from it along its yaw.
static func part_json(type: String, pos: Vector3, yaw: float, on_wall := false) -> Dictionary:
	var size := parts[type].size
	if on_wall:
		pos += Vector3(sin(yaw), 0, cos(yaw)) * size.z / 2
	var hx := (absf(cos(yaw)) * size.x + absf(sin(yaw)) * size.z) / 2
	var hz := (absf(sin(yaw)) * size.x + absf(cos(yaw)) * size.z) / 2
	return {
		"type": type, "r": 0, "pos": JsonText.xyz(pos), "yaw": yaw, "occ": [], "host": {"cells": []},
		"bounds": {
			"minx": JsonText.r4(pos.x - hx), "maxx": JsonText.r4(pos.x + hx),
			"minz": JsonText.r4(pos.z - hz), "maxz": JsonText.r4(pos.z + hz),
			"top": JsonText.r4(pos.y + size.y),
		},
	}


# ---------- floor, wall and ceiling ----------
## How a part is turned on a surface, before its yaw.
static func _turn(type: String, face: String) -> Basis:
	var stands := type in STANDING
	match face:
		"floor" when not stands and type != "logic_tripwire":  # its wire runs level
			return TURNS_FLAT
		"wall" when type in ["elec_insulator", "elec_wire", "trap_spikes", "trap_shock"]:
			return STICKS_OUT
		"ceiling" when type != "elec_battery":
			return HANGS if stands else TURNS_DOWN
	return Basis.IDENTITY


static func face_of(decor: Dictionary) -> String:
	return JsonText.text(decor.get("face"))


## Local to world for a placed part: its foot in the middle at the origin, y to its top
## and +z to its front. Not for rotating parts.
static func frame(decor: Dictionary) -> Transform3D:
	var turn := Basis(Vector3.UP, PartShape.yaw_of(decor)) * _turn(decor.type, face_of(decor))
	return Transform3D(turn, PartShape.saved_bounds(decor).get_center() - turn.y * parts[decor.type].size.y / 2)


## The thin layer a flat part lies on, in the world.
static func behind(decor: Dictionary) -> AABB:
	var s := parts[decor.type].size
	return frame(decor) * AABB(Vector3(-s.x / 2, -0.06, -s.z / 2), Vector3(s.x, 0.06, s.z))


## Decor entry for a part on a floor, wall or ceiling, turned to suit it. point: on the
## surface, at the middle of the part. On a wall yaw is the way the wall faces.
static func face_json(type: String, point: Vector3, face: String, yaw: float) -> Dictionary:
	var s := parts[type].size
	var turn := Basis(Vector3.UP, yaw) * _turn(type, face)
	var out := Vector3.UP if face == "floor" else Vector3.DOWN if face == "ceiling" else Vector3(sin(yaw), 0, cos(yaw))
	var box := Transform3D(turn, Vector3.ZERO) * AABB(-s / 2, s)
	box.position += point + out * box.size.dot(out.abs()) / 2
	var low := Vector3(box.get_center().x, box.position.y, box.get_center().z)
	return {
		"type": type, "r": 0, "pos": JsonText.xyz(low), "yaw": yaw, "face": face, "occ": [], "host": {"cells": []},
		"bounds": {
			"minx": JsonText.r4(box.position.x), "maxx": JsonText.r4(box.end.x),
			"minz": JsonText.r4(box.position.z), "maxz": JsonText.r4(box.end.z), "top": JsonText.r4(box.end.y),
		},
	}
