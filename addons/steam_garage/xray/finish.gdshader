shader_type spatial;
// The paint of a better part: its own colours, worked over in steel or gilt.

uniform vec3 metal : source_color = vec3(0.6, 0.65, 0.72);
uniform float share : hint_range(0.0, 1.0) = 0.5;
uniform float roughness : hint_range(0.0, 1.0) = 0.4;

void fragment() {
	// Dark things stay darker, so tyres and grates keep their shape
	float light = dot(COLOR.rgb, vec3(0.3, 0.59, 0.11));
	ALBEDO = mix(COLOR.rgb, metal * (0.45 + 0.9 * light), share);
	ROUGHNESS = roughness;
	METALLIC = 0.1;
	SPECULAR = 0.7;
}
