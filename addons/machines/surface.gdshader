// Every still block of a machine part, in one material.
shader_type spatial;
#include "surfaces.gdshaderinc"

varying flat int tile;

void vertex() {
	tile = surface_tile(COLOR.a);
	// Rods and ropes are 1 m blocks stretched along their grain.
	UV.y *= tile > 9 ? 1.0 : abs(determinant(mat3(MODEL_MATRIX)));
}

void fragment() {
	vec3 c = surface(COLOR.rgb, UV, tile);
	ALBEDO = OUTPUT_IS_SRGB ? c : pow(c, vec3(2.2)); // the Compatibility renderer lights in sRGB
	ROUGHNESS = tile == 2 || tile == 9 ? 0.6 : 0.9;
}
