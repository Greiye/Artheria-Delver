using Godot;

namespace FieldBook;

// What the book is written with: parchment, iron ink gone brown, and lamp amber for what is chosen.
public static class Ink
{
    public static readonly Color Paper = new("dcc08c"), Stain = new("8a5a2b"), Dark = new("2a1a10"), Faded = new("523821"), Amber = new("dd8a1c"), Rust = new("98391f"), Brass = new("b9964f");
    public static readonly FontFile Title = GD.Load<FontFile>("res://addons/field_book/fonts/IMFellEnglish-Regular.ttf");
    public static readonly FontFile Note = GD.Load<FontFile>("res://addons/field_book/fonts/IMFellEnglish-Italic.ttf");
    public static readonly FontFile Plain = GD.Load<FontFile>("res://addons/field_book/fonts/AlegreyaSans-Medium.ttf");

    public static ShaderMaterial Parchment()
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = PaperShader } };
        material.SetShaderParameter("paper", Paper);
        material.SetShaderParameter("stain", Stain);
        return material;
    }

    private const string PaperShader = """
        shader_type canvas_item;
        uniform vec3 paper : source_color;
        uniform vec3 stain : source_color;
        uniform vec2 size = vec2(2048.0, 1104.0);
        float hash(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5); }
        float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
        float cloud(vec2 p) { return noise(p) * 0.5 + noise(p * 2.1 + 7.0) * 0.27 + noise(p * 4.3 + 3.0) * 0.15 + noise(p * 9.1) * 0.08; }
        void fragment() {
            // Two skins, one a page, so the clouds don't run across the fold
            vec2 p = UV * size, q = p + step(size.x * 0.5, p.x) * vec2(5000.0, 900.0);
            float skin = cloud(q * 0.0042), fine = cloud(q * 0.035);
            vec3 c = paper * (0.86 + 0.24 * skin) * (0.95 + 0.10 * fine);
            c = mix(c, stain, 0.30 * smoothstep(0.52, 0.80, skin));
            // Veins of the hide, and the pores the hair left
            float vein = abs(cloud(q * 0.0065 + 40.0) - 0.5);
            c = mix(c, stain, 0.05 * smoothstep(0.022, 0.0, vein));
            vec2 cell = floor(q / 9.0), in_cell = fract(q / 9.0) - 0.5;
            float pore = step(0.80, hash(cell)) * smoothstep(0.20, 0.05, length(in_cell - (vec2(hash(cell + 3.0), hash(cell + 8.0)) - 0.5) * 0.5));
            c = mix(c, stain, 0.28 * pore * smoothstep(0.42, 0.62, cloud(q * 0.008 + 90.0)));
            // Browned from the edges in
            vec2 e = min(p, size - p);
            float in_by = min(e.x, e.y) + (cloud(q * 0.012) - 0.5) * 120.0;
            c = mix(stain * 0.62, c, 0.35 + 0.65 * smoothstep(-20.0, 34.0, in_by));
            c = mix(stain, c, 0.72 + 0.28 * smoothstep(0.0, 170.0, in_by));
            COLOR = vec4(c, 1.0);
        }
        """;

    // A picture of the game as a pen sketch: outlines, and hatching where it is dark
    public const string SketchShader = """
        shader_type canvas_item;
        uniform vec3 ink : source_color;
        uniform float strength = 1.0;
        #define LUM(at) dot(textureLod(TEXTURE, at, 1.0).rgb, vec3(0.3, 0.59, 0.11))
        float hash(vec2 p) { return fract(sin(dot(p, vec2(41.3, 289.1))) * 43758.5); }
        float noise(vec2 p) { vec2 i = floor(p), f = fract(p); f = f * f * (3.0 - 2.0 * f);
            return mix(mix(hash(i), hash(i + vec2(1, 0)), f.x), mix(hash(i + vec2(0, 1)), hash(i + vec2(1, 1)), f.x), f.y); }
        void fragment() {
            vec2 s = 1.0 / TEXTURE_PIXEL_SIZE, uv = UV + (vec2(noise(UV * 60.0), noise(UV * 60.0 + 9.0)) - 0.5) * 0.004;
            vec2 d = TEXTURE_PIXEL_SIZE * 1.3;
            float gx = LUM(uv + vec2(d.x, 0)) - LUM(uv - vec2(d.x, 0)), gy = LUM(uv + vec2(0, d.y)) - LUM(uv - vec2(0, d.y));
            float l = pow(LUM(uv), 0.6), edge = smoothstep(0.05, 0.22, length(vec2(gx, gy)));
            vec2 p = UV * s;
            float one = smoothstep(0.35, 0.9, sin((p.x + p.y) * 1.15 + noise(p * 0.08) * 2.0)), two = smoothstep(0.35, 0.9, sin((p.x - p.y) * 1.25 + noise(p * 0.07) * 2.0));
            float hatch = max(one * smoothstep(0.52, 0.30, l) * 0.62, two * smoothstep(0.34, 0.14, l) * 0.62);
            vec2 e = min(UV, 1.0 - UV);
            float fade = smoothstep(0.0, 0.14, min(e.x, e.y) + (noise(UV * 18.0) - 0.5) * 0.08);
            COLOR = vec4(ink, max(edge * 0.92, hatch) * fade * strength);
        }
        """;
}
