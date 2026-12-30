## Machine parts as live nodes and the sims that drive them: signals, rotation, power,
## traps and moving structures. The editor adds its tools on top (Machines); a game runs
## this as it is on a BakedSite. The owner calls step once a frame and acts on harmed.
## Idle circuits evaluate nothing, and nodes only move while something is part-way.
class_name MachineWorks
extends Node3D

## A trap hurt a body. amount is health: a whole hit, or this frame's share of damage
## that runs on. first: a new strike, not more of the last one.
signal harmed(id: int, body: int, harm: String, amount: float, first: bool)
## A trapdoor starts to open under a body.
signal dropped(id: int, body: int)
## A millstone, saw bench, press or mixer finished a job: its done-th.
signal worked(id: int, done: int)
## Something made a noise at a place in this node's space. what: click (a plate or tripwire), lever, chest, warn (a trap about
## to strike), spikes, darts, flame, blade, crush, boulder (it ran into something), shot, door, door_shut, gate, gate_shut, lid or burst (a boiler).
signal heard(id: int, what: String, at: Vector3)
## A noise that runs on starts, or ends when what is empty: saw, wall, boulder, shock or whistle (a boiler that ran dry). from: what it comes from. After a new
## set_up those that still run start again, as the old nodes are gone.
signal droned(id: int, what: String, from: Node3D)

const Part := MachineCatalog.Kind
const ACCENT := Color(0.16, 0.75, 0.72)
const WOOD := Color(0.42, 0.28, 0.16)
const IRON := Color(0.23, 0.24, 0.27)
const SLATE := Color(0.36, 0.38, 0.42)
const BRASS := Color(0.74, 0.58, 0.28)
const STEEL := RotationView.STEEL
const GATE_NAMES := {
	Part.AND: ["AND", "NAND"], Part.OR: ["OR", "NOR"], Part.XOR: ["XOR", "XNOR"], Part.NOT: ["NOT", "OR"],
	Part.NIGHT_SENSOR: ["NIGHT", "DAY"],
}
## The symbol on each gate's face and its colour: brass for gates, steel for the rest.
const PLATES := {
	Part.AND: [BRASS, Surfaces.Tile.AND], Part.OR: [BRASS, Surfaces.Tile.OR],
	Part.XOR: [BRASS, Surfaces.Tile.XOR], Part.NOT: [BRASS, Surfaces.Tile.NOT],
	Part.LATCH: [STEEL, Surfaces.Tile.LATCH], Part.TOGGLE: [STEEL, Surfaces.Tile.TOGGLE],
	Part.DELAY: [STEEL, Surfaces.Tile.DELAY], Part.PULSE: [STEEL, Surfaces.Tile.PULSE],
	Part.NIGHT_SENSOR: [STEEL, Surfaces.Tile.NIGHT],
}

var site := MachineSite.new()
var sim := LogicSim.new(site)
var turning := RotationSim.new([])
var mech := MechTraps.new(turning)
var workshop := Workshop.new(turning)
var working := WorkView.new()
var power := ElectricSim.new([])
var movers := Movers.new(turning)
var cranes := Cranes.new(turning)
var view := RotationView.new()
var wiring := ElectricView.new(self)
var wires := Wires.new([], [])
var wire_view := WireView.new()
var lifting := MoverView.new()
var hoisting := CraneView.new()
var crew := WorkerView.new()
var flow := FlowSim.new([])
var piping := FlowView.new(self)
var steam := Steam.new()
var boiling := SteamView.new(self)
var goods := Conveyors.new()
var loads := LoadView.new()
var traps := TrapView.new(self)
## The bodies of this step: any numbers that tell them apart (in a game their instance ids), and where their feet are.
## The first safe ones work plates and doors but can't be hurt.
var bodies := PackedInt64Array()
var feet := PackedVector3Array()
var safe := 0
## Bodies that a lift moved in this step: the new height of their feet.
var lifted: Dictionary[int, float] = {}
## Bodies that rode on a bearing's or piston's load or on a crate in this step: where their feet are now.
var carried: Dictionary[int, Vector3] = {}
## Show what gives a trap away: lamps, and the tint of overloaded parts.
var marks := true:
	set(value):
		marks = value
		view.marks = value
		for id in _secret:
			_lamps[id].visible = value

var _shown := -1  # sim.version the lamps show
var _root := Node3D.new()
var _nodes: Dictionary[int, Node3D] = {}
var _lamps: Dictionary[int, MeshInstance3D] = {}
var _movers: Dictionary[int, Node3D] = {}  # doors and portcullises
var _doors: Dictionary[int, bool] = {}  # the ones that swing
var _away: Dictionary[int, float] = {}  # which way each door swings: 1 to its front, or -1
var _lids: Dictionary[int, bool] = {}  # trapdoors
var _chests: Dictionary[int, bool] = {}
var _secret: Dictionary[int, bool] = {}  # no lamp in Play
var _levers: Dictionary[int, Node3D] = {}
var _plates: Dictionary[int, AABB] = {}
var _wheels: Dictionary[int, AABB] = {}  # where to walk in each treadwheel
var _triggers: Dictionary[int, String] = {}  # their noise
var _were_on: Dictionary[int, bool] = {}  # triggers, when last heard
var _were_open: Dictionary[int, float] = {}  # doors
var _droning: Dictionary[int, bool] = {}
var _lamp_on := StandardMaterial3D.new()
var _lamp_off := StandardMaterial3D.new()


func _init() -> void:
	for child: Node3D in [_root, view, traps, wiring, wire_view, lifting, hoisting, crew, piping, loads]:
		add_child(child)
	_lamp_on.albedo_color = ACCENT
	_lamp_on.emission_enabled = true
	_lamp_on.emission = ACCENT
	_lamp_on.emission_energy_multiplier = 2.5
	_lamp_off.albedo_color = Color(0.10, 0.12, 0.13)


## For a game: the "machines" of a building file, parsed or as JSON text. False when
## there are none it can run. mask: the physics layers that stop a turret's sight.
func load_table(table: Variant, night := false, mask := 1) -> bool:
	var baked := BakedSite.read(JsonText.parse(table) if table is String else table)
	if baked == null:
		return false
	baked.works = self
	baked.mask = mask
	marks = false
	set_up(baked, night)
	flow.start()
	return true


# ---------- building the parts ----------
## Again after an edit: running timers and half-open doors of the same site carry on.
func set_up(new_site: MachineSite, night := false) -> void:
	var same := site == new_site
	site = new_site
	wires = Wires.new(site.decor, site.links)
	sim = LogicSim.new(site, night, sim, wires.links)
	turning = RotationSim.new(site.decor, wires.links, turning if same else null, site)
	mech = MechTraps.new(turning, site, mech if same else null)
	power = ElectricSim.new(site.decor, wires.links, power if same else null)
	movers = Movers.new(turning, site.decor, site.links, site, movers if same else null)
	cranes = Cranes.new(turning, site.decor, wires.links, site, cranes if same else null)
	flow = FlowSim.new(site.decor, site, flow if same else null)
	goods = Conveyors.new(turning, flow, goods if same else null)
	steam = Steam.new(turning, flow, site, steam if same else null)
	workshop = Workshop.new(turning, flow, goods, workshop if same else null)
	view.rebuild(turning, site.decor, site.links)
	_shown = -1
	_root.queue_free()
	_root = Node3D.new()
	add_child(_root)
	for known: Dictionary in [_nodes, _lamps, _movers, _doors, _lids, _chests, _secret, _levers, _plates, _wheels, _triggers, _were_on, _were_open, _droning]:
		known.clear()
	traps.clear()
	wiring.clear()
	working.clear()
	piping.clear()
	boiling.clear()
	for d: Variant in site.decor:
		var def := MachineCatalog.def_of(d)
		var box := PartShape.saved_bounds(d)
		if def == null or not PartShape.has_bounds(box) or Wires.is_wire(d):
			continue
		var id := PartShape.id_of(d)
		if d.type == "mech_treadwheel":
			_wheels[id] = RotationParts.worker_zone(d)
		var node := Node3D.new()
		node.position = Vector3(box.get_center().x, box.position.y, box.get_center().z)
		if def.kind != Part.ROTATING:
			node.transform = MachineCatalog.frame(d)
		_root.add_child(node)
		_nodes[id] = node
		if def.kind in [Part.PLATE, Part.TRIPWIRE]:
			_triggers[id] = "click"
		elif def.kind in [Part.LEVER, Part.BUTTON]:
			_triggers[id] = "lever"
		elif def.kind == Part.CHEST:
			_triggers[id] = "chest"
		_build(node, id, def, d, box)
		Surfaces.paint_over(node, Surfaces.paint_of(d))
	for job in workshop.jobs:
		if _nodes.has(job.id):
			working.build(_nodes[job.id], job)
	traps.finish()
	wiring.finish()
	wire_view.rebuild(wires, site)
	piping.finish()
	boiling.refresh()
	loads.rebuild(goods)
	lifting.rebuild(movers, site.decor, true)
	hoisting.rebuild(cranes, true, site.decor)
	crew.rebuild(turning, site.decor)
	marks = marks
	_show_signals()
	wire_view.refresh(power, sim)


static func _block(parent: Node3D, size: Vector3, pos: Vector3, color: Color, tile := Surfaces.of(color)) -> MeshInstance3D:
	var node := MeshInstance3D.new()
	node.mesh = Surfaces.block(size, color, tile, pos)
	node.position = pos
	node.material_override = Surfaces.material
	parent.add_child(node)
	return node


## A moving part the player can't walk through.
static func _leaf(size: Vector3, centre: Vector3) -> AnimatableBody3D:
	var leaf := AnimatableBody3D.new()
	leaf.sync_to_physics = false
	leaf.collision_mask = 0
	var shape := CollisionShape3D.new()
	shape.shape = BoxShape3D.new()
	shape.shape.size = size
	shape.position = centre
	leaf.add_child(shape)
	return leaf


func _build(root: Node3D, id: int, def: MachineCatalog.MachineDef, d: Dictionary, box: AABB) -> void:
	var w := def.size.x
	var h := def.size.y
	var dp := def.size.z
	var lamp_at := Vector3(0, h - 0.05, dp / 2 + 0.01)
	if def.kind in [Part.TRAP, Part.TRAPDOOR, Part.TRIPWIRE, Part.CHEST] or d.type == "logic_hidden_plate":
		_secret[id] = true
		if def.kind == Part.TRAPDOOR:
			_movers[id] = null  # TrapView has it
			_lids[id] = true
		elif def.kind == Part.CHEST:
			_chests[id] = true
		elif def.kind == Part.PLATE:
			_plates[id] = box
		_lamps[id] = _block(root, Vector3(0.07, 0.05, 0.03), traps.build(root, id, def, d, box), IRON)
		return
	match def.kind:
		Part.ELECTRIC:
			wiring.build(root, id, def, d)
			return
		Part.LOAD:  # CraneView draws and moves it
			return
		Part.FLOW:
			if d.type in [Steam.BOILER, Steam.FIREBOX]:
				boiling.build(root, id, d)
				return
			piping.build(root, id, d)
			if d.type == "flow_pipe":
				return
			lamp_at = Vector3(0, h - 0.03, dp / 2 - 0.02) if d.type == "flow_cask" else Vector3(0, 0.41, 0.17)
		Part.ROTATING:  # RotationView draws it; here only the lamp of those with a signal
			if d.type == "mech_dynamo":
				wiring.build(root, id, def, d)
			if d.type == "mech_engine":
				boiling.engines.build(root, id, RotationParts.shape_of(d))
			elif (def.has_input or def.has_output) and not RotationParts.PARTS[d.type].kind in [RotationParts.Kind.WORKER, RotationParts.Kind.WALKER]:
				_lamps[id] = _block(root, Vector3(0.09, 0.05, 0.09), Vector3(0, box.size.y - 0.04, 0), IRON)
			return
		Part.DOOR:  # hinged on the left edge, swings towards the front
			var leaf := _leaf(Vector3(w - 0.04, h - 0.02, 0.08), Vector3(w / 2 - 0.02, h / 2, 0))
			leaf.position.x = -w / 2 + 0.02
			for i in 4:
				_block(leaf, Vector3(0.23, h - 0.02, 0.06), Vector3(0.12 + i * 0.24, h / 2, 0), WOOD)
			for y: float in [0.35, h - 0.35]:
				_block(leaf, Vector3(w - 0.08, 0.08, 0.09), Vector3(w / 2 - 0.02, y, 0), IRON)
			_block(leaf, Vector3(0.05, 0.14, 0.16), Vector3(w - 0.14, 1, 0), BRASS)
			root.add_child(leaf)
			_movers[id] = leaf
			_doors[id] = true
			return
		Part.PORTCULLIS:
			var grid := MoverView.grid(def.size)
			root.add_child(grid)
			_movers[id] = grid
			return
		Part.PLATE:
			_plates[id] = box
			_block(root, Vector3(w, h * 0.6, dp), Vector3(0, h * 0.3, 0), SLATE)
			_block(root, Vector3(w * 0.8, h * 0.4, dp * 0.8), Vector3(0, h * 0.8, 0), IRON, Surfaces.Tile.TREAD)
			lamp_at = Vector3(0, h, dp * 0.46)
		Part.LEVER:
			_block(root, Vector3(w * 0.6, h, dp * 0.4), Vector3(0, h / 2, -dp * 0.3), IRON)
			var arm := Node3D.new()
			arm.position = Vector3(0, h / 2, -dp * 0.1)
			_block(arm, Vector3(0.05, 0.05, 0.3), Vector3(0, 0, 0.15), WOOD)
			_block(arm, Vector3(0.08, 0.08, 0.08), Vector3(0, 0, 0.3), BRASS)
			root.add_child(arm)
			_levers[id] = arm
		Part.BUTTON:
			_block(root, Vector3(w, h, dp * 0.5), Vector3(0, h / 2, -dp * 0.25), SLATE)
			_block(root, Vector3(w * 0.5, h * 0.5, dp * 0.5), Vector3(0, h / 2, dp * 0.2), BRASS)
		_:
			_block(root, Vector3(w, h, dp), Vector3(0, h / 2, 0), SLATE if def.kind == Part.NIGHT_SENSOR else WOOD)
			_block(root, Vector3(w - 0.06, h - 0.06, dp + 0.01), Vector3(0, h / 2, 0), IRON)
			_block(root, Vector3(0.2, 0.2, 0.02), Vector3(0, h - 0.17, dp / 2), PLATES[def.kind][0], PLATES[def.kind][1])
			var label := Label3D.new()
			label.text = _label(def, d, sim.time_of(id))
			label.font_size = 48
			label.pixel_size = 0.0011
			label.outline_size = 0
			label.position = Vector3(0, 0.055, dp / 2 + 0.012)
			root.add_child(label)
	_lamps[id] = _block(root, Vector3(0.07, 0.05, 0.03), lamp_at, IRON)


static func _label(def: MachineCatalog.MachineDef, d: Dictionary, time: float) -> String:
	var inverted := LogicSim._flag(d, "inv")
	var name: String = GATE_NAMES[def.kind][int(inverted)] if GATE_NAMES.has(def.kind) \
			else def.name.to_upper() + (" INV" if inverted else "")
	return "%s  %s s" % [name, String.num(time, 2)] if def.timed else name


## A slab that looks like the floor it lies in. around: the floor blocks it touches.
func like_floor(parent: Node3D, id: int, box: AABB, _around: AABB) -> void:
	var baked := site as BakedSite
	var color: Color = baked.floors.get(id, Color.GRAY) if baked != null else Color.GRAY
	_block(parent, box.size, box.get_center(), color).set_meta("floor", color)  # for a game to texture as it does its floors


## Stretches a 1 m upright mesh from a to b, for links, ropes and cables.
static func between(a: Vector3, b: Vector3, radius: float) -> Transform3D:
	var y := b - a
	if y.length_squared() < 1e-6:
		y = Vector3.UP * 0.01
	var dir := y.normalized()
	var x := dir.cross(Vector3.RIGHT if absf(dir.y) > 0.9 else Vector3.UP).normalized()
	return Transform3D(Basis(x * radius, y, x.cross(dir) * radius), (a + b) / 2)


func _show_signals() -> void:
	if _shown == sim.version:
		return
	_shown = sim.version
	for id in _lamps:
		_lamps[id].material_override = _lamp_on if sim.signal_of(id) else _lamp_off
	for id in _chests:
		traps.open_chest(id, sim.signal_of(id))
	for id in _levers:
		_levers[id].rotation_degrees.x = 40 if sim.signal_of(id) else -40
	for id in _triggers:
		var on := sim.signal_of(id)
		if _were_on.has(id) and _were_on[id] != on and (on or _triggers[id] != "click"):
			say(id, _triggers[id])
		_were_on[id] = on
	_signals_shown()


## For the editor: after a signal changed.
func _signals_shown() -> void:
	pass


# ---------- every frame ----------
## at: the bodies' feet, in this node's space.
func step(delta: float, who: PackedInt64Array, at: PackedVector3Array, safe_ones := 0) -> void:
	bodies = who
	feet = at
	safe = safe_ones
	lifted.clear()
	carried.clear()
	if not turning.ids.is_empty():
		for id in _wheels:
			turning.set_worked(id, _someone_in(_wheels[id]))
		turning.update(delta, sim)
		view.refresh()
		mech.update(delta)
		for job in workshop.update():
			worked.emit(job.id, job.done)
		working.refresh()
		_lift(delta)
		crew.refresh()
		if not cranes.cranes.is_empty():
			cranes.update(delta, feet, sim)
			for i in cranes.riding:
				carried[bodies[i]] = cranes.riding[i]
			hoisting.refresh()
	if not power.ids.is_empty():
		power.update(delta, turning, sim)
		wiring.refresh(delta)
	if not flow.is_empty():
		flow.update(delta, turning, sim)
		piping.refresh()
	if not steam.boilers.is_empty():
		for burst in steam.update(delta, flow.running):
			_burst(burst)
		for boiler in steam.boilers:
			drone(boiler.ids[0], "whistle", boiler.state == Steam.State.DRY, _nodes[boiler.ids[0]])
	boiling.refresh()
	if not goods.rows.is_empty():
		goods.update(delta)
		loads.refresh()
	if sim.count() > 0:
		_step_signals(delta)
	wire_view.refresh(power, sim)
	traps.refresh(delta)


## Scalds whoever is near a boiler that bursts, unless something solid is between.
func _burst(boiler: Steam.Boiler) -> void:
	say(boiler.ids[0], "burst")
	boiling.burst(boiler)
	for i in range(safe, feet.size()):
		var chest := feet[i] + Vector3.UP
		var from := chest.clamp(boiler.box.position, boiler.box.end)
		var way := chest - from
		var far := way.length()
		if far > Steam.BLAST:
			continue
		if far > 0.3 and site.clear_way(from + way / far * 0.1, way / far, far - 0.1) < far - 0.15:
			continue
		harmed.emit(boiler.ids[0], bodies[i], "fire", Steam.HIT, true)


func _step_signals(delta: float) -> void:
	for id in _plates:
		var box := _plates[id].grow(0.1)
		box.position.y -= 0.1
		box.size.y += 0.3
		sim.set_pressed(id, _someone_in(box))
	for id in _movers:
		var zone := sim.clear_zone(id)
		zone.position.y -= 0.2
		zone.size.y += 0.2
		sim.set_blocked(id, _someone_in(zone))
	sim.update(delta)
	for id in _movers:
		var open := sim.openness(id)
		var node := _movers[id]
		_hear_door(id, open)
		if _lids.has(id):
			if open > 0 and traps.is_shut(id):
				var above := PartShape.saved_bounds(site.part(id)).grow(0.1)
				for i in feet.size():
					if above.has_point(feet[i]):
						dropped.emit(id, bodies[i])
			traps.swing(id, open)
		elif _doors.has(id):
			var turn: float = -open * PI / 2 * _away.get(id, 1.0)
			if node.rotation.y != turn:
				node.rotation.y = turn
		elif node.position.y != open * Movers.GATE_LIFT:
			node.position.y = open * Movers.GATE_LIFT
	_show_signals()


## A door is heard as it sets off and as it falls shut.
func _hear_door(id: int, open: float) -> void:
	var was: float = _were_open.get(id, open)
	_were_open[id] = open
	if was == open:
		return
	var kind := "lid" if _lids.has(id) else "door" if _doors.has(id) else "gate"
	if open == 0:
		say(id, kind if kind == "lid" else kind + "_shut")
	elif was == 0 or was == 1 and kind != "lid":
		say(id, kind)


## at: the middle of the part unless given.
func say(id: int, what: String, at := Vector3.INF) -> void:
	heard.emit(id, what, at if at != Vector3.INF else PartShape.saved_bounds(site.part(id)).get_center())


## Every frame if you like: only the changes are passed on.
func drone(id: int, what: String, on: bool, from: Node3D) -> void:
	if _droning.get(id, false) != on:
		_droning[id] = on
		droned.emit(id, what if on else "", from)


## Drawbridges, lifts and winches.
func _lift(delta: float) -> void:
	if movers.movers.is_empty():
		return
	var on: Dictionary[int, Movers.Mover] = {}
	for mover in movers.movers:
		for i in feet.size():
			if Movers.carries(mover, feet[i]):
				on[i] = mover
	movers.update(delta, feet, sim)
	lifting.refresh()
	for i in movers.riding:
		carried[bodies[i]] = movers.riding[i]
	for i in on:
		lifted[bodies[i]] = Movers.platform_box(on[i].shape, on[i].pos).end.y


func _someone_in(box: AABB) -> bool:
	for at in feet:
		if box.has_point(at):
			return true
	return false


# ---------- by hand ----------
## Pull a lever, press a button, open a chest or a door nothing is linked to, or turn a
## crank. from: where the user stands; a door opens away from there.
func use(id: int, from := Vector3.INF) -> bool:
	if from.is_finite() and _doors.has(id) and sim.openness(id) == 0:
		_away[id] = -1.0 if (_nodes[id].transform.affine_inverse() * from).z > 0 else 1.0
	return sim.use(id) or turning.use(id)


## Every part, for a game: [id, type, name, middle, worked by hand, hurts for as long as
## one stands in it rather than once a strike]. Middles are in this node's space.
func listing() -> Array:
	var out := []
	for d: Variant in site.decor:
		var def := MachineCatalog.def_of(d)
		var id := PartShape.id_of(d)
		if def != null and _nodes.has(id):
			out.append([id, d.type, def.name, PartShape.saved_bounds(d).get_center(), def.usable, Traps.row_of(d.type).has("damage")])
	return out


func name_of(id: int) -> String:
	var def := MachineCatalog.def_of(site.part(id))
	return def.name if def != null else ""
