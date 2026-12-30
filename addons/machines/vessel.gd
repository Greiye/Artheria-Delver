## Something that holds a liquid or goods, one kind at a time: a cask, or a pool in the
## building. Amounts are cubic metres. A pool is a stack of layers of different sizes, so
## its surface moves faster where the basin is narrow.
class_name Vessel

var kind := ""  ## a row of FlowSim.KINDS, "" when empty
var volume := 0.0
var capacity := 0.0
var goods := false  ## takes dry goods too, not only liquids
var only: Array = []  ## the kinds it takes; empty = any
var version := 0  ## goes up whenever the amount changes

var _bottom: float
var _tops: PackedFloat64Array  # height of the surface when that layer is full
var _sizes: PackedFloat64Array


## tops and sizes: height and volume of each layer, lowest first.
func _init(bottom: float, tops: PackedFloat64Array, sizes: PackedFloat64Array) -> void:
	_bottom = bottom
	_tops = tops
	_sizes = sizes
	for size in sizes:
		capacity += size


func fill(with: String, amount: float) -> void:
	kind = with if amount > 0 else ""
	volume = clampf(amount, 0, capacity)
	version += 1


func accepts(what: String) -> bool:
	return room() > 0 and (kind == "" or kind == what) and (goods or not FlowSim.KINDS[what].goods) \
			and (only.is_empty() or what in only)


func room() -> float:
	return capacity - volume


## Returns how much went in.
func put(what: String, amount: float) -> float:
	var fits := minf(amount, room())
	if fits > 0:
		fill(what, volume + fits)
	return fits


func take(amount: float) -> float:
	var out := minf(amount, volume)
	if out > 0:
		var left := volume - out
		fill(kind, left if left > 1e-9 else 0.0)
	return out


## The layer the surface is in.
func layer() -> int:
	var below := 0.0
	for i in _sizes.size():
		below += _sizes[i]
		if volume <= below + 1e-9:
			return i
	return _sizes.size() - 1


## Height of the surface.
func level() -> float:
	var i := layer()
	var below := 0.0
	for j in i:
		below += _sizes[j]
	return lerpf(_floor(i), _tops[i], clampf((volume - below) / _sizes[i], 0, 1))


## Height of the bottom of a layer.
func volume_height(i: int) -> float:
	return _floor(i)


## Square metres of surface.
func area() -> float:
	var i := layer()
	return _sizes[i] / (_tops[i] - _floor(i))


## How much lies below a height.
func volume_below(y: float) -> float:
	var sum := 0.0
	for i in _sizes.size():
		sum += _sizes[i] * clampf((y - _floor(i)) / (_tops[i] - _floor(i)), 0, 1)
	return sum


func _floor(i: int) -> float:
	return _tops[i - 1] if i > 0 else _bottom
