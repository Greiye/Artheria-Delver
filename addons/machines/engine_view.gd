## The cylinder and rod of each steam engine, which rock as its flywheel turns.
## RotationView draws the rest. Only engines that turn are touched in a frame.
class_name EngineView

const PIN := 0.16  ## metres from the axle to the crank pin
const TRUNNION := 0.5  ## metres from the axle to what the cylinder rocks on
const ALONG := -0.12  ## the plane they move in


class Rocker:
	var id: int
	var cylinder: Node3D
	var rod: Node3D
	var way: float
	var shown := INF


var _all: Array[Rocker] = []


func clear() -> void:
	_all.clear()


## Local x towards the boiler, y up, z along the axle.
static func frame(s: RotationParts.Shape) -> Basis:
	return Basis(s.face, Vector3.UP, s.face.cross(Vector3.UP))


## root: stands level at the middle of the engine's underside.
func build(root: Node3D, id: int, s: RotationParts.Shape) -> void:
	var engine := Rocker.new()
	engine.id = id
	engine.way = -s.dir[s.axis]
	var body := Node3D.new()
	body.basis = frame(s)
	body.position.y = s.size.y / 2
	root.add_child(body)
	engine.cylinder = MeshInstance3D.new()
	engine.cylinder.mesh = RotationView.mesh_of("engine_cylinder")
	engine.rod = MeshInstance3D.new()
	engine.rod.mesh = RotationView.mesh_of("engine_rod")
	for node: MeshInstance3D in [engine.cylinder, engine.rod]:
		node.material_override = Surfaces.material
		body.add_child(node)
	_all.append(engine)


## Call once a frame, after the RotationSim.
func refresh(turning: RotationSim) -> void:
	for engine in _all:
		var angle: float = turning.angle(turning.first[turning._index[engine.id]]) * engine.way
		if angle == engine.shown:
			continue
		engine.shown = angle
		var pin := Vector3(cos(angle) * PIN, sin(angle) * PIN, ALONG)
		var pivot := Vector3(TRUNNION, 0, ALONG)
		var turn := Basis(Vector3.BACK, atan2(pivot.y - pin.y, pivot.x - pin.x))
		engine.cylinder.transform = Transform3D(turn, pivot)
		engine.rod.transform = Transform3D(turn, pin)
