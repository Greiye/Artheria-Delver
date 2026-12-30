## Carrying belts: rows of conveyor cells that turn as one, and the loads on them. A load
## is PARCEL of one kind of goods. A row takes loads from the store behind it and hands
## them to the store or the row in front; when that is full, or there is none, they queue.
## Like FlowSim it moves goods only while that runs. No scene nodes.
class_name Conveyors

const PER_TURN := 2.0  ## metres
const PARCEL := 0.05  ## cubic metres, so a cask is 20 loads
const GAP := 0.3  ## metres between the middles of two loads
const STILL := 1e-5  ## metres; less is rounding
const RETRY := 0.1  ## seconds before a stuck row looks again


class Row:
	var parts: PackedInt32Array  ## in the order things travel at positive rpm
	var from: Vector3  ## middle of the edge where it begins
	var along: Vector3
	var length: float
	var rotor: int
	var first: Vector3i  ## its end cells
	var last: Vector3i
	var at := PackedFloat32Array()  ## metres from the beginning, rising
	var kinds := PackedStringArray()
	var wait := 0.0


var rows: Array[Row] = []
var version := 0  ## goes up when a load moved

var _turning: RotationSim
var _flow: FlowSim
var _row_at := {}  # cell: Row


## Which way the top moves at positive rpm.
static func along(s: RotationParts.Shape) -> Vector3:
	return RotationParts.axis_vector(s.axis).cross(Vector3.UP)


## Conveyor cells next to each other in the way they travel, as part numbers.
static func rows_of(shapes: Array[RotationParts.Shape]) -> Array[PackedInt32Array]:
	var there := {}
	for part in shapes.size():
		if shapes[part].kind == RotationParts.Kind.CONVEYOR:
			there[_key(FlowParts.cell_at(shapes[part].centre), shapes[part].axis)] = part
	var out: Array[PackedInt32Array] = []
	for key: Vector4i in there:
		var step := Vector3i(along(shapes[there[key]]))
		var cell := Vector3i(key.x, key.y, key.z)
		if there.has(_key(cell - step, key.w)):
			continue
		var row := PackedInt32Array()
		while there.has(_key(cell, key.w)):
			row.append(there[_key(cell, key.w)])
			cell += step
		out.append(row)
	return out


static func _key(cell: Vector3i, axis: int) -> Vector4i:
	return Vector4i(cell.x, cell.y, cell.z, axis)


## previous: from before an edit; loads stay on rows that didn't change.
func _init(turning: RotationSim = null, flow: FlowSim = null, previous: Conveyors = null) -> void:
	if turning == null:
		return
	_turning = turning
	_flow = flow
	for parts in rows_of(turning.shapes):
		var row := Row.new()
		row.parts = parts
		row.along = along(turning.shapes[parts[0]])
		row.length = parts.size() * FlowParts.CELL
		row.from = turning.shapes[parts[0]].centre - row.along * 0.25
		row.rotor = turning.first[parts[0]]
		row.first = FlowParts.cell_at(turning.shapes[parts[0]].centre)
		row.last = FlowParts.cell_at(turning.shapes[parts[-1]].centre)
		rows.append(row)
		for part in parts:
			_row_at[FlowParts.cell_at(turning.shapes[part].centre)] = row
		var was: Row = previous._row_at.get(row.first) if previous != null else null
		if was != null and was.from == row.from and was.along == row.along and was.length == row.length:
			row.at = was.at
			row.kinds = was.kinds


func clear() -> void:
	version += 1
	for row in rows:
		row.at.clear()
		row.kinds.clear()


func count() -> int:
	var sum := 0
	for row in rows:
		sum += row.at.size()
	return sum


func update(dt: float) -> void:
	if not _flow.running:
		return
	for row in rows:
		var rpm := _turning.rpm[row.rotor]
		if rpm == 0:
			continue
		row.wait -= dt
		if row.wait > 0:
			continue
		if not _move(row, rpm / 60 * PER_TURN * dt, rpm > 0):
			row.wait = RETRY


## False when nothing on the row could move.
func _move(row: Row, step: float, ahead: bool) -> bool:
	var moved := false
	var n := row.at.size()
	if n > 0:
		var lead := n - 1 if ahead else 0
		var far := row.length if ahead else 0.0
		if absf(far - row.at[lead]) <= absf(step) + 1e-4 and _hand_on(row, lead, ahead):
			row.at.remove_at(lead)
			row.kinds.remove_at(lead)
			n -= 1
			moved = true
		if ahead:
			var most := row.length
			for i in range(n - 1, -1, -1):
				var to := maxf(row.at[i], minf(row.at[i] + step, most))
				moved = moved or to - row.at[i] > STILL
				row.at[i] = to
				most = to - GAP
		else:
			var least := 0.0
			for i in n:
				var to := minf(row.at[i], maxf(row.at[i] + step, least))
				moved = moved or row.at[i] - to > STILL
				row.at[i] = to
				least = to + GAP
	moved = _load(row, ahead) or moved
	version += int(moved)
	return moved


## Take a load from the store behind.
func _load(row: Row, ahead: bool) -> bool:
	if not row.at.is_empty() and (row.at[0] < GAP if ahead else row.at[-1] > row.length - GAP):
		return false
	var way := Vector3i(row.along)
	var vessel := _flow.output(_flow.store_at(row.first - way if ahead else row.last + way))
	if vessel == null or vessel.volume < PARCEL - 1e-6 or not FlowSim.KINDS[vessel.kind].goods:
		return false
	_put(row, 0.0 if ahead else row.length, vessel.kind)
	vessel.take(PARCEL)
	_flow.wake()
	return true


func _put(row: Row, at: float, kind: String) -> void:
	var i := row.at.bsearch(at)
	row.at.insert(i, at)
	row.kinds.insert(i, kind)


## Off the end: into a store, or on to another row if it has a gap there.
func _hand_on(row: Row, load: int, ahead: bool) -> bool:
	var way := Vector3i(row.along)
	var cell := row.last + way if ahead else row.first - way
	var store := _flow.store_at(cell)
	if store != 0:
		return _flow.give(store, row.kinds[load], PARCEL)
	var next: Row = _row_at.get(cell)
	if next == null:
		return false
	var spot := (FlowParts.middle(cell) - next.from).dot(next.along)
	for at in next.at:
		if absf(at - spot) < GAP:
			return false
	_put(next, spot, row.kinds[load])
	next.wait = 0
	version += 1
	return true
