using System;
using System.Linq;
using Godot;

// What a camp needs and no model was there for: lanterns of iron and glass, banners and flags of the tents' own cloth, and the fire.
// Boxes and cylinders with few sides. The origin is on the ground, and for the lantern at the ring it hangs by.
public static partial class CampProps
{
    private static readonly Color Linen = new(0.95f, 0.93f, 0.88f);
    private static StandardMaterial3D _iron, _glow, _fire, _ash;
    private static StandardMaterial3D Iron => _iron ??= new() { AlbedoColor = new(0.2f, 0.2f, 0.22f), Roughness = 0.7f, Metallic = 0.3f };
    private static StandardMaterial3D Glow => _glow ??= new() { AlbedoColor = new(1f, 0.82f, 0.5f), EmissionEnabled = true, Emission = new(1f, 0.66f, 0.28f), EmissionEnergyMultiplier = 1.6f };
    private static StandardMaterial3D Fire => _fire ??= new() { AlbedoColor = new(1f, 0.6f, 0.15f), EmissionEnabled = true, Emission = new(1f, 0.42f, 0.08f), EmissionEnergyMultiplier = 2f };
    private static StandardMaterial3D Ash => _ash ??= new() { AlbedoColor = new(0.13f, 0.12f, 0.11f), Roughness = 1f };
    private static Material Beam => GD.Load<Material>(OpenWorld.Folder + "/textures/beam.tres");
    private static Material Rock => GD.Load<Material>(OpenWorld.Folder + "/textures/rock.tres");

    private static MeshInstance3D Put(Node3D on, Mesh mesh, Material of, Vector3 at, Vector3 turn = default)
    {
        var node = new MeshInstance3D { Mesh = mesh, MaterialOverride = of, Position = at, RotationDegrees = turn };
        on.AddChild(node);
        return node;
    }
    private static BoxMesh Box(float x, float y, float z) => new() { Size = new(x, y, z) };
    private static CylinderMesh Rod(float low, float high, float tall, int sides = 6) => new() { BottomRadius = low, TopRadius = high, Height = tall, RadialSegments = sides, Rings = 0 };

    // Cloth between two lines, hanging in a slight wave. Seen from both sides
    private static void Hang(Node3D on, Func<float, float, Vector3> at, int across, int down, Color color)
    {
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (int i = 0; i < across; i++) for (int j = 0; j < down; j++)
            foreach (var (a, b) in new[] { (0, 0), (1, 0), (1, 1), (0, 0), (1, 1), (0, 1) })
            {
                Vector3 p = at((i + a) / (float)across, (j + b) / (float)down);
                tool.SetUV(new(p.X + p.Z, p.Y));
                tool.AddVertex(p);
            }
        tool.GenerateNormals();
        Put(on, tool.Commit(), TentModel.Cloth(color, 0.3f), Vector3.Zero);
    }

    // ---------- lanterns ----------
    public static Node3D Lantern()
    {
        var all = new Node3D { Name = "Lantern" };
        Put(all, new TorusMesh { InnerRadius = 0.035f, OuterRadius = 0.048f, Rings = 8, RingSegments = 4 }, Iron, new(0f, -0.045f, 0f), new(90f, 0f, 0f));
        Put(all, Rod(0.12f, 0.02f, 0.1f, 4), Iron, new(0f, -0.14f, 0f), new(0f, 45f, 0f));
        Put(all, Box(0.1f, 0.19f, 0.1f), Glow, new(0f, -0.29f, 0f));
        foreach (float x in new[] { -0.065f, 0.065f }) foreach (float z in new[] { -0.065f, 0.065f }) Put(all, Box(0.016f, 0.22f, 0.016f), Iron, new(x, -0.29f, z));
        foreach (float y in new[] { -0.19f, -0.29f }) foreach (bool side in new[] { false, true })
            foreach (float off in new[] { -0.065f, 0.065f }) Put(all, side ? Box(0.01f, 0.01f, 0.13f) : Box(0.13f, 0.01f, 0.01f), Iron, side ? new(off, y, 0f) : new(0f, y, off));
        Put(all, Box(0.17f, 0.03f, 0.17f), Iron, new(0f, -0.41f, 0f));
        return all;
    }

    public static Node3D LanternPost()
    {
        var all = new Node3D { Name = "LanternPost" };
        Put(all, Rod(0.05f, 0.04f, 2.2f), Beam, new(0f, 1.1f, 0f));
        Put(all, Box(0.5f, 0.05f, 0.05f), Beam, new(0.18f, 2.1f, 0f));
        Put(all, Box(0.035f, 0.35f, 0.035f), Beam, new(0.13f, 1.97f, 0f), new(0f, 0f, -45f));
        var lantern = Lantern();
        lantern.Position = new(0.36f, 2.08f, 0f);
        all.AddChild(lantern);
        return all;
    }

    // ---------- banners ----------
    // White linen on a crossbar: straight with a blunt point, or long and sharp
    public static Node3D Banner(bool sharp)
    {
        var all = new Node3D { Name = "Banner" };
        Put(all, Rod(0.035f, 0.03f, 2.9f), Beam, new(0f, 1.45f, 0f));
        Put(all, Rod(0.035f, 0f, 0.14f), Iron, new(0f, 2.97f, 0f));
        Put(all, Rod(0.02f, 0.02f, 0.86f), Beam, new(0f, 2.7f, 0.05f), new(0f, 0f, 90f));
        float half = 0.34f, tall = sharp ? 2f : 1.7f, point = sharp ? 1.95f : 0.28f;
        Hang(all, (u, v) =>
        {
            float x = 2f * u - 1f, side = tall - point * Mathf.Abs(x);
            return new(x * half, 2.69f - side * v, 0.075f + 0.03f * Mathf.Sin(v * 5f + x));
        }, 6, 5, Linen);
        return all;
    }

    // One color on a pole: swallow-tailed, three-cornered or with a blunt point
    public static Node3D Flag(Color color, int shape)
    {
        var all = new Node3D { Name = "Flag" };
        Put(all, Rod(0.035f, 0.03f, 2.8f), Beam, new(0f, 1.4f, 0f));
        Put(all, Rod(0.035f, 0f, 0.14f), Iron, new(0f, 2.87f, 0f));
        Hang(all, (u, v) =>
        {
            float y = 2f * v - 1f, off = Mathf.Abs(y);
            float length = shape switch { 0 => 0.62f + 0.24f * off, 1 => 0.95f, _ => 0.85f - 0.22f * off }, high = shape == 1 ? 0.27f * (1f - u * 0.97f) : 0.24f;
            return new(0.03f + length * u, 2.48f - y * high - 0.05f * u, 0.07f * Mathf.Sin(u * 5f) * u);
        }, 6, 4, color);
        return all;
    }

    // ---------- on the ground ----------
    public static Node3D Barrels(string model)
    {
        var all = new Node3D { Name = "Barrels" };
        foreach (var (x, z, turn) in new[] { (-0.37f, 0.02f, 20f), (0.37f, -0.02f, 75f) })
        {
            var barrel = GD.Load<PackedScene>(model).Instantiate<Node3D>();
            (barrel.Position, barrel.RotationDegrees) = (new(x, 0f, z), new(0f, turn, 0f));
            all.AddChild(barrel);
        }
        return all;
    }

    public static Node3D Campfire()
    {
        var all = new Node3D { Name = "Campfire" };
        Put(all, Rod(0.42f, 0.4f, 0.03f, 8), Ash, new(0f, 0.015f, 0f));
        for (int i = 0; i < 9; i++)
        {
            float a = Mathf.Tau * i / 9f;
            Put(all, Box(0.2f, 0.14f + 0.03f * (i % 3), 0.16f), Rock, new(0.47f * Mathf.Cos(a), 0.06f, 0.47f * Mathf.Sin(a)), new(4f * (i % 2), -Mathf.RadToDeg(a) + 90f, 6f - 5f * (i % 3)));
        }
        for (int i = 0; i < 5; i++)
        {
            // Leaning together over the middle
            var stick = Put(all, Rod(0.05f, 0.04f, 0.62f), Beam, Vector3.Zero);
            stick.Basis = new Basis(Vector3.Up, Mathf.Tau * i / 5f) * new Basis(Vector3.Forward, Mathf.DegToRad(-42f));
            stick.Position = stick.Basis.Y * -0.05f + new Basis(Vector3.Up, Mathf.Tau * i / 5f) * Vector3.Left * 0.17f + Vector3.Up * 0.24f;
        }
        all.AddChild(new Flames { Name = "Flames", Of = Fire, Core = Glow });
        all.AddChild(SoundPlaces.Burning(Vector3.Up * 0.3f));
        return all;
    }

    // Three tongues that lick up and down, and the light that goes with them
    public partial class Flames : Node3D
    {
        public Material Of { get; init; }
        public Material Core { get; init; }
        private float _time;
        private OmniLight3D _light;
        private float _bright;

        public override void _Ready()
        {
            foreach (var (x, z, wide, tall, of) in new[] { (0f, 0f, 0.15f, 0.62f, Of), (0.1f, 0.06f, 0.1f, 0.42f, Of), (-0.09f, 0.05f, 0.1f, 0.36f, Of), (0.01f, 0.03f, 0.09f, 0.3f, Core) })
            {
                var mesh = Rod(wide, 0f, tall, 5);
                var tongue = new MeshInstance3D { Mesh = mesh, MaterialOverride = of, Position = new(x, 0.12f, z), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
                tongue.Mesh = mesh;
                AddChild(tongue);
            }
            _light = GetParent().GetParent()?.GetChildren().OfType<OmniLight3D>().FirstOrDefault();
            _bright = _light?.LightEnergy ?? 0f;
        }

        public override void _Process(double delta)
        {
            _time += (float)delta;
            for (int i = 0; i < GetChildCount(); i++)
            {
                var tongue = GetChild<MeshInstance3D>(i);
                float lick = 1f + 0.18f * Mathf.Sin(_time * (7f + 2.3f * i) + i) + 0.1f * Mathf.Sin(_time * 13f + 2f * i);
                tongue.Scale = new(1f, lick, 1f);
                tongue.Position = tongue.Position with { Y = 0.12f + ((CylinderMesh)tongue.Mesh).Height * 0.5f * lick };
                tongue.Rotation = new(0.1f * Mathf.Sin(_time * 5f + i), _time * 0.6f + i, 0.1f * Mathf.Cos(_time * 4f + i));
            }
            if (_light != null) _light.LightEnergy = _bright * (1f + 0.12f * Mathf.Sin(_time * 9f) + 0.08f * Mathf.Sin(_time * 23f));
        }
    }
}
