shader_type spatial;
render_mode specular_disabled;
// One pixel picture on any shape, by world position: walls and timber. The corner's colour tints it
#include "pixel_ground.gdshaderinc"
uniform sampler2D picture : source_color, filter_nearest_mipmap, repeat_enable;
uniform vec3 tint = vec3(1.0);      // above 1 makes it paler

varying vec3 world;
varying vec3 facing;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = abs(normalize(MODEL_NORMAL_MATRIX * NORMAL));
}

void fragment() {
	vec2 at = spot(world, facing) / SIDE;
	if (facing.y <= 0.5) at.y = -at.y;      // pictures start at the top
	ALBEDO = min(texture(picture, at).rgb * tint * COLOR.rgb, vec3(1.0));
	ROUGHNESS = 1.0;
}
