shader_type spatial;
render_mode cull_disabled;
// A fish that swims by itself: the body bends more toward the tail. INSTANCE_CUSTOM.x is its place in the beat, y its pace
uniform float bend = 0.16;
varying float side;

void vertex() {
	float back = clamp(0.5 - VERTEX.z, 0.0, 1.0);
	VERTEX.x += sin(TIME * (5.0 + 7.0 * INSTANCE_CUSTOM.y) + INSTANCE_CUSTOM.x * 6.283 - back * 3.0) * bend * back * back;
	side = VERTEX.y;
}

void fragment() {
	ALBEDO = mix(COLOR.rgb, COLOR.rgb * vec3(0.45, 0.6, 0.7), smoothstep(-0.05, 0.16, side));
	ROUGHNESS = 0.35;
	SPECULAR = 0.6;
	EMISSION = COLOR.rgb * 0.05;
}
