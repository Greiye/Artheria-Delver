// All the small fixed things of a cell in one material (tools/open_world/join_cells.gd). The corner's colour is the tint over four, its alpha
// the sheet of the array. Where the source was laid on by world position that is in the UVs already, so each dot reads one picture, not three.
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

uniform sampler2DArray sheets : source_color, filter_linear_mipmap_anisotropic, repeat_enable;
varying flat float sheet;

void vertex() {
	sheet = round(COLOR.a * 15.0);
}

void fragment() {
	ALBEDO = COLOR.rgb * 4.0 * texture(sheets, vec3(UV, sheet)).rgb;
	ROUGHNESS = 0.95;
}
