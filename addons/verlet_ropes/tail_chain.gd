## Tails and ears that lag behind the body, on Godot's own spring bones: they follow the played clip, so a wag still shows.
class_name TailChain
extends SpringBoneSimulator3D

const JUMP := 1.0  ## metres in one frame that count as being put somewhere else

var _at := Vector3.INF


## chains: the name of each chain's first bone, with Vector3(stiffness, drag, gravity). Call it after every other modifier is
## on the skeleton. Null when the model has none of the bones.
static func grow(model: Node, chains: Dictionary) -> TailChain:
	var found := model.find_children("*", "Skeleton3D", true, false)
	if model is Skeleton3D:
		found = [model]
	if found.is_empty():
		return null
	var skeleton: Skeleton3D = found[0]
	var roots := chains.keys().filter(func(bone: String) -> bool: return skeleton.find_bone(bone) >= 0)
	if roots.is_empty():
		return null
	var tail := TailChain.new()
	tail.name = "TailChain"
	skeleton.add_child(tail)
	tail.setting_count = roots.size()
	for i in roots.size():
		var root := skeleton.find_bone(roots[i])
		var end := root
		while not skeleton.get_bone_children(end).is_empty():
			end = skeleton.get_bone_children(end)[0]
		var feel: Vector3 = chains[roots[i]]
		tail.set_root_bone(i, root)
		tail.set_end_bone(i, end)
		tail.set_extend_end_bone(i, true)
		tail.set_end_bone_length(i, maxf(skeleton.get_bone_rest(end).origin.length(), 0.01))
		tail.set_stiffness(i, feel.x)
		tail.set_drag(i, feel.y)
		tail.set_gravity(i, feel.z)
	return tail


# Moved across the map in one go: hang still there instead of streaming after it
func _process(delta: float) -> void:
	var at := (get_parent() as Node3D).global_position
	if _at.is_finite() and _at.distance_to(at) > maxf(JUMP, 60.0 * delta):
		reset()
	_at = at
