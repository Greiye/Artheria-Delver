shader_type spatial;
render_mode cull_disabled, specular_disabled;
// Leaf cards. COLOR: r light that gets in, g how much it sways, b a colour of its own
#include "sway.gdshaderinc"
uniform sampler2D sheet : source_color, filter_nearest_mipmap;
uniform vec3 cool : source_color = vec3(0.62, 0.78, 0.72);
uniform vec3 warm : source_color = vec3(1.0, 0.9, 0.62);
uniform float through = 0.55;      // light from behind
varying vec3 tint;

void vertex() {
	vec3 root = MODEL_MATRIX[3].xyz, world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	tint = mix(cool, warm, fract(COLOR.b * 0.6 + chance(root.xz) * 0.7)) * COLOR.r;
	VERTEX = (inverse(MODEL_MATRIX) * vec4(blown(world, root, COLOR.g, min(COLOR.g, 0.3) * 0.12), 1.0)).xyz;
}

void fragment() {
	vec4 leaf = texture(sheet, UV);
	// Small ones would thin out to nothing far away
	ALPHA = leaf.a * (1.0 + 0.35 * max(0.0, textureQueryLod(sheet, UV).x));
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	ALBEDO = leaf.rgb * tint;
	NORMAL = FRONT_FACING ? NORMAL : -NORMAL;      // as the crown faces, not the card
	ROUGHNESS = 1.0;
	BACKLIGHT = leaf.rgb * tint * through;
}
