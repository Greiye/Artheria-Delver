## Runs the on/off signals between machine parts, 20 steps a second with one step of
## delay per gate: every gate reads the outputs of the step before, so feedback loops
## become clocks and can never hang. Only parts whose inputs changed, or whose timer
## ran out, are worked out, so an idle circuit costs nothing.
class_name LogicSim

const STEP_SECONDS := 0.05


enum Phase { READY, WARNING, STRIKING, SPENT }


class Part:
	var id: int
	var type: String
	var def: MachineCatalog.MachineDef  ## null = a light
	var kind := -1
	var json: Dictionary
	# Indices into _parts.
	var inputs: Array[int] = []
	var resets: Array[int] = []
	var outs: Array[int] = []
	var invert: bool
	var time: float
	var travel: float  ## seconds from shut to open
	var state: bool  ## before inversion
	var output: bool
	var was_on: bool  ## the input a step ago
	var due := -1  ## step at which the running timer ends
	var open := 0.0  ## 0 shut to 1 open
	var driven := -1.0  ## how far a winch holds it open; -1 = no rope, signals move it
	var by_hand: bool  ## pushed the other way than its signal would have it
	var blocked: bool
	var phase := Phase.READY  ## of a trap
	var strikes := 0
	var box: AABB


var _parts: Array[Part] = []
var _index: Dictionary[int, int] = {}
var _dirty: Dictionary[int, bool] = {}
var _timers: Dictionary[int, Array] = {}  # step: parts
var _moving: Dictionary[int, bool] = {}
var _step := 0
var _acc := 0.0
var _night: bool

## Parts worked out so far, for the tests and the readout.
var evaluations := 0
## Goes up whenever a visible signal or light changes.
var version := 0
## Ids of doors that are part-way.
var moving: Array:
	get: return _moving.keys().map(func(i: int) -> int: return _parts[i].id)


## previous is the sim before an edit; its running state carries over. links: instead of
## the site's own, see Wires.
func _init(world: MachineSite, night := false, previous: LogicSim = null, links: Variant = null) -> void:
	_night = night
	if previous != null:
		_step = previous._step
		_acc = previous._acc
	for d: Variant in world.decor:
		var def := MachineCatalog.def_of(d)
		if def == null and not MachineCatalog.is_light(PartShape.type_of(d)):
			continue
		if def != null and not def.has_input and not def.has_output:
			continue  # shafts and cogs know nothing of signals
		var p := Part.new()
		p.id = PartShape.id_of(d)
		p.type = d.type
		p.def = def
		p.json = d
		p.invert = _flag(d, "inv")
		p.box = PartShape.saved_bounds(d)
		if def != null:
			p.kind = def.kind
			p.time = JsonText.num(d.get("time"))
			if p.time <= 0:
				p.time = def.time
			p.travel = JsonText.num(d.get("travel"))
			if p.travel <= 0:
				p.travel = def.travel
			p.state = def.stored and _flag(d, "on")
			if def.kind == MachineCatalog.Kind.TRAP:
				p.time = Traps.rearm_of(d)
		_index[p.id] = _parts.size()
		_parts.append(p)
	for l: MachineSite.LogicLink in world.links if links == null else links:
		if l.port == "rope" and _index.has(l.to):
			_parts[_index[l.to]].driven = 0.0
		if not _index.has(l.from) or not _index.has(l.to) or not l.port in ["", "reset"]:
			continue
		var to := _parts[_index[l.to]]
		(to.resets if l.port == "reset" else to.inputs).append(_index[l.from])
		_parts[_index[l.from]].outs.append(_index[l.to])
	var carried := {}
	for i in _parts.size():
		var p := _parts[i]
		if previous != null and previous._index.has(p.id):
			var q := previous._parts[previous._index[p.id]]
			if q.type == p.type:
				carried[i] = true
				if p.def == null or not p.def.stored:
					p.state = q.state
				p.was_on = q.was_on
				p.open = q.open
				if p.driven >= 0:
					p.driven = q.open
				p.due = q.due
				p.blocked = q.blocked
				p.by_hand = q.by_hand and _swings_by_hand(p)
				p.phase = q.phase
				p.strikes = q.strikes
				if p.phase == Phase.SPENT and p.due < 0 and p.time > 0:
					p.phase = Phase.READY  # was set to fire once, no longer is
				if p.due >= 0:
					_wake(i, p.due)
		p.output = p.state != p.invert
	_settle(carried)


static func _flag(d: Dictionary, key: String) -> bool:
	return d.get(key) is bool and d[key]


## Loading must not look like someone pulled a lever: let plain gates reach a steady
## state first, then arm the parts that react to a change. New doors start where
## their input says.
func _settle(carried: Dictionary) -> void:
	const Kind := MachineCatalog.Kind
	var queue := range(_parts.size())
	for guard in _parts.size() + 2:
		var changed := []
		for i: int in queue:
			var p := _parts[i]
			var s := p.state
			match p.kind:
				Kind.AND, Kind.OR, Kind.XOR, Kind.NOT: s = _gate(p)
				Kind.NIGHT_SENSOR: s = _night
				Kind.DELAY when not carried.has(i): s = _any(p.inputs)
			if s != p.state:
				p.state = s
				changed.append(i)
		var next := {}
		for i: int in changed:
			_parts[i].output = _parts[i].state != _parts[i].invert
			for o in _parts[i].outs:
				next[o] = true
		if next.is_empty():
			break
		queue = next.keys()
	for i in _parts.size():
		var p := _parts[i]
		if not carried.has(i):
			p.was_on = _any(p.inputs)
		if _follows(p):
			p.state = _any(p.inputs)
			p.output = p.state != p.invert
			if p.def != null and p.def.moves:
				if not carried.has(i):
					p.open = _target(p)
				if p.open != _target(p):
					_moving[i] = true
		_dirty[i] = true


# ---------- questions ----------
func count() -> int:
	return _parts.size()


func _find(id: int) -> Part:
	return _parts[_index[id]] if _index.has(id) else null


## The signal a part sends; for doors and lights, the one it receives.
func signal_of(id: int) -> bool:
	var p := _find(id)
	return p != null and (p.output if p.def != null and p.def.has_output else p.state)


## A torch or lantern burns unless a link holds it off.
func light_on(id: int) -> bool:
	var p := _find(id)
	return p == null or p.inputs.is_empty() or p.state


## Parts that work without a link, and with one only while it is on.
func switched_on(id: int) -> bool:
	var p := _find(id)
	return p == null or p.inputs.is_empty() or p.output


func openness(id: int) -> float:
	var p := _find(id)
	return p.open if p != null else 0.0


func time_of(id: int) -> float:
	var p := _find(id)
	return p.time if p != null else 0.0


## What a trap is doing: a Phase.
func phase_of(id: int) -> Phase:
	var p := _find(id)
	return p.phase if p != null else Phase.READY


## How often a trap has struck.
func strikes_of(id: int) -> int:
	var p := _find(id)
	return p.strikes if p != null else 0


## Boxes of the doors a body can't get through right now, by id.
func shut_doors() -> Dictionary[int, AABB]:
	var shut: Dictionary[int, AABB] = {}
	for p in _parts:
		if p.def != null and p.def.moves and p.open < 0.9 and p.kind != MachineCatalog.Kind.TRAPDOOR:
			shut[p.id] = p.box
	return shut


## Space that must be clear before a door may shut: a swing door needs its whole arc,
## a portcullis only the ground under it.
func clear_zone(id: int) -> AABB:
	var p := _find(id)
	if p == null or p.def == null or not p.def.moves:
		return PartShape.NONE
	if p.kind == MachineCatalog.Kind.TRAPDOOR:  # the lid swings up through the hole
		return AABB(p.box.position - Vector3(0, 1.7, 0), p.box.size + Vector3(0, 1.7, 0))
	var pad := p.def.size.x if p.kind == MachineCatalog.Kind.DOOR else 0.3
	return AABB(p.box.position - Vector3(pad, 0, pad), p.box.size + Vector3(2 * pad, 0, 2 * pad))


# ---------- from outside ----------
## A swing door that nothing is linked to is opened and shut by hand.
static func _swings_by_hand(p: Part) -> bool:
	return p.kind == MachineCatalog.Kind.DOOR and p.inputs.is_empty()


func swings_by_hand(id: int) -> bool:
	var p := _find(id)
	return p != null and _swings_by_hand(p)


func is_by_hand(id: int) -> bool:
	var p := _find(id)
	return p != null and p.by_hand


## Is it open, or on its way there?
func opens(id: int) -> bool:
	var p := _find(id)
	return p != null and _target(p) > 0


## Doors opened by hand go back to how they were.
func let_go() -> void:
	for i in _parts.size():
		if _parts[i].by_hand:
			_parts[i].by_hand = false
			_moving[i] = true


## Pull a lever, press a button, open or shut a chest or a door nothing is linked to.
## False for anything else.
func use(id: int) -> bool:
	var p := _find(id)
	if p != null and _swings_by_hand(p):
		p.by_hand = not p.by_hand
		_moving[_index[id]] = true
		return true
	if p == null or p.def == null or not p.def.usable:
		return false
	if p.def.stored:
		_set_state(_index[id], not p.state)
	else:
		_set_state(_index[id], true)
		_arm(_index[id])
	return true


## Someone is, or is no longer, on a pressure plate or in a tripwire.
func set_pressed(id: int, on: bool) -> void:
	if _index.has(id) and _find(id).kind in [MachineCatalog.Kind.PLATE, MachineCatalog.Kind.TRIPWIRE]:
		_set_state(_index[id], on)


## A speed sensor's shaft turns, or no longer does. RotationSim calls this.
func set_sensor(id: int, on: bool) -> void:
	if _index.has(id) and _find(id).kind in [MachineCatalog.Kind.ROTATING, MachineCatalog.Kind.FLOW] and _find(id).def.has_output:
		_set_state(_index[id], on)


func set_night(night: bool) -> void:
	if _night == night:
		return
	_night = night
	for i in _parts.size():
		if _parts[i].kind == MachineCatalog.Kind.NIGHT_SENSOR:
			_set_state(i, night)


## A winch holds a portcullis this far open.
func set_driven(id: int, open: float) -> void:
	var p := _find(id)
	if p != null and p.driven >= 0:
		p.driven = open
		p.open = open


## Someone stands in the door's clear zone: it will not shut on them.
func set_blocked(id: int, blocked: bool) -> void:
	var p := _find(id)
	if p == null or p.def == null or not p.def.moves or p.blocked == blocked:
		return
	p.blocked = blocked
	if p.open != _target(p):
		_moving[_index[id]] = true


# ---------- time ----------
func update(dt: float) -> void:
	_acc = minf(_acc + dt, 0.5)  # after a hitch, skip ahead rather than spiral
	while _acc >= STEP_SECONDS - 1e-9:
		_acc -= STEP_SECONDS
		step()
	if not _moving.is_empty():
		_move(dt)


func step() -> void:
	_step += 1
	if _timers.has(_step):
		for i: int in _timers[_step]:
			if _parts[i].due == _step:  # else re-armed or cancelled
				_dirty[i] = true
		_timers.erase(_step)
	if _dirty.is_empty():
		return
	var work := _dirty.keys()
	_dirty.clear()
	var states := work.map(_evaluate)
	evaluations += work.size()
	for i in work.size():
		_set_state(work[i], states[i])


func _move(dt: float) -> void:
	for i: int in _moving.keys():
		var p := _parts[i]
		var target := _target(p)
		if target < p.open and p.blocked:
			if p.kind == MachineCatalog.Kind.TRAPDOOR:
				target = 1.0  # let them fall, not stand on a half-open lid
			else:  # hold still where it is
				_moving.erase(i)
				continue
		var falls := target < p.open and p.kind == MachineCatalog.Kind.PORTCULLIS
		p.open = move_toward(p.open, target, dt / p.travel * (3 if falls else 1))
		if p.open == target:
			_moving.erase(i)


func _any(inputs: Array[int]) -> bool:
	for i in inputs:
		if _parts[i].output:
			return true
	return false


func _gate(p: Part) -> bool:
	var on := 0
	for i in p.inputs:
		if _parts[i].output:
			on += 1
	match p.kind:
		MachineCatalog.Kind.AND: return on > 0 and on == p.inputs.size()
		MachineCatalog.Kind.OR: return on > 0
		MachineCatalog.Kind.XOR: return on % 2 == 1
	return on == 0


## Lights, doors and whatever else only takes a signal.
static func _follows(p: Part) -> bool:
	return p.def == null or not p.def.has_output and p.kind != MachineCatalog.Kind.TRAP


static func _target(p: Part) -> float:
	if p.driven >= 0:
		return p.driven
	return 1.0 if p.output != p.by_hand else 0.0  # inverted: open until the signal comes


func _wake(i: int, at: int) -> void:
	if not _timers.has(at):
		_timers[at] = []
	_timers[at].append(i)


func _arm(i: int, seconds := -1.0) -> void:
	if seconds < 0:
		seconds = _parts[i].time
	_parts[i].due = _step + maxi(1, roundi(seconds / STEP_SECONDS))
	_wake(i, _parts[i].due)


## Ready, a warning, the strike, then spent until the time is up or a reset comes.
## Still on by then, it goes again. A reset that stays on keeps it safe.
func _run_trap(i: int, on: bool, due: bool) -> bool:
	var p := _parts[i]
	var row: Dictionary = Traps.TABLE[p.type]
	if due:
		p.due = -1
		match p.phase:
			Phase.WARNING:
				p.phase = Phase.STRIKING
				p.strikes += 1
				_arm(i, row.hold)
			Phase.STRIKING:
				p.phase = Phase.SPENT
				if p.time > 0:
					_arm(i, p.time)
			Phase.SPENT:
				p.phase = Phase.READY
	var reset := _any(p.resets)
	if reset and p.phase == Phase.SPENT:
		p.phase = Phase.READY
		p.due = -1
	if on and not reset and p.phase == Phase.READY:
		p.phase = Phase.WARNING
		_arm(i, row.warn)
	return p.phase == Phase.STRIKING


func _evaluate(i: int) -> bool:
	const Kind := MachineCatalog.Kind
	var p := _parts[i]
	if p.kind >= Kind.AND and p.kind <= Kind.NOT:
		return _gate(p)
	if _follows(p):
		return _any(p.inputs)
	var on := p.def.has_input and _any(p.inputs)
	var rising := on and not p.was_on
	var due := p.due >= 0 and p.due <= _step
	p.was_on = on
	match p.kind:
		Kind.LATCH:
			return not _any(p.resets) and (on or p.state)
		Kind.TOGGLE:
			return p.state != rising
		Kind.DELAY:
			if on == p.state:
				p.due = -1
			elif due:
				p.due = -1
				return on
			elif p.due < 0:
				_arm(i)
		Kind.PULSE:
			if rising:
				_arm(i)
				return true
			if due:
				p.due = -1
				return false
		Kind.BUTTON:
			if due:
				p.due = -1
				return false
		Kind.TRAP:
			return _run_trap(i, on, due)
	return p.state  # lever, plate, sensor: set from outside


func _set_state(i: int, state: bool) -> void:
	var p := _parts[i]
	if p.state == state:
		return
	p.state = state
	p.output = state != p.invert
	version += 1
	if p.def != null:
		if p.def.stored:
			p.json["on"] = state  # saved, but not an undo step
		if p.def.moves:
			_moving[i] = true
	for o in p.outs:
		_dirty[o] = true
