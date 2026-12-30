shader_type spatial;
render_mode cull_disabled;
// Strips of weed, one metre high, held at the foot and carried about by the water
uniform vec3 low : source_color = vec3(0.05, 0.16, 0.09);
uniform vec3 high : source_color = vec3(0.26, 0.42, 0.14);
varying float up;

void vertex() {
	up = VERTEX.y;
	vec3 foot = MODEL_MATRIX[3].xyz;
	float t = TIME * 0.9 + foot.x * 0.7 + foot.z * 0.5;
	VERTEX.x += (sin(t - up * 3.5) * 0.35 + sin(up * 14.0) * 0.06) * up * up;
	VERTEX.z += cos(t * 0.8 - up * 3.0) * 0.25 * up * up;
}

void fragment() {
	ALBEDO = mix(low, high, up) * (0.8 + 0.4 * smoothstep(0.0, 0.5, abs(UV.x - 0.5)));
	ROUGHNESS = 0.7;
	BACKLIGHT = high * 0.35;
}
