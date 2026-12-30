// Everything that turns. Vertex colour alpha: the tile, and whether a vertex turns or
// is part of the housing.
shader_type spatial;
#include "surfaces.gdshaderinc"

uniform float clock;
uniform float marks : hint_range(0, 1) = 1.0;
uniform float cut_y = 1000000.0;
varying flat float state;
varying flat int tile;
varying float height;

void vertex() {
	// custom: speed in rad/s, angle at clock 0, 0 fine / 1 overloaded / 2 jammed / 3 to blame
	int code = int(COLOR.a * 255.0 + 0.5);
	float a = (INSTANCE_CUSTOM.x * clock + INSTANCE_CUSTOM.y) * float(code % 2);
	mat2 turn = mat2(vec2(cos(a), sin(a)), vec2(-sin(a), cos(a)));
	VERTEX.xy = turn * VERTEX.xy;
	NORMAL.xy = turn * NORMAL.xy;
	state = INSTANCE_CUSTOM.z;
	tile = code / 2;
	height = (MODEL_MATRIX * vec4(VERTEX, 1.0)).y;
}

void fragment() {
	if (height > cut_y) discard;
	vec3 warn = state < 1.5 ? vec3(1.0, 0.45, 0.05) : vec3(1.0, 0.05, 0.03);
	float much = state < 0.5 ? 0.0 : state < 2.5 ? 0.35 : 0.9;
	vec3 c = mix(surface(COLOR.rgb, UV, tile), warn, much * marks);
	ALBEDO = OUTPUT_IS_SRGB ? c : pow(c, vec3(2.2)); // the Compatibility renderer lights in sRGB
	EMISSION = warn * much * marks * 0.5;
	ROUGHNESS = tile == 2 ? 0.6 : 0.9;
}
