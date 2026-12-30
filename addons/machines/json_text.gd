## JSON in and out. Godot reads every number as a float and writes 1 as "1.0",
## which the games' readers reject where they want a whole number. Here whole
## numbers stay ints both ways, as the web version writes them.
class_name JsonText


## Null when the text is not JSON.
static func parse(text: String) -> Variant:
	var json := JSON.new()
	if json.parse(text) != OK:
		return null
	return whole(json.data)


static func stringify(value: Variant, indent := "") -> String:
	return JSON.stringify(whole(value.duplicate(true)), indent, false, true)


## Whole floats to ints, through arrays and dictionaries, in place.
static func whole(value: Variant) -> Variant:
	match typeof(value):
		TYPE_FLOAT:
			var i := int(value)
			return i if float(i) == value and absf(value) < 1e15 else value
		TYPE_ARRAY:
			for i in value.size():
				var e: Variant = value[i]
				if typeof(e) == TYPE_FLOAT or typeof(e) == TYPE_ARRAY or typeof(e) == TYPE_DICTIONARY:
					value[i] = whole(e)
		TYPE_DICTIONARY:
			for key: Variant in value:
				value[key] = whole(value[key])
	return value


static func is_num(value: Variant) -> bool:
	return typeof(value) == TYPE_INT or typeof(value) == TYPE_FLOAT


## A number, or the fallback for anything else.
static func num(value: Variant, fallback := 0.0) -> float:
	return float(value) if is_num(value) else fallback


static func text(value: Variant, fallback := "") -> String:
	return value if value is String else fallback


## A nested array or an empty one, whatever the file holds.
static func list(value: Variant) -> Array:
	return value if value is Array else []


## {x, y, z} as a vector; missing fields count as 0.
static func vec(value: Variant) -> Vector3:
	if not value is Dictionary:
		return Vector3.ZERO
	return Vector3(num(value.get("x")), num(value.get("y")), num(value.get("z")))


## Vectors are 32-bit: rounding to 0.1 mm keeps 1.3 from being saved as 1.2999999523.
static func r4(v: float) -> float:
	return roundf(v * 1e4) / 1e4


static func xyz(v: Vector3) -> Dictionary:
	return {"x": r4(v.x), "y": r4(v.y), "z": r4(v.z)}
