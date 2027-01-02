shader_type spatial;
render_mode specular_disabled;
// The castle's stone and slates, in the ground's pixels: one picture, and the corner's colour for what it is
#include "res://demo/textures/pixel_ground.gdshaderinc"
varying vec3 world;
varying vec3 facing;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = abs(MODEL_NORMAL_MATRIX * NORMAL);
}

void fragment() {
	vec2 at = facing.y > max(facing.x, facing.z) ? world.xz : facing.x > facing.z ? world.zy : world.xy;
	ALBEDO = texture(cobbles, at / SIDE).rgb * COLOR.rgb * 2.0 * shade(wear(at).r);
	ROUGHNESS = 1.0;
}
