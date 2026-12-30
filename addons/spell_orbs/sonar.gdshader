shader_type spatial;
render_mode unshaded, cull_disabled, depth_test_disabled, depth_draw_never, fog_disabled;

uniform sampler2D depth_tex : hint_depth_texture, filter_nearest;
uniform vec3 origin;
uniform float radius = -1.0;
uniform float max_range = 40.0;
uniform float ring_width = 0.4;
uniform float trail = 8.0;       // metres of afterglow behind the wavefront
uniform float fill = 0.1;        // faint surface glow
uniform float edge_threshold = 0.02;
uniform vec3 color : source_color = vec3(0.2, 0.9, 1.0);
uniform vec3 foe_color : source_color = vec3(1.0, 0.1, 0.1);
uniform vec3 foes[16];            // feet of each foe, world space
uniform int foe_count = 0;
uniform float foe_radius = 0.6;
uniform float foe_height = 1.9;

void vertex() {
	POSITION = vec4(VERTEX.xy, 1.0, 1.0); // full-screen quad
}

vec3 view_pos(vec2 uv, mat4 inv_proj) {
	float d = texture(depth_tex, uv).r;
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
	vec3 ndc = vec3(uv, d) * 2.0 - 1.0;
#else
	vec3 ndc = vec3(uv * 2.0 - 1.0, d);
#endif
	vec4 v = inv_proj * vec4(ndc, 1.0);
	return v.xyz / v.w;
}

void fragment() {
	vec2 px = 1.0 / VIEWPORT_SIZE;
	vec3 p = view_pos(SCREEN_UV, INV_PROJECTION_MATRIX);
	vec3 world = (INV_VIEW_MATRIX * vec4(p, 1.0)).xyz;
	float dist = distance(world, origin);

	// depth second derivative = silhouettes and creases, not slopes
	float c = -p.z;
	float l = -view_pos(SCREEN_UV - vec2(px.x, 0.0), INV_PROJECTION_MATRIX).z;
	float r = -view_pos(SCREEN_UV + vec2(px.x, 0.0), INV_PROJECTION_MATRIX).z;
	float u = -view_pos(SCREEN_UV - vec2(0.0, px.y), INV_PROJECTION_MATRIX).z;
	float d = -view_pos(SCREEN_UV + vec2(0.0, px.y), INV_PROJECTION_MATRIX).z;
	float edge = step(edge_threshold, (abs(l + r - 2.0 * c) + abs(u + d - 2.0 * c)) / c);

	float behind = radius - dist;
	float glow = 0.0;
	if (radius >= 0.0 && behind >= 0.0) {
		float ring = 1.0 - smoothstep(0.0, ring_width, behind);
		glow = ring + exp(-3.0 * behind / trail) * (fill + edge);
		glow *= 1.0 - smoothstep(max_range * 0.7, max_range, dist);
	}

	vec3 tint = color;
	for (int i = 0; i < foe_count; i++) {
		vec3 on = foes[i] + vec3(0.0, clamp(world.y - foes[i].y, 0.1, foe_height), 0.0);
		if (world.y > foes[i].y + 0.05 && distance(world, on) < foe_radius) {
			tint = foe_color;
			glow *= 3.0;
		}
	}

	ALBEDO = tint * glow;
	ALPHA = 1.0; // forces the transparent pass, after depth is written
}
