shader_type spatial;
render_mode specular_disabled;
// Cobbles everywhere: the town's squares
#include "pixel_ground.gdshaderinc"

varying vec3 world;
varying vec3 facing;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = abs(normalize(MODEL_NORMAL_MATRIX * NORMAL));
}

void fragment() {
	vec2 at = spot(world, facing);
	ALBEDO = texture(cobbles, at / SIDE).rgb * stone * shade(wear(at).r);
	ROUGHNESS = 1.0;
}
