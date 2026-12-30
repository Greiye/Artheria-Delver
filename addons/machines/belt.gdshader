shader_type spatial;
#include "surfaces.gdshaderinc"

uniform float clock;
uniform float cut_y = 1000000.0;
varying float along;
varying float height;

void vertex() {
	// custom: belt speed in m/s, offset in m at clock 0, length in m
	along = VERTEX.y * INSTANCE_CUSTOM.z - INSTANCE_CUSTOM.x * clock - INSTANCE_CUSTOM.y;
	height = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

void fragment() {
	if (height > cut_y) discard;
	vec3 c = mix(vec3(0.16, 0.10, 0.06), vec3(0.30, 0.20, 0.12), step(0.12, abs(fract(along / 0.4) - 0.5)));
	c = surface(c, vec2(UV.x * 0.4, along), 8);
	ALBEDO = OUTPUT_IS_SRGB ? c : pow(c, vec3(2.2));
	ROUGHNESS = 0.95;
}
