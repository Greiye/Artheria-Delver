// The open world's ground in pixels of 5 cm: grass, on slopes too, earth where it is trodden, rock only where it
// is steepest and then in patches, cobbles where it is paved, snow high up. What lies where is in the corners' colour (tools/open_world/heights.py): red earth, green paving, 0.5 at the edge
#include "res://demo/textures/pixel_ground.gdshaderinc"
uniform sampler2D grass : source_color, filter_nearest_mipmap, repeat_enable;
uniform sampler2D earth : source_color, filter_nearest_mipmap, repeat_enable;
uniform sampler2D rock : source_color, filter_nearest_mipmap, repeat_enable;

vec3 soil(vec3 world, vec2 worn) { return texture(earth, world.xz / SIDE).rgb * vec3(0.62, 0.58, 0.52) * (0.8 + 0.1 * floor(worn.g * 4.0)); }
vec3 turf(vec3 world, vec2 worn) {
	float broad = texture(noise, (floor(world.xz * PIXELS) + 0.5) / PIXELS / 190.0).g;
	return texture(grass, world.xz / SIDE).rgb * mix(vec3(0.72, 0.8, 0.6), vec3(1.1, 1.0, 0.72), smoothstep(0.35, 0.65, broad)) * (0.8 + 0.1 * floor(worn.r * 4.0));
}

vec3 land(vec3 world, vec3 up, vec2 laid, vec3 green, vec2 worn) {
	float ragged = worn.g - 0.5;
	vec3 mud = soil(world, worn);
	float paved = step(0.5, laid.g + ragged * 0.06);
	vec3 seen = mix(green, mud, step(0.5, laid.r + ragged * 0.14));
	// On a slope the grass is laid along it, in tussocks with their own shade under them. Bare rock comes through in patches of some metres
	vec2 face = abs(up.x) > abs(up.z) ? world.zy : world.xy;
	float patches = texture(noise, (floor(face * PIXELS) + 0.5) / PIXELS / 46.0).g, bare = up.y + (patches - 0.5) * 1.1 + ragged * 0.12;
	float tussock = fract(face.y / 0.9 + texture(noise, face / 21.0).r * 5.0);
	vec3 hangs = texture(grass, face / SIDE).rgb * mix(vec3(0.66, 0.76, 0.56), vec3(0.98, 0.95, 0.7), step(0.45, patches)) * (0.72 + 0.12 * floor(tussock * 3.0));
	seen = mix(seen, hangs, step(up.y + ragged * 0.2, 0.74));
	vec3 stones = texture(rock, face / 3.2).rgb * vec3(0.92, 0.86, 0.76);
	seen = mix(seen, stones, step(bare, 0.16));
	seen = mix(seen, texture(cobbles, world.xz / SIDE).rgb * stone * shade(worn.r), paved);
	return mix(seen, vec3(0.9, 0.93, 0.97), step(1.0, smoothstep(120.0, 190.0, world.y) + up.y * 0.55 + ragged * 0.3));
}
