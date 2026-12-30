## Draws cranes and crates. A crane is one mesh that swings plus its rope and tongs; its
## frame and axles are RotationView's.
class_name CraneView
extends Node3D

const WOOD := RotationView.WOOD
const DARK := RotationView.DARK
const IRON := RotationView.IRON
const ROPE := MoverView.ROPE

static var _meshes := {}

var _cranes: Cranes
var _heads: Array[Node3D] = []
var _ropes: Array[Node3D] = []
var _tongs: Array[Node3D] = []
var _crates: Array[Node3D] = []
var _shown := []
var _crates_shown := -1


## solid: people can stand on the crates. decor: where their paint is read from.
func rebuild(cranes: Cranes, solid := false, decor := []) -> void:
	_cranes = cranes
	var paints := {}
	for d: Variant in decor:
		paints[PartShape.id_of(d)] = Surfaces.paint_of(d)
	for child in get_children():
		child.queue_free()
	for list: Array in [_heads, _ropes, _tongs, _crates]:
		list.clear()
	_crates_shown = -1
	_shown.resize(cranes.cranes.size())
	_shown.fill(null)
	for c in cranes.cranes:
		var head := part(boom_mesh(c.boom))
		head.position = c.foot
		Surfaces.paint_over(head, paints.get(c.id, Color.TRANSPARENT))
		add_child(head)
		_heads.append(head)
		_ropes.append(MachineWorks._block(self, Vector3(0.035, 1, 0.035), Vector3.ZERO, ROPE))
		var tongs := Node3D.new()
		for side: float in [-1, 1]:
			var jaw := part(_mesh("jaw"))
			jaw.scale.x = side
			tongs.add_child(jaw)
		add_child(tongs)
		_tongs.append(tongs)
	for crate in cranes.crates:
		var node: Node3D = MachineWorks._leaf(Vector3.ONE * Cranes.SIZE, Vector3(0, Cranes.SIZE / 2, 0)) if solid else Node3D.new()
		node.add_child(part(_mesh("crate")))
		Surfaces.paint_over(node, paints.get(crate.id, Color.TRANSPARENT))
		add_child(node)
		_crates.append(node)
	refresh()


## Nothing above the cut, and nothing of a crane whose foot is.
func set_cut(y: float) -> void:
	for i in _heads.size():
		var foot := _cranes.cranes[i].foot.y
		_heads[i].visible = foot + Cranes.TOP < y
		_ropes[i].visible = _heads[i].visible
		_tongs[i].visible = _heads[i].visible
	for i in _crates.size():
		_crates[i].visible = _cranes.crates[i].pos.y < y


## Call after cranes.update.
func refresh() -> void:
	for i in _heads.size():
		var c := _cranes.cranes[i]
		var now := [c.turn, c.drop, c.load != null]
		if _shown[i] == now:
			continue
		_shown[i] = now
		var out := c.out()
		var turned := Basis(Vector3.UP, atan2(out.x, out.z))
		var tip := c.tip()
		_heads[i].basis = turned
		_ropes[i].transform = MachineWorks.between(tip + Vector3.UP * 0.4, tip + Vector3.UP * c.drop, 1)
		_tongs[i].transform = Transform3D(turned, tip)
		for k in 2:  # they hang open until they hold something
			_tongs[i].get_child(k).rotation.z = 0.0 if c.load != null else (0.5 if k else -0.5) * -1
	if _crates_shown == _cranes.version:
		return
	_crates_shown = _cranes.version
	for i in _crates.size():
		var crate := _cranes.crates[i]
		_crates[i].transform = Transform3D(Basis(Vector3.UP, crate.yaw), crate.pos)


# ---------- meshes ----------
static func part(mesh: Mesh) -> MeshInstance3D:
	var node := MeshInstance3D.new()
	node.mesh = mesh
	node.material_override = Surfaces.material
	return node


## A bar in the y-z plane.
static func beam(m: RotationView.Maker, from: Vector3, to: Vector3, thick: float, color: Color) -> void:
	var box := BoxMesh.new()
	box.size = Vector3(thick, thick, from.distance_to(to))
	m.add(box, Transform3D(Basis(Vector3.RIGHT, -atan2(to.y - from.y, to.z - from.z)), (from + to) / 2), color)


## Mast, boom and brace, about the crane's foot, pointing to +z.
static func boom_mesh(boom: float) -> ArrayMesh:
	var key := "boom%s" % boom
	if not _meshes.has(key):
		var m := RotationView.Maker.new()
		var top := Cranes.TOP
		m.box(Vector3(0.28, top - 1.4, 0.28), Vector3(0, (top + 1.4) / 2, 0), WOOD)
		for y: float in [1.55, 2.6, top - 0.35]:
			m.box(Vector3(0.33, 0.08, 0.33), Vector3(0, y, 0), IRON)
		beam(m, Vector3(0, top + 0.12, -0.9), Vector3(0, top + 0.12, boom + 0.15), 0.2, WOOD)
		beam(m, Vector3(0, top - 1.5, 0.1), Vector3(0, top + 0.03, boom * 0.62), 0.14, DARK)
		m.box(Vector3(0.5, 0.5, 0.5), Vector3(0, top - 0.1, -0.75), RotationView.STONE)  # counterweight
		m.box(Vector3(0.54, 0.06, 0.54), Vector3(0, top - 0.2, -0.75), IRON)
		for x: float in [-0.13, 0.13]:
			m.box(Vector3(0.05, 0.3, 0.3), Vector3(x, top + 0.06, boom), IRON)
		_meshes[key] = m.done()
	return _meshes[key]


static func _mesh(piece: String) -> ArrayMesh:
	if not _meshes.has(piece):
		var m := RotationView.Maker.new()
		if piece == "jaw":  # turns about its pin, 0.35 above its point
			m.box(Vector3(0.05, 0.24, 0.05), Vector3(0.12, 0.24, 0), IRON, true, 0.35)
			m.box(Vector3(0.05, 0.2, 0.05), Vector3(0.12, 0.06, 0), IRON, true, -0.45)
			m.box(Vector3(0.1, 0.08, 0.08), Vector3(0.0, 0.38, 0), IRON)
		else:
			const S := Cranes.SIZE
			m.box(Vector3(S - 0.06, S - 0.06, S - 0.06), Vector3(0, S / 2, 0), WOOD)
			for a: float in [-0.46, 0.46]:
				for b: float in [-0.46, 0.46]:
					m.box(Vector3(0.08, S, 0.08), Vector3(a, S / 2, b), DARK)
					m.box(Vector3(S, 0.08, 0.08), Vector3(0, S / 2 + a, b), DARK)
					m.box(Vector3(0.08, 0.08, S), Vector3(a, S / 2 + b, 0), DARK)
			for z: float in [-0.485, 0.485]:
				m.box(Vector3(1.2, 0.09, 0.02), Vector3(0, S / 2, z).rotated(Vector3.BACK, -PI / 4), DARK, true, PI / 4)
			for x: float in [-0.08, 0.08]:  # the ring the tongs take
				m.box(Vector3(0.04, 0.14, 0.05), Vector3(x, S + 0.05, 0), IRON)
			m.box(Vector3(0.2, 0.04, 0.05), Vector3(0, S + 0.11, 0), IRON)
		_meshes[piece] = m.done()
	return _meshes[piece]
