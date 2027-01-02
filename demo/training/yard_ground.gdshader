shader_type spatial;
render_mode specular_disabled;
// Packed earth with cobbled walks. Where the walks go: YardModel.Walks
#include "res://demo/textures/pixel_ground.gdshaderinc"
uniform sampler2D earth : source_color, filter_nearest_mipmap, repeat_enable;
uniform sampler2D walks : filter_linear, repeat_disable;    // how far it is to the edge of a walk: 0.5 at the edge, 1 is 4 m inside. Green: 1 at the foot of a wall, 0 from 2 m away
uniform vec3 soil : source_color = vec3(0.77, 0.76, 0.75);
uniform vec2 corner;
uniform vec2 size;

varying vec3 world;
varying vec3 facing;

void vertex() {
	world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	facing = abs(normalize(MODEL_NORMAL_MATRIX * NORMAL));
}

void fragment() {
	vec2 at = spot(world, facing), worn = wear(at);
	vec2 map = texture(walks, ((floor(world.xz * PIXELS) + 0.5) / PIXELS - corner) / size).rg;
	float inside = (map.r - 0.5) * 8.0 - (worn.g - 0.5) * 3.0;
	float paved = clamp(0.5 + inside / max(length(fwidth(world.xz)), 0.001), 0.0, 1.0);      // a hard edge near by, a soft one where pixels are too small to see
	// Each tile of earth turned its own way, so that its pebbles make no pattern
	vec2 tile = floor(at / SIDE), part = at / SIDE - tile;
	uint any = (uint(int(tile.x) + 500) * 2654435769u) ^ (uint(int(tile.y) + 500) * 2246822519u);
	if ((any & 4096u) != 0u) part.x = 1.0 - part.x;
	if ((any & 65536u) != 0u) part.y = 1.0 - part.y;
	if ((any & 1048576u) != 0u) part = part.yx;
	vec3 mud = textureGrad(earth, part, dFdx(at) / SIDE, dFdy(at) / SIDE).rgb;
	mud = mix(vec3(dot(mud, vec3(0.333))), mud, 0.7) * soil;
	vec3 look = mix(mud, texture(cobbles, at / SIDE).rgb * stone, paved);
	float foot = map.g + (worn.g - 0.5) * 0.9 * step(0.02, map.g);      // where nobody walks: weeds, and the shade of the wall
	if (foot > 0.72) look *= vec3(0.62, 0.80, 0.42); else if (foot > 0.5) look *= vec3(0.78, 0.88, 0.62);
	ALBEDO = look * shade(worn.r) * (1.0 - 0.3 * floor(map.g * 4.0) / 4.0);
	ROUGHNESS = 1.0;
}
