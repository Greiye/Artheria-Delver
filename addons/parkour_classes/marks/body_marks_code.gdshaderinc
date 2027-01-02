// The body's own look with everything that has happened to it on top: wounds, blood, mud, water, and the folds of its clothes as the
// joints bend. Replaces a plain StandardMaterial3D (BodyLook.cs). One read each of the skin, the dye, the marks' picture and the body's own map.
#ifdef PLATE
uniform sampler2D skin : source_color, filter_nearest_mipmap, repeat_enable;
uniform float metal = 0.0;
#else
uniform sampler2D skin : source_color, filter_linear_mipmap, repeat_enable;
#endif
uniform bool hurt = false;                                                             // has anything painted on: most don't, and skip all of that
uniform vec3 under : source_color = vec3(0.71, 0.61, 0.54);                            // the skin where cloth is torn
uniform vec3 eye_tint = vec3(1.1, 0.5, 0.48);                                          // what a hurt eye turns, for other kinds of damage too
uniform vec4 tint : source_color = vec4(1.0);
uniform float rough = 0.8;
uniform sampler2D dye : source_color, filter_nearest, hint_default_white;           // white where nothing is dyed
uniform sampler2D marks : filter_nearest_mipmap;                                    // body_marks.png
uniform sampler2D painted : filter_nearest, hint_default_black;                     // R blows, G cuts, B blood, A mud
instance uniform vec4 bend0; instance uniform vec4 bend1; instance uniform vec4 bend2; instance uniform vec4 bend3; instance uniform vec4 bend4;
instance uniform vec4 fade0 = vec4(1.0); instance uniform vec4 fade1 = vec4(1.0);   // head, torso, arms, legs: 1 a new wound, 0 healed
instance uniform vec4 fresh0; instance uniform vec4 fresh1;                         // 1 while it bleeds
uniform vec4 eye_a = vec4(-1.0); uniform vec4 eye_b = vec4(-1.0);                    // on the skin's picture: middle and half size
instance uniform vec4 swell;                                                        // left eye, right eye: 1 is nearly shut
instance uniform vec4 water;                                                        // how wet, up to what height in metres at rest

varying flat float amount;
varying flat float bare;     // 1 skin, 0 cloth, -1 hair
varying flat vec2 cell;
varying flat vec2 state;
varying vec2 fold_at;
varying vec3 at;            // place on the map, height at rest

void vertex() {
	int zone = int(CUSTOM0.z + 0.5);
	bare = zone >= 16 ? -1.0 : zone >= 8 ? 1.0 : 0.0;
	zone = zone % 8;
	state = zone < 4 ? vec2(fade0[zone], fresh0[zone]) : vec2(fade1[zone - 4], fresh1[zone - 4]);
	at = vec3(CUSTOM0.xy, CUSTOM0.w);
	int place = int(CUSTOM1.w + 0.5);
	vec4 bends[5] = {bend0, bend1, bend2, bend3, bend4};
	amount = bends[place / 4][place % 4];
	int c = int(CUSTOM1.z + 0.5);
	cell = vec2(float(c % 4), float(c / 4));
	fold_at = CUSTOM1.xy;
}

vec3 blow_new(float b) {
	vec3 a = mix(vec3(0.93, 0.45, 0.40), vec3(0.72, 0.20, 0.30), smoothstep(0.12, 0.45, b));
	a = mix(a, vec3(0.42, 0.11, 0.32), smoothstep(0.4, 0.85, b));
	a = mix(a, vec3(0.20, 0.07, 0.24), smoothstep(0.8, 1.4, b));
	return mix(a, vec3(0.09, 0.04, 0.13), smoothstep(1.4, 2.2, b));
}

vec3 blow_old(float b) {
	vec3 a = mix(vec3(0.86, 0.74, 0.36), vec3(0.56, 0.60, 0.30), smoothstep(0.15, 0.5, b));
	return mix(a, vec3(0.34, 0.28, 0.38), smoothstep(0.6, 1.4, b));
}

void fragment() {
	// A hit eye squints: its picture is squeezed together, and the skin above and below closes in
	vec2 uv = UV;
	float eyeball = 0.0, swollen = at.x * 256.0 > 149.0 ? swell.x : swell.y;
	vec4 eye = abs(UV.x - eye_a.x) < eye_a.z ? eye_a : eye_b;
	vec2 off = (UV - eye.xy) / eye.zw;
	if (abs(off.x) < 1.0 && abs(off.y) < 1.0) {
		off.y = clamp(off.y / (1.0 - 0.65 * swollen), -1.0, 1.0);
		uv.y = eye.y + off.y * eye.w;
		eyeball = step(dot(off, off), 0.8);
	}
	vec3 look = texture(skin, uv).rgb * tint.rgb * texture(dye, UV).rgb;
	vec2 on = at.xy;
#ifdef PLATE
	look *= COLOR.rgb;
	on.x = fold_at.x + mod(on.x - fold_at.x, fold_at.y);      // round the body
#endif
	vec2 pixel = floor(on * 256.0);
	float dither = fract(dot(pixel, vec2(0.25, 0.5))); // 0, 1/4, 1/2, 3/4

#ifndef PLATE
	// Cloth folds. Those of the trunk end at the edge of their cell, those of a limb run on round it
	vec2 fold = texture(marks, (cell + clamp(fold_at, 0.016, 0.984)) * vec2(0.25, 0.125)).rg;
	float shade = fold.r < 0.2 ? 0.36 : fold.r < 0.4 ? 0.58 : fold.r > 0.7 ? 1.2 : 1.0;
	if (cell.y > 0.5 && abs(fold_at.x - 0.5) > 0.5) shade = 1.0;
	look *= mix(1.0, shade, step(fold.g, amount));
#endif

	// The colours below are as the eye sees them, so they are mixed that way
	look = sqrt(look);
	bool flesh = bare > 0.5;
	float soaked = water.x * step(at.z, water.y), mud = 0.0;
	if (hurt) {
		vec4 p = texture(painted, on) * (1.0 - eyeball);      // the marks go behind the eye
		look *= mix(vec3(1.0), eye_tint, eyeball * swollen);
		float age = 1.0 - state.x, blow = p.r * 2.2 * (1.0 - age * 0.75);
		blow = step(0.07, blow) * floor(blow * 6.0 + dither) / 6.0;
		float cut = p.g, blood = floor(p.b * state.x * 4.0 + dither) / 4.0;
		// Torn cloth: the body has none of its own under it, so the skin is painted in the hole, in the shade of the upper edge
#ifndef PLATE
		if (abs(bare) < 0.5 && cut > 0.23) {
			flesh = true;
			float over = texture(painted, on - vec2(0.0, 1.0 / 256.0)).g;
			look = sqrt(under) * (dither > 0.6 ? 0.95 : 1.0) * (over < 0.23 ? 0.66 : 1.0);
			cut = cut > 0.7 ? cut : cut > 0.5 ? 0.42 : cut > 0.36 ? 0.12 : 0.0;
			blood = step(0.97, p.b) * state.x;
		}
#endif
		vec3 red = mix(vec3(0.27, 0.05, 0.05), vec3(0.55, 0.03, 0.05), state.y);
#ifdef PLATE
		// Armor is dented dark by blows, and a blade leaves a bright scratch. Blood only lies on it
		look *= 1.0 - 0.55 * clamp(blow * 1.6, 0.0, 1.0);
		look = mix(look, red * 0.6, 0.8 * step(0.5, blood));
		look = mix(look, look * 0.5, step(0.5, cut));
		look = mix(look, look * 1.5 + 0.18, step(0.7, cut));
#else
		if (flesh) {
			look = mix(look, mix(blow_new(blow), blow_old(blow * 1.6), smoothstep(0.15, 0.7, age)), step(0.06, blow) * clamp(blow * 1.25, 0.0, 0.93) * (1.0 - smoothstep(0.8, 1.0, age)));
			look = mix(look, vec3(0.78, 0.22, 0.20), 0.65 * step(0.15, cut) * state.x);
			look = mix(look, red, step(0.3, blood));
			look = mix(look, mix(mix(vec3(0.50, 0.02, 0.04), vec3(0.22, 0.0, 0.02), step(0.8, cut)), vec3(0.80, 0.50, 0.45), smoothstep(0.4, 1.0, age)), step(0.45, cut));
			look = mix(look, vec3(0.80, 0.50, 0.45), step(0.1, cut) * step(cut, 0.14)); // a scar
		} else if (bare < -0.5) {
			// Blood mats the hair. It takes no bruises or cuts
			look = mix(look, red * 0.8, 0.85 * step(0.3, blood));
		} else {
			// A blow scuffs cloth. After several in one place the blood comes through
			look *= 1.0 - 0.45 * clamp(blow * 1.6, 0.0, 1.0);
			blood = max(blood, smoothstep(0.95, 1.9, blow) * 0.8);
			look = mix(look, red * 0.6, clamp(blood * 1.1, 0.0, 0.88));
			look = mix(look, mix(look * 0.5, red * 0.55, 0.65 * state.x), step(0.1, cut));      // the frayed edge
		}
#endif

		// Mud is dark while it is wet and pale once dry
		mud = floor(p.a * 3.0 + 0.5) / 3.0;
		vec3 earth = mix(mix(vec3(0.56, 0.46, 0.34), vec3(0.46, 0.35, 0.24), step(0.5, mud)), vec3(0.27, 0.19, 0.12), soaked);
		look = mix(look, earth, step(0.3, mud) * (mud > 0.5 ? 0.95 : 0.75));
	}

	// Water goes up to where it reached, and dries in patches
	float patch = step(dither * 0.5 + 0.02, soaked) * (0.5 + 0.5 * soaked);
	// Wet hair goes dark and hangs in clumps, along the strands that are painted on it
	float strand = bare < -0.5 ? 0.40 + 0.13 * floor(smoothstep(0.45, 0.95, look.g) * 3.0) : 0.0;
	look *= mix(1.0, flesh ? 0.88 : bare > -0.5 ? 0.68 : strand, patch);
	ALBEDO = look * look;
	ROUGHNESS = mix(mix(rough, 0.95, mud), min(rough, 0.55), patch);
#ifdef PLATE
	METALLIC = metal * (1.0 - clamp(mud * 1.4, 0.0, 1.0));
#endif
}
