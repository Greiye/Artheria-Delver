## Draws the loads on carrying belts: one MultiMesh, written only when something moved.
class_name LoadView
extends MultiMeshInstance3D

const SIZE := 0.22
const ABOVE := 0.22 + SIZE / 2  ## the canvas

var _goods: Conveyors
var _shown := -1


func _init() -> void:
	multimesh = MultiMesh.new()
	multimesh.transform_format = MultiMesh.TRANSFORM_3D
	multimesh.use_colors = true
	var sack := RotationView.Maker.new()
	sack.box(Vector3(SIZE, SIZE * 0.8, SIZE), Vector3(0, -SIZE * 0.1, 0), Color.WHITE)
	sack.box(Vector3(SIZE * 0.5, SIZE * 0.2, SIZE * 0.5), Vector3(0, SIZE * 0.4, 0), Color(0.8, 0.8, 0.8))
	multimesh.mesh = sack.done()
	var mat := StandardMaterial3D.new()
	mat.vertex_color_use_as_albedo = true
	mat.vertex_color_is_srgb = true
	mat.roughness = 0.95
	material_override = mat


func rebuild(goods: Conveyors) -> void:
	_goods = goods
	_shown = -1
	var most := 0
	for row in goods.rows:
		most += ceili(row.length / Conveyors.GAP) + 2
	multimesh.instance_count = most
	refresh()


func refresh() -> void:
	if _goods == null or _shown == _goods.version:
		return
	_shown = _goods.version
	var i := 0
	for row in _goods.rows:
		var start := row.from + Vector3.UP * ABOVE
		for j in row.at.size():
			multimesh.set_instance_transform(i, Transform3D(Basis.IDENTITY, start + row.along * row.at[j]))
			multimesh.set_instance_color(i, FlowSim.KINDS[row.kinds[j]].color)
			i += 1
	multimesh.visible_instance_count = i
