## What moves in workshop machines besides their shafts: the timber on a saw bench, the
## head of a press and the metal under it, the lumps in a mixer. RotationView draws the
## frames. A piece only moves in a frame in which its machine worked, and is hidden while
## the machine waits for goods.
class_name WorkView

const Kind := RotationParts.Kind
const HOT := Color(0.95, 0.42, 0.12)
const DOUGH := Color(0.80, 0.70, 0.50)
const TIMBER := Vector3(0.5, 0.1, 0.12)  ## one half: along its way, up, along the axle
const ANVIL := 0.65  ## height of a press's anvil
const HEAD_UP := 1.15  ## height of the underside of its raised head
const BILLET := 0.3  ## width of the metal before the first blow
## Its thickness after each blow.
const THICK: Array[float] = [0.24, 0.16, 0.1, 0.05]

var _jobs: Array[Workshop.Job] = []
var _pieces: Array[Array] = []  # one list of nodes a job
var _shown := PackedFloat64Array()


func clear() -> void:
	_jobs.clear()
	_pieces.clear()
	_shown.clear()


## parent: stands level at the middle of the machine's underside.
func build(parent: Node3D, job: Workshop.Job) -> void:
	var nodes := []
	var put := func(size: Vector3, at: Vector3, color: Color) -> void:
		nodes.append(MachineWorks._block(parent, size, at, color))
	match job.shape.kind:
		Kind.SAWMILL:
			var bench := Node3D.new()
			bench.basis = RotationView.level_basis(job.shape.axis)
			parent.add_child(bench)
			for i in 2:
				nodes.append(MachineWorks._block(bench, TIMBER, Vector3.ZERO, RotationView.WOOD.lightened(0.25), Surfaces.Tile.WOOD))
		Kind.PRESS:
			put.call(Vector3(0.6, 0.3, 0.6), Vector3.ZERO, RotationView.IRON)
			put.call(Vector3(0.16, 0.55, 0.16), Vector3.ZERO, RotationView.WOOD)
			nodes.append(MachineWorks._block(parent, Vector3.ONE, Vector3.ZERO, HOT, Surfaces.Tile.FLAT))
		Kind.MIXER:
			var stir := Node3D.new()
			stir.position.y = 0.56
			parent.add_child(stir)
			nodes.append(stir)
			for i in 4:
				var at := Vector3(0.25 + 0.07 * i, 0, 0).rotated(Vector3.UP, TAU * i / 4 + 0.6)
				nodes.append(MachineWorks._block(stir, Vector3(0.2, 0.14, 0.17), at, DOUGH, Surfaces.Tile.FLAT))
	_jobs.append(job)
	_pieces.append(nodes)
	_shown.append(INF)
	_show(_jobs.size() - 1)


## Call after Workshop.update.
func refresh() -> void:
	for i in _jobs.size():
		if _key(_jobs[i]) != _shown[i]:
			_show(i)


static func _key(job: Workshop.Job) -> float:
	return job.part if job.has_work() else -1.0


## How thick the metal is, and how high the head's underside, both above the anvil.
static func press_state(part: float) -> Vector2:
	var turns: float = part * Workshop.TURNS[Kind.PRESS]
	var blow := mini(floori(turns), THICK.size() - 2)
	var head := lerpf(HEAD_UP - ANVIL, THICK[blow + 1], MechTraps.press_at(turns * TAU))
	var struck := turns - blow >= 0.1  # when the head is all the way down
	return Vector2(THICK[blow + 1] if struck else minf(THICK[blow], head), head)


func _show(i: int) -> void:
	var part := _jobs[i].part
	var nodes := _pieces[i]
	_shown[i] = _key(_jobs[i])
	var loaded := _jobs[i].has_work()
	match _jobs[i].shape.kind:
		Kind.SAWMILL:
			# In one piece until it is past the blade, then the halves part.
			var apart := TIMBER.z / 2 + 0.05 * smoothstep(0.7, 1.0, part)
			for side in 2:
				nodes[side].visible = loaded
				nodes[side].position = Vector3(part - 0.5, 1.05 + TIMBER.y / 2, apart if side else -apart)
		Kind.PRESS:
			var state := press_state(part)
			nodes[0].position.y = ANVIL + state.y + 0.15
			nodes[1].position.y = nodes[0].position.y + 0.425
			var wide := BILLET * sqrt(THICK[0] / state.x)  # as much metal as before
			nodes[2].visible = loaded
			nodes[2].scale = Vector3(wide, state.x, wide)
			nodes[2].position = Vector3(0.4 * smoothstep(0.88, 1.0, part), ANVIL + state.x / 2, 0)  # out of the way
		Kind.MIXER:
			nodes[0].visible = loaded
			nodes[0].rotation.y = part * Workshop.TURNS[Kind.MIXER] * TAU * 0.75  # a little behind the paddles
			for k in range(1, nodes.size()):
				nodes[k].scale = Vector3.ONE * lerpf(1.0, 0.25, part)
