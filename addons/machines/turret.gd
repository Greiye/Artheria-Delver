## A powered turret: turns towards a target it can see in front of it and shoots when
## it has it in line.
class_name Turret

const TURN := 1.8  ## radians a second
const PAUSE := 0.8  ## seconds between shots
const MUZZLE := 0.45  ## metres from its foot
const CHEST := 1.1  ## where it aims on a body

var at: Vector3  ## the pivot
var front: Vector3
var yaw := 0.0  ## in the world
var pitch := 0.0
var wait := PAUSE
var shots := 0


func _init(decor: Dictionary) -> void:
	yaw = PartShape.yaw_of(decor)
	front = Vector3(sin(yaw), 0, cos(yaw))
	var box := PartShape.saved_bounds(decor)
	at = Vector3(box.get_center().x, box.position.y + MUZZLE, box.get_center().z)
	if MachineCatalog.face_of(decor) == "ceiling":
		at.y = box.end.y - MUZZLE


## The way from the turret to a body's chest, or ZERO when it is out of reach, behind
## the turret or behind something.
func sight(world: MachineSite, feet: Vector3) -> Vector3:
	var way := feet + Vector3.UP * CHEST - at
	var far := way.length()
	if far > Traps.ELECTRICAL.trap_turret.reach or far < 0.1 or way.dot(front) < 0:
		return Vector3.ZERO
	var dir := way / far
	return way if world.clear_way(at + dir * 0.35, dir, far - 0.35) >= far - 0.4 else Vector3.ZERO


## way: from sight(). True on the frame it fires.
func update(dt: float, way: Vector3) -> bool:
	wait = maxf(0, wait - dt)
	if way == Vector3.ZERO:
		wait = maxf(wait, 0.3)  # a moment to run past a gap
		return false
	yaw = rotate_toward(yaw, atan2(way.x, way.z), TURN * dt)
	pitch = move_toward(pitch, atan2(way.y, Vector2(way.x, way.z).length()), TURN * dt)
	if wait > 0 or absf(angle_difference(yaw, atan2(way.x, way.z))) > 0.08:
		return false
	wait = PAUSE
	shots += 1
	return true
