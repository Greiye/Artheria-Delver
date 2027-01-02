shader_type spatial;
render_mode specular_disabled;
// 9-slice for boxes and round posts: a rim of whole stones or rails at every edge, and between them a middle that repeats in whole pieces.
// Slicing idea from GaidamakUA's "9-slice shader" (CC0, godotshaders.com), moved from a 2D sprite to faces measured in metres.
// The mesh is a BoxMesh or CsgBox3D, or with post a CylinderMesh, and size is what it measures
uniform sampler2D picture : source_color, filter_nearest_mipmap;
uniform vec3 tint = vec3(1.0);      // above 1 makes it paler
uniform float border = 8.0;         // pixels of the picture's 64 that the rim takes
instance uniform vec3 size = vec3(1.0);
instance uniform bool post = false;
const float PIXELS = 20.0;          // a metre
const float PIECE = 8.0;            // a plank or a course, in pixels

varying vec2 at;                    // pixels from the face's top left corner
varying flat vec2 face;             // how many there are
varying flat vec2 give;             // how far the middle is squeezed to end in a whole piece, 1 = not at all
varying flat float around;          // 1 on a post: no rim at the sides

vec2 whole(vec2 pixels) { return max(round(pixels / PIECE), 1.0) * PIECE; }

void vertex() {
	vec3 scale = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz)) * PIXELS;
	vec3 all = size * scale;
	vec3 p = VERTEX * scale + 0.5 * all;
	vec3 n = abs(NORMAL);
	around = post ? 1.0 : 0.0;
	if (n.y > 0.5) { at = p.xz; face = post ? vec2(1e4) : all.xz; if (post) at += 100.0; }      // the ends of a post are plain
	else if (post) { at = vec2(UV.x * whole(vec2(PI * all.x)).x, all.y - p.y); face = vec2(1e4, all.y); }
	else if (n.x > 0.5) { at = vec2(p.z, all.y - p.y); face = all.zy; }
	else { at = vec2(p.x, all.y - p.y); face = all.xy; }
	vec2 inner = max(face - 2.0 * border, vec2(0.01));
	give = whole(inner) / inner;
}

// Where on the picture: near one end, near the other, or in between
float slice(float a, float length_, float squeeze) {
	float rim = min(border, 0.5 * length_);
	if (a < rim) return a;
	if (length_ - a < rim) return 64.0 - (length_ - a);
	return border + mod((a - border) * squeeze, 64.0 - 2.0 * border);
}

void fragment() {
	vec2 spot = vec2(around > 0.5 ? border + mod(at.x, 64.0 - 2.0 * border) : slice(at.x, face.x, give.x), slice(at.y, face.y, give.y));
	ALBEDO = min(textureGrad(picture, clamp(spot, 0.02, 63.98) / 64.0, dFdx(at) / 64.0, dFdy(at) / 64.0).rgb * tint * COLOR.rgb, vec3(1.0));
	ROUGHNESS = 1.0;
}
