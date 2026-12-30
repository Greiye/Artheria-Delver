## Wire: half-metre tiles that lie on a floor, wall or ceiling and join whatever they
## touch, without links. A run carries power between electrical parts, and signals from
## levers, buttons, plates and sensors to doors, traps, clutches and lights. Parts that
## both take and send a signal (gates, timers) would feed themselves, so they join a run
## by a link, which also says in which direction. Works out which links the tiles stand
## for, so the sims know nothing of wire. No scene nodes.
class_name Wires

const TYPE := "elec_wire"
const TILE := 0.5
const THICK := 0.03
const FACES := {"floor": Vector3.UP, "ceiling": Vector3.DOWN}  # on a wall: along the yaw
const NEAR := 0.03
const EDGE := 0.15  ## shared edge that counts as touching, so corners alone don't


## Tiles that carry one signal.
class Run:
	var tiles := PackedInt32Array()
	var senders: Dictionary[int, bool] = {}
	var takers: Dictionary[int, bool] = {}


## All links, with what the wires join instead of the signals into and out of wires.
var links: Array = []
var runs: Array[Run] = []
var run_of: Dictionary[int, Run] = {}  ## by tile
## Touching pairs [tile, other id], for drawing.
var joints: Array[Vector2i] = []
var boxes: Dictionary[int, AABB] = {}  ## of tiles and the parts they touch

var _grid: Dictionary[Vector3i, Array] = {}


static func is_wire(d: Variant) -> bool:
	return PartShape.type_of(d) == TYPE


## at: the middle of the tile on the surface it lies on.
static func entry(at: Vector3, normal: Vector3) -> Dictionary:
	var face := "wall"
	for name: String in FACES:
		if normal.dot(FACES[name]) > 0.5:
			face = name
	var size := Vector3.ONE * TILE
	size[normal.abs().max_axis_index()] = THICK
	var box := AABB(at + normal * THICK / 2 - size / 2, size)
	return {
		"type": TYPE, "r": 0, "pos": JsonText.xyz(Vector3(at.x, box.position.y, at.z)),
		"yaw": atan2(normal.x, normal.z) if face == "wall" else 0.0, "face": face, "occ": [], "host": {"cells": []},
		"bounds": {
			"minx": JsonText.r4(box.position.x), "maxx": JsonText.r4(box.end.x),
			"minz": JsonText.r4(box.position.z), "maxz": JsonText.r4(box.end.z), "top": JsonText.r4(box.end.y),
		},
	}


static func normal_of(d: Dictionary) -> Vector3:
	var yaw := PartShape.yaw_of(d)
	return FACES.get(d.get("face"), Vector3(sin(yaw), 0, cos(yaw)))


## What a tile holds on to is behind it: the ground beside a wall doesn't count.
static func hold_box(d: Dictionary) -> AABB:
	var box := PartShape.saved_bounds(d)
	var normal := normal_of(d)
	var inset := (Vector3.ONE - normal.abs()) * 0.06
	return AABB(box.position + inset - normal * THICK, box.size - 2 * inset)


static func touch(a: AABB, b: AABB) -> bool:
	var shared := a.grow(NEAR).intersection(b.grow(NEAR))
	return shared.has_volume() and shared.get_longest_axis_size() > EDGE


## Sends signals without taking any?
static func _sends(d: Variant) -> bool:
	var def := MachineCatalog.def_of(d)
	return def != null and def.has_output and not def.has_input


static func _takes(d: Variant) -> bool:
	var def := MachineCatalog.def_of(d)
	return MachineCatalog.is_light(PartShape.type_of(d)) if def == null \
			else def.has_input and not def.has_output and def.kind != MachineCatalog.Kind.ELECTRIC


func _init(decor: Array, all: Array) -> void:
	var tiles := {}
	for d: Variant in decor:
		if is_wire(d):
			var box := PartShape.saved_bounds(d)
			if PartShape.has_bounds(box):
				var id := PartShape.id_of(d)
				tiles[id] = d
				boxes[id] = box
				_grid.get_or_add(Vector3i(box.get_center().floor()), []).append(id)
	if tiles.is_empty():
		links = all
		return
	var beside := {}  # tile: tiles it touches
	for id: int in tiles:
		for other in _around(boxes[id]):
			if other > id and touch(boxes[id], boxes[other]):
				beside.get_or_add(id, []).append(other)
				beside.get_or_add(other, []).append(id)
				_join(id, other)
	var rest := []
	for l: MachineSite.LogicLink in all:
		if tiles.has(l.from) and tiles.has(l.to):  # a cable between two runs carries both
			beside.get_or_add(l.from, []).append(l.to)
			beside.get_or_add(l.to, []).append(l.from)
		if l.port == "cable" or not (tiles.has(l.from) or tiles.has(l.to)):
			links.append(l)
		else:
			rest.append(l)
	for id: int in tiles:
		if run_of.has(id):
			continue
		var run := Run.new()
		runs.append(run)
		run.tiles.append(id)
		run_of[id] = run
		var at := 0
		while at < run.tiles.size():
			for other: int in beside.get(run.tiles[at], []):
				if not run_of.has(other):
					run_of[other] = run
					run.tiles.append(other)
			at += 1
	for d: Variant in decor:
		var id := PartShape.id_of(d)
		if tiles.has(id):
			continue
		var power := ElectricSim.is_part(PartShape.type_of(d))
		var sends := _sends(d)
		var takes := _takes(d)
		if not (power or sends or takes):
			continue
		var box := PartShape.saved_bounds(d)
		if not PartShape.has_bounds(box):
			continue
		for tile in _around(box):
			if not touch(boxes[tile], box):
				continue
			boxes[id] = box
			if power:
				_join(tile, id)
			else:
				joints.append(Vector2i(tile, id))
				(run_of[tile].senders if sends else run_of[tile].takers)[id] = true
	for l: MachineSite.LogicLink in rest:
		if tiles.has(l.to):
			run_of[l.to].senders[l.from] = true
		else:
			run_of[l.from].takers[l.to] = true
	for run in runs:
		for from in run.senders:
			for to in run.takers:
				if from != to:
					links.append(MachineSite.LogicLink.new(from, to))


func _join(a: int, b: int) -> void:
	joints.append(Vector2i(a, b))
	links.append(MachineSite.LogicLink.new(a, b, "cable"))


## Tiles whose middle is close enough to this box to touch it.
func _around(box: AABB) -> Array:
	var reach := TILE / 2 + 2 * NEAR
	var lo := Vector3i((box.position - Vector3.ONE * reach).floor())
	var hi := Vector3i((box.end + Vector3.ONE * reach).floor())
	var found := []
	for x in range(lo.x, hi.x + 1):
		for y in range(lo.y, hi.y + 1):
			for z in range(lo.z, hi.z + 1):
				found.append_array(_grid.get(Vector3i(x, y, z), []))
	return found


## Is there a signal on the run this tile belongs to?
func signal_on(tile: int, sim: LogicSim) -> bool:
	return run_of.has(tile) and run_of[tile].senders.keys().any(sim.signal_of)
