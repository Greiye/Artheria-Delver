// Shared by the liquid skins. Patterns live on the same 32 texels a metre as
// the building's textures: the position snaps to a texel, the noise moves on
// underneath, so liquids look like they belong to the blocks around them.
uniform sampler2D noise : repeat_enable, filter_linear_mipmap; // soft waves
uniform sampler2D cells : repeat_enable, filter_linear_mipmap; // cell pattern
uniform vec3 color : source_color;
uniform vec3 deep : source_color;

varying vec3 wp;
varying vec3 wn;
varying float depth;

void vertex() {
	wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
	wn = NORMAL;
	depth = COLOR.r;
}

vec2 plane() {
	return abs(wn.y) > 0.5 ? wp.xz : (abs(wn.x) > 0.5 ? wp.zy : wp.xy);
}

vec2 texel(vec2 p) {
	return (floor(p * 32.0) + 0.5) / 32.0;
}

// Mip level from the smooth position: the snapped one has jumps.
float lod(vec2 p, float per_metre) {
	return max(0.0, log2(length(fwidth(p)) * per_metre * 256.0));
}
