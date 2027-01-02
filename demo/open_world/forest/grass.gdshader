shader_type spatial;
render_mode cull_disabled, specular_disabled;
// Tufts on crossed cards of 16 pixels. They grow where the floor's picture says, shrink into the ground far off, and give way to whoever walks there
#include "sway.gdshaderinc"
uniform sampler2D ground : filter_linear, repeat_disable;      // r light, g path, b how high it grows
uniform vec3 corner;
uniform sampler2D rise : filter_linear, repeat_disable;       // how high the ground is there, a dot every 2 m (tools/open_world/ground.gd)
uniform float side = 64.0;
uniform float fades = 17.0;
uniform float ends = 28.0;
uniform vec3 walker = vec3(0.0, -1000.0, 0.0);
uniform sampler2D tufts : source_color, filter_nearest_mipmap, repeat_disable;     // four, side by side
uniform vec3 dry : source_color = vec3(1.0, 0.86, 0.55);
varying vec3 paint;

void vertex() {
	vec3 root = MODEL_MATRIX[3].xyz, world = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	vec3 spot = textureLod(ground, (root.xz - corner.xz) / side, 0.0).rgb;
	float grown = spot.b * (1.0 - smoothstep(fades, ends, distance(root.xz, CAMERA_POSITION_WORLD.xz)));
	float up = 1.0 - UV.y;
	float lies = textureLod(rise, ((root.xz - corner.xz) / side * 32.0 + 0.5) / 33.0, 0.0).r;
	root.y += lies; world.y += lies;
	world = mix(root, world, grown);
	vec3 away = world - walker;
	float near = (1.0 - smoothstep(0.2, 0.9, length(away.xz))) * step(abs(away.y), 1.2);
	world.xz += normalize(away.xz + 0.001) * near * up * 0.35;
	world.y -= near * up * 0.2;
	world = blown(world, root, up * up * 0.16 * grown, 0.0);
	float own = chance(root.zx);
	UV.x = (UV.x + (own > 0.92 ? 3.0 : floor(own * 3.26))) * 0.25;
	paint = mix(vec3(1.0), dry, step(0.8, chance(root.xz))) * (0.55 + 0.45 * spot.r);
	VERTEX = (inverse(MODEL_MATRIX) * vec4(world, 1.0)).xyz;
	NORMAL = normalize(inverse(mat3(MODEL_MATRIX)) * vec3(0.0, 1.0, 0.0));
}

void fragment() {
	vec4 blade = texture(tufts, UV);
	ALPHA = blade.a * (1.0 + 0.5 * max(0.0, textureQueryLod(tufts, UV).x));
	ALPHA_SCISSOR_THRESHOLD = 0.5;
	NORMAL = FRONT_FACING ? NORMAL : -NORMAL;
	ALBEDO = blade.rgb * paint;
	BACKLIGHT = blade.rgb * paint * 0.5;
	ROUGHNESS = 1.0;
}
