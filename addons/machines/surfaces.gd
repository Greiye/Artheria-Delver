## Textures of machine parts, furniture and ground: one 32 KB sheet of grey tiles
## (surfaces.webp, from tools/gen-painted.py) that vary the colour under them. A mesh
## says which tile it wears in its vertex colour's alpha, so parts of every colour and
## surface share one material, and equal blocks one mesh: Godot can draw them together.
class_name Surfaces

enum Tile {
	FLAT, WOOD, METAL, STONE, CLOTH, ROPE, LEAF, GRIT, LEATHER, TREAD,
	AND, OR, XOR, NOT, LATCH, TOGGLE, DELAY, PULSE, NIGHT, BOLT,  # symbols, once over a face
}

const SHEET: TextureLayered = preload("surfaces.webp")

## What the named colours are made of. Others get GRIT, which hardly shows.
static var _made_of: Dictionary[Color, Tile] = {
	MachineWorks.WOOD: Tile.WOOD, RotationView.WOOD: Tile.WOOD, RotationView.DARK: Tile.WOOD,
	MachineWorks.IRON: Tile.METAL, MachineWorks.BRASS: Tile.METAL, RotationView.IRON: Tile.METAL,
	RotationView.BRASS: Tile.METAL, RotationView.STEEL: Tile.METAL, RotationView.PAINTED: Tile.METAL,
	TrapView.STEEL: Tile.METAL, ElectricView.COPPER: Tile.METAL, SteamView.COPPER: Tile.METAL, SteamView.SOOT: Tile.METAL,
	MachineWorks.SLATE: Tile.STONE, RotationView.STONE: Tile.STONE, RotationView.GROOVE: Tile.STONE,
	RotationView.CLOTH: Tile.CLOTH, MoverView.ROPE: Tile.ROPE,
	MachineWorks.ACCENT: Tile.FLAT, TrapView.HOLE: Tile.FLAT,
}
static var material := _material()
static var textured := true
static var _blocks: Dictionary[Array, ArrayMesh] = {}
static var _areas: Dictionary[Mesh, Vector3] = {}
static var _painted: Dictionary[Array, ArrayMesh] = {}


static func _material() -> ShaderMaterial:
	var m := ShaderMaterial.new()
	m.shader = preload("surface.gdshader")
	m.set_shader_parameter("surfaces", SHEET)
	return m


## Plain colours instead. RotationView has materials of its own.
static func set_textures(on: bool) -> void:
	textured = on
	material.set_shader_parameter("textured", float(on))


static func of(color: Color) -> Tile:
	return _made_of.get(color, Tile.GRIT)


## The colour with its tile, and for rotating parts whether it turns, in the alpha.
static func code(color: Color, tile: Tile, turns := false) -> Color:
	return Color(color, (tile * 2 + int(turns)) / 255.0)


## A block of one colour. at: where it goes; neighbours get other bits of the tile.
static func block(size: Vector3, color: Color, tile: Tile, at := Vector3.ZERO) -> ArrayMesh:
	var bit := absi(hash(at.snappedf(0.001))) % 8
	var key := [size, color, tile, bit]
	if not _blocks.has(key):
		var box := BoxMesh.new()
		box.size = size
		_blocks[key] = paint(box, color, tile, Vector2(bit * 0.375, bit * 0.25))
	return _blocks[key]


## Any mesh in one colour and tile.
static func paint(mesh: Mesh, color: Color, tile: Tile, shift := Vector2.ZERO) -> ArrayMesh:
	var from := mesh.surface_get_arrays(0)
	var arrays := []
	arrays.resize(Mesh.ARRAY_MAX)
	for kind: int in [Mesh.ARRAY_VERTEX, Mesh.ARRAY_NORMAL, Mesh.ARRAY_INDEX]:
		arrays[kind] = from[kind]
	arrays[Mesh.ARRAY_TEX_UV] = lay(mesh, from, tile, shift)
	var colors := PackedColorArray()
	colors.resize(from[Mesh.ARRAY_VERTEX].size())
	colors.fill(code(color, tile))
	arrays[Mesh.ARRAY_COLOR] = colors
	var out := ArrayMesh.new()
	out.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
	return out


## Texture coordinates in metres, with the grain (v) along the mesh's longest side.
## Cylinders are wrapped round, and a symbol fills each face once.
static func lay(mesh: Mesh, arrays: Array, tile: Tile, shift := Vector2.ZERO) -> PackedVector2Array:
	var points: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var normals: PackedVector3Array = arrays[Mesh.ARRAY_NORMAL]
	var uvs := PackedVector2Array()
	uvs.resize(points.size())
	var size := mesh.get_aabb().size
	var tube := mesh as CylinderMesh
	var grain := 1 if tube != null else size.max_axis_index()
	for i in points.size():
		var p := points[i]
		var face := normals[i].abs().max_axis_index()
		if tile >= Tile.AND:
			var q := p / size
			uvs[i] = Vector2(0.5, 0.5) + (Vector2(q.x, -q.y) if face == 2 else Vector2(-q.z, -q.y) if face == 0 else Vector2(q.x, q.z))
		elif tube != null and face != 1:
			uvs[i] = shift + Vector2(arrays[Mesh.ARRAY_TEX_UV][i].x * TAU * tube.bottom_radius, p.y)
		else:
			var v := grain if grain != face else (face + 1) % 3
			uvs[i] = shift + Vector2(p[3 - face - v], p[v])
	return uvs


# ---------- paint ----------
## The paint of a decor entry, transparent for none.
static func paint_of(decor: Variant) -> Color:
	var css: Variant = decor.get("paint") if decor is Dictionary else null
	return Color.from_string(css, Color.TRANSPARENT) if css is String else Color.TRANSPARENT


## What paint leaves alone on a part made of these meshes: metal fittings and leaves, unless
## the part is mostly metal, or nothing but leaves.
static func unpainted(meshes: Array) -> Array:
	var all := Vector3.ZERO
	for mesh: Mesh in meshes:
		if not _areas.has(mesh):
			_areas[mesh] = _area(mesh)
		all += _areas[mesh]
	if all.x == 0 and all.y == 0:
		return []
	return [Tile.LEAF] if all.x < 0.25 * (all.x + all.y) else [Tile.LEAF, Tile.METAL, Tile.TREAD]


# The surface that is leaves (z), metal (y) and anything else that takes paint (x).
static func _area(mesh: Mesh) -> Vector3:
	var arrays := mesh.surface_get_arrays(0)
	var at: PackedVector3Array = arrays[Mesh.ARRAY_VERTEX]
	var index: PackedInt32Array = arrays[Mesh.ARRAY_INDEX] if arrays[Mesh.ARRAY_INDEX] != null else PackedInt32Array(range(at.size()))
	var out := Vector3.ZERO
	for i in range(0, index.size(), 3):
		var tile := roundi(arrays[Mesh.ARRAY_COLOR][index[i]].a * 255) / 2
		if tile < Tile.AND and tile != Tile.FLAT:
			var kind := 2 if tile == Tile.LEAF else 1 if tile in [Tile.METAL, Tile.TREAD] else 0
			out[kind] += (at[index[i + 1]] - at[index[i]]).cross(at[index[i + 2]] - at[index[i]]).length()
	return out


## The mesh in another colour, with its textures and its lighter and darker parts. Fire
## and symbols stay as they are. lift: the power that the mesh's shader raises its
## colours by, 1 / 1.8 for furniture.
static func repaint(mesh: Mesh, color: Color, keep: Array, lift := 1.0) -> ArrayMesh:
	var key := [mesh, color, keep]
	if not _painted.has(key):
		var arrays := mesh.surface_get_arrays(0)
		var colors: PackedColorArray = arrays[Mesh.ARRAY_COLOR]
		for i in colors.size():
			var tile := roundi(colors[i].a * 255) / 2
			if tile >= Tile.AND or tile == Tile.FLAT or tile in keep:
				continue
			var shade := clampf(pow(colors[i].get_luminance(), lift) / 0.36, 0.6, 1.0)
			var to := color * shade
			colors[i] = Color(pow(to.r, 1 / lift), pow(to.g, 1 / lift), pow(to.b, 1 / lift), colors[i].a)
		arrays[Mesh.ARRAY_COLOR] = colors
		var out := ArrayMesh.new()
		out.add_surface_from_arrays(Mesh.PRIMITIVE_TRIANGLES, arrays)
		_painted[key] = out
	return _painted[key]


## Repaint every block under a node. Blocks that look like the floor are left alone.
static func paint_over(root: Node3D, color: Color) -> void:
	if color.a == 0 or root == null:
		return
	var blocks := []
	for node: Node in [root] + root.find_children("*", "MeshInstance3D", true, false):
		if node is MeshInstance3D and node.material_override == material and not node.has_meta("floor"):
			blocks.append(node)
	var keep := unpainted(blocks.map(func(b: MeshInstance3D) -> Mesh: return b.mesh))
	for b: MeshInstance3D in blocks:
		b.mesh = repaint(b.mesh, color, keep)
