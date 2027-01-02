shader_type spatial;
render_mode specular_disabled;
#include "land.gdshaderinc"
varying vec3 world;

void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	vec2 worn = wear(world.xz);
	ALBEDO = land(world, normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz), COLOR.rg, turf(world, worn), worn);
	ROUGHNESS = 1.0;
}
