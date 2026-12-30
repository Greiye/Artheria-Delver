shader_type canvas_item;
render_mode unshaded;
// The picture through water: bent, softened and tinted below the waterline, with a bright edge along it.
// After underwater_post.gdshader of godot-water by Jose Alexis Correa Valencia (MIT, see LICENSE.txt), cut down and given air.
uniform sampler2D screen_texture : hint_screen_texture, repeat_disable, filter_linear_mipmap;
uniform vec3 water_tint : source_color = vec3(0.12, 0.46, 0.52);
uniform float line = 1.0;   // how high up the picture the surface stands in the middle: over 1 is all under
uniform float tilt = 0.0;   // and how much higher at the right edge
uniform float air = 1.0;    // breath left

void fragment() {
	float from_bottom = 1.0 - SCREEN_UV.y;
	float top = line + (SCREEN_UV.x - 0.5) * tilt + sin(SCREEN_UV.x * 17.0 + TIME * 2.6) * 0.006 + sin(SCREEN_UV.x * 7.0 - TIME * 1.7) * 0.01;
	float under = 1.0 - smoothstep(top - 0.006, top + 0.006, from_bottom);
	vec2 at = SCREEN_UV + vec2(sin(SCREEN_UV.y * 24.0 + TIME * 2.1), cos(SCREEN_UV.x * 20.0 + TIME * 1.7)) * 0.0016 * under;
	at = clamp(at, vec2(0.002), vec2(0.998));
	vec3 col = textureLod(screen_texture, at, 0.0).rgb;
	vec3 soft = textureLod(screen_texture, at, 2.0).rgb;
	float edge = length((SCREEN_UV - 0.5) * vec2(1.25, 1.0));
	vec3 wet = mix(col, soft, 0.25 + 0.5 * smoothstep(0.3, 0.8, edge));
	wet = mix(wet, wet * water_tint * 2.1, 0.45) + water_tint * 0.025;
	wet *= 1.0 - smoothstep(0.5, 1.0, edge) * 0.35;
	// Short of air the picture closes in, in time with the heart
	float want = 1.0 - smoothstep(0.0, 0.3, air);
	float beat = 0.5 + 0.5 * sin(TIME * (5.0 + 4.0 * want));
	wet *= 1.0 - want * smoothstep(0.62 - 0.38 * want + 0.05 * beat, 0.95, edge + 0.12 * want);
	wet = mix(wet, vec3(dot(wet, vec3(0.3, 0.6, 0.1))), want * 0.5);
	float lip = exp(-pow((from_bottom - top) / 0.007, 2.0));
	COLOR = vec4(mix(col, wet, under) + vec3(0.35, 0.6, 0.65) * lip * 0.35, 1.0);
}
