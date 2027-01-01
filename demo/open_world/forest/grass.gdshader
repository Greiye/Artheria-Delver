shader_type spatial;
render_mode cull_disabled, specular_disabled;
// Blades without a texture. They grow where the floor's picture says, shrink into the ground far off, and give way to whoever walks there
#include "sway.gdshaderinc"
uniform sampler2D ground : filter_linear, repeat_disable;      // r light, g path, b how high it grows
uniform vec3 corner;
uniform float side = 64.0;
uniform float fades = 24.0;
uniform float ends = 34.0;
uniform vec3 walker = vec3(0.0, -1000.0, 0.0);
uniform vec3 low : source_color = vec3(0.07, 0.1, 0.045);
uniform vec3 high : source_color = vec3(0.34, 0.42, 0.17);
uniform vec3 dry : source_color = vec3(0.5, 0.45, 0.24);
varying vec3 paint;

void vertex() {
	vec3 root = MODEL_MATRIX[3].xyz, world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 spot = textureLod(ground, (root.xz - corner.xz) / side, 0.0).rgb;
	float grown = spot.b * (1.0 - smoothstep(fades, ends, distance(root.xz, CAMERA_POSITION_WORLD.xz)));
	float up = COLOR.r;
	world = mix(root, world, grown);
	vec3 away = world - walker;
	float near = (1.0 - smoothstep(0.2, 0.9, length(away.xz))) * step(abs(away.y), 1.2);
	world.xz += normalize(away.xz + 0.001) * near * up * 0.35;
	world.y -= near * up * 0.2;
	world = blown(world, root, up * up * 0.16 * grown, 0.0);
	paint = mix(low, mix(high, dry, step(0.8, chance(root.zx)) * 0.7), up) * (0.55 + 0.45 * spot.r) * (0.8 + 0.4 * COLOR.b);
	VERTEX = (inverse(MODEL_MATRIX) * vec4(world, 1.0)).xyz;
	NORMAL = normalize(inverse(mat3(MODEL_MATRIX)) * vec3(0.0, 1.0, 0.0));
}

void fragment() {
	NORMAL = FRONT_FACING ? NORMAL : -NORMAL;
	ALBEDO = paint;
	BACKLIGHT = paint * 0.5;
	ROUGHNESS = 1.0;
}
