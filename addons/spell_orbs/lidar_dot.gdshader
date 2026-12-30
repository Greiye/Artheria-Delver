shader_type spatial;
render_mode unshaded, depth_draw_never, fog_disabled, cull_disabled;

uniform float now;
uniform float life = 10.0;

varying float born;
varying vec3 tint;

void vertex() {
	born = INSTANCE_CUSTOM.r;
	tint = COLOR.rgb;
}

void fragment() {
	float left = 1.0 - (now - born) / life;
	if (left <= 0.0) {
		discard;
	}
	ALBEDO = tint;
	ALPHA = smoothstep(0.0, 0.3, left);
}
