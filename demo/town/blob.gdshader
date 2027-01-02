// A soft dark spot on the ground. All of them are one MultiMesh (BlobShadows.cs)
shader_type spatial;
render_mode unshaded, blend_mix, depth_draw_never, shadows_disabled, fog_disabled, cull_disabled;

uniform float dark = 0.8;

void fragment() {
	float away = length(UV - 0.5) * 2.0;
	ALBEDO = vec3(0.02, 0.02, 0.03);
	ALPHA = dark * COLOR.a * (1.0 - smoothstep(0.15, 1.0, away));
}
