shader_type spatial;
render_mode specular_disabled;
// Packed earth with cobbled walks. Where the walks go: YardModel.Walks
#include "res://demo/textures/pixel_ground.gdshaderinc"
uniform sampler2D earth : source_color, filter_nearest_mipmap, repeat_enable;
uniform sampler2D walks : filter_linear, repeat_disable;    // how far it is to the edge of a walk: 0.5 at the edge, 1 is 4 m inside
uniform vec3 soil : source_color = vec3(0.77, 0.76, 0.75);
uniform vec2 corner;
uniform vec2 size;

varying vec3 world;
varying vec3 facing;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = abs(normalize(MODEL_NORMAL_MATRIX * NORMAL));
}

void fragment() {
	vec2 at = spot(world, facing), worn = wear(at);
	float inside = (texture(walks, ((floor(world.xz * PIXELS) + 0.5) / PIXELS - corner) / size).r - 0.5) * 8.0 - (worn.g - 0.5) * 3.0;
	float paved = clamp(0.5 + inside / max(length(fwidth(world.xz)), 0.001), 0.0, 1.0);      // a hard edge near by, a soft one where pixels are too small to see
	vec3 mud = texture(earth, at / SIDE).rgb;
	mud = mix(vec3(dot(mud, vec3(0.333))), mud, 0.7) * soil;
	ALBEDO = mix(mud, texture(cobbles, at / SIDE).rgb * stone, paved) * shade(worn.r);
	ROUGHNESS = 1.0;
}
