using Godot;

namespace FieldBook;

// An open surveyor's field book, as a thing in the world: leather boards with brass corners, two curved pages and a row of brass tabs.
// What is on the pages and the tabs is one picture, Sheet, that any Control can be put into. X is right, Y up the page, Z toward the reader.
public partial class Book : Node3D
{
    public const int Across = 2048, Down = 1104, TabHigh = 96;     // points of the sheet: the spread, and the tabs above it
    public const float Wide = 0.62f, High = Wide * Down / Across;   // metres
    private const float TabUp = Wide * TabHigh / Across, Thick = 0.022f, Board = 0.006f, Lip = 0.011f;

    public SubViewport Sheet { get; private set; }
    public float FullHigh => High + TabUp;      // with the tabs
    public int Tabs { get; init; } = 7;
    public int Open { get; init; }

    public override void _Ready()
    {
        AddChild(Sheet = new SubViewport { Size = new Vector2I(Across, Down + TabHigh), RenderTargetUpdateMode = SubViewport.UpdateMode.Always, TransparentBg = true, Msaa2D = Viewport.Msaa.Msaa4X });
        var leather = new StandardMaterial3D { AlbedoTexture = GD.Load<Texture2D>("res://addons/parkour_weapons/models/leather.png"), AlbedoColor = new("7a5a40"), Roughness = 0.75f, Uv1Triplanar = true, Uv1Scale = Vector3.One * 7f, EmissionEnabled = true, Emission = new("1c120b") };
        var brass = new StandardMaterial3D { AlbedoColor = new("b08d4a"), Metallic = 0.55f, Roughness = 0.38f, EmissionEnabled = true, Emission = new("2a1f0c") };
        Box(new(Wide + Lip * 2f, High + Lip * 2f, Board), new(0f, 0f, -Board * 0.5f), leather);
        foreach (float x in new[] { -1f, 1f }) foreach (float y in new[] { -1f, 1f }) Corner(x, y, brass);
        AddChild(new MeshInstance3D { Mesh = Pages(), MaterialOverride = Print(0f), CastShadow = GeometryInstance3D.ShadowCastingSetting.On });
        AddChild(new MeshInstance3D { Mesh = Edges(), MaterialOverride = new ShaderMaterial { Shader = new Shader { Code = EdgeShader } } });
        for (int i = 0; i < Tabs; i++) Tab(i, brass);
    }

    private void Box(Vector3 size, Vector3 at, Material material) => AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = material });

    // How high the page lies, from the spine (0) to its edge (1)
    private static float Lift(float t) => Thick * (1f - Mathf.Exp(-t * 11f)) * (1f - 0.42f * t * t) + 0.001f;

    private ShaderMaterial Print(float metal)
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = PrintShader } };
        material.SetShaderParameter("sheet", Sheet.GetTexture());
        material.SetShaderParameter("metal", metal);
        return material;
    }

    private static ArrayMesh Pages()
    {
        const int cuts = 48;
        var made = new SurfaceTool();
        made.Begin(Mesh.PrimitiveType.Triangles);
        float top = (float)TabHigh / (Down + TabHigh);
        foreach (int side in new[] { -1, 1 }) for (int i = 0; i < cuts; i++)
        {
            float a = Mathf.Pow(i / (float)cuts, 1.7f), b = Mathf.Pow((i + 1) / (float)cuts, 1.7f);
            void Point(float t, float v)
            {
                float d = 0.002f, slope = (Lift(Mathf.Min(t + d, 1f)) - Lift(Mathf.Max(t - d, 0f))) / (d * Wide);
                made.SetNormal(new Vector3(-slope * side, 0f, 1f).Normalized());
                made.SetUV(new(0.5f + side * t * 0.5f, Mathf.Lerp(top, 1f, v)));
                made.AddVertex(new(side * t * Wide * 0.5f, (0.5f - v) * High, Lift(t)));
            }
            var (l, r) = side > 0 ? (a, b) : (b, a);
            Point(l, 0f); Point(r, 0f); Point(r, 1f);
            Point(l, 0f); Point(r, 1f); Point(l, 1f);
        }
        return made.Commit();
    }

    // The cut edges of the paper, outside and below
    private static ArrayMesh Edges()
    {
        const int cuts = 32;
        var made = new SurfaceTool();
        made.Begin(Mesh.PrimitiveType.Triangles);
        void Quad(Vector3 a, Vector3 b, Vector3 normal)
        {
            void P(Vector3 v, bool low) { made.SetNormal(normal); made.SetUV(new(0f, low ? 0f : v.Z / Thick)); made.AddVertex(low ? v with { Z = 0f } : v); }
            P(a, false); P(b, false); P(b, true); P(a, false); P(b, true); P(a, true);
        }
        foreach (int side in new[] { -1, 1 })
        {
            float x = side * Wide * 0.5f, z = Lift(1f);
            Quad(new(x, High * 0.5f, z), new(x, -High * 0.5f, z), new(side, 0f, 0f));
            foreach (int y in new[] { -1, 1 }) for (int i = 0; i < cuts; i++)
            {
                float a = i / (float)cuts, b = (i + 1) / (float)cuts;
                Quad(new(side * a * Wide * 0.5f, y * High * 0.5f, Lift(a)), new(side * b * Wide * 0.5f, y * High * 0.5f, Lift(b)), new(0f, y, 0f));
            }
        }
        return made.Commit();
    }

    private void Corner(float x, float y, Material brass)
    {
        const float size = 0.034f;
        var corner = new MeshInstance3D { Mesh = new PrismMesh { LeftToRight = 0f, Size = new(size, size, Board + 0.003f) }, MaterialOverride = brass, Position = new(x * (Wide * 0.5f + Lip + 0.001f - size * 0.5f), y * (High * 0.5f + Lip + 0.001f - size * 0.5f), -Board * 0.5f) };
        corner.Scale = new(-x, -y, 1f);
        AddChild(corner);
    }

    // A brass plate riveted to the top of the board. Its face is the strip of the sheet above it
    private void Tab(int i, Material brass)
    {
        float each = Wide * 0.94f / Tabs, wide = each * 0.94f, x = -Wide * 0.47f + each * (i + 0.5f), up = i == Open ? TabUp : TabUp * 0.86f;
        float y = High * 0.5f + up * 0.5f, z = i == Open ? Thick : Thick * 0.8f;
        Box(new(wide, up, 0.003f), new(x, y, z), brass);
        float u0 = (x - wide * 0.5f) / Wide + 0.5f, u1 = (x + wide * 0.5f) / Wide + 0.5f, v = (float)TabHigh / (Down + TabHigh);
        var made = new SurfaceTool();
        made.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (px, py) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 0f), (1f, 1f), (0f, 1f) })
        {
            made.SetNormal(Vector3.Back);
            made.SetUV(new(Mathf.Lerp(u0, u1, px), Mathf.Lerp(0f, v, py)));
            made.AddVertex(new(x + (px - 0.5f) * wide, High * 0.5f + up - py * up, z + 0.0017f));
        }
        AddChild(new MeshInstance3D { Mesh = made.Commit(), MaterialOverride = Print(1f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    // Lit by the place it is read in, but never too dark to read
    private const string PrintShader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform sampler2D sheet : source_color, filter_linear_mipmap_anisotropic;
        uniform float metal;
        void fragment() {
            vec4 c = texture(sheet, UV);
            float spine = 1.0 - 0.42 * exp(-abs(UV.x - 0.5) * 46.0) * (1.0 - metal);
            ALBEDO = c.rgb * 0.42 * spine;
            EMISSION = c.rgb * 0.5 * spine;
            ROUGHNESS = 0.95;
            SPECULAR = 0.05;
        }
        """;

    private const string EdgeShader = """
        shader_type spatial;
        render_mode cull_disabled;
        void fragment() {
            float leaf = 0.5 + 0.5 * sin(UV.y * 70.0);
            vec3 c = mix(vec3(0.42, 0.42, 0.33), vec3(0.74, 0.74, 0.62), leaf);
            ALBEDO = c * 0.5; EMISSION = c * 0.25; ROUGHNESS = 0.95;
        }
        """;
}
