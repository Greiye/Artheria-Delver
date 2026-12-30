shader_type spatial;
// See-through skins: water and acid. No screen or depth reads, so a pool costs
// about as much as a plain window.
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_lambert, specular_schlick_ggx;
#include "liquid.gdshaderinc"
uniform float alpha = 0.72;
uniform float speed = 1.0;
uniform float bubbles = 0.0; // rising rings, for acid
uniform float glow = 0.0;

void fragment() {
	vec2 flat_p = plane();
	vec2 p = texel(flat_p);
	float t = TIME * speed;
	float l = lod(flat_p, 0.25);
	float a = textureLod(noise, p * 0.16 + vec2(t * 0.02, t * 0.013), l).r;
	float b = textureLod(noise, p * 0.21 - vec2(t * 0.017, -t * 0.021), l).r;
	float wave = a + b - 1.0;
	// Bright lines where the two layers cross.
	float sunk = 1.0 - exp(-depth * 3.2); // one block deep 0.33, four 0.8
	float line = smoothstep(0.07, 0.0, abs(wave)) * smoothstep(0.35, 0.65, a) * (1.0 - sunk * 0.6);
	vec3 c = mix(color, deep, clamp(sunk * 0.9 + wave * 0.3, 0.0, 1.0));
	c += color * line * 0.4;
	float ring = 0.0;
	if (bubbles > 0.0) {
		float d = textureLod(cells, p * 0.3, lod(flat_p, 0.3)).r;
		float phase = fract(t * 0.25 + textureLod(noise, floor(p) * 0.37, 0.0).r * 3.0);
		ring = smoothstep(0.05, 0.0, abs(d - phase * 0.45)) * (1.0 - phase) * bubbles;
		c = mix(c, vec3(0.85, 1.0, 0.5), ring * 0.7);
	}
	ALBEDO = c;
	EMISSION = c * glow * (0.6 + line + ring);
	ALPHA = clamp(mix(alpha * 0.75, 1.0, sunk * 0.85) + line * 0.1, 0.0, 1.0);
	ROUGHNESS = 0.18;
	SPECULAR = 0.5;
	if (abs(wn.y) > 0.5)
		NORMAL = normalize((VIEW_MATRIX * vec4(normalize(vec3((a - 0.5) * 0.5, 1.0, (b - 0.5) * 0.5)), 0.0)).xyz);
}
