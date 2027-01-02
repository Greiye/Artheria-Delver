using System.Linq;
using Godot;

// What the wood in cell 0,0 needs beside its scene: the sky over the whole area, the light between the trees, grass that gives way,
// and hands that know what to do at a lookout. What stands there is in cells/cell_0_0.tscn, how it was made in tools/forest.
public partial class Forest : Node3D
{
    public const string Folder = OpenWorld.Folder + "/forest";
    private const float Climbs = 2.5f;              // m from a lookout's trunk where limb climbing is on

    public DemoPlayer Player { get; init; }
    public Sky Sky { get; } = new() { RadianceSize = Sky.RadianceSizeEnum.Size32, ProcessMode = Sky.ProcessModeEnum.Incremental };

    // Where light comes down, in the wood's own metres, how broad and how long
    private static readonly (float X, float Y, float Z, float Wide, float Long)[] Beams =
    [
        (35f, 2.2f, 26f, 1.6f, 15f), (31f, 2.4f, 30f, 2.4f, 17f), (38f, 2f, 31f, 1.1f, 13f), (28f, 2.6f, 25f, 2f, 18f),
        (41f, 1.8f, 24f, 0.9f, 12f), (24f, 2.8f, 36f, 2.6f, 18f), (33f, 2f, 35f, 1.3f, 14f), (45f, 2f, 20f, 1.2f, 13f),
    ];

    private readonly ShaderMaterial _sky = new() { Shader = GD.Load<Shader>(Folder + "/sky.gdshader") };
    private readonly ShaderMaterial _beam = new() { Shader = GD.Load<Shader>(Folder + "/beams.gdshader") };
    private readonly ShaderMaterial _blades = GD.Load<ShaderMaterial>(Folder + "/blades.tres");
    private bool _near, _limbs;

    public override void _Ready()
    {
        Sky.SkyMaterial = _sky;
        var strips = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new QuadMesh { Size = new(2f, 1f), CenterOffset = new(0f, 0.5f, 0f), Material = _beam }, InstanceCount = Beams.Length };
        for (int i = 0; i < Beams.Length; i++) { var b = Beams[i]; strips.SetInstanceTransform(i, new(Basis.FromScale(new(b.Wide, b.Long, 1f)), new(b.X, Land.Level(b.X, b.Z) + b.Y - 2.5f, b.Z))); }
        strips.CustomAabb = new(new(5f, 0f, 5f), new(55f, 46f, 50f));
        AddChild(new MultiMeshInstance3D { Name = "Beams", Multimesh = strips, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, VisibilityRangeEnd = 90f });
    }

    // The sky of a part of the day. The horizon is the colour the fog closes with
    public void Light(Segment segment, Color horizon, Color sun, Vector3 ray, Tween turning, float takes)
    {
        var (zenith, glowing, beams) = segment switch
        {
            Segment.Morning => (new Color(0.52f, 0.66f, 0.84f), 0.55f, 0.09f),
            Segment.Market => (new Color(0.36f, 0.56f, 0.84f), 0.25f, 0.04f),
            Segment.Dusk => (new Color(0.34f, 0.38f, 0.6f), 1f, 0.13f),
            _ => (new Color(0.015f, 0.025f, 0.07f), 0.05f, 0f),
        };
        void Turn(ShaderMaterial paint, string what, Variant to)
        {
            if (paint.GetShaderParameter(what).VariantType == Variant.Type.Nil) paint.SetShaderParameter(what, to);      // not there to be turned until it has been set
            turning.TweenProperty(paint, "shader_parameter/" + what, to, takes);
        }
        Turn(_sky, "horizon", horizon); Turn(_sky, "zenith", zenith); Turn(_sky, "glow", sun); Turn(_sky, "glowing", glowing); Turn(_sky, "sun", -ray);
        Turn(_beam, "strength", beams); Turn(_beam, "ray", ray); Turn(_beam, "colour", sun);
    }

    public override void _PhysicsProcess(double delta)
    {
        Vector3 at = Player.GlobalPosition;
        _blades.SetShaderParameter("walker", at);
        bool near = false;
        foreach (var node in GetTree().GetNodesInGroup("climb_tree")) if (node is Node3D tree) { Vector3 to = tree.GlobalPosition - at; near |= new Vector2(to.X, to.Z).Length() < Climbs; }
        if (near == _near) return;
        _near = near;
        if (near) (_limbs, Player.Motor.LimbClimbing) = (Player.Motor.LimbClimbing, true);
        else Player.Motor.LimbClimbing = _limbs;
    }

    public override void _ExitTree() { if (_near && IsInstanceValid(Player)) Player.Motor.LimbClimbing = _limbs; }
}
