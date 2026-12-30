## Draws what a shaft moves: drawbridge decks, lift platforms with their rails, the ropes
## of winches, and bearings and pistons with what they carry. Machines draws the portcullises themselves.
class_name MoverView
extends Node3D

const Kind := RotationParts.Kind
const WOOD := RotationView.WOOD
const DARK := RotationView.DARK
const IRON := RotationView.IRON
const BRASS := RotationView.BRASS
const ROPE := Color(0.62, 0.52, 0.36)

var _movers: Movers
var _heads: Array[Node3D] = []  # deck, platform, or a parent of ropes
var _ends: Array = []  # of each winch: where its ropes hold the gates
var _shown := PackedFloat64Array()
var _carried: Dictionary[MovingLoad, Node3D] = {}  # kept from one rebuild to the next
## Makes the node for a load, solid and standing where it was attached: a decor id and a
## MovingLoad in. The editor draws the real blocks instead.
var make_load := plain_load


## solid: people can stand on them. In a demo nothing else draws the gates, so gates
## says to do it here.
func rebuild(movers: Movers, decor: Array, solid := false, gates := false) -> void:
	_movers = movers
	var carried := _carried
	_carried = {}
	for mover in movers.movers:
		if mover.load != null:
			_carried[mover.load] = carried.get(mover.load)
	for child in get_children():
		if not _carried.values().has(child):
			child.queue_free()
	_heads.clear()
	_ends.clear()
	_shown.resize(movers.movers.size())
	_shown.fill(INF)
	var paints := {}
	for d: Variant in decor:
		paints[PartShape.id_of(d)] = Surfaces.paint_of(d)
	for mover in movers.movers:
		var s := mover.shape
		var paint: Color = paints.get(mover.id, Color.TRANSPARENT)
		var head: Node3D
		var ends := []
		match s.kind:
			Kind.WINCH:
				head = Node3D.new()
				for d: Variant in decor:
					if not PartShape.id_of(d) in mover.gates:
						continue
					ends.append(Movers.rope_end(d))
					_block(head, Vector3(0.035, 1, 0.035), Vector3.ZERO, ROPE)
					if gates:
						var gate := grid(MachineCatalog.parts["mech_portcullis"].size)
						gate.position = ends[-1] - Vector3(0, 3, 0)
						gate.rotation.y = PartShape.yaw_of(d)
						gate.name = "gate%d" % ends.size()
						add_child(gate)
			Kind.BRIDGE:
				var size := Movers.DECK
				head = _body(size, Vector3(0, -size.y / 2, size.z / 2), solid)
				for i in 10:
					_block(head, Vector3(size.x, size.y * 0.7, size.z / 10 - 0.02),
							Vector3(0, -size.y * 0.35, (i + 0.5) * size.z / 10), WOOD if i % 2 else DARK)
				for x: float in [-0.9, 0.9]:
					_block(head, Vector3(0.14, 0.05, size.z), Vector3(x, -size.y * 0.8, size.z / 2), IRON)
				head.position = Movers.hinge(s)
			Kind.BEARING:
				head = Node3D.new()
				head.position = s.centre
				_block(head, Vector3(0.44, 0.44, 0.06), Vector3(0, 0, 0.21), BRASS)
				_block(head, Vector3(0.1, 0.5, 0.05), Vector3(0, 0, 0.2), IRON)
			Kind.PISTON:
				head = Node3D.new()
				_block(head, Vector3(0.4, 0.4, 0.06), Vector3(0, 0, 0.21), BRASS)
				_block(head, Vector3(0.18, 0.18, 1), Vector3.ZERO, WOOD)
			Kind.LIFT:
				var size := Movers.PLATFORM
				head = _body(size, Vector3(0, -size.y / 2, 0), solid)
				_block(head, size - Vector3(0.02, 0, 0.02), Vector3(0, -size.y / 2, 0), WOOD)
				for x: float in [-size.x / 2 + 0.05, size.x / 2 - 0.05]:
					_block(head, Vector3(0.1, size.y + 0.01, size.z), Vector3(x, -size.y / 2, 0), IRON)
				_block(head, Vector3(1.0, 0.16, 0.12), Vector3(0, -0.02, -size.z / 2 - 0.05), IRON)
				var tall := mover.reach + 0.4
				for x: float in [-0.35, 0.35]:
					var rail := _block(self, Vector3(0.08, tall, 0.08), Vector3.ZERO, DARK)
					rail.position = s.centre + Movers.out(s) * 0.12 + s.dir * x + Vector3.UP * (tall / 2 - 0.25)
					Surfaces.paint_over(rail, paint)
		if mover.load != null and _carried[mover.load] == null:
			_carried[mover.load] = make_load.call(mover.id, mover.load)
			add_child(_carried[mover.load])
		if Movers.is_carrier(s.kind):
			if s.kind == Kind.PISTON:
				head.basis = _faced(s.dir)
			Surfaces.paint_over(head, paint)
		elif s.kind != Kind.WINCH:
			head.basis = _turned(s)
			Surfaces.paint_over(head, paint)
		add_child(head)
		_heads.append(head)
		_ends.append(ends)
	refresh()


static func _turned(s: RotationParts.Shape) -> Basis:
	var out := Movers.out(s)
	return Basis(Vector3.UP, atan2(out.x, out.z))


static func _faced(dir: Vector3) -> Basis:
	return Basis.looking_at(-dir, Vector3.UP if dir.y == 0 else Vector3.BACK)


## The boxes of a load in their colours.
static func plain_load(_id: int, load: MovingLoad) -> Node3D:
	var node := solid_load(load)
	for box in load.boxes:
		_block(node, box.half * 2, box.at.origin, box.color).basis = box.at.basis
	return node


## A body with the shape of a load, and nothing to see.
static func solid_load(load: MovingLoad) -> AnimatableBody3D:
	var body := AnimatableBody3D.new()
	body.sync_to_physics = false
	body.collision_mask = 0
	for box in load.boxes:
		var shape := CollisionShape3D.new()
		shape.shape = BoxShape3D.new()
		shape.shape.size = box.half * 2
		shape.transform = box.at
		body.add_child(shape)
	return body


static func _body(size: Vector3, centre: Vector3, solid: bool) -> Node3D:
	return MachineWorks._leaf(size, centre) if solid else Node3D.new()


## The iron grid of a portcullis, solid.
static func grid(size: Vector3) -> AnimatableBody3D:
	var leaf := MachineWorks._leaf(Vector3(size.x - 0.04, size.y - 0.02, size.z), Vector3(0, size.y / 2, 0))
	for i in 7:
		_block(leaf, Vector3(0.07, size.y - 0.02, 0.07), Vector3((i - 3) * (size.x - 0.12) / 6, size.y / 2, 0), MachineWorks.IRON)
	for i in 5:
		_block(leaf, Vector3(size.x - 0.04, 0.07, 0.1), Vector3(0, 0.35 + i * (size.y - 0.6) / 4, 0), MachineWorks.IRON)
	return leaf


static func _block(parent: Node3D, size: Vector3, at: Vector3, color: Color) -> MeshInstance3D:
	return MachineWorks._block(parent, size, at, color)


func set_cut(y: float) -> void:
	visible = y > 1.0
	for i in _heads.size():
		_heads[i].visible = _movers.movers[i].shape.centre.y - 0.25 < y


## Call after movers.update.
func refresh() -> void:
	for i in _heads.size():
		var mover := _movers.movers[i]
		if mover.pos == _shown[i]:
			continue
		_shown[i] = mover.pos
		var s := mover.shape
		if mover.load != null:
			_carried[mover.load].transform = Movers.pose(mover)
		match s.kind:
			Kind.WINCH:
				for k: int in _ends[i].size():
					var hold: Vector3 = _ends[i][k] + Vector3.UP * mover.pos
					var rope: Node3D = _heads[i].get_child(k)
					rope.transform = MachineWorks.between(s.centre, hold, 1)
					if has_node("gate%d" % (k + 1)):
						get_node("gate%d" % (k + 1)).position = hold - Vector3(0, 3, 0)
			Kind.BRIDGE:
				_heads[i].basis = _turned(s) * Basis(Vector3.RIGHT, -Movers.angle_of(mover))
			Kind.BEARING:
				_heads[i].basis = Basis(s.dir, mover.pos * mover.side * TAU) * _faced(s.dir)
			Kind.PISTON:
				_heads[i].position = s.centre + s.dir * mover.pos
				var pole: Node3D = _heads[i].get_child(1)
				pole.scale.z = mover.pos + 0.2
				pole.position.z = 0.1 - mover.pos / 2
			Kind.LIFT:
				var box := Movers.platform_box(s, mover.pos)
				_heads[i].position = Vector3(box.get_center().x, box.end.y, box.get_center().z)
