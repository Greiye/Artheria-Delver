## The moving heads of mechanical traps: blades, press heads, closing walls and
## boulders. RotationView draws their frames and shafts. A head is only moved in a
## frame in which its trap moved.
class_name TrapHeads
extends Node3D

const Kind := RotationParts.Kind
const WOOD := RotationView.WOOD
const DARK := RotationView.DARK
const IRON := RotationView.IRON
const STONE := RotationView.STONE
const STEEL := RotationView.STEEL

var _mech: MechTraps
var _heads: Array[Node3D] = []  # one a trap, or null for a saw
var _rods: Array[Node3D] = []  # what a head hangs or pushes on
var _shown := PackedFloat64Array()


## solid: walls push the player. site: where the parts' paint is read from.
func rebuild(mech: MechTraps, solid := false, site: MachineSite = null) -> void:
	_mech = mech
	for child in get_children():
		child.queue_free()
	_heads.clear()
	_rods.clear()
	_shown.resize(mech.traps.size())
	_shown.fill(INF)
	for t in mech.traps:
		var head: Node3D = null
		var rod: Node3D = null
		var turned := Basis(Vector3.UP, atan2(t.shape.dir.x, t.shape.dir.z)) if t.shape.axis != 1 else Basis.IDENTITY
		match t.shape.kind:
			Kind.BLADE:
				head = Node3D.new()
				head.basis = Basis(Vector3.UP, PI / 2 if t.shape.axis == 0 else 0.0)
				var arm := Node3D.new()  # swings about its local z
				head.add_child(arm)
				_part(arm, Vector3(0.08, t.reach, 0.06), Vector3(0, -t.reach / 2, 0), WOOD)
				_part(arm, Vector3(0.9, 0.14, 0.09), Vector3(0, -t.reach + 0.16, 0), IRON)
				_part(arm, Vector3(0.9, 0.3, 0.035), Vector3(0, -t.reach - 0.05, 0), STEEL)
				head.position = t.shape.centre
			Kind.CRUSHER:
				head = Node3D.new()
				_part(head, Vector3(MechTraps.PRESS, 0.22, MechTraps.PRESS), Vector3(0, 0.19, 0), DARK)
				_part(head, Vector3(MechTraps.PRESS + 0.04, 0.08, MechTraps.PRESS + 0.04), Vector3(0, 0.04, 0), IRON)
				rod = _part(self, Vector3(0.2, 1, 0.2), Vector3.ZERO, IRON)
			Kind.RAM:
				var size := Vector3(MechTraps.SLAB, MechTraps.SLAB, 0.2)
				head = MachineWorks._leaf(size, Vector3(0, 0, -0.1)) if solid else Node3D.new()
				head.basis = turned
				_part(head, size, Vector3(0, 0, -0.1), STONE)
				for x: float in [-0.8, 0, 0.8]:
					_part(head, Vector3(0.12, MechTraps.SLAB, 0.24), Vector3(x, 0, -0.11), IRON)
				rod = _part(self, Vector3(0.16, 0.16, 1), Vector3.ZERO, WOOD)
				rod.basis = turned
			Kind.BOULDER:
				head = Node3D.new()
				head.basis = turned
				var ball := MeshInstance3D.new()
				ball.mesh = Surfaces.paint(_ball(), STONE, Surfaces.Tile.STONE)
				ball.material_override = Surfaces.material
				head.add_child(ball)
		if head != null:
			add_child(head)
			if site != null:
				var paint := Surfaces.paint_of(site.part(t.id))
				Surfaces.paint_over(head, paint)
				Surfaces.paint_over(rod, paint)
		_heads.append(head)
		_rods.append(rod)
	refresh()


static func _part(parent: Node3D, size: Vector3, at: Vector3, color: Color) -> MeshInstance3D:
	return MachineWorks._block(parent, size, at, color)


## A rough stone: a sphere of few faces with dents, flat shaded.
static func _ball() -> ArrayMesh:
	var sphere := SphereMesh.new()
	sphere.radius = MechTraps.BOULDER_RADIUS
	sphere.height = MechTraps.BOULDER_RADIUS * 2
	sphere.radial_segments = 11
	sphere.rings = 6
	var tool := SurfaceTool.new()
	tool.begin(Mesh.PRIMITIVE_TRIANGLES)
	tool.set_smooth_group(-1)
	var arrays := sphere.get_mesh_arrays()
	for i: int in arrays[Mesh.ARRAY_INDEX]:
		var v: Vector3 = arrays[Mesh.ARRAY_VERTEX][i]
		tool.add_vertex(v * (1 - 0.09 * absf(sin(v.x * 9.1 + v.y * 5.3) * cos(v.z * 7.7 - v.y * 3.1))))
	tool.generate_normals()
	return tool.commit()


## Null for a saw, which has none.
func head(i: int) -> Node3D:
	return _heads[i]


func set_cut(y: float) -> void:
	for i in _heads.size():
		if _heads[i] != null:
			_heads[i].visible = _mech.traps[i].shape.centre.y - 1.25 < y
			if _rods[i] != null:
				_rods[i].visible = _heads[i].visible


## Call after mech.update.
func refresh() -> void:
	for i in _heads.size():
		var t := _mech.traps[i]
		if t.pos == _shown[i] or _heads[i] == null:
			continue
		_shown[i] = t.pos
		var head := _heads[i]
		var at := MechTraps.head_of(t)
		match t.shape.kind:
			Kind.BLADE:
				# Local x points across: world -z for an axle along x, world x for one along z.
				head.get_child(0).rotation.z = -t.pos if t.shape.axis == 0 else t.pos
			Kind.CRUSHER:
				head.position = at
				_stretch(_rods[i], 1, at + Vector3.UP * 0.3, t.shape.centre)
			Kind.RAM:
				head.position = at
				_stretch(_rods[i], 2, at - t.shape.dir * 0.2, t.shape.centre)
			Kind.BOULDER:
				head.position = at
				head.get_child(0).rotation.x = t.pos / MechTraps.BOULDER_RADIUS


static func _stretch(rod: Node3D, axis: int, a: Vector3, b: Vector3) -> void:
	rod.position = (a + b) / 2
	rod.scale[axis] = maxf(0.01, a.distance_to(b))
