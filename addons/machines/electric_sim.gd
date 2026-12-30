## A small electrical system: dynamos make power, cables carry it, batteries store it,
## relays switch it, and shock floors and turrets use it. Everything joined by cables
## (and closed relays) is one network. A network is worked out only when a dynamo,
## switch or cable in it changes; until then a battery's charge is a straight line, so
## a frame costs one comparison per network. No scene nodes.
class_name ElectricSim

enum State { IDLE, OK, SHORT }  ## nothing asked for, enough power, too little

const MAX_CABLE := 10.0
const DYNAMO := 2.0  ## power per rpm
const CAPACITY := 300.0  ## of a battery: power times seconds
const RESTART := 0.1  ## a drained network starts again at this much charge

## power: what a part draws while it is switched on.
const PARTS := {
	"mech_dynamo": {}, "elec_battery": {}, "elec_relay": {}, "elec_insulator": {}, "elec_wire": {},
	"trap_shock": {power = 4.0}, "trap_turret": {power = 4.0},
}


class Net:
	var state := State.IDLE
	var supply := 0.0
	var demand := 0.0
	var charge := 0.0  ## at time `since`
	var room := 0.0  ## all its batteries together
	var since := 0.0
	var flow := 0.0  ## charge a second
	var due := INF  ## when a battery runs dry or a drained net can start again
	var members := PackedInt32Array()


var time := 0.0
var version := 0  ## goes up on every change
var solves := 0
var ids := PackedInt32Array()
var types := PackedStringArray()
var nets: Array[Net] = []

var _index := {}
var _wires: Array[PackedInt32Array] = []
var _on := PackedByteArray()  # switched on by its signal, or without one
var _supply := PackedFloat64Array()
var _charge := PackedFloat64Array()
var _net_of: Array[Net] = []
var _turning_seen := -1
var _logic_seen := -1


static func is_part(type: Variant) -> bool:
	return type is String and PARTS.has(type)


## Why two parts can't share a cable; "" when they can.
static func cable_problem(a: Dictionary, b: Dictionary) -> String:
	if not is_part(b.type):
		return "A cable runs between electrical parts"
	if terminal(a).distance_to(terminal(b)) > MAX_CABLE:
		return "A cable reaches %d m at most" % int(MAX_CABLE)
	return ""


## Where cables join a part.
static func terminal(decor: Dictionary) -> Vector3:
	var box := PartShape.saved_bounds(decor)
	if MachineCatalog.face_of(decor) != "" and not RotationParts.is_part(decor.type):
		if decor.type == "elec_battery" and decor.face == "ceiling":  # its top is out of reach
			return Vector3(box.get_center().x, box.position.y + 0.03, box.get_center().z)
		return MachineCatalog.frame(decor) * Vector3(0, MachineCatalog.parts[decor.type].size.y - 0.03, 0)
	return Vector3(box.get_center().x, box.end.y - 0.03, box.get_center().z)


## previous: the sim before an edit, so batteries keep their charge. New ones are full.
func _init(decor: Array, links: Array = [], previous: ElectricSim = null) -> void:
	if previous != null:
		time = previous.time
		previous._bank()
	for d: Variant in decor:
		var type := PartShape.type_of(d)
		if not is_part(type):
			continue
		var id := PartShape.id_of(d)
		var was: int = previous._index.get(id, -1) if previous != null else -1
		if was >= 0 and previous.types[was] != type:
			was = -1
		_index[id] = ids.size()
		ids.append(id)
		types.append(type)
		_wires.append(PackedInt32Array())
		_on.append(previous._on[was] if was >= 0 else 1)
		_supply.append(previous._supply[was] if was >= 0 else 0.0)
		_charge.append(previous._charge[was] if was >= 0 else CAPACITY if type == "elec_battery" else 0.0)
	for l: MachineSite.LogicLink in links:
		if l.port == "cable" and _index.has(l.from) and _index.has(l.to):
			_wires[_index[l.from]].append(_index[l.to])
			_wires[_index[l.to]].append(_index[l.from])
	_net_of.resize(ids.size())
	_solve(previous)


## Write each network's charge back to its batteries, evenly.
func _bank() -> void:
	for net in nets:
		var full := charge_of(net) / net.room if net.room > 0 else 0.0
		for i in net.members:
			if types[i] == "elec_battery":
				_charge[i] = full * CAPACITY


func _solve(previous: ElectricSim = null) -> void:
	solves += 1
	version += 1
	var was_short := {}
	var before := previous if previous != null else self
	for net in before.nets:
		if net.state == State.SHORT:
			for i in net.members:
				was_short[before.ids[i]] = true
	if previous == null:
		_bank()
	nets.clear()
	var seen := PackedByteArray()
	seen.resize(ids.size())
	for start in ids.size():
		if seen[start]:
			continue
		seen[start] = 1
		var net := Net.new()
		net.since = time
		var starved := false
		net.members.append(start)
		var at := 0
		while at < net.members.size():
			var a := net.members[at]
			at += 1
			_net_of[a] = net
			starved = starved or was_short.has(ids[a])
			net.supply += _supply[a]
			net.charge += _charge[a]
			if types[a] == "elec_battery":
				net.room += CAPACITY
			if _on[a]:
				net.demand += PARTS[types[a]].get("power", 0.0)
			for b in _wires[a]:
				if not seen[b] and not _open(a) and not _open(b):
					seen[b] = 1
					net.members.append(b)
		nets.append(net)
		_settle(net, starved)


## An open relay lets nothing through.
func _open(i: int) -> bool:
	return types[i] == "elec_relay" and not _on[i]


func _settle(net: Net, starved: bool) -> void:
	var enough := net.supply >= net.demand - 1e-6
	var start := net.room * RESTART if starved else 0.0
	var runs := enough or net.charge > start + 1e-6
	net.state = State.IDLE if net.demand == 0 else State.OK if runs else State.SHORT
	net.flow = net.supply - (net.demand if net.state == State.OK else 0.0)
	net.due = INF
	if net.state == State.OK and net.flow < 0:
		net.due = time + net.charge / -net.flow
	elif net.state == State.SHORT and net.flow > 0 and net.room > 0:
		net.due = time + (net.room * RESTART - net.charge) / net.flow + 0.01


func charge_of(net: Net) -> float:
	return clampf(net.charge + net.flow * (time - net.since), 0, net.room)


## turning: speeds of the dynamos. logic: switches relays and traps; null = all on.
func update(dt: float, turning: RotationSim = null, logic: LogicSim = null) -> void:
	time += dt
	var changed := false
	if turning != null and turning.version != _turning_seen:
		_turning_seen = turning.version
		for i in ids.size():
			if types[i] == "mech_dynamo":
				var power: float = DYNAMO * absf(turning.speed_of(ids[i]))
				if power != _supply[i]:
					_supply[i] = power
					changed = true
	if logic != null and logic.version != _logic_seen:
		_logic_seen = logic.version
		for i in ids.size():
			var on := 1 if logic.switched_on(ids[i]) else 0
			if on != _on[i]:
				_on[i] = on
				changed = true
	for net in nets:
		if net.due <= time:
			changed = true
			net.charge = charge_of(net)
			net.since = time
			net.due = INF
			if net.state == State.OK:
				net.charge = 0.0  # dry
				net.state = State.SHORT
	if changed:
		_solve()


# ---------- questions ----------
func net_of(id: int) -> Net:
	return _net_of[_index[id]] if _index.has(id) else null


## Is this part switched on, with power to run it?
func live(id: int) -> bool:
	var net := net_of(id)
	return net != null and _on[_index[id]] == 1 and (net.state == State.OK
			or net.state == State.IDLE and (net.supply > 0 or charge_of(net) > 0))


## 0 to 1.
func fullness(id: int) -> float:
	var net := net_of(id)
	return charge_of(net) / net.room if net != null and net.room > 0 else 0.0


## One line for the hint bar.
func describe(id: int) -> String:
	var net := net_of(id)
	if net == null:
		return ""
	var i: int = _index[id]
	if _wires[i].is_empty():
		return "%s: not connected. Run wire up to it, or link it to another electrical part." % MachineCatalog.parts[types[i]].name
	var text := "%s: its network makes %d power and uses %d." % [MachineCatalog.parts[types[i]].name,
			roundi(net.supply), roundi(net.demand)]
	if net.room > 0:
		text += " Batteries %d%% full." % roundi(fullness(id) * 100)
	if net.state == State.SHORT:
		text += " Not enough: everything on it is off."
	if not _on[i]:
		text += " Switched off by its signal."
	return text
