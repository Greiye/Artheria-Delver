shader_type spatial;
render_mode specular_disabled;
// The ground of the wood: the grass of the cells round it at the edges, dark under the trees, trodden earth on the path
uniform sampler2D grass : source_color, filter_nearest_mipmap, repeat_enable;
uniform sampler2D earth : source_color, filter_nearest_mipmap, repeat_enable;
uniform sampler2D ground : filter_linear, repeat_disable;
uniform vec3 corner;
uniform float side = 64.0;
varying vec3 world;

void vertex() { world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz; }

void fragment() {
	vec2 at = (world.xz - corner.xz) / side;
	vec3 spot = texture(ground, at).rgb;
	vec2 uv = world.xz / 6.0;
	vec3 turf = texture(grass, uv).rgb, soil = texture(earth, uv).rgb * vec3(0.62, 0.6, 0.56);
	float inside = smoothstep(0.0, 0.12, min(min(at.x, at.y), min(1.0 - at.x, 1.0 - at.y)));
	vec3 litter = mix(soil * 0.75, turf * vec3(0.62, 0.66, 0.5), 0.35 + 0.65 * spot.b);
	vec3 wood = mix(litter, soil, smoothstep(0.3, 0.6, spot.g + (soil.r - 0.3) * 0.5));
	ALBEDO = mix(turf, wood, inside) * mix(1.0, 0.45 + 0.55 * spot.r, inside);
	ROUGHNESS = 1.0;
}
