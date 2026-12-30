// Pipes and hoses: textured like every machine part, and cut off above a height.
shader_type spatial;
#include "surfaces.gdshaderinc"

uniform float cut_y = 1000000.0;
varying flat int tile;
varying float height;

void vertex() {
	tile = surface_tile(COLOR.a);
	height = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

void fragment() {
	if (height > cut_y) discard;
	vec3 c = surface(COLOR.rgb, UV, tile);
	ALBEDO = OUTPUT_IS_SRGB ? c : pow(c, vec3(2.2)); // the Compatibility renderer lights in sRGB
	ROUGHNESS = tile == 2 ? 0.6 : 0.9;
}
