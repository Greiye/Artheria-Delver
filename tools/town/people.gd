extends SceneTree
# Makes one mesh with one texture of the soldier's five pieces, for the people about town: one draw call each instead of five.
#   godot --headless --path . -s tools/town/people.gd      then open the project once, or --import, for the picture. After tools/pixel_people.py
# The corner's colour says what is dyed: red the shirt, green the breeches. The cloth is bleached so that white dyes white.
const FROM := "res://demo/models/soldier.glb"
const MESH := "res://demo/town/townsfolk.res"
const PICTURE := "res://demo/town/townsfolk.webp"
const SIZE := Vector2(384, 128)
const PLACE := {"Body_Material": Rect2i(0, 0, 128, 128), "Head_Material": Rect2i(128, 0, 128, 128), "BootAndSkin_Material": Rect2i(256, 0, 128, 128)}
const LIT := 0.76           # how bright the lit cloth is, as in CombatDummy.Bleach

func _init() -> void:
	var soldier: Node = load(FROM).instantiate()
	var picture := Image.create_empty(int(SIZE.x), int(SIZE.y), false, Image.FORMAT_RGB8)
	var to := []
	to.resize(Mesh.ARRAY_MAX)
	for i in [[Mesh.ARRAY_VERTEX, PackedVector3Array()], [Mesh.ARRAY_NORMAL, PackedVector3Array()], [Mesh.ARRAY_TEX_UV, PackedVector2Array()], [Mesh.ARRAY_COLOR, PackedColorArray()], [Mesh.ARRAY_BONES, PackedInt32Array()], [Mesh.ARRAY_WEIGHTS, PackedFloat32Array()], [Mesh.ARRAY_INDEX, PackedInt32Array()]]: to[i[0]] = i[1]
	var done := {}
	for piece: MeshInstance3D in soldier.find_children("*", "MeshInstance3D", true, false):
		var paint: BaseMaterial3D = piece.mesh.surface_get_material(0)
		var place: Rect2i = PLACE[paint.resource_name]
		if not done.has(paint.resource_name):
			done[paint.resource_name] = true
			var image := paint.albedo_texture.get_image()
			if image.is_compressed(): image.decompress()
			image.clear_mipmaps()
			image.convert(Image.FORMAT_RGB8)
			if paint.resource_name == "Body_Material": bleach(image)
			picture.blit_rect(image, Rect2i(Vector2i.ZERO, place.size), place.position)
		var arrays := piece.mesh.surface_get_arrays(0)
		var first: int = to[Mesh.ARRAY_VERTEX].size()
		var dye := Color(1, 0, 0) if piece.name.begins_with("body_Cube") or piece.name.begins_with("arm_") else Color(0, 1, 0) if piece.name.begins_with("hips_Cube") or piece.name.begins_with("leg_") else Color(0, 0, 0)
		for uv: Vector2 in arrays[Mesh.ARRAY_TEX_UV]:
			to[Mesh.ARRAY_TEX_UV].append((Vector2(place.position) + uv * Vector2(place.size)) / SIZE)
			to[Mesh.ARRAY_COLOR].append(dye)
		for i in [Mesh.ARRAY_VERTEX, Mesh.ARRAY_NORMAL, Mesh.ARRAY_BONES, Mesh.ARRAY_WEIGHTS]: to[i].append_array(arrays[i])
		for i in arrays[Mesh.ARRAY_INDEX]: to[Mesh.ARRAY_INDEX].append(first + i)
	picture.save_webp(PICTURE)
	# No LODs: the soldier is 2 cm high before its skeleton makes it big, and simplifying that loses the head. 936 triangles do
	var made := ArrayMesh.new()
	made.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, to)
	print("%d triangles, %d corners, %s" % [to[Mesh.ARRAY_INDEX].size() / 3, to[Mesh.ARRAY_VERTEX].size(), error_string(ResourceSaver.save(made, MESH, ResourceSaver.FLAG_COMPRESS))])
	soldier.free()
	quit()

func bleach(image: Image) -> void:
	for y in image.get_height():
		for x in image.get_width():
			var was := image.get_pixel(x, y)
			var v := minf(1.0, pow(maxf(was.r, maxf(was.g, was.b)) / LIT, 0.7))
			image.set_pixel(x, y, Color(v, v, v))
