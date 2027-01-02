shader_type spatial;
render_mode specular_disabled;
// Bark and stone, with moss where they face up. COLOR as for the leaves
#include "sway.gdshaderinc"
uniform sampler2D skin : source_color, filter_nearest_mipmap, repeat_enable;
uniform vec3 moss : source_color = vec3(0.2, 0.28, 0.12);
uniform float mossy = 0.0;
varying float up;
varying vec3 tint;

void vertex() {
	vec3 root = MODEL_MATRIX[3].xyz, world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	up = normalize(MODEL_NORMAL_MATRIX * NORMAL).y;
	tint = COLOR.r * mix(vec3(0.82, 0.84, 0.86), vec3(1.06, 1.0, 0.92), chance(root.xz));
	if (COLOR.g > 0.0) VERTEX = (inverse(MODEL_MATRIX) * vec4(blown(world, root, COLOR.g, 0.0), 1.0)).xyz;
}

void fragment() {
	vec3 base = texture(skin, UV).rgb;
	ALBEDO = mix(base * tint, moss * (0.6 + base.g), mossy * smoothstep(0.35, 0.75, up + (base.g - 0.3) * 0.6));
	ROUGHNESS = 1.0;
}
