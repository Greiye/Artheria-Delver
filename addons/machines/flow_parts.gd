## Pipes, valves and casks: where they go on the half-metre grid and which join. The
## pump is a rotating part (RotationParts). Pure data and geometry, no scene nodes.
class_name FlowParts

const CELL := 0.5
const SIZES := {"flow_pipe": Vector3(0.5, 0.5, 0.5), "flow_valve": Vector3(0.5, 0.5, 0.5), "flow_cask": Vector3.ONE,
		"steam_boiler": Vector3.ONE, "steam_firebox": Vector3(1, 0.5, 1)}
## Parts that hold liquids or goods. Pipes, pumps and carrying belts that touch one put into
## its first vessel in `into` that takes the kind, and take from `out`. Each vessel is
## [cubic metres, kinds it takes (empty = any)]; no `out` = they take from the first of `into`.
## A machine that works goods adds a row here, and moves them from FlowSim.intake(id) to
## FlowSim.output(id) itself.
const STORES := {
	"flow_cask": {into = [[1.0, []]]},
	# Steam uses up what is in these. Nothing takes it out again.
	"steam_boiler": {into = [[0.6, ["water"]]], out = [0.0, []]},
	"steam_firebox": {into = [[0.2, ["timber"]]], out = [0.0, []]},
	# Workshop turns the one into the other.
	"mech_millstone": {into = [[0.2, ["grain"]]], out = [0.2, ["flour"]]},
	"mech_sawmill": {into = [[0.2, ["timber"]]], out = [0.2, ["plank"]]},
	"mech_press": {into = [[0.2, ["ore"]]], out = [0.2, ["plate"]]},
	"mech_mixer": {into = [[0.2, ["flour"]], [0.2, ["water"]]], out = [0.2, ["dough"]]},
}
## What some start full of when they are placed.
const HOLDS := {"steam_boiler": "water", "steam_firebox": "timber"}
const PUMP := "mech_pump"
const HOSE := "mech_hose"
const DIRS: Array[Vector3i] = [Vector3i.RIGHT, Vector3i.LEFT, Vector3i.BACK, Vector3i.FORWARD, Vector3i.UP, Vector3i.DOWN]


static func is_part(type: Variant) -> bool:
	return type is String and SIZES.has(type)


static func cell_at(p: Vector3) -> Vector3i:
	return Vector3i((p / CELL + Vector3.ONE * 1e-3).floor())


static func middle(cell: Vector3i) -> Vector3:
	return (Vector3(cell) + Vector3.ONE * 0.5) * CELL


static func is_store(type: Variant) -> bool:
	return type is String and STORES.has(type)


## Every cell a part fills.
static func cells_of(decor: Dictionary) -> Array[Vector3i]:
	var box := PartShape.saved_bounds(decor)
	var from := cell_at(box.position)
	var out: Array[Vector3i] = []
	var n := Vector3i((box.size / CELL).round()).max(Vector3i.ONE)
	for x in n.x:
		for y in n.y:
			for z in n.z:
				out.append(from + Vector3i(x, y, z))
	return out


## centre: of the part.
static func json(type: String, centre: Vector3) -> Dictionary:
	var made := MachineCatalog.part_json(type, centre - Vector3.UP * SIZES[type].y / 2, 0)
	if HOLDS.has(type):
		made.holds = HOLDS[type]
	return made


## The part in front of a face that was clicked.
static func place(type: String, point: Vector3, normal: Vector3) -> Dictionary:
	var axis := normal.abs().max_axis_index()
	var n := Vector3.ZERO
	n[axis] = signf(normal[axis])
	var cell := cell_at(point + n * 0.05)
	if SIZES[type].x < 1:
		return json(type, middle(cell))
	var centre := (point / CELL).round() * CELL
	centre[axis] = (cell[axis] + (1 if n[axis] > 0 else 0)) * CELL
	var half: float = SIZES[type].y / 2
	centre.y = (cell.y + 1) * CELL - half if n.y < 0 else cell.y * CELL + half
	if axis != 1 and n[axis] > 0:
		centre[axis] = cell[axis] * CELL + 0.5
	return json(type, centre)
