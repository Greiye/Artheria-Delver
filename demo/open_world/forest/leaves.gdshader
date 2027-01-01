shader_type spatial;
render_mode cull_disabled, specular_disabled;
// Leaf cards. COLOR: r light that gets in, g how much it sways, b a colour of its own, a 0 on the bark: a whole tree is one draw
#include "sway.gdshaderinc"
uniform sampler2D sheet : source_color, filter_nearest_mipmap;
uniform vec3 cool : source_color = vec3(0.62, 0.78, 0.72);
uniform vec3 warm : source_color = vec3(1.0, 0.9, 0.62);
uniform float through = 0.55;      // light from behind
uniform sampler2D skin : source_color, filter_nearest_mipmap, repeat_enable;
uniform vec3 moss : source_color = vec3(0.2, 0.28, 0.12);
uniform float mossy = 0.55;
varying vec3 tint;
varying float up;
varying flat float wood;

void vertex() {
	vec3 root = MODEL_MATRIX[3].xyz, world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	tint = mix(cool, warm, fract(COLOR.b * 0.6 + chance(root.xz) * 0.7)) * COLOR.r;
	wood = COLOR.a < 0.5 ? 1.0 : 0.0;
	if (wood > 0.5) { up = normalize(MODEL_NORMAL_MATRIX * NORMAL).y; tint = COLOR.r * mix(vec3(0.82, 0.84, 0.86), vec3(1.06, 1.0, 0.92), chance(root.xz)); }
	VERTEX = (inverse(MODEL_MATRIX) * vec4(blown(world, root, COLOR.g, min(COLOR.g, 0.3) * 0.12 * (1.0 - wood)), 1.0)).xyz;
}

void fragment() {
	vec4 leaf = texture(sheet, UV);
	vec3 bark = texture(skin, UV).rgb;
	float thin = textureQueryLod(sheet, UV).x;
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	ROUGHNESS = 1.0;
	if (wood > 0.5) {
		ALPHA = 1.0;
		ALBEDO = mix(bark * tint, moss * (0.6 + bark.g), mossy * smoothstep(0.35, 0.75, up + (bark.g - 0.3) * 0.6));
	} else {
		ALPHA = leaf.a * (1.0 + 0.35 * max(0.0, thin));      // small ones would thin out to nothing far away
		ALBEDO = leaf.rgb * tint;
		BACKLIGHT = leaf.rgb * tint * through;
		NORMAL = FRONT_FACING ? NORMAL : -NORMAL;            // as the crown faces, not the card
	}
}
