shader_type spatial;
// Stone for something that moves: the texture sits on the figure at rest (CUSTOM0), so it doesn't swim as the limbs bend.
uniform sampler2D albedo_tex : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
uniform sampler2D moss_tex : source_color, filter_linear_mipmap, repeat_enable;
uniform float scale = 0.3;
uniform vec3 tint : source_color = vec3(1.0);
// Chips and grooves from blows (Giant.Marks.cs): where and how wide, and along what
const int MOST = 24;
uniform int marks = 0;
uniform vec4 chipped[MOST];
uniform vec4 grooves[MOST];
varying vec3 rest;
varying vec3 rest_n;
varying float up;

float hash(vec3 c) { return fract(sin(dot(c, vec3(127.1, 311.7, 74.7))) * 43758.5); }
// Uneven broken stone, 0 to 1, smooth between corners
float flake(vec3 p) {
	vec3 c = floor(p), f = fract(p);
	return mix(mix(mix(hash(c), hash(c + vec3(1, 0, 0)), f.x), mix(hash(c + vec3(0, 1, 0)), hash(c + vec3(1, 1, 0)), f.x), f.y),
		mix(mix(hash(c + vec3(0, 0, 1)), hash(c + vec3(1, 0, 1)), f.x), mix(hash(c + vec3(0, 1, 1)), hash(c + vec3(1, 1, 1)), f.x), f.y), f.z);
}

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
	for (int i = 0; i < marks; i++) {
		vec3 off = rest - chipped[i].xyz;
		float wide = chipped[i].w;
		if (dot(off, off) > wide * wide * 4.0) continue;
		float rough = (flake(rest / 0.07) * 0.65 + flake(rest / 0.022) * 0.35) - 0.5;
		vec3 way = grooves[i].xyz;
		float hollow, crack = 0.0;
		if (dot(way, way) > 0.5) {
			float on = dot(off, way);
			hollow = length(off - way * on) / (wide * 0.11 * max(0.02, 1.0 - pow(abs(on) / wide, 2.0))) + rough * 1.2;
		} else {
			hollow = length(off) / (wide * 0.42) + rough * 1.1;
			// Round the hollow, in the plane the stone faces
			vec3 side = normalize(cross(rest_n, abs(rest_n.y) < 0.9 ? vec3(0.0, 1.0, 0.0) : vec3(1.0, 0.0, 0.0)));
			float far = length(off), turn = atan(dot(off, cross(rest_n, side)), dot(off, side)) + grooves[i].w + rough * 1.1;
			float ray = abs(fract(turn * 0.7958) - 0.5) / 0.7958 * far;      // five of them, as thick all along
			crack = (1.0 - smoothstep(0.003, 0.009, ray)) * (1.0 - smoothstep(wide * 0.8, wide * (1.2 + sin(floor(turn * 0.7958) * 2.3 + grooves[i].w) * 0.5), far));
		}
		vec3 fresh = vec3(0.5, 0.43, 0.32) * (0.9 + rough * 1.2) * (0.55 + dot(col, vec3(1.2)));
		ALBEDO = mix(ALBEDO, fresh, 1.0 - smoothstep(0.95, 1.05, hollow));
		ALBEDO *= 1.0 - 0.8 * (1.0 - smoothstep(0.25, 0.7, hollow));
		ALBEDO *= 1.0 - 0.8 * crack;
	}
	ROUGHNESS = 0.9;
	SPECULAR = 0.3;
}
