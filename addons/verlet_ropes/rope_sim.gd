## Points joined by links of one length: Verlet steps, then every link pulled back to its length a few times over.
## Pinned points stay where they are put. A link that is cut, or stretched past snap_ratio, stays gone. No scene nodes.
class_name RopeSim
extends RefCounted

const FASTEST := 40.0  ## m/s, so nothing blows up when an end is thrown across the map
const STILL := 0.0004  ## metres a tick, below which a point counts as at rest

var points := PackedVector3Array()
var whole := PackedByteArray()  ## 1 per link that still holds
var link_length: float
var gravity := Vector3.DOWN * 9.8
var drag := 0.9  ## share of the speed lost per second
var rounds := 12
var snap_ratio := 0.0  ## a link longer than this many times its length snaps; 0 is never
var floor_y := -INF  ## loose points come to rest here
var _was := PackedVector3Array()
var _give := PackedFloat32Array()  ## 0 for a pinned point, 1 for a free one
var _quiet := 0


func _init(from: Vector3, to: Vector3, links: int, length: float) -> void:
	links = maxi(links, 1)
	link_length = maxf(length, 0.01) / links
	points.resize(links + 1)
	_give.resize(links + 1)
	_give.fill(1.0)
	whole.resize(links)
	whole.fill(1)
	for i in links + 1:
		points[i] = from.lerp(to, float(i) / links)
	_was = points.duplicate()


func pin(i: int, at: Vector3) -> void:
	if _give[i] == 0.0 and points[i].distance_squared_to(at) < STILL * STILL:
		return
	points[i] = at
	_was[i] = at
	_give[i] = 0.0
	_quiet = 0


func free_point(i: int) -> void:
	_give[i] = 1.0
	_quiet = 0


## At rest for half a second.
func still() -> bool:
	return _quiet > 30


func wake() -> void:
	_quiet = 0


func cut(link: int) -> bool:
	if link < 0 or link >= whole.size() or whole[link] == 0:
		return false
	whole[link] = 0
	_quiet = 0
	return true


## Do all links from point a to point b hold?
func joined(a: int, b: int) -> bool:
	return whole.slice(a, b).find(0) < 0


## The link nearest the way from one place to another, or -1 when none is within reach.
func link_near(from: Vector3, to: Vector3, reach: float) -> int:
	var best := -1
	var nearest := reach * reach
	for i in whole.size():
		if whole[i] == 0:
			continue
		var pair := Geometry3D.get_closest_points_between_segments(from, to, points[i], points[i + 1])
		var off := pair[0].distance_squared_to(pair[1])
		if off <= nearest:
			nearest = off
			best = i
	return best


## Length along the links that hold, as they are now.
func piece_length(a: int, b: int) -> float:
	var sum := 0.0
	for i in range(a, b):
		if whole[i] == 1:
			sum += points[i].distance_to(points[i + 1])
	return sum


## One tick. Gives the link that snapped, or -1.
func step(dt: float) -> int:
	if dt <= 0.0 or still():
		return -1
	var count := points.size()
	var keep := maxf(1.0 - drag * dt, 0.0)
	var fall := gravity * dt * dt
	var most := FASTEST * dt
	var before := points.duplicate()
	for i in count:
		if _give[i] == 0.0:
			continue
		points[i] += ((points[i] - _was[i]) * keep).limit_length(most) + fall
	_was = before

	for _round in rounds:
		for i in count - 1:
			if whole[i] == 0:
				continue
			var share := _give[i] + _give[i + 1]
			if share == 0.0:
				continue
			var way := points[i + 1] - points[i]
			var far := way.length()
			if far < 0.00001:
				continue
			way *= (far - link_length) / (far * share)
			points[i] += way * _give[i]
			points[i + 1] -= way * _give[i + 1]

	var moved := 0.0
	for i in count:
		if _give[i] == 1.0 and points[i].y < floor_y:
			points[i].y = floor_y
			_was[i] = _was[i].lerp(points[i], 0.5)  # drags to a stop
		moved = maxf(moved, points[i].distance_squared_to(before[i]))
	_quiet = _quiet + 1 if moved < STILL * STILL else 0
	return _snap() if snap_ratio > 0.0 else -1


# The most stretched link, one a tick: a rope parts in one place
func _snap() -> int:
	var worst := -1
	var most := link_length * snap_ratio
	for i in whole.size():
		if whole[i] == 0:
			continue
		var far := points[i].distance_to(points[i + 1])
		if far > most:
			most = far
			worst = i
	if worst >= 0:
		cut(worst)
	return worst
