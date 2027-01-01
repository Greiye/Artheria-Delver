// Every house of the town, in one material. The corner's colour is the paint, its alpha the sheet of the array (tools/town/kit.gd): 0..9 are
// pictures, 14 and 15 window glass that glows by the segment. Nothing see-through, nothing cut out, no normal maps: made for phones.
shader_type spatial;
render_mode diffuse_lambert, specular_disabled;

uniform sampler2DArray sheets : source_color, filter_linear_mipmap, repeat_enable;
uniform vec2 glow = vec2(0.0);      // windows of the houses, windows of whoever is up late
uniform vec3 glow_color : source_color = vec3(1.0, 0.66, 0.3);
varying flat float sheet;

void vertex() {
	sheet = round(COLOR.a * 15.0);
}

void fragment() {
	ALBEDO = COLOR.rgb * texture(sheets, vec3(UV, min(sheet, 9.0) * step(sheet, 13.0))).rgb;
	EMISSION = glow_color * (sheet > 14.5 ? glow.y : sheet > 13.5 ? glow.x : 0.0);
	ROUGHNESS = 0.9;
}
