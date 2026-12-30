using System;
using Godot;

namespace SteamMotorcycles;

// The model of the motorcycle and what moves on it: forks, wheels, pistons and rods. Made in Marmor, see models/motorcycle.marmor
public partial class MotorcycleModel : Node3D
{
    public const string Path = "res://addons/steam_motorcycle/models/motorcycle.glb";

    public SteamMotorcycle Bike { get; init; }
    public Func<string, Material> Dress { get; init; }      // by what a part is made of: metal, wood, leather. Null: plain vertex colours
    public float Glow { get; set; } = 1f;                   // of the fire, 0..1
    public bool Lit { get; set; }                           // the lantern
    public Func<bool> Trails { get; init; }                 // drawn between two physics steps, as the rider is. Null: always
    public Node3D Chimney { get; private set; }             // where smoke comes out, and steam from the whistle
    public Node3D Whistle { get; private set; }

    // glTF metres, the front toward +Z
    private const float Axle = -0.75f, Crank = 0.07f, Rod = 0.3f, Rake = 27f;
    private static readonly Vector3 Steers = new(0f, Mathf.Cos(Mathf.DegToRad(Rake)), -Mathf.Sin(Mathf.DegToRad(Rake)));

    private Node3D _steering, _front, _back;
    private readonly Node3D[] _pistons = new Node3D[2], _rods = new Node3D[2];
    private StandardMaterial3D _ember;
    private SpotLight3D _beam;
    private OmniLight3D _fire;

    public override void _Ready()
    {
        var parts = GD.Load<PackedScene>(Path).Instantiate<Node3D>();
        parts.Rotation = new(0f, Mathf.Pi, 0f);
        AddChild(parts);
        Node3D Part(string name) => parts.GetNode<Node3D>(name);
        (_steering, _front, _back) = (Part("steering"), Part("wheel_F"), Part("wheel_R"));
        (_pistons[0], _pistons[1], _rods[0], _rods[1]) = (Part("piston_L"), Part("piston_R"), Part("conrod_L"), Part("conrod_R"));
        _front.Reparent(_steering);

        _ember = Shines(new(1f, 0.42f, 0.1f), 2.5f);
        var lamp = Shines(new(1f, 0.85f, 0.55f), 1.2f);
        var tail = Shines(new(0.7f, 0.1f, 0.06f), 0.8f);
        foreach (var node in parts.FindChildren("*", "MeshInstance3D", true, false))
        {
            var part = (MeshInstance3D)node;
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
            {
                string of = part.Mesh.SurfaceGetMaterial(i).ResourceName;
                part.SetSurfaceOverrideMaterial(i, of switch { "ember" => _ember, "lamp" => lamp, "lamp_back" => tail, _ => Dress?.Invoke(of) ?? Plain(of) });
            }
        }
        parts.AddChild(Chimney = new Node3D { Name = "Chimney", Position = new(0.132f, 0.63f, -1f) });
        parts.AddChild(Whistle = new Node3D { Name = "Whistle", Position = new(0.062f, 0.97f, 0.19f) });
        parts.AddChild(_fire = new OmniLight3D { Name = "Fire", Position = new(0f, 0.28f, 0.42f), OmniRange = 1.1f, LightColor = new(1f, 0.5f, 0.2f), ShadowEnabled = false, DistanceFadeEnabled = true, DistanceFadeBegin = 25f });
        // Spots shine along -Z. The lantern is on the steering
        _steering.AddChild(_beam = new SpotLight3D { Name = "Beam", Position = new(0f, 0f, 0.2f), RotationDegrees = new(-7f, 180f, 0f), SpotRange = 28f, SpotAngle = 32f, LightColor = new(1f, 0.85f, 0.6f), LightEnergy = 4f, ShadowEnabled = false, Visible = false });
        Turn();
    }

    private static StandardMaterial3D Shines(Color color, float energy) => new() { AlbedoColor = color, EmissionEnabled = true, Emission = color, EmissionEnergyMultiplier = energy };
    private static StandardMaterial3D Plain(string of) => new() { VertexColorUseAsAlbedo = true, Metallic = of == "metal" ? 0.4f : 0f, Roughness = of == "metal" ? 0.45f : 0.85f };

    public override void _Process(double delta) => Turn();

    private void Turn()
    {
        if (Bike == null) return;
        // As far behind as MotionSmoother puts the rider, or one would slide about on the other
        float left = 1f - Mathf.Clamp((float)Engine.GetPhysicsInterpolationFraction(), 0f, 1f);
        Position = Trails?.Invoke() ?? true ? Bike.Body.GlobalBasis.Inverse() * -Bike.Stepped * left : Vector3.Zero;
        float at = Mathf.PosMod(Bike.Rolled, Mathf.Tau);
        _steering.Basis = new Basis(Steers, Bike.Steered);
        _front.Rotation = _back.Rotation = new(at, 0f, 0f);
        for (int i = 0; i < 2; i++)
        {
            // At rest the left pin points back and the right one up
            float up = Crank * (i == 0 ? Mathf.Sin(at) : Mathf.Cos(at)), back = Axle + Crank * (i == 0 ? -Mathf.Cos(at) : Mathf.Sin(at));
            float head = back + Mathf.Sqrt(Rod * Rod - up * up);
            _pistons[i].Position = _pistons[i].Position with { Z = head };
            _rods[i].Position = _rods[i].Position with { Z = head };
            _rods[i].Rotation = new(Mathf.Asin(up / Rod), 0f, 0f);
        }
        _ember.EmissionEnergyMultiplier = 2.5f * Glow;
        _fire.LightEnergy = 0.25f * Glow;
        _beam.Visible = Lit;
    }
}
