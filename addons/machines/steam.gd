## Boilers, what heats them and the engines on their sides.
##
## Boilers on top of one another are one, with a layer of water each (FlowSim.stacks). It
## makes steam while it has water and stands on burning timber or over lava. Steam for one
## engine a boiler; more engines share it, and turn slower.
##
## While goods move (Play), engines use up water and timber. A boiler that ran dry over a
## fire whistles, and bursts unless water comes in time. Otherwise it runs on what it
## starts with. Looks four times a second. No scene nodes.
class_name Steam

enum State { COLD, EMPTY, RUNNING, DRY, BURST }

const BOILER := "steam_boiler"
const FIREBOX := "steam_firebox"
const MOST := 3  ## boilers in a stack
const LOOK := 0.25  ## seconds
const WATER := 0.005  ## cubic metres a second for an engine at full power
const TIMBER := 0.0025
const FUSE := 10.0  ## seconds from dry to burst
const BLAST := 2.5  ## metres
const HIT := 60.0


class Boiler:
	var ids: PackedInt32Array  ## of the stack, lowest first
	var box: AABB
	var water: Vessel
	var fuel: Vessel  ## of the firebox under it, or null
	var engines := PackedInt32Array()
	var lava := false
	var state := State.COLD
	var dry := 0.0  ## seconds since the water ran out

	func is_hot() -> bool:
		return lava or fuel != null and fuel.volume > 0


var boilers: Array[Boiler] = []
var _turning: RotationSim
var _flow: FlowSim
var _site: MachineSite
var _boiler_of := {}  # id of a boiler or engine: Boiler
var _parts := {}  # id: entry of a boiler
var _uses: bool  # water and timber
var _ran := false
var _due := 0.0


## previous: from before an edit, which carries on.
func _init(turning: RotationSim = null, flow: FlowSim = null, site: MachineSite = null, previous: Steam = null) -> void:
	_turning = turning
	_flow = flow
	_site = site
	if flow == null:
		return
	# A game doesn't run the pools that pipes draw from yet, so nothing runs dry there.
	_uses = not site is BakedSite
	for d: Variant in site.decor:
		if PartShape.type_of(d) == BOILER:
			_parts[PartShape.id_of(d)] = d
	for stack in flow.stacks:
		var boiler := Boiler.new()
		boilers.append(boiler)
		boiler.ids = stack
		boiler.water = flow.intake(stack[0])[0]
		for id in stack:
			_boiler_of[id] = boiler
			var own := PartShape.saved_bounds(_parts[id])
			boiler.box = own if id == stack[0] else boiler.box.merge(own)
		for at in _under(_parts[stack[0]]):
			var id := flow.store_at(FlowParts.cell_at(at))
			if id > 0 and PartShape.type_of(site.part(id)) == FIREBOX:
				boiler.fuel = flow.intake(id)[0]
				break
		if flow.running and previous != null and previous._boiler_of.has(stack[0]):
			var was: Boiler = previous._boiler_of[stack[0]]
			boiler.state = was.state
			boiler.dry = was.dry
	for part in turning.ids.size():
		var s := turning.shapes[part]
		if s.kind != RotationParts.Kind.ENGINE:
			continue
		var id := turning.ids[part]
		for up: float in [0.0, -0.5, 0.5]:
			var beside := flow.store_at(FlowParts.cell_at(s.centre + s.face + Vector3.UP * up))
			if _boiler_of.has(beside):
				_boiler_of[id] = _boiler_of[beside]
				_boiler_of[id].engines.append(id)
				break
		if not _boiler_of.has(id):
			turning.set_steam(id, 0)
	_ran = flow.running
	for boiler in boilers:
		_look(boiler, 0)


## The middles of the four cells right under a boiler.
static func _under(boiler: Dictionary) -> Array[Vector3]:
	var box := PartShape.saved_bounds(boiler)
	var middle := box.get_center()
	var out: Array[Vector3] = []
	for x: float in [-0.25, 0.25]:
		for z: float in [-0.25, 0.25]:
			out.append(Vector3(middle.x + x, box.position.y - 0.25, middle.z + z))
	return out


static func over_lava(site: MachineSite, boiler: Dictionary) -> bool:
	var id := PartShape.id_of(boiler)
	return site.heats[id] if site.heats.has(id) else _under(boiler).any(site.hot_at)


## Height of what a stack stands on: the foot of its firebox, if it has one.
func foot_of(id: int) -> float:
	var boiler: Boiler = _boiler_of[id]
	return boiler.box.position.y - (0.5 if boiler.fuel != null else 0.0)


## Call once a frame, after the FlowSim. running: goods move. Returns the boilers that
## burst just now.
func update(dt: float, running: bool) -> Array[Boiler]:
	var burst: Array[Boiler] = []
	if running != _ran:
		_ran = running
		_due = LOOK
		for boiler in boilers:
			boiler.state = State.COLD
			boiler.dry = 0
	_due += dt
	if _due < LOOK:
		return burst
	var passed := _due
	_due = 0
	for boiler in boilers:
		var was := boiler.state
		_look(boiler, passed if running else 0.0)
		if boiler.state == State.BURST and was != State.BURST:
			burst.append(boiler)
	return burst


func _look(boiler: Boiler, passed: float) -> void:
	if boiler.state == State.BURST:
		_feed(boiler, 0)
		return
	boiler.lava = over_lava(_site, _parts[boiler.ids[0]])
	var share := minf(1.0, float(boiler.ids.size()) / maxi(1, boiler.engines.size()))
	if boiler.state == State.RUNNING and passed > 0 and _uses:
		var used := 0.0
		for id in boiler.engines:
			if _turning.is_on(id):
				used += share * passed
		if used > 0:
			boiler.water.take(used * WATER)
			if boiler.fuel != null and not boiler.lava:
				boiler.fuel.take(used * TIMBER)
			_flow.wake()
	if not boiler.is_hot():
		boiler.state = State.COLD
	elif boiler.water.volume > 0:
		boiler.state = State.RUNNING
	elif boiler.state == State.RUNNING and _ran:
		boiler.state = State.DRY
		boiler.dry = 0
	elif boiler.state == State.DRY:
		boiler.dry += passed
		if boiler.dry >= FUSE:
			boiler.state = State.BURST
	else:  # it never had water
		boiler.state = State.EMPTY
	_feed(boiler, share if boiler.state == State.RUNNING else 0.0)


func _feed(boiler: Boiler, share: float) -> void:
	for id in boiler.engines:
		_turning.set_steam(id, share)


# ---------- questions ----------
func boiler_of(id: int) -> Boiler:
	return _boiler_of.get(id)


## One line for the hint bar, on a boiler or an engine.
func describe(id: int) -> String:
	var boiler := boiler_of(id)
	if boiler == null:
		return "It needs a boiler where its cylinder points." if _turning != null and _turning.kind_of(id) == RotationParts.Kind.ENGINE else ""
	match boiler.state:
		State.COLD:
			return "The boiler is cold: %s." % ("its firebox is out of timber" if boiler.fuel != null else "put a firebox or lava under it")
		State.EMPTY:
			return "The boiler needs water."
		State.DRY:
			return "The boiler is dry and bursts in %d seconds!" % ceili(FUSE - boiler.dry)
		State.BURST:
			return "The boiler has burst. It is whole again after Play."
	if boiler.engines.size() > boiler.ids.size():
		return "Under steam: %d engines share the steam for %d." % [boiler.engines.size(), boiler.ids.size()]
	return "Under steam for %d engine%s." % [boiler.ids.size(), "" if boiler.ids.size() == 1 else "s"]
