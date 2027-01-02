shader_type spatial;
render_mode unshaded, blend_add, cull_disabled, depth_draw_never, shadows_disabled, fog_disabled;
// Light between the trees: strips along the sun's rays, turned to the eye. Nothing is marched
uniform vec3 ray = vec3(0.0, -1.0, 0.0);      // the way the light goes
uniform vec3 colour : source_color = vec3(1.0, 0.7, 0.42);
uniform float strength = 0.0;
uniform sampler2D deep : hint_depth_texture, filter_nearest;
varying float shows;

void vertex() {
	vec3 root = MODEL_MATRIX[3].xyz; float wide = length(MODEL_MATRIX[0].xyz), far = length(MODEL_MATRIX[1].xyz);
	vec3 along = normalize(ray), eye = CAMERA_POSITION_WORLD - root;
	vec3 across = normalize(cross(along, eye) + 0.0001);
	vec3 world = root + across * VERTEX.x * wide - along * VERTEX.y * far;
	// Away when it would fill the screen, and weaker seen end on
	shows = smoothstep(3.0, 9.0, distance(world, CAMERA_POSITION_WORLD)) * (1.0 - smoothstep(45.0, 70.0, length(eye)));
	shows *= smoothstep(0.05, 0.5, length(cross(along, normalize(eye)))) * (0.75 + 0.25 * sin(TIME * 0.35 + root.x));
	VERTEX = (inverse(MODEL_MATRIX) * vec4(world, 1.0)).xyz;
}

void fragment() {
	float edge = 1.0 - abs(UV.x * 2.0 - 1.0);
	// Faint where it meets a trunk or the ground, so no line shows
	vec4 behind = INV_PROJECTION_MATRIX * vec4(SCREEN_UV * 2.0 - 1.0, texture(deep, SCREEN_UV).r, 1.0);
	float room = clamp((VERTEX.z - behind.z / behind.w) / 2.5, 0.0, 1.0);
	ALBEDO = colour;
	ALPHA = edge * edge * smoothstep(0.0, 0.3, UV.y) * smoothstep(1.0, 0.6, UV.y) * strength * shows * room;
}
