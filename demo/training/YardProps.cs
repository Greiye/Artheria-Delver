using Godot;
using ParkourWeapons;

// What stands about in the training yard: fires, racks, wooden men, straw butts, banners, tents. In world places, clear of every lane of the course.
public partial class YardProps : Node3D
{
    private const float ToWest = -Mathf.Pi * 0.5f, ToNorth = Mathf.Pi;      // the models face +Z

    public override void _Ready()
    {
        // The sword yard and the arena, along the south wall
        foreach (var at in new Vector3[] { new(-20.4f, 0f, 43.4f), new(-20.4f, 0f, 39f), new(36.6f, 0f, 20f) }) Put("post-dummy", at, at.X < 0f ? -ToWest : -0.5f, new(0.5f, 1.85f, 0.4f));
        foreach (float x in new[] { -17f, -12.5f, 12.5f }) Stand(new(x, 0f, 45.3f), ToNorth);
        Stand(new(59.3f, 0f, 22f), ToWest);
        Stand(new(59.3f, 0f, 35f), ToWest);

        // The range
        Put("straw-target", new(29.5f, 0f, 32.4f), ToWest, new(1.2f, 1.7f, 0.6f));
        Put("straw-target", new(29.5f, 0f, 40.4f), ToWest, new(1.2f, 1.7f, 0.6f));
        Put("target-tree", new(31.5f, 0f, 43.2f), ToWest - 0.5f, new(0.3f, 2.7f, 0.3f));
        foreach (var at in new Vector3[] { new(15.6f, 0f, 45.2f), new(16.5f, 0f, 45.4f), new(59.2f, 0f, 26f), new(-22.4f, 0f, 45.2f), new(32.9f, 0f, 45.2f) }) Put("barrel", at, at.X, new(0.7f, 0.95f, 0.7f));

        // The camp, between the lanes
        foreach (var (kind, at, yaw) in new[] { (TentKind.Great, new Vector3(8.6f, 0f, 14.5f), 0f), (TentKind.Traveller, new(-21.6f, 0f, -21f), -ToWest), (TentKind.Small, new(-21.4f, 0f, -15f), -ToWest) })
            AddChild(new TentModel { Kind = kind, Position = at, Rotation = new(0f, yaw, 0f) });

        foreach (var at in new Vector3[] { new(-9.6f, 0f, 44.9f), new(10.2f, 0f, 44.9f), new(35f, 0f, 45f), new(59.2f, 0f, 29f), new(59.2f, 0f, -12f), new(5f, 0f, 19.6f), new(34.5f, 0f, -41f), new(-37.2f, 0f, -41f) }) Brazier(this, at);

        for (float x = -36f; x < 58f; x += 16f) Hang(new(x, 4f, 46f), ToNorth);
        for (float z = -34f; z < 46f; z += 16f) Hang(new(60f, 4f, z), ToWest);

        // The lodges over the east wall. Nobody gets there
        foreach (float z in new[] { -18f, 24f })
        {
            var lodge = YardModel.Make("timber-tower");
            (lodge.Position, lodge.Rotation) = (new(65.5f, 0f, z), new(0f, ToWest, 0f));
            AddChild(lodge);
        }
        SceneTuning.SceneTuner.JoinShadows(this);
    }

    private void Put(string model, Vector3 at, float yaw, Vector3 solid)
    {
        var made = YardModel.Make(model);
        (made.Position, made.Rotation) = (at, new(0f, yaw, 0f));
        AddChild(made);
        YardSign.Collide(this, at + Vector3.Up * solid.Y * 0.5f, new BoxShape3D { Size = solid }, made.Rotation);
    }

    private void Hang(Vector3 at, float yaw)
    {
        var cloth = YardModel.Make("banner");
        (cloth.Position, cloth.Rotation) = (at, new(0f, yaw, 0f));
        AddChild(cloth);
    }

    // Four blades, points down, between two shields. Only for looks: what can be taken is in the armory
    private void Stand(Vector3 at, float yaw)
    {
        Put("weapon-stand", at, yaw, new(2.3f, 1.8f, 0.5f));
        var stand = new Node3D { Position = at, Rotation = new(0f, yaw, 0f) };
        AddChild(stand);
        var down = new Basis(Vector3.Right, Mathf.Pi);
        foreach (float x in new[] { -0.61f, -0.19f, 0.19f, 0.61f })
            foreach (string part in new[] { "blade", "guard", "grip", "pommel" })
            {
                var piece = WeaponModels.Part("longsword", down, part);
                piece.Position = new(x, 1.6f, 0.14f);
                stand.AddChild(piece);
            }
        foreach (float side in new[] { -1f, 1f })
        {
            var shield = WeaponModels.Part("round-shield", Basis.Identity);
            shield.Position = new(side * 1.1f, 1.3f, 0.12f);
            stand.AddChild(shield);
        }
    }

    public static void Brazier(Node3D parent, Vector3 at)
    {
        var fire = YardModel.Make("brazier");
        fire.Position = at;
        parent.AddChild(fire);
        YardSign.Collide(parent, at + Vector3.Up * 0.5f, new CylinderShape3D { Radius = 0.34f, Height = 1f });
        parent.AddChild(new OmniLight3D
        {
            Position = at + Vector3.Up * 1.5f, LightColor = new(1f, 0.55f, 0.22f), LightEnergy = 1.6f, OmniRange = 7f, LightSpecular = 0.2f,
            DistanceFadeEnabled = true, DistanceFadeBegin = 35f, DistanceFadeLength = 10f,
        });
        // Three crossed tongues of flame
        foreach (float turn in new[] { 0f, 1.05f, 2.1f })
            parent.AddChild(new MeshInstance3D { Mesh = Flame, Position = at + Vector3.Up * 1.3f, Rotation = new(0f, turn, 0f), CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private static QuadMesh _flame;
    private static QuadMesh Flame => _flame ??= new QuadMesh
    {
        Size = new(0.55f, 0.75f),
        Material = new ShaderMaterial { Shader = new Shader { Code = """
            shader_type spatial;
            render_mode unshaded, cull_disabled, blend_add, shadows_disabled, fog_disabled;
            void fragment() {
                float up = 1.0 - UV.y;
                float sway = sin(TIME * 7.0 + up * 6.0 + MODEL_MATRIX[3].x) * 0.12 * up;
                float side = abs(UV.x - 0.5 + sway) * 2.0;
                float lick = 0.75 + 0.2 * sin(TIME * 11.0 + MODEL_MATRIX[3].z * 3.0 + UV.x * 9.0);
                float body = smoothstep(0.0, 0.35, (1.0 - up / lick) * 0.9 - side * (0.5 + up * 0.5)) * smoothstep(0.0, 0.08, up);
                ALBEDO = mix(vec3(1.0, 0.22, 0.03), vec3(1.0, 0.75, 0.25), body * (1.0 - up)) * body;
                ALPHA = body;
            }
            """ } },
    };
}
