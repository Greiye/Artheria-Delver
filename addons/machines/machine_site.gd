## What machines need to know of the building they stand in. In the editor that is the
## BuildWorld itself; a game has a BakedSite instead, made from an exported file.
class_name MachineSite


## Output of one machine part feeds another. Port is "", "reset" on a latch or trap,
## "belt" between two pulleys, which carries rotation instead of a signal, "cable"
## between two electrical parts or "rope" from a winch to a portcullis.
class LogicLink:
	var from: int
	var to: int
	var port: String

	func _init(p_from: int, p_to: int, p_port := "") -> void:
		from = p_from
		to = p_to
		port = p_port


# Undo shares list entries with the live lists. So an edit replaces a decor entry,
# it never changes one in place; only running state (a lever's "on") does that.
var decor: Array = []
## Links between machine parts (decor ids), see LogicSim.
var links: Array = []
## By part: how far it reaches, when that was worked out on export. Metres to the first
## obstacle for a dart, a flame or a wire, a trap's head, or the rise of a lift.
var reaches: Dictionary[int, float] = {}
var drives: Dictionary[int, float] = {}  ## the same for wind and water, see NaturalPower
var heats: Dictionary[int, bool] = {}  ## the same for boilers: is there lava under them?
var swings: Dictionary[int, float] = {}  ## the same for how far a blade swings, in radians

## By bearing or piston: what it carries.
var loads: Dictionary[int, MovingLoad] = {}


func load_of(id: int) -> MovingLoad:
	return loads.get(id)


## The entry with this id, or null.
func part(id: int) -> Variant:
	for d: Variant in decor:
		if PartShape.id_of(d) == id:
			return d
	return null


func touches_anything(_box: AABB) -> bool:
	return false


## Height of the ground outside the building.
func ground_at(_x: float, _z: float) -> float:
	return 0.0


## How hard the liquid at this point pushes a water wheel. 0 where there is none.
func push_at(_at: Vector3) -> float:
	return 0.0


## Is there lava at this point?
func hot_at(_at: Vector3) -> bool:
	return false


## Metres from a point to the first block, wall or piece, up to reach.
func clear_way(from: Vector3, dir: Vector3, reach: float) -> float:
	const LONG := 0.5
	const SHORT := 0.05
	var free := 0.0
	while free < reach and not _hits(from, dir, free, LONG):
		free += LONG
	while free < reach and not _hits(from, dir, free, SHORT):
		free += SHORT
	return minf(free, reach)


## The same straight down, to the last millimetre, ground included: how far something falls.
func fall(from: Vector3, reach: float) -> float:
	return clampf(from.y - ground_at(from.x, from.z), 0, reach)


func _hits(from: Vector3, dir: Vector3, at: float, length: float) -> bool:
	return touches_anything(AABB(from + dir * at, dir * length).abs().grow(0.01))
