## How hard wind and water drive a windmill or water wheel, from what stands around it.
## The result is a share of the part's own speed and power: 1 is the figure in its table,
## 0 is still, and below 0 turns it round.
class_name NaturalPower

## Metres above the ground where wind has its normal strength, and what each metre adds.
const WIND_HEIGHT := 5.0
const WIND_A_METRE := 0.1
const WIND_MIN := 0.75
const WIND_MAX := 1.5
const OPEN_AHEAD := 8.0  ## metres in front of the sails that must be free for full wind
const SHELTERED := 0.25  ## what is left of the wind straight behind a wall
const STEP := 0.25  ## the wind comes in steps, so small edits don't change a machine
const STREAM := 0.5  ## water under a wheel, against 1 for water falling on one side


static func is_natural(kind: int) -> bool:
	return is_wind(kind) or is_water(kind)


static func is_wind(kind: int) -> bool:
	return kind == RotationParts.Kind.WINDMILL or kind == RotationParts.Kind.HUB


static func is_water(kind: int) -> bool:
	return kind == RotationParts.Kind.WATER_WHEEL or kind == RotationParts.Kind.LARGE_WATER_WHEEL


## reversed: the part's "inv". Without a site, as in a demo, everything gives its normal power.
static func drive(site: MachineSite, id: int, s: RotationParts.Shape, reversed: bool) -> float:
	if site == null or not is_natural(s.kind):
		return 1.0
	if site.drives.has(id):  # worked out on export
		return site.drives[id]
	return wind(site, s) if is_wind(s.kind) else water(site, s, reversed)


static func wind(site: MachineSite, s: RotationParts.Shape) -> float:
	var up := s.centre.y - site.ground_at(s.centre.x, s.centre.z)
	var high := clampf(1.0 + (up - WIND_HEIGHT) * WIND_A_METRE, WIND_MIN, WIND_MAX)
	var side := Vector3.UP.cross(s.dir)
	var from := s.centre + s.dir * (s.size[s.axis] / 2 + 0.05)
	var out := (s.size.y / 2) * 0.7
	var free := 0.0
	for at: Vector3 in [Vector3.ZERO, Vector3.UP * out, Vector3.DOWN * out, side * out, -side * out]:
		free += site.clear_way(from + at, s.dir, OPEN_AHEAD) / OPEN_AHEAD / 5.0
	return maxf(SHELTERED, snappedf(high * lerpf(SHELTERED, 1.0, free), STEP))


## Liquids stand still, so this goes by where the liquid touches the paddles. Falling on
## one side, level with the axle or higher, it pushes that side down at full power. Only
## under the axle it is a stream: half power, either way round. As high on both sides it
## holds the wheel still.
static func water(site: MachineSite, s: RotationParts.Shape, reversed: bool) -> float:
	const CELL := RotationParts.CELL
	var along := RotationParts.axis_vector(s.axis)
	var side := along.cross(Vector3.UP)
	var n := roundi((s.size.y / CELL - 1) / 2)
	var deep := roundi(s.size[s.axis] / CELL)
	var left := 0
	var right := 0
	var push := 0.0
	for u in range(-n, n + 1):
		for v in range(-n, n + 1):
			var far := Vector2(u, v).length()
			if far > n + 0.5 or far < n - 0.5:
				continue  # not where the paddles are
			for k in deep:
				var force := site.push_at(s.centre + side * u * CELL + Vector3.UP * v * CELL
						+ along * (k - (deep - 1) / 2.0) * CELL)
				if force <= 0.0:
					continue
				push = maxf(push, force)
				if v >= 0:
					right += int(u > 0)
					left += int(u < 0)
	if push == 0.0:
		return 0.0
	if left != right:
		# The heavy side goes down, whichever way the wheel faces.
		var turn := side.cross(Vector3.DOWN).dot(along) * (1.0 if right > left else -1.0)
		return push * turn * s.dir[s.axis] * (-1.0 if reversed else 1.0)
	return push * STREAM if left == 0 else 0.0


## What to add when someone points at it.
static func note(s: RotationParts.Shape, drive_now: float) -> String:
	if s.kind == RotationParts.Kind.HUB and s.sails.is_empty():
		return "It has no sails yet. Pick Sail and click the hub."
	if is_wind(s.kind):
		return "Wind %d%%." % roundi(drive_now * 100)
	if drive_now == 0.0:
		return "Let liquid reach its lowest paddles but not its axle, or fall on one side of it."
	return "Driven by %s, %d%%." % ["a fall" if falls(drive_now) else "a stream", roundi(absf(drive_now) * 100)]


## Is it a fall that turns a wheel, so that the liquid decides which way it goes?
static func falls(drive_now: float) -> bool:
	return drive_now < 0.0 or drive_now > STREAM
