## Draws the people who work machines by hand: turning a crank, or walking in a
## treadwheel. A body is one mesh; only the two limbs that work move, and only while
## their shaft turns.
class_name WorkerView
extends Node3D

const Kind := RotationParts.Kind
const SKIN := Color(0.80, 0.60, 0.46)
const HAIR := Color(0.25, 0.17, 0.11)
const HOSE := Color(0.33, 0.29, 0.25)
const TUNICS: Array[Color] = [Color(0.55, 0.25, 0.18), Color(0.28, 0.38, 0.27), Color(0.27, 0.35, 0.48), Color(0.62, 0.50, 0.26)]
const HIP := 0.78
const SHOULDER := 1.36
const HANDLE := 0.2  ## how far a crank's handle is from its axle
const STRIDE := 1.3  ## metres walked for two steps

static var _meshes := {}

var _sim: RotationSim
var _who: Array[Worker] = []
var _shown := -1.0


class Worker:
	var node: Node3D
	var body: Node3D
	var limbs: Array[Node3D] = []
	var shape: RotationParts.Shape
	var rotor: int  ## of the shaft, or of the wheel they walk in
	var wheel: RotationParts.Shape
	var at := INF  ## the angle drawn


func rebuild(sim: RotationSim, decor: Array) -> void:
	_sim = sim
	_who.clear()
	for child in get_children():
		child.queue_free()
	for d: Variant in decor:
		if not PartShape.type_of(d) in ["mech_worker", "mech_walker"]:
			continue
		var id := PartShape.id_of(d)
		var w := Worker.new()
		w.shape = RotationParts.shape_of(d)
		w.rotor = sim.first[sim._index[id]]
		w.node = Node3D.new()
		w.node.transform = _place(w.shape)
		var walks := w.shape.kind == Kind.WALKER
		if walks:
			var wheel := RotationParts.wheel_of(d, decor)
			if wheel != 0:
				w.rotor = sim.first[sim._index[wheel]]
				w.wheel = sim.shapes[sim._index[wheel]]
		w.body = CraneView.part(body_mesh(walks, id % TUNICS.size()))
		w.node.add_child(w.body)
		for i in 2:
			var limb := CraneView.part(_limb(walks, id % TUNICS.size()))
			w.limbs.append(limb)
			w.node.add_child(limb)
		Surfaces.paint_over(w.node, Surfaces.paint_of(d))  # their clothes
		add_child(w.node)
		_who.append(w)
	refresh()


## Their feet, and which way they look: +z.
static func _place(s: RotationParts.Shape) -> Transform3D:
	return Transform3D(Basis(Vector3.UP, atan2(s.face.x, s.face.z)), s.centre - Vector3(0, s.size.y / 2, 0))


func set_cut(y: float) -> void:
	for w in _who:
		w.node.visible = w.node.position.y + 0.3 < y


## Call after sim.update.
func refresh() -> void:
	for w in _who:
		var angle := _sim.angle(w.rotor)
		if angle == w.at:
			continue
		w.at = angle
		if w.shape.kind == Kind.WALKER:
			_walk(w, angle)
		else:
			_crank(w, angle)


func _crank(w: Worker, angle: float) -> void:
	var facing := w.shape.dir[w.shape.axis]
	var grip := RotationView.crank_place(w.shape) * Transform3D(Basis(Vector3.BACK, angle * facing), Vector3.ZERO)
	var back := w.node.transform.affine_inverse()
	var middle := back * (grip * Vector3(0, HANDLE, 0))
	w.body.rotation.x = 0.12 + (middle.z - 0.5) * 0.4  # they lean into it
	for i in 2:
		var side := -1.0 if i == 0 else 1.0
		var hand := middle + Vector3(side * 0.09, 0, 0)
		w.limbs[i].transform = MachineWorks.between(w.body.transform * Vector3(side * 0.21, SHOULDER, 0), hand, 1)


func _walk(w: Worker, angle: float) -> void:
	var way := 1.0
	if w.wheel != null:
		way = signf(_sim.rpm[w.rotor] * w.wheel.dir[w.wheel.axis])
		if way != 0:
			w.body.rotation.y = 0.0 if way > 0 else PI
	var step := sin(angle * 1.16 / STRIDE * TAU * signf(way if way != 0 else 1.0))
	w.body.position.y = absf(step) * -0.03
	for i in 2:
		var side := -1.0 if i == 0 else 1.0
		var foot := Vector3(0, 0.02 + maxf(0, step * side) * 0.04, step * side * 0.3)
		w.limbs[i].transform = MachineWorks.between(Vector3(side * 0.1, HIP, 0), Vector3(side * 0.1, 0, 0) + foot, 1)


# ---------- meshes ----------
static func body_mesh(walks: bool, tunic := 0) -> ArrayMesh:
	var key := "%s%d" % [walks, tunic]
	if not _meshes.has(key):
		var m := RotationView.Maker.new()
		var color := TUNICS[tunic]
		m.box(Vector3(0.36, 0.62, 0.22), Vector3(0, 1.12, 0), color, false, 0.0, Surfaces.Tile.CLOTH)
		m.box(Vector3(0.40, 0.24, 0.26), Vector3(0, 0.74, 0), color.darkened(0.12), false, 0.0, Surfaces.Tile.CLOTH)
		m.box(Vector3(0.42, 0.06, 0.28), Vector3(0, 0.88, 0), HAIR, false, 0.0, Surfaces.Tile.FLAT)
		m.box(Vector3(0.10, 0.08, 0.10), Vector3(0, 1.46, 0), SKIN, false, 0.0, Surfaces.Tile.FLAT)
		m.box(Vector3(0.21, 0.23, 0.22), Vector3(0, 1.61, 0.01), SKIN, false, 0.0, Surfaces.Tile.FLAT)
		m.box(Vector3(0.05, 0.05, 0.05), Vector3(0, 1.60, 0.14), SKIN, false, 0.0, Surfaces.Tile.FLAT)
		m.box(Vector3(0.25, 0.09, 0.26), Vector3(0, 1.74, -0.01), HAIR, false, 0.0, Surfaces.Tile.FLAT)
		m.box(Vector3(0.25, 0.18, 0.06), Vector3(0, 1.64, -0.12), HAIR, false, 0.0, Surfaces.Tile.FLAT)
		if walks:  # hands on the hips
			for x: float in [-0.24, 0.24]:
				m.box(Vector3(0.1, 0.34, 0.12), Vector3(x, 1.2, -0.04), color.darkened(0.2), false, 0.0, Surfaces.Tile.CLOTH)
				m.box(Vector3(0.09, 0.09, 0.22), Vector3(x, 1.0, 0.03), SKIN, false, 0.0, Surfaces.Tile.FLAT)
		else:
			for x: float in [-0.1, 0.1]:
				m.box(Vector3(0.14, 0.7, 0.15), Vector3(x, 0.4, 0), HOSE, false, 0.0, Surfaces.Tile.FLAT)
				m.box(Vector3(0.15, 0.09, 0.26), Vector3(x, 0.045, 0.04), HAIR, false, 0.0, Surfaces.Tile.FLAT)
		_meshes[key] = m.done()
	return _meshes[key]


## An arm or a leg, 1 m long, to be stretched between its two ends.
static func _limb(leg: bool, tunic: int) -> ArrayMesh:
	var key := "limb%s%d" % [leg, tunic]
	if not _meshes.has(key):
		var m := RotationView.Maker.new()
		if leg:
			m.box(Vector3(0.14, 0.9, 0.15), Vector3(0, -0.05, 0), HOSE, false, 0.0, Surfaces.Tile.FLAT)
			m.box(Vector3(0.15, 0.12, 0.2), Vector3(0, 0.44, 0), HAIR, false, 0.0, Surfaces.Tile.FLAT)
		else:
			m.box(Vector3(0.1, 0.62, 0.11), Vector3(0, -0.19, 0), TUNICS[tunic].darkened(0.2), false, 0.0, Surfaces.Tile.CLOTH)
			m.box(Vector3(0.08, 0.38, 0.09), Vector3(0, 0.31, 0), SKIN, false, 0.0, Surfaces.Tile.FLAT)
		_meshes[key] = m.done()
	return _meshes[key]
