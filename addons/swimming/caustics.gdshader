shader_type spatial;
render_mode unshaded, blend_add, cull_front, depth_test_disabled, depth_draw_never, shadows_disabled, fog_disabled;
// Light bent by the waves, thrown onto whatever is inside the box this is drawn on, stronger near the surface and on faces turned up.
// After Caustics.gdshader of godot-realtimecaustics by paddy-exe (MIT, see LICENSE.txt): the place comes from the depth picture.
uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
#if CURRENT_RENDERER == RENDERER_FORWARD_PLUS
uniform sampler2D normal_tex : hint_normal_roughness_texture, filter_nearest;
#endif
uniform sampler2D cells : repeat_enable, filter_linear_mipmap;
uniform vec3 tint : source_color = vec3(0.45, 0.85, 0.8);
uniform float strength = 0.5;
uniform float reach = 13.0;     // m under the surface where it has gone
uniform vec3 half_size;
uniform float surface = 0.0;    // world

float web(vec2 at) {
	float a = texture(cells, at * 0.16 + TIME * vec2(0.014, 0.009)).r;
	float b = texture(cells, at * 0.19 - TIME * vec2(0.011, 0.015)).r;
	return pow(min(a, b) * 1.45, 5.0);
}

void fragment() {
	float z = texture(depth_tex, SCREEN_UV).x;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	z = z * 2.0 - 1.0;
#endif
	vec4 v = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, z, 1.0);
	vec3 world = (INV_VIEW_MATRIX * vec4(v.xyz / v.w, 1.0)).xyz;
	vec3 inside = (inverse(MODEL_MATRIX) * vec4(world, 1.0)).xyz;
	if (any(greaterThan(abs(inside), half_size))) discard;
#if CURRENT_RENDERER == RENDERER_FORWARD_PLUS
	vec3 n = normalize(mat3(INV_VIEW_MATRIX) * (texture(normal_tex, SCREEN_UV).xyz * 2.0 - 1.0));
#else
	vec3 n = normalize(cross(dFdx(world), dFdy(world)));     // only Forward+ has the picture of normals
	n *= sign(dot(n, CAMERA_POSITION_WORLD - world));
#endif
	float deep = surface - world.y;
	float far = exp(-0.06 * length(v.xyz / v.w));
	ALBEDO = tint * web(world.xz + world.y * 0.35) * strength * clamp(n.y * 0.8 + 0.3, 0.0, 1.0) * clamp(1.0 - deep / reach, 0.0, 1.0) * step(0.0, deep) * far;
}
