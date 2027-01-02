shader_type sky;
// Two colours by height and a glow round the sun. The fog takes its colour from here, so it is warm toward the sun and cool away from it
uniform vec3 horizon : source_color = vec3(0.66, 0.79, 0.92);
uniform vec3 zenith : source_color = vec3(0.45, 0.6, 0.85);
uniform vec3 glow : source_color = vec3(1.0, 0.8, 0.55);
uniform vec3 sun = vec3(0.0, 1.0, 0.0);      // where it stands
uniform float glowing = 0.0;

void sky() {
	float up = max(EYEDIR.y, 0.0);
	vec3 air = mix(horizon, zenith, smoothstep(0.0, 0.62, pow(up, 0.75)));
	float near = max(dot(EYEDIR, normalize(sun)), 0.0);
	air += glow * glowing * (0.3 * pow(near, 4.0) + 0.5 * pow(near, 40.0)) * (1.0 - 0.6 * up);
	// A little grain hides the steps between shades
	COLOR = air + (fract(sin(dot(floor(SKY_COORDS * 1400.0), vec2(12.9898, 78.233))) * 43758.5453) - 0.5) / 255.0;
}
