// Furniture from Artheria-Architect: its vertex colours, and the tile of its sheet that their alpha names.
shader_type spatial;
render_mode cull_disabled, diffuse_lambert, specular_disabled;
#include "res://addons/machines/surfaces.gdshaderinc"

varying flat int tile;

void vertex() {
	tile = surface_tile(COLOR.a);
}

void fragment() {
	vec3 c = surface(pow(COLOR.rgb, vec3(1.0 / 2.2)), UV, tile);
	ALBEDO = OUTPUT_IS_SRGB ? c : pow(c, vec3(2.2));
	ROUGHNESS = 0.95;
}
