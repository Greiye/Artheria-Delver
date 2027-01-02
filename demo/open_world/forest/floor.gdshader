shader_type spatial;
render_mode specular_disabled;
// The ground of the wood: as everywhere at the edges, dark under the trees, trodden earth on the path
#include "res://demo/open_world/ground/land.gdshaderinc"
uniform sampler2D ground : filter_linear, repeat_disable;
uniform vec3 corner;
uniform float side = 64.0;
varying vec3 world;

void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	vec2 at = (world.xz - corner.xz) / side, worn = wear(world.xz);
	vec3 spot = texture(ground, at).rgb, green = turf(world, worn), mud = soil(world, worn);
	float inside = smoothstep(0.0, 0.12, min(min(at.x, at.y), min(1.0 - at.x, 1.0 - at.y)));
	vec3 litter = mix(mud * 0.75, green * vec3(0.72, 0.74, 0.6), 0.35 + 0.65 * spot.b);
	vec3 wood = mix(litter, mud, step(0.45, spot.g + (worn.g - 0.5) * 0.5));
	green = mix(green, wood, inside);
	ALBEDO = land(world, normalize((INV_VIEW_MATRIX * vec4(NORMAL, 0.0)).xyz), COLOR.rg, green, worn) * mix(1.0, 0.45 + 0.55 * spot.r, inside);
	ROUGHNESS = 1.0;
}
