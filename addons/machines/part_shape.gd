## Type, id, place and bounds of a decor entry, from what the save says. DecorShape
## adds the furniture's real sizes; machine parts carry their own bounds.
class_name PartShape

## Bounds of something that has none.
const NONE := AABB(Vector3.ZERO, Vector3(-1, -1, -1))


static func type_of(decor: Variant) -> String:
	if decor is Dictionary:
		var type: Variant = decor.get("type")
		if type is String:
			return type
	return ""


static func id_of(decor: Variant) -> int:
	return int(JsonText.num(decor.get("id"))) if decor is Dictionary else 0


static func pos_of(decor: Dictionary) -> Vector3:
	return JsonText.vec(decor.get("pos"))


static func yaw_of(decor: Dictionary) -> float:
	return JsonText.num(decor.get("yaw"))


## Local to world for a decor at pos turned by yaw. +z is its front.
static func place(pos: Vector3, yaw: float) -> Transform3D:
	return Transform3D(Basis(Vector3.UP, yaw), pos)


## World bounds as saved, or NONE.
static func saved_bounds(decor: Variant) -> AABB:
	if not decor is Dictionary or not decor.get("bounds") is Dictionary:
		return NONE
	var b: Dictionary = decor.bounds
	for key: String in ["minx", "maxx", "minz", "maxz", "top"]:
		if not JsonText.is_num(b.get(key)):
			return NONE
	var y := pos_of(decor).y
	return AABB(Vector3(b.minx, y, b.minz), Vector3(b.maxx - b.minx, b.top - y, b.maxz - b.minz))


static func has_bounds(box: AABB) -> bool:
	return box.size.x >= 0
