using System.Collections.Generic;
using Godot;

namespace FieldBook;

// An old book as a thing in the world: two leather boards with brass corners, curved parchment pages and a row of brass tabs. What is on the
// pages and the tabs is one picture, Sheet, that any Control can be put into. X is right, Y up the page, Z toward the reader.
public partial class Book : Node3D
{
    public const int Across = 2048, Down = 1104, TabHigh = 96;     // points of the sheet: the spread, and the tabs above it
    public const float Wide = 0.62f, High = Wide * Down / Across;   // metres
    private const float TabUp = Wide * TabHigh / Across, Thick = 0.022f, Board = 0.006f, Lip = 0.011f;
    private const float Folded = 176f;                              // degrees the left half lies over the right when it is shut

    public SubViewport Sheet { get; private set; }
    public float FullHigh => High + TabUp;      // with the tabs
    public int Tabs { get; init; } = 7;
    public int Open { get; private set; }       // the tab that stands out
    public bool Turning => _leaf is { Visible: true };

    private readonly Node3D[] _half = [new(), new()];               // left and right, hinged on the spine
    private readonly ShaderMaterial[] _print = new ShaderMaterial[2];
    private readonly List<Node3D> _plates = [];
    private StandardMaterial3D _brass;
    private ShaderMaterial _tabPrint, _leafPrint;
    private MeshInstance3D _leaf;
    private SubViewport _before;                // what was on the sheet before the page is turned

    public override void _Ready()
    {
        AddChild(Sheet = new SubViewport { Name = "Sheet", Size = new Vector2I(Across, Down + TabHigh), RenderTargetUpdateMode = SubViewport.UpdateMode.Always, TransparentBg = true, Msaa2D = Viewport.Msaa.Msaa4X });
        AddChild(_before = new SubViewport { Name = "Before", Size = Sheet.Size, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled, TransparentBg = true });
        _before.AddChild(new TextureRect { Texture = Sheet.GetTexture() });
        // The parchment is worked out once and is a picture after that
        var skin = new SubViewport { Name = "Skin", Size = new Vector2I(Across, Down), RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        AddChild(skin);
        skin.AddChild(new ColorRect { Size = skin.Size, Material = Ink.Parchment() });
        Sheet.AddChild(new TextureRect { Texture = skin.GetTexture(), Position = new(0f, TabHigh), MouseFilter = Control.MouseFilterEnum.Ignore });

        var leather = new StandardMaterial3D { AlbedoTexture = GD.Load<Texture2D>("res://addons/field_book/leather.png"), AlbedoColor = new("7a5a40"), Roughness = 0.75f, Uv1Triplanar = true, Uv1Scale = Vector3.One * 7f, EmissionEnabled = true, Emission = new("1c120b") };
        _brass = new StandardMaterial3D { AlbedoColor = new("b08d4a"), Metallic = 0.55f, Roughness = 0.38f, EmissionEnabled = true, Emission = new("2a1f0c") };
        _tabPrint = Print(1f);
        var edge = new ShaderMaterial { Shader = new Shader { Code = EdgeShader } };
        for (int i = 0; i < 2; i++)
        {
            int side = i * 2 - 1;
            AddChild(_half[i]);
            Box(_half[i], new(Wide * 0.5f + Lip, High + Lip * 2f, Board), new(side * (Wide * 0.5f + Lip) * 0.5f, 0f, -Board * 0.5f), leather);
            foreach (float y in new[] { -1f, 1f }) Corner(_half[i], side, y);
            _half[i].AddChild(new MeshInstance3D { Mesh = Pages(side), MaterialOverride = _print[i] = Print(0f) });
            _half[i].AddChild(new MeshInstance3D { Mesh = Edges(side), MaterialOverride = edge });
        }
        _leafPrint = new ShaderMaterial { Shader = new Shader { Code = LeafShader } };
        _leafPrint.SetShaderParameter("sheet", Sheet.GetTexture());
        _leafPrint.SetShaderParameter("before", _before.GetTexture());
        _leafPrint.SetShaderParameter("wide", Wide);
        AddChild(_leaf = new MeshInstance3D { Mesh = Pages(1), MaterialOverride = _leafPrint, Visible = false, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, CustomAabb = new(new(-Wide, -High, 0f), new(Wide * 2f, High * 2f, Wide)) });
        Stand(Open);
    }

    // 0 shut, 1 lying open
    public void Unfold(float open)
    {
        open = Mathf.Clamp(open, 0f, 1f);
        _half[0].RotationDegrees = new(0f, Folded * (1f - open), 0f);
    }

    // The tab that stands out. They are few, so they are made again
    public void Stand(int tab)
    {
        Open = tab;
        foreach (var plate in _plates) plate.QueueFree();
        _plates.Clear();
        for (int i = 0; i < Tabs; i++) Tab(i);
    }

    // Keeps what is on the sheet now, for the page that will be turned. It takes until the next picture is drawn
    public void Keep() => _before.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;

    // The page on its way, 0 to 1. Forward it goes from the right to the left
    public void Turn(float share, bool forward)
    {
        bool on = share < 1f;
        _leaf.Visible = on;
        _leafPrint.SetShaderParameter("turn", forward ? share : 1f - share);
        _leafPrint.SetShaderParameter("forward", forward ? 1f : 0f);
        // What the page has not uncovered or covered yet is still the old sheet
        _print[0].SetShaderParameter("old", on && forward ? 1f : 0f);
        _print[1].SetShaderParameter("old", on && !forward ? 1f : 0f);
    }

    // Where on the sheet a line of sight falls, or null beside the book
    public Vector2? PointAt(Vector3 from, Vector3 way)
    {
        var into = GlobalTransform.AffineInverse();
        (from, way) = (into * from, into.Basis * way);
        if (way.Z >= -0.0001f) return null;
        Vector3 at = default;
        float z = Thick * 0.8f;
        for (int i = 0; i < 4; i++)
        {
            at = from + way * ((z - from.Z) / way.Z);
            if (at.Y < High * 0.5f) z = Lift(Mathf.Min(1f, Mathf.Abs(at.X) / (Wide * 0.5f)));
        }
        if (Mathf.Abs(at.X) > Wide * 0.5f || at.Y < -High * 0.5f || at.Y > High * 0.5f + TabUp) return null;
        return new((at.X / Wide + 0.5f) * Across, TabHigh + (0.5f - at.Y / High) * Down);
    }

    // The tab under a point of the sheet, or -1
    public int TabAt(Vector2 point)
    {
        if (point.Y > TabHigh) return -1;
        int i = Mathf.FloorToInt((point.X / Across - 0.03f) / (0.94f / Tabs));
        return i >= 0 && i < Tabs ? i : -1;
    }

    public Rect2 TabRect(int i) => new(Across * (0.03f + 0.94f / Tabs * i), 0f, Across * 0.94f / Tabs, TabHigh);

    private static void Box(Node3D to, Vector3 size, Vector3 at, Material material) => to.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = material });

    // How high the page lies, from the spine (0) to its edge (1)
    private static float Lift(float t) => Thick * (1f - Mathf.Exp(-t * 11f)) * (1f - 0.42f * t * t) + 0.001f;

    private ShaderMaterial Print(float metal)
    {
        var material = new ShaderMaterial { Shader = new Shader { Code = PrintShader } };
        material.SetShaderParameter("sheet", Sheet.GetTexture());
        material.SetShaderParameter("before", _before.GetTexture());
        material.SetShaderParameter("metal", metal);
        return material;
    }

    private static ArrayMesh Pages(int side)
    {
        const int cuts = 48;
        var made = new SurfaceTool();
        made.Begin(Mesh.PrimitiveType.Triangles);
        float top = (float)TabHigh / (Down + TabHigh);
        for (int i = 0; i < cuts; i++)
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
    private static ArrayMesh Edges(int side)
    {
        const int cuts = 32;
        var made = new SurfaceTool();
        made.Begin(Mesh.PrimitiveType.Triangles);
        void Quad(Vector3 a, Vector3 b, Vector3 normal)
        {
            void P(Vector3 v, bool low) { made.SetNormal(normal); made.SetUV(new(0f, low ? 0f : v.Z / Thick)); made.AddVertex(low ? v with { Z = 0f } : v); }
            P(a, false); P(b, false); P(b, true); P(a, false); P(b, true); P(a, true);
        }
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

    private void Corner(Node3D to, float x, float y)
    {
        const float size = 0.034f;
        var corner = new MeshInstance3D { Mesh = new PrismMesh { LeftToRight = 0f, Size = new(size, size, Board + 0.003f) }, MaterialOverride = _brass, Position = new(x * (Wide * 0.5f + Lip + 0.001f - size * 0.5f), y * (High * 0.5f + Lip + 0.001f - size * 0.5f), -Board * 0.5f) };
        corner.Scale = new(-x, -y, 1f);
        to.AddChild(corner);
    }

    // A brass plate riveted to the top of the board. Its face is the strip of the sheet above it
    private void Tab(int i)
    {
        float each = Wide * 0.94f / Tabs, wide = each * 0.94f, x = -Wide * 0.47f + each * (i + 0.5f), up = i == Open ? TabUp : TabUp * 0.86f;
        float y = High * 0.5f + up * 0.5f, z = i == Open ? Thick : Thick * 0.8f;
        var plate = new Node3D();
        _plates.Add(plate);
        _half[x < -0.001f ? 0 : 1].AddChild(plate);
        Box(plate, new(wide, up, 0.003f), new(x, y, z), _brass);
        float u0 = (x - wide * 0.5f) / Wide + 0.5f, u1 = (x + wide * 0.5f) / Wide + 0.5f, v = (float)TabHigh / (Down + TabHigh);
        var made = new SurfaceTool();
        made.Begin(Mesh.PrimitiveType.Triangles);
        foreach (var (px, py) in new[] { (0f, 0f), (1f, 0f), (1f, 1f), (0f, 0f), (1f, 1f), (0f, 1f) })
        {
            made.SetNormal(Vector3.Back);
            made.SetUV(new(Mathf.Lerp(u0, u1, px), Mathf.Lerp(0f, v, py)));
            made.AddVertex(new(x + (px - 0.5f) * wide, High * 0.5f + up - py * up, z + 0.0017f));
        }
        plate.AddChild(new MeshInstance3D { Mesh = made.Commit(), MaterialOverride = _tabPrint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    // Lit by the place it is read in, but never too dark to read
    private const string PrintShader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform sampler2D sheet : source_color, filter_linear_mipmap_anisotropic;
        uniform sampler2D before : source_color, filter_linear_mipmap_anisotropic;
        uniform float metal;
        uniform float old = 0.0;
        void fragment() {
            vec4 c = old > 0.5 ? texture(before, UV) : texture(sheet, UV);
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
            vec3 c = mix(vec3(0.42, 0.31, 0.17), vec3(0.80, 0.67, 0.44), leaf);
            ALBEDO = c * 0.5; EMISSION = c * 0.25; ROUGHNESS = 0.95;
        }
        """;

    // A page being turned: the right half of the spread, swung over the spine with its outer edge trailing. Seen from the front it is a
    // right page, from behind the left page of the next spread
    private const string LeafShader = """
        shader_type spatial;
        render_mode cull_disabled;
        uniform sampler2D sheet : source_color, filter_linear_mipmap_anisotropic;
        uniform sampler2D before : source_color, filter_linear_mipmap_anisotropic;
        uniform float turn = 0.0;
        uniform float forward = 1.0;
        uniform float wide = 0.62;
        void vertex() {
            float t = VERTEX.x / (wide * 0.5);
            float a = 3.14159 * clamp(turn - 0.16 * t * t * sin(3.14159 * turn), 0.0, 1.0);
            float lift = VERTEX.z;
            VERTEX = vec3(cos(a) * VERTEX.x, VERTEX.y, sin(a) * VERTEX.x * 0.6 + lift + 0.0012);
            NORMAL = normalize(vec3(-sin(a), 0.0, cos(a)));
        }
        void fragment() {
            bool right = FRONT_FACING;
            vec2 uv = right ? UV : vec2(1.0 - UV.x, UV.y);
            vec3 c = (right == (forward > 0.5)) ? texture(before, uv).rgb : texture(sheet, uv).rgb;
            float spine = 1.0 - 0.42 * exp(-abs(uv.x - 0.5) * 46.0);
            float bent = 1.0 - 0.28 * sin(3.14159 * turn);
            ALBEDO = c * 0.42 * spine * bent;
            EMISSION = c * 0.5 * spine * bent;
            ROUGHNESS = 0.95;
            SPECULAR = 0.05;
        }
        """;
}
