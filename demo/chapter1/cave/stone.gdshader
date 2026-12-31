shader_type spatial;
// World-projected stone: one block texture on any shape, moss on what faces up,
// wet and lit by the water near the water line. Vertex colour: r brightness, g moss.
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D normal_tex : hint_normal, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D moss_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float scale = 0.3;
uniform vec3 tint : source_color = vec3(1.0);
uniform float normal_depth = 1.2;
uniform float overgrown = 0.0;      // moss on the upright faces too
uniform float water_y = -1000.0;
varying vec3 wp;
varying vec3 wn;

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = normalize(MODEL_NORMAL_MATRIX * NORMAL);
}

vec3 unpack(vec2 uv) {
	vec2 n = (texture(normal_tex, uv).xy * 2.0 - 1.0) * normal_depth;
	return vec3(n, sqrt(max(0.05, 1.0 - dot(n, n))));
}

void fragment() {
	vec3 n = normalize(wn);
	vec3 w = pow(abs(n), vec3(5.0));
	w /= w.x + w.y + w.z;
	vec3 p = wp * scale;
	vec2 ux = vec2(p.z, -p.y), uy = p.xz, uz = vec2(p.x, -p.y);
	vec3 col = texture(albedo_tex, ux).rgb * w.x + texture(albedo_tex, uy).rgb * w.y + texture(albedo_tex, uz).rgb * w.z;
	vec3 tx = unpack(ux), ty = unpack(uy), tz = unpack(uz);
	vec3 bump = vec3(0.0, -tx.y, tx.x) * w.x + vec3(ty.x, 0.0, ty.y) * w.y + vec3(tz.x, -tz.y, 0.0) * w.z;
	n = normalize(n + bump);
	col *= tint * COLOR.r;
	float patchy = texture(moss_tex, wp.xz * 0.06 + wp.y * 0.045).g + texture(moss_tex, wp.zx * 0.21 + wp.y * 0.13).g * 0.5;
	float moss = COLOR.g * smoothstep(0.45, 0.8, wn.y * 0.45 + patchy * 0.75 + overgrown);
	vec3 green = (texture(moss_tex, ux * 1.7).rgb * w.x + texture(moss_tex, uy * 1.7).rgb * w.y + texture(moss_tex, uz * 1.7).rgb * w.z) * vec3(0.42, 0.62, 0.34);
	col = mix(col, green, moss * 0.9);
	float up = wp.y - water_y;
	float wet = 1.0 - smoothstep(0.1, 0.9, up);
	col *= mix(1.0, 0.5, wet);
	ALBEDO = col;
	ROUGHNESS = mix(0.86, 0.25, wet);
	SPECULAR = 0.35;
	NORMAL = normalize((VIEW_MATRIX * vec4(n, 0.0)).xyz);
	// Light thrown back up by moving water.
	vec2 c = wp.xz * 0.5 + wp.y * 0.35;
	float a = sin(c.x * 3.1 + TIME * 1.1 + sin(c.y * 2.3 + TIME)) + sin(c.y * 3.7 - TIME * 0.9 + sin(c.x * 2.9 - TIME * 0.7));
	float ripple = pow(1.0 - abs(a) * 0.5, 6.0);
	EMISSION = col * vec3(0.25, 0.75, 0.8) * ripple * 0.9 * (1.0 - abs(wn.y)) * (1.0 - smoothstep(0.0, 4.0, up)) * step(-3.0, up);
}
