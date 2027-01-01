shader_type canvas_item;
uniform sampler2D screen : hint_screen_texture, filter_nearest;
uniform float big = 4.0;
uniform float levels = 28.0;
const float BAYER[16] = float[](0.0, 8.0, 2.0, 10.0, 12.0, 4.0, 14.0, 6.0, 3.0, 11.0, 1.0, 9.0, 15.0, 7.0, 13.0, 5.0);

void fragment() {
	ivec2 at = ivec2(FRAGCOORD.xy / big);
	vec3 seen = textureLod(screen, (vec2(at) + 0.5) * big * SCREEN_PIXEL_SIZE, 0.0).rgb;
	float step_ = (BAYER[(at.y % 4) * 4 + at.x % 4] + 0.5) / 16.0;
	COLOR = vec4(floor(seen * (levels - 1.0) + step_) / (levels - 1.0), 1.0);
}
