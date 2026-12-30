shader_type spatial;
// Stone for something that moves: the texture sits on the figure at rest (CUSTOM0), so it doesn't swim as the limbs bend.
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D moss_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float scale = 0.3;
uniform vec3 tint : source_color = vec3(1.0);
varying vec3 rest;
varying vec3 rest_n;
varying float up;

void vertex() {
	rest = CUSTOM0.xyz;
	rest_n = CUSTOM1.xyz;
	up = normalize(MODEL_NORMAL_MATRIX * NORMAL).y;
}

void fragment() {
	vec3 w = pow(abs(normalize(rest_n)), vec3(5.0));
	w /= w.x + w.y + w.z;
	vec3 p = rest * scale;
	vec3 col = texture(albedo_tex, p.zy).rgb * w.x + texture(albedo_tex, p.xz).rgb * w.y + texture(albedo_tex, p.xy).rgb * w.z;
	col *= tint;
	float patchy = texture(moss_tex, rest.xz * 0.11 + rest.y * 0.07).g + texture(moss_tex, rest.zy * 0.23).g * 0.5;
	float moss = smoothstep(0.55, 0.9, up * 0.5 + patchy * 0.75);
	ALBEDO = mix(col, texture(moss_tex, p.xy * 1.7).rgb * vec3(0.42, 0.62, 0.34), moss * 0.85);
	ROUGHNESS = 0.9;
	SPECULAR = 0.3;
}
