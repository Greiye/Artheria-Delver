shader_type spatial;
// Lava: a dark crust drifting over a glowing melt. Opaque, so it costs no blending.
render_mode diffuse_lambert, specular_disabled;
#include "liquid.gdshaderinc"
uniform float speed = 1.0;
uniform float glow = 1.0;

void fragment() {
	vec2 flat_p = plane();
	vec2 p = texel(flat_p);
	float t = TIME * speed;
	float l = lod(flat_p, 0.2);
	vec2 bend = vec2(textureLod(noise, p * 0.2 + t * 0.006, l).r,
		textureLod(noise, p * 0.2 + vec2(0.5, 0.2) - t * 0.007, l).r) - 0.5;
	float crust = textureLod(cells, p * 0.16 + bend * 0.22 + vec2(t * 0.004, 0.0), l).r;
	float heat = textureLod(noise, p * 0.11 - vec2(t * 0.01, t * 0.004), l).r;
	// Cracks between plates, wider where it is hotter.
	float melt = smoothstep(0.62 - heat * 0.35, 0.92 - heat * 0.35, crust);
	float core = smoothstep(0.75, 1.0, melt) * smoothstep(0.35, 0.7, heat);
	vec3 c = mix(deep * (0.7 + 0.6 * heat), color, melt);
	c = mix(c, vec3(1.0, 0.83, 0.3), core);
	ALBEDO = c * (1.0 - melt * 0.6);
	EMISSION = c * melt * glow * (0.85 + 0.15 * sin(t * 1.3 + heat * 9.0)) + deep * 0.12;
	ROUGHNESS = 1.0;
}
