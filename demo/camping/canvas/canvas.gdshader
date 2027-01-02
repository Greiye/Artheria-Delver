shader_type spatial;
render_mode cull_disabled, specular_disabled;

// Tent cloth. It is never see-through: the cutaway takes away whole pieces of it instead. UV is in metres, COLOR the stripe, UV2.x the way
// across a panel from seam to seam (0.5 where there is none).
uniform sampler2D cloth : filter_nearest_mipmap, repeat_enable;      // red: light, green: stains, blue: runs
uniform vec3 tint : source_color = vec3(1.0);
uniform vec3 dirt : source_color = vec3(0.42, 0.36, 0.28);
uniform float worn : hint_range(0.0, 1.0) = 0.3;
uniform float seams = 0.0;                  // 1 draws them, for cloth with UV2
uniform float hem = 0.0;                    // how high the mud of the ground goes, m. 0 for what does not stand on it
uniform vec4 mark : source_color = vec4(0.0);       // while it is being placed: green or red, and how much

// The cutaway, in the tent's own space. Camp.Cutaway says when
uniform float cut : hint_range(0.0, 1.0) = 0.0;
uniform vec2 toward = vec2(0.0, 1.0);       // flat, to the camera
uniform float top = 3.0;                    // of the tent
uniform float keep = 1.9;                   // what stays of the far side, m
uniform float stub = 0.3;                   // and of the near one
uniform float slope = 0.9;                  // m over which one goes into the other

varying vec3 at;

void vertex() { at = VERTEX; }

void fragment() {
	float line = mix(top + 1.0, mix(keep, stub, smoothstep(-slope, slope, dot(at.xz, toward))), cut);
	if (at.y > line) discard;
	vec3 t = texture(cloth, UV * 0.5).rgb;      // 64 pixels over 2 m
	float blotch = smoothstep(0.62 - 0.35 * worn, 0.95, t.g * 0.7 + t.b * 0.4);
	float mud = hem > 0.0 ? 1.0 - smoothstep(0.0, hem, floor(at.y * 32.0) / 32.0 + (t.g - 0.5) * hem * 1.6) : 0.0;
	float seam = seams - seams * smoothstep(0.012, 0.03, min(UV2.x, 1.0 - UV2.x));
	vec3 color = tint * COLOR.rgb * t.r;
	color = mix(color, color * dirt * 1.5, clamp(blotch * worn + mud * (0.6 + 0.3 * worn), 0.0, 0.9));
	color *= 1.0 - 0.22 * seam;
	color *= 1.0 - 0.35 * step(line - 0.035, at.y);      // a hem along the cut
	ALBEDO = mix(color, mark.rgb, mark.a);
	ROUGHNESS = 0.95;
	BACKLIGHT = color * 0.22;
}
