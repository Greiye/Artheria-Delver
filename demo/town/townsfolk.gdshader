// Everybody about town in one material: the colours of their clothes are their own, the corner's colour says where they go (tools/town/people.gd).
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

uniform sampler2D worn : source_color, filter_nearest_mipmap;
instance uniform vec3 shirt : source_color = vec3(1.0);
instance uniform vec3 breeches : source_color = vec3(1.0);

void fragment() {
	ALBEDO = texture(worn, UV).rgb * mix(vec3(1.0), shirt, COLOR.r) * mix(vec3(1.0), breeches, COLOR.g);
	ROUGHNESS = 0.9;
}
