// The wind of the forest, the same for trunks, leaves and grass. much: how far it gives, 0 at the foot
uniform float wind = 1.0;

vec3 blown(vec3 world, vec3 root, float much, float flutter) {
	float gust = 0.55 + 0.45 * sin(TIME * 0.5 - root.x * 0.06 - root.z * 0.04);
	float t = TIME * 1.1 + root.x * 0.37 + root.z * 0.23;
	vec2 lean = vec2(0.35 + 0.65 * sin(t), 0.45 * cos(t * 0.83)) * gust * much;
	float shake = sin(TIME * 4.3 + dot(world, vec3(1.7, 2.3, 1.3))) * flutter * gust;
	return world + vec3(lean.x + shake, shake * 0.5, lean.y) * wind;
}
float chance(vec2 at) { return fract(sin(dot(at, vec2(12.9898, 78.233))) * 43758.5453); }

// The browser's renderer has no textureQueryLod
#if CURRENT_RENDERER == RENDERER_COMPATIBILITY
#define SMALLER(sheet, at) (0.5 * log2(max(dot(dFdx(at), dFdx(at)), dot(dFdy(at), dFdy(at))) * pow(float(textureSize(sheet, 0).x), 2.0)))
#else
#define SMALLER(sheet, at) textureQueryLod(sheet, at).x
#endif
