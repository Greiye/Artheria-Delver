## Blocks and furniture that a bearing or piston carries as one piece, as solid boxes. Knows
## who stands on them, whom they would run into and where a ray meets them. The boxes
## are where things stand at rest; a pose (rest to now) moves them all at once.
class_name MovingLoad

const RADIUS := Traps.BODY_RADIUS
## Of the spheres that stand for a body, above its feet. The lowest clears a floor.
const HEIGHTS: Array[float] = [RADIUS + 0.12, 0.8, 1.15, Traps.BODY_HEIGHT - RADIUS]
const STEP := 0.15  ## how far feet may be off a floor and still stand on it


class Box:
	var at: Transform3D  ## its middle; the basis has no scale
	var back: Transform3D
	var half: Vector3
	var color: Color

	func _init(p_at: Transform3D, size: Vector3, p_color := Color.GRAY) -> void:
		at = p_at
		back = at.affine_inverse()
		half = size / 2
		color = p_color


var boxes: Array[Box] = []
var bounds := AABB()


func add(at: Transform3D, size: Vector3, color := Color.GRAY) -> void:
	var box := at * AABB(-size / 2, size)
	bounds = box if boxes.is_empty() else bounds.merge(box)
	boxes.append(Box.new(at, size, color))


## Do feet at this place, in rest space, stand on it?
func carries(feet: Vector3) -> bool:
	if not bounds.grow(STEP).has_point(feet):
		return false
	for box in boxes:
		if absf(box.at.basis.y.y) < 0.999:
			continue
		var p := box.back * feet
		if absf(p.x) < box.half.x and absf(p.z) < box.half.z and absf(p.y * signf(box.at.basis.y.y) - box.half.y) < STEP:
			return true
	return false


## Metres between a body and the nearest box, RADIUS when that is further.
## back: from the building's space to rest space.
func gap(back: Transform3D, feet: Vector3) -> float:
	var near := bounds.grow(RADIUS)
	var points := PackedVector3Array()
	for h in HEIGHTS:
		var p := back * (feet + Vector3(0, h, 0))
		if near.has_point(p):
			points.append(p)
	var least := RADIUS
	if points.is_empty():
		return least
	for box in boxes:
		for p in points:
			least = minf(least, ((box.back * p).abs() - box.half).max(Vector3.ZERO).length())
	return least


## Where a ray in rest space first meets it: [distance, normal], or empty. dir has length 1.
func ray(from: Vector3, dir: Vector3) -> Array:
	if not bounds.has_point(from) and bounds.intersects_ray(from, dir) == null:
		return []
	var best := INF
	var normal := Vector3.UP
	for box in boxes:
		var o := box.back * from
		var d := box.back.basis * dir
		var t_in := -INF
		var t_out := INF
		var side := 0
		for a in 3:
			if absf(d[a]) < 1e-9:
				if absf(o[a]) > box.half[a]:
					t_out = -INF
				continue
			var t0 := (-signf(d[a]) * box.half[a] - o[a]) / d[a]
			if t0 > t_in:
				t_in = t0
				side = a
			t_out = minf(t_out, (signf(d[a]) * box.half[a] - o[a]) / d[a])
		if t_in <= t_out and t_in >= 0 and t_in < best:
			best = t_in
			normal = box.at.basis[side] * -signf(d[side])
	return [] if best == INF else [best, normal]


# ---------- in a file ----------
## A row per box: middle, size, colour, and for turned ones the quaternion.
func to_rows() -> Array:
	var rows := []
	for box in boxes:
		var c := box.at.origin
		var s := box.half * 2
		var row := []
		for v: float in [c.x, c.y, c.z, s.x, s.y, s.z]:
			row.append(JsonText.r4(v))
		row.append("#" + box.color.to_html(false))
		if not box.at.basis.is_equal_approx(Basis.IDENTITY):
			var q := box.at.basis.get_rotation_quaternion()
			for v: float in [q.x, q.y, q.z, q.w]:
				row.append(JsonText.r4(v))
		rows.append(row)
	return rows


## Null when there is nothing in it. Damaged rows are left out.
static func from_rows(rows: Variant) -> MovingLoad:
	var made := MovingLoad.new()
	for row: Variant in JsonText.list(rows):
		if not row is Array or row.size() < 6:
			continue
		var n: Array = row.slice(0, 6) + (row.slice(7, 11) if row.size() >= 11 else [])
		if not n.all(JsonText.is_num):
			continue
		var turn := Quaternion(n[6], n[7], n[8], n[9]) if n.size() == 10 else Quaternion.IDENTITY
		var size := Vector3(n[3], n[4], n[5])
		if size.x <= 0 or size.y <= 0 or size.z <= 0 or turn.length_squared() < 0.5:
			continue
		made.add(Transform3D(Basis(turn.normalized()), Vector3(n[0], n[1], n[2])), size,
				Color.from_string(row[6], Color.GRAY) if row.size() > 6 and row[6] is String else Color.GRAY)
	return made if not made.boxes.is_empty() else null
