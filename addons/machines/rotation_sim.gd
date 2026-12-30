class_name RotationSim
extends RefCounted
## Turns machine parts into networks and works out who spins how fast.
##
## Speeds are signed rpm about the positive world axis. Each part is one rotor,
## or two for a clutch, gearshift or crane. The strongest speed any running source asks
## for drives its network; slower sources that push the same way add power.
## A network stops when its load is more than its power (overloaded), or when it
## can't turn at all (jammed): a loop with two speeds, sources that fight, or a
## part above MAX_RPM.
##
## Nothing is stepped per part: a network is solved again only when a source,
## signal or part in it changes. angle = phase + rate * time, so the GPU can
## do the spinning from two numbers per rotor.

enum State { OK, OVERLOADED, JAMMED }

const MAX_RPM := 256.0
const RATE := TAU / 60.0

class Net:
	var state := State.OK
	var why := ""          # for jams: "loop", "fight" or "fast"
	var culprit := -1      # id of the part to blame for a jam
	var load := 0.0
	var power := 0.0

var time := 0.0
## Goes up on every change. `changed` lists the rotors to redraw since it was last cleared.
var version := 0
var changed := PackedInt32Array()
var solves := 0

var ids := PackedInt32Array()
var shapes: Array[RotationParts.Shape] = []
var first := PackedInt32Array()     # part -> its first rotor
var part_of := PackedInt32Array()   # rotor -> part
var rpm := PackedFloat64Array()
var phase := PackedFloat64Array()
var nets: Array[Net] = []           # rotor -> network

var _index := {}                    # id -> part
var _edges: Array[Array] = []       # rotor -> [[to, ratio, gate part or -1, cog contact angle or NAN]]
var _group := PackedInt32Array()    # rotor -> group: everything that could ever be connected
var _groups: Array[PackedInt32Array] = []
var _dirty := {}                    # groups to solve
var _drive := PackedFloat64Array()  # share of its speed and power that wind or water gives a source
var _reverse := PackedByteArray()   # source turns the other way
var _on := PackedByteArray()        # source is running, or clutch/gearshift has a signal
var _due := {}                      # crank part -> time it stops
var _turns := PackedFloat64Array()  # millstone turns up to _since
var _since := PackedFloat64Array()
var _signal := PackedByteArray()    # what each sensor last said
var _least := PackedFloat64Array()  # sensor threshold
var _speed := PackedFloat64Array()  # of a source
var _power := PackedFloat64Array()  # of a source
var _controls := PackedInt32Array()
var _linked := {}                   # workers and engines that wait for a signal
var _walked := {}                   # treadwheel part -> the part of the worker in it
var _stepped := {}                  # treadwheels someone else walks in
var _sensors := PackedInt32Array()
var _logic_seen := -1


## world.decor and world.links. previous: the sim before an edit, so nothing jumps.
## site: where wind and water are felt; without one they have their normal strength.
func _init(decor: Array, links: Array = [], previous: RotationSim = null, site: MachineSite = null) -> void:
	if previous: time = previous.time
	for d: Variant in decor:
		if not (d is Dictionary and d.has("id") and RotationParts.is_part(d.get("type"))): continue
		var part := ids.size()
		var s := RotationParts.shape_of(d)
		var id := int(d.id)
		_index[id] = part
		ids.append(id)
		shapes.append(s)
		first.append(part_of.size())
		part_of.append(part)
		if RotationParts.has_two_shafts(s.kind): part_of.append(part)
		_reverse.append(1 if d.get("inv", false) else 0)
		_least.append(JsonText.num(d.get("rpm")))
		_speed.append(RotationParts.drive_of(d, "rpm"))
		_power.append(RotationParts.drive_of(d, "power"))
		_drive.append(NaturalPower.drive(site, id, s, _reverse[part] == 1))
		var hand := RotationParts.waits_when_linked(s.kind)
		if hand and links.any(func(l: MachineSite.LogicLink) -> bool: return l.to == id and l.port == ""): _linked[part] = true
		var on := NaturalPower.is_natural(s.kind) or hand and not _linked.has(part)
		var was: int = previous._index.get(id, -1) if previous else -1
		if was >= 0 and previous.shapes[was].kind != s.kind: was = -1
		if was >= 0:
			if not hand or _linked.has(part): on = previous._on[was]
			if s.kind == RotationParts.Kind.ENGINE: _drive[part] = previous._drive[was]
			if previous._due.has(was): _due[part] = previous._due[was]
		_on.append(1 if on else 0)
		_turns.append(previous.turns(id) if was >= 0 else 0.0)
		_since.append(time)
		_signal.append(previous._signal[was] if was >= 0 else 0)
		if RotationParts.takes_signal(s.kind) and s.kind != RotationParts.Kind.CRANE: _controls.append(part)
		if s.kind == RotationParts.Kind.SENSOR: _sensors.append(part)
	for d: Variant in decor:
		if PartShape.type_of(d) == "mech_walker":
			var wheel: int = _index.get(RotationParts.wheel_of(d, decor), -1)
			if wheel >= 0: _walked[wheel] = _index[PartShape.id_of(d)]
	_walk()
	var rotors := part_of.size()
	rpm.resize(rotors)
	phase.resize(rotors)
	_edges.resize(rotors)
	nets.resize(rotors)
	_group.resize(rotors)
	_group.fill(-1)
	for r in rotors:
		_edges[r] = []
		nets[r] = Net.new()
	_connect(links)
	_find_groups()
	_align(previous)
	for g in _groups.size(): _dirty[g] = true
	_solve_dirty()


# ---------- connections ----------
func _join(a: int, b: int, ratio: float, gate := -1, contact := NAN) -> void:
	_edges[a].append([b, ratio, gate, contact])
	_edges[b].append([a, 1.0 / ratio, gate, contact + PI])


static func _key(p: Vector3, axis: int) -> Vector4i:
	return Vector4i(roundi(p.x * 4), roundi(p.y * 4), roundi(p.z * 4), axis)


func _connect(links: Array) -> void:
	var open := {}  # shaft ends by place
	var cogs := {}
	for part in ids.size():
		var s := shapes[part]
		for e: Array in s.ends:
			var key := _key(e[0], e[1])
			var rotor: int = first[part] + e[2]
			var other: Variant = open.get(key)
			if other == null: open[key] = [rotor, e[3]]
			else: _join(other[0], rotor, other[1] * e[3])
		if s.kind == RotationParts.Kind.CLUTCH or s.kind == RotationParts.Kind.GEARSHIFT: _join(first[part], first[part] + 1, 1.0, part)
		if RotationParts.is_cog(s.kind): cogs[_key(s.centre, s.axis)] = part
	for row in Conveyors.rows_of(shapes):
		for i in row.size() - 1:
			_join(first[row[i]], first[row[i + 1]], 1.0)
	for key: Vector4i in cogs:
		var a: int = cogs[key]
		var axis := key.w
		var u := (axis + 1) % 3
		var v := (axis + 2) % 3
		var large := shapes[a].kind == RotationParts.Kind.LARGE_COG
		# Each pair once: look only towards one half of the plane.
		for step: Array in [[2, 0], [0, 2], [2, 2], [2, -2], [4, 0], [0, 4]]:
			var at := key
			at[u] += step[0]
			at[v] += step[1]
			var b: int = cogs.get(at, -1)
			if b < 0: continue
			var other_large := shapes[b].kind == RotationParts.Kind.LARGE_COG
			var diagonal: bool = step[0] != 0 and step[1] != 0
			var far: bool = absi(step[0]) + absi(step[1]) == 4 and not diagonal
			if diagonal != (large != other_large) or far != (large and other_large): continue
			var ratio := -(1.0 if large == other_large else 2.0 if large else 0.5)
			_join(first[a], first[b], ratio, -1, atan2(step[1], step[0]))
	for l: MachineSite.LogicLink in links:
		if l.port != "belt": continue
		var a: int = _index.get(l.from, -1)
		var b: int = _index.get(l.to, -1)
		if a >= 0 and b >= 0: _join(first[a], first[b], 1.0)


func _find_groups() -> void:
	for start in part_of.size():
		if _group[start] >= 0: continue
		var g := _groups.size()
		var found := PackedInt32Array([start])
		_group[start] = g
		var at := 0
		while at < found.size():
			for e: Array in _edges[found[at]]:
				if _group[e[0]] < 0:
					_group[e[0]] = g
					found.append(e[0])
			at += 1
		_groups.append(found)


## Give every rotor an angle: where it was before the edit, with cog teeth
## falling into each other's gaps.
func _align(previous: RotationSim) -> void:
	var seen := PackedByteArray()
	seen.resize(part_of.size())
	for start in part_of.size():
		if seen[start]: continue
		seen[start] = 1
		phase[start] = 0.0
		if previous:
			var was: int = previous._index.get(ids[part_of[start]], -1)
			if was >= 0 and previous.shapes[was].kind == shapes[part_of[start]].kind:
				phase[start] = previous.angle(previous.first[was] + start - first[part_of[start]])
		var queue := PackedInt32Array([start])
		while not queue.is_empty():
			var a := queue[-1]
			queue.resize(queue.size() - 1)
			for e: Array in _edges[a]:
				var b: int = e[0]
				if seen[b] or e[2] >= 0: continue
				seen[b] = 1
				if is_nan(e[3]): phase[b] = phase[a] * e[1]
				else:
					var na := teeth(shapes[part_of[a]].kind)
					var nb := teeth(shapes[part_of[b]].kind)
					var tooth: float = na * (e[3] - phase[a]) / TAU
					phase[b] = e[3] + PI - (0.5 - tooth) * TAU / nb
				phase[b] = fposmod(phase[b], TAU)
				queue.append(b)


static func teeth(kind: RotationParts.Kind) -> int:
	return 16 if kind == RotationParts.Kind.LARGE_COG else 8


# ---------- solving ----------
func _solve_dirty() -> void:
	if _dirty.is_empty(): return
	var todo := _dirty.keys()
	_dirty.clear()
	for g: int in todo: _solve(_groups[g])
	version += 1


func _solve(group: PackedInt32Array) -> void:
	solves += 1
	var ratio := {}
	for start in group:
		if ratio.has(start): continue
		var net := Net.new()
		ratio[start] = 1.0
		var members := PackedInt32Array([start])
		var at := 0
		while at < members.size():
			var a := members[at]
			at += 1
			for e: Array in _edges[a]:
				var r: float = ratio[a] * e[1]
				if e[2] >= 0 and _on[e[2]]:
					if shapes[e[2]].kind == RotationParts.Kind.CLUTCH: continue
					r = -r
				if not ratio.has(e[0]):
					ratio[e[0]] = r
					members.append(e[0])
				elif absf(ratio[e[0]] - r) > absf(r) * 1e-6:
					_jam(net, "loop", e[0])
		# The strongest source sets the speed.
		var drive := 0.0
		for r in members:
			var want := _asked(r)
			if want == 0.0: continue
			want /= ratio[r]
			if drive != 0.0 and signf(want) != signf(drive): _jam(net, "fight", r)
			if absf(want) > absf(drive): drive = want
			net.power += _given(part_of[r])
		var fastest := members[0]
		for r in members:
			net.load += RotationParts.PARTS[shapes[part_of[r]].type].get("load", 0.0) * absf(drive * ratio[r])
			if absf(ratio[r]) > absf(ratio[fastest]): fastest = r
		if absf(drive * ratio[fastest]) > MAX_RPM: _jam(net, "fast", fastest)
		if net.state == State.OK and net.load > net.power + 1e-6: net.state = State.OVERLOADED
		if net.state != State.OK: drive = 0.0
		for r in members: _set_speed(r, drive * ratio[r], net)


func _jam(net: Net, why: String, rotor: int) -> void:
	if net.state == State.JAMMED: return
	net.state = State.JAMMED
	net.why = why
	net.culprit = ids[part_of[rotor]]


## Speed a running source wants, 0 for everything else.
func _asked(rotor: int) -> float:
	var part := part_of[rotor]
	var s := shapes[part]
	if not (_on[part] and RotationParts.is_source(s.kind)): return 0.0
	if s.kind == RotationParts.Kind.HUB and s.sails.is_empty(): return 0.0
	return _speed[part] * _drive[part] * s.dir[s.axis] * (-1.0 if _reverse[part] else 1.0)


## Power grows with the speed, so stronger wind never overloads what turned before.
func _given(part: int) -> float:
	var s := shapes[part]
	var power := _power[part] * absf(_drive[part])
	if s.kind != RotationParts.Kind.HUB: return power
	return power * s.sails.reduce(func(sum: int, n: int) -> int: return sum + n, 0)


## Blocks, ground or liquid changed around the machines.
func feel(site: MachineSite) -> void:
	for part in ids.size():
		if not NaturalPower.is_natural(shapes[part].kind): continue
		var now := NaturalPower.drive(site, ids[part], shapes[part], _reverse[part] == 1)
		if now == _drive[part]: continue
		_drive[part] = now
		_dirty[_group[first[part]]] = true
	_solve_dirty()


## Steam reaches an engine: a share of its speed and power, 0 for none.
func set_steam(id: int, share: float) -> void:
	var part: int = _index.get(id, -1)
	if part < 0 or _drive[part] == share: return
	_drive[part] = share
	_dirty[_group[first[part]]] = true
	_solve_dirty()


## Does it run, as far as its signal goes?
func is_on(id: int) -> bool:
	return _index.has(id) and _on[_index[id]] == 1


func _set_speed(rotor: int, speed: float, net: Net) -> void:
	var old := nets[rotor]
	nets[rotor] = net
	if speed == rpm[rotor]:
		if old.state != net.state or old.culprit != net.culprit: changed.append(rotor)
		return
	var part := part_of[rotor]
	_turns[part] += absf(rpm[rotor]) / 60.0 * (time - _since[part])
	_since[part] = time
	phase[rotor] = fposmod(angle(rotor) - speed * RATE * time, TAU)
	rpm[rotor] = speed
	changed.append(rotor)


# ---------- running ----------
## logic: the signal sim, or null. Needs `version`, signal_of(id), set_sensor(id, on).
func update(dt: float, logic: Object = null) -> void:
	time += dt
	if time > 1800.0: _rebase()
	for part: int in _due.keys():
		if _due[part] <= time:
			_due.erase(part)
			_run(part, false)
	if logic and logic.version != _logic_seen:
		_logic_seen = logic.version
		for part in _controls:
			var kind := shapes[part].kind
			var hand := RotationParts.waits_when_linked(kind)
			_run(part, hand and not _linked.has(part) or logic.signal_of(ids[part]))
		_walk()
	_solve_dirty()
	if logic:
		for part in _sensors:
			var on := 1 if absf(rpm[first[part]]) > maxf(0.0, _least[part] - 0.01) else 0
			if on != _signal[part]:
				_signal[part] = on
				logic.set_sensor(ids[part], on == 1)


## Keep the clock small, so the shader's 32-bit angles stay exact.
func _rebase() -> void:
	for r in rpm.size(): phase[r] = fposmod(angle(r), TAU)
	for part in ids.size():
		_turns[part] = turns(ids[part])
		_since[part] = 0.0
	for part: int in _due: _due[part] -= time
	time = 0.0
	for r in rpm.size(): changed.append(r)
	version += 1


func _run(part: int, on: bool) -> void:
	if (_on[part] == 1) == on: return
	_on[part] = 1 if on else 0
	if not _groups.is_empty(): _dirty[_group[first[part]]] = true


## Turn a crank. False for anything else.
func use(id: int) -> bool:
	var part: int = _index.get(id, -1)
	if part < 0 or shapes[part].kind != RotationParts.Kind.CRANK: return false
	_due[part] = time + RotationParts.CRANK_SECONDS
	_run(part, true)
	return true


## Someone is, or is no longer, walking in a treadwheel.
func set_worked(id: int, on: bool) -> void:
	var part: int = _index.get(id, -1)
	if part < 0 or shapes[part].kind != RotationParts.Kind.TREADWHEEL: return
	if on: _stepped[part] = true
	else: _stepped.erase(part)
	_run(part, on or _walked.has(part) and _on[_walked[part]] == 1)


## Treadwheels with a worker in them turn while that worker walks.
func _walk() -> void:
	for wheel: int in _walked: _run(wheel, _stepped.has(wheel) or _on[_walked[wheel]] == 1)


# ---------- questions ----------
## A RotationParts.Kind, or -1 for anything that doesn't turn.
func kind_of(id: int) -> int:
	return shapes[_index[id]].kind if _index.has(id) else -1


func angle(rotor: int) -> float:
	return phase[rotor] + rpm[rotor] * RATE * time


## Share of its normal speed that wind or water gives a source; below 0 turns it round.
func drive_of(id: int) -> float:
	return _drive[_index[id]] if _index.has(id) else 0.0


## side 1 is the + end of a clutch or gearshift.
func speed_of(id: int, side := 0) -> float:
	return rpm[first[_index[id]] + side] if _index.has(id) else 0.0


func net_of(id: int, side := 0) -> Net:
	return nets[first[_index[id]] + side] if _index.has(id) else null


## Full turns a part has made since it was placed or loaded.
func turns(id: int) -> float:
	if not _index.has(id): return 0.0
	var part: int = _index[id]
	return _turns[part] + absf(rpm[first[part]]) / 60.0 * (time - _since[part])


## One line for the hint bar.
func describe(id: int) -> String:
	if not _index.has(id): return ""
	var net := net_of(id)
	var part: int = _index[id]
	var title: String = RotationParts.PARTS[shapes[part].type].name
	if shapes[part].kind == RotationParts.Kind.WALKER:
		return "%s: %s." % [title, "walking" if _on[part] else "resting until the signal comes"]
	if shapes[part].kind == RotationParts.Kind.ENGINE and not _on[part]:
		return "%s: shut off until the signal comes." % title
	if shapes[part].kind == RotationParts.Kind.WORKER and not _on[part]:
		return "%s: resting until the signal comes." % title
	var note := " " + NaturalPower.note(shapes[part], _drive[part]) if NaturalPower.is_natural(shapes[part].kind) else ""
	match net.state:
		State.OVERLOADED: return "%s: overloaded, needs %d power and has %d." % [title, ceili(net.load), int(net.power)]
		State.JAMMED:
			return "%s: jammed. %s" % [title, {
				"loop": "Parts in this loop need two different speeds.",
				"fight": "Two sources turn against each other. Reverse one with Adjust.",
				"fast": "A part would pass %d rpm." % int(MAX_RPM)}[net.why]]
	if net.power == 0.0: return "%s: still.%s" % [title, note if note != "" or shapes[part].kind == RotationParts.Kind.ENGINE else " Nothing is driving it."]
	return "%s: %s rpm, using %d of %d power.%s" % [title, String.num(absf(speed_of(id)), 1), ceili(net.load), int(net.power), note]
