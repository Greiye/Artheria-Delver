using System.Collections.Generic;
using Godot;

namespace SteamWagon;

// What is seen of the wagon: models/steam-wagon.glb, whose nodes are the parts, with whatever moves put on its pivot. It only follows.
public partial class WagonModel : Node3D
{
    public const string File = "res://addons/steam_wagon/models/steam-wagon.glb";
    public static readonly Vector3 ChimneyAt = new(0f, 2.8f, -2.3f), SafetyAt = new(0.27f, 1.95f, -0.33f), WhistleAt = new(-0.27f, 2.02f, -0.33f), SeamsAt = new(0.36f, 1.4f, -0.9f);
    private static readonly Vector3 CrankAt = new(0f, 1.92f, -0.62f), SteeringAt = new(0.3f, 1.7f, -0.02f), RegulatorAt = new(0.02f, 1.32f, -0.13f), ReverserAt = new(0.66f, 0.89f, 0.1f), NeedleAt = new(0.14f, 1.62f, -0.105f), CoalAt = new(0f, 0.95f, 0f);
    private const float Throw = 0.11f, Rod = 0.5f, Beside = 0.15f;

    public readonly record struct Openings(Vector3 Chimney, Vector3 Safety, Vector3 Whistle, Vector3 Seams);
    public virtual Openings Vents => new(ChimneyAt, SafetyAt, WhistleAt, SeamsAt);

    public Dictionary<string, MeshInstance3D> Parts { get; } = new();       // by name, for whoever takes it apart
    private readonly (Node3D Node, Node3D Spins)[] _wheels = new (Node3D, Node3D)[4];
    private readonly (Node3D Rod, Node3D Piston, float Side, float Behind)[] _motion = new (Node3D, Node3D, float, float)[2];
    private Node3D _crank, _steering, _regulator, _reverser, _needle, _coal;
    private readonly StandardMaterial3D _glow = new() { AlbedoColor = new(0.25f, 0.07f, 0.02f), EmissionEnabled = true, Emission = new(1f, 0.42f, 0.1f) };
    private readonly StandardMaterial3D _glass = new() { AlbedoColor = new(0.85f, 0.78f, 0.6f), EmissionEnabled = true, Emission = new(1f, 0.8f, 0.45f), EmissionEnergyMultiplier = 0f };
    private OmniLight3D _fire;
    private float _flicker;

    public virtual float Lamps { get => _glass.EmissionEnergyMultiplier; set => _glass.EmissionEnergyMultiplier = value; }

    public override void _EnterTree()
    {
        if (Parts.Count > 0) return;
        var made = GD.Load<PackedScene>(File).Instantiate();
        var meshes = new Dictionary<string, Mesh>();
        foreach (var node in made.FindChildren("*", "MeshInstance3D", true, false)) meshes[node.Name] = ((MeshInstance3D)node).Mesh;
        made.Free();
        MeshInstance3D Put(string mesh, string name = null, Node3D under = null, Vector3 at = default)
        {
            var part = new MeshInstance3D { Name = name ?? mesh, Mesh = meshes[mesh], Position = at };
            (under ?? this).AddChild(part);
            return Parts[name ?? mesh] = part;
        }
        foreach (string whole in new[] { "frame", "boiler", "smokebox", "chimney", "firebox", "fire", "engine", "cab", "bunker", "tank", "bed", "lamp", "chain", "safety" }) Put(whole);
        for (int i = 0; i < 4; i++)
        {
            string end = i switch { 0 => "fl", 1 => "fr", 2 => "rl", _ => "rr" };
            var node = new Node3D { Name = "Wheel_" + end };
            AddChild(node);
            _wheels[i] = (node, Put(i < 2 ? "wf" : "wr", "wheel_" + end, node));
        }
        for (int i = 0; i < 2; i++) _motion[i] = (Put("rod", i == 0 ? "rod_l" : "rod_r"), Put("piston", i == 0 ? "piston_l" : "piston_r"), i == 0 ? -Beside : Beside, i == 0 ? 0f : Mathf.Pi * 0.5f);
        _crank = Put("crank", at: CrankAt);
        _steering = Put("steering", at: SteeringAt);
        _regulator = Put("regulator", at: RegulatorAt);
        _reverser = Put("reverser", at: ReverserAt);
        _needle = Put("needle", at: NeedleAt);
        _coal = Put("coal", at: CoalAt);
        Parts["fire"].MaterialOverride = _glow;
        Parts["lamp"].MaterialOverride = _glass;
        AddChild(_fire = new OmniLight3D { Position = new(0f, 1.05f, 0.15f), LightColor = new(1f, 0.5f, 0.2f), OmniRange = 1.1f, LightEnergy = 0f, ShadowEnabled = false, DistanceFadeEnabled = true, DistanceFadeBegin = 20f });
    }

    public virtual (Node3D Node, Node3D Spins) Wheel(int i) => _wheels[i];

    public virtual void Show(Wagon wagon, float steer, float dt)
    {
        // The left pin starts on top; the crank turns as the wheels do, over the top and forward
        float turned = -wagon.Engine.Turned;
        _crank.Rotation = new(turned, 0f, 0f);
        foreach (var (rod, piston, side, behind) in _motion)
        {
            float at = turned + behind;
            var pin = new Vector3(side, Throw * Mathf.Cos(at), Throw * Mathf.Sin(at));
            float lean = Mathf.Asin(-pin.Y / Rod);
            rod.Position = CrankAt + pin;
            rod.Rotation = new(lean, 0f, 0f);
            piston.Position = CrankAt + new Vector3(side, 0f, pin.Z - Rod * Mathf.Cos(lean));
        }
        // Leaning back towards the driver
        _steering.Basis = new Basis(Vector3.Right, 0.38f) * new Basis(Vector3.Up, steer * 3f);
        _regulator.Rotation = new(0f, 0f, -0.9f + 1.4f * wagon.Engine.Regulator);
        _reverser.Rotation = new(-0.35f * wagon.Engine.Reverser, 0f, 0f);
        _needle.Rotation = new(0f, 0f, Mathf.DegToRad(130f - 260f * Mathf.Clamp(wagon.Boiler.Pressure / 16f, 0f, 1f)));
        _coal.Visible = wagon.Boiler.BunkerLevel > 0.01f;
        _coal.Position = CoalAt;
        _coal.Scale = new(1f, Mathf.Lerp(0.2f, 1f, wagon.Boiler.BunkerLevel), 1f);
        _flicker = Mathf.Lerp(_flicker, GD.Randf() * 0.35f, 1f - Mathf.Exp(-14f * dt));
        float glow = wagon.Boiler.Glow * (0.8f + _flicker);
        _glow.EmissionEnergyMultiplier = glow * 2.2f;
        _fire.LightEnergy = glow * 0.7f;
    }
}
