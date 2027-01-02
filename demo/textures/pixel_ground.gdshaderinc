// Ground in pixels of 5 cm, laid on by world position. One plain reading of each picture: no triplanar and no normal map, for phones
uniform sampler2D cobbles : source_color, filter_nearest_mipmap, repeat_enable;
uniform sampler2D noise : filter_linear_mipmap, repeat_enable;      // red light and dark, green ragged edges
uniform vec3 stone : source_color = vec3(0.9, 0.9, 0.9);
const float PIXELS = 20.0;      // a metre
const float SIDE = 3.2;         // metres that a picture of 64 pixels covers

// Seen from above, or along the side it is on
vec2 spot(vec3 world, vec3 facing) { return facing.y > 0.5 ? world.xz : facing.x > 0.5 ? world.zy : world.xy; }

vec2 wear(vec2 at) { return texture(noise, (floor(at * PIXELS) + 0.5) / PIXELS / 37.0).rg; }

// Patches of four shades
float shade(float worn) { return 0.76 + 0.12 * floor(worn * 4.0); }
