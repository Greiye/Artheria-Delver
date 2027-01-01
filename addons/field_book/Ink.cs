using Godot;

namespace FieldBook;

// What the book is written with: surveyor's paper, ruled on the left and squared on the right, iron ink, and lamp amber for what is chosen.
public static class Ink
{
    public static readonly Color Paper = new("d3d7c2"), Blue = new("6f9ba3"), Margin = new("a8503c"), Dark = new("1f2d36"), Faded = new("53615f"), Amber = new("e39a2d"), Rust = new("98391f"), Brass = new("b9964f");
    public static readonly FontFile Title = GD.Load<FontFile>("res://addons/field_book/fonts/IMFellEnglish-Regular.ttf");
    public static readonly FontFile Note = GD.Load<FontFile>("res://addons/field_book/fonts/IMFellEnglish-Italic.ttf");
    public static readonly FontFile Plain = GD.Load<FontFile>("res://addons/field_book/fonts/AlegreyaSans-Medium.ttf");

    public const string PaperShader = """
        shader_type canvas_item;
        uniform vec3 paper : source_color;
        uniform vec3 blue : source_color;
        uniform vec3 margin : source_color;
        uniform vec2 size = vec2(2048.0, 1104.0);
        uniform float ruled = 1.0;
        float hash(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5); }
        float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
        float line(float at, float width) { return 1.0 - smoothstep(width * 0.5, width * 0.5 + 1.0, abs(at)); }
        void fragment() {
            vec2 p = UV * size;
            vec3 c = paper * (0.955 + 0.045 * noise(p * 0.5)) * (0.93 + 0.09 * noise(p * 0.006));
            float half_wide = size.x * 0.5;
            bool left = p.x < half_wide;
            float faint = 0.55 + 0.45 * noise(p * 0.03);
            if (left) c = mix(c, blue, ruled * 0.38 * faint * line(mod(p.y - 20.0, 56.0) - 28.0, 1.5) * step(120.0, p.y));
            else { vec2 g = mod(vec2(p.x - half_wide, p.y) - 20.0, 28.0) - 14.0; c = mix(c, blue, ruled * 0.24 * faint * max(line(g.x, 1.2), line(g.y, 1.2))); }
            c = mix(c, margin, 0.55 * faint * (line(p.x - 112.0, 2.0) + line(p.x - half_wide - 88.0, 2.0)));
            // Handled: darker at the edges, two damp marks
            vec2 e = min(p, size - p);
            float worn = smoothstep(0.0, 70.0, min(e.x, e.y) + noise(p * 0.02) * 34.0);
            c *= mix(vec3(0.74, 0.70, 0.60), vec3(1.0), worn);
            float ring = length(p - vec2(1790.0, 930.0)) + noise(p * 0.02) * 16.0;
            c *= 1.0 - 0.10 * smoothstep(9.0, 0.0, abs(ring - 116.0)) - 0.025 * step(ring, 116.0);
            COLOR = vec4(c, 1.0);
        }
        """;

    // A picture of the game as a pen sketch: outlines, and hatching where it is dark
    public const string SketchShader = """
        shader_type canvas_item;
        uniform vec3 ink : source_color;
        uniform float strength = 1.0;
        float lum(sampler2D t, vec2 uv) { return dot(textureLod(t, uv, 1.0).rgb, vec3(0.3, 0.59, 0.11)); }
        float hash(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5); }
        float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
        void fragment() {
            vec2 s = 1.0 / TEXTURE_PIXEL_SIZE, uv = UV + (vec2(noise(UV * 60.0), noise(UV * 60.0 + 9.0)) - 0.5) * 0.004;
            vec2 d = TEXTURE_PIXEL_SIZE * 1.3;
            float gx = lum(TEXTURE, uv + vec2(d.x, 0)) - lum(TEXTURE, uv - vec2(d.x, 0)), gy = lum(TEXTURE, uv + vec2(0, d.y)) - lum(TEXTURE, uv - vec2(0, d.y));
            float l = pow(lum(TEXTURE, uv), 0.6), edge = smoothstep(0.05, 0.22, length(vec2(gx, gy)));
            vec2 p = UV * s;
            float one = smoothstep(0.35, 0.9, sin((p.x + p.y) * 1.15 + noise(p * 0.08) * 2.0)), two = smoothstep(0.35, 0.9, sin((p.x - p.y) * 1.25 + noise(p * 0.07) * 2.0));
            float hatch = max(one * smoothstep(0.52, 0.30, l) * 0.62, two * smoothstep(0.34, 0.14, l) * 0.62);
            vec2 e = min(UV, 1.0 - UV);
            float fade = smoothstep(0.0, 0.14, min(e.x, e.y) + (noise(UV * 18.0) - 0.5) * 0.08);
            COLOR = vec4(ink, max(edge * 0.92, hatch) * fade * strength);
        }
        """;
}
