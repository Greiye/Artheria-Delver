using System.Collections.Generic;
using Godot;
using SteamWagon;

namespace SteamJeep;

// What is seen of the jeep: models/jeep.glb, whose nodes are the parts and stand where they belong. Whatever moves is turned here; it only follows.
public partial class JeepModel : WagonModel
{
    public const string Source = "res://addons/steam_jeep/models/jeep.glb";
    private const float Throw = 0.08f, Rod = 0.26f, SpringLong = 0.56f, ValveThrow = 0.035f;
    private static readonly Material Nine = GD.Load<Material>("res://addons/pixel_style/nine_model.tres");      // the pixel look with rims, measured by tools/nine_slice.mjs
    private static readonly string[] Ends = { "fl", "fr", "rl", "rr" };

    public override Openings Vents => new(new(0.32f, 2.82f, 1.5f), new(-0.08f, 2.42f, 1.36f), new(-0.36f, 2.42f, 1.3f), new(-0.1f, 2.1f, 1.2f));

    private readonly Dictionary<string, (Mesh Mesh, Vector3 At)> _made = new();
    private readonly (Node3D Node, Node3D Spins)[] _corners = new (Node3D, Node3D)[4];
    private readonly Node3D[] _springs = new Node3D[4], _axles = new Node3D[2], _rods = new Node3D[2], _pistons = new Node3D[2], _valves = new Node3D[2];
    private Node3D _crank, _steering, _regulator, _reverser, _needle, _coal, _cogA, _cogB, _cogC, _drum, _hook;
    private MeshInstance3D _rope;
    private readonly StandardMaterial3D _glow = new() { AlbedoColor = new(0.25f, 0.07f, 0.02f), EmissionEnabled = true, Emission = new(1f, 0.42f, 0.1f) };
    private readonly StandardMaterial3D _glass = new() { AlbedoColor = new(0.85f, 0.78f, 0.6f), EmissionEnabled = true, Emission = new(1f, 0.8f, 0.45f), EmissionEnergyMultiplier = 0f };
    private readonly List<Light3D> _beams = new();
    private OmniLight3D _fire;
    private float _flicker, _lamps, _lit = 1f;

    public override float Lamps { get => _lamps; set { _lamps = value; Shine(); } }
    public float LampsWork { get => _lit; set { _lit = value; Shine(); } }      // 1 is sound, 0 broken or off

    private void Shine()
    {
        float much = _lamps * _lit;
        _glass.EmissionEnergyMultiplier = much;
        foreach (var beam in _beams) { beam.Visible = much > 0.02f; beam.LightEnergy = much * (beam is SpotLight3D ? 2.2f : 0.35f); }
    }

    // Inside parts are hidden till the garage shows them
    public MeshInstance3D Put(string mesh, string name = null, Node3D under = null, Vector3? at = null, bool seen = true)
    {
        var (shape, own) = _made[mesh];
        var part = new MeshInstance3D { Name = name ?? mesh, Mesh = shape, Position = at ?? own, Visible = seen };
        (under ?? this).AddChild(part);
        if (seen) Parts[name ?? mesh] = part;
        return part;
    }
    public Vector3 Place(string mesh) => _made[mesh].At;

    public override void _EnterTree()
    {
        if (Parts.Count > 0) return;
        var made = GD.Load<PackedScene>(Source).Instantiate();
        foreach (var node in made.FindChildren("*", "MeshInstance3D", true, false))
        {
            var shape = (MeshInstance3D)node;
            shape.Mesh.SurfaceSetMaterial(0, Nine);
            _made[node.Name] = (shape.Mesh, shape.Position);
        }
        made.Free();
        foreach (string whole in new[] { "body", "frame", "hood", "boiler", "smokebox", "chimney", "safety", "firebox", "fire", "engine", "chain", "tank", "bunker", "lights", "lamp" }) Put(whole);
        for (int i = 0; i < 4; i++)
        {
            var (left, back) = (i % 2 == 0, i > 1);
            var node = new Node3D { Name = "Wheel_" + Ends[i] };
            AddChild(node);
            var spins = new Node3D { Name = "Spins" };      // one wheel for all four, so they are drawn together
            node.AddChild(spins);
            Put("wheel", "wheel_" + Ends[i], spins, Vector3.Zero).Rotation = new(0f, left ? 0f : Mathf.Pi, 0f);
            _corners[i] = (node, spins);
            Vector3 at = Place("spring");
            _springs[i] = Put("spring", "spring_" + Ends[i], at: new(left ? at.X : -at.X, at.Y, back ? -at.Z : at.Z));
        }
        for (int i = 0; i < 2; i++)
        {
            _axles[i] = Put("axle", i == 0 ? "axle_f" : "axle_r");
            (_rods[i], _pistons[i]) = (Put("rod", i == 0 ? "rod_l" : "rod_r"), Put("piston", i == 0 ? "piston_l" : "piston_r"));
            _valves[i] = Put("valve", i == 0 ? "valve_l" : "valve_r");
        }
        _crank = Put("crank");
        (_cogA, _cogB, _cogC) = (Put("coga"), Put("cogb"), Put("cogc"));
        (_steering, _needle, _regulator, _reverser) = (Put("steering"), Put("needle"), Put("regulator"), Put("reverser"));
        _coal = Put("coal");
        (_drum, _hook) = (Put("winch"), Put("hook"));
        Parts["fire"].MaterialOverride = _glow;
        Parts["lamp"].MaterialOverride = _glass;
        AddChild(_fire = new OmniLight3D { Position = new(-0.2f, 1.06f, 0.85f), LightColor = new(1f, 0.5f, 0.2f), OmniRange = 1.1f, LightEnergy = 0f, ShadowEnabled = false, DistanceFadeEnabled = true, DistanceFadeBegin = 20f });
        foreach (float side in new[] { -1f, 1f })
        {
            _beams.Add(new SpotLight3D { Position = new(side * 0.78f, 1.3f, -2.1f), RotationDegrees = new(-7f, 0f, 0f), SpotRange = 22f, SpotAngle = 27f, LightColor = new(1f, 0.85f, 0.6f) });
            _beams.Add(new OmniLight3D { Position = new(side * 1.08f, 1.57f, -1.35f), OmniRange = 3f, LightColor = new(1f, 0.75f, 0.42f) });
        }
        foreach (var beam in _beams) { (beam.ShadowEnabled, beam.DistanceFadeEnabled, beam.DistanceFadeBegin) = (false, true, 50f); AddChild(beam); }
        // The rope, one metre long till it is stretched
        AddChild(_rope = new MeshInstance3D { Name = "Rope", Visible = false, Mesh = new CylinderMesh { TopRadius = 0.022f, BottomRadius = 0.022f, Height = 1f, RadialSegments = 6, Rings = 1, Material = new StandardMaterial3D { AlbedoColor = new(0.56f, 0.45f, 0.29f), Roughness = 1f } } });
        Shine();
    }

    public override (Node3D Node, Node3D Spins) Wheel(int i) => _corners[i];

    public override void Show(Wagon wagon, float steer, float dt)
    {
        var jeep = (Jeep)wagon;
        // The left pin starts on top; the crank turns as the wheels do, over the top and forward
        float turned = -wagon.Engine.Turned;
        Vector3 crank = Place("crank"), cylinder = Place("piston"), slide = Place("valve");
        _crank.Rotation = new(turned, 0f, 0f);
        for (int i = 0; i < 2; i++)
        {
            float at = turned + (i == 0 ? 0f : Mathf.Pi * 0.5f), side = i == 0 ? cylinder.X : -cylinder.X;
            var pin = new Vector3(side, Throw * Mathf.Cos(at), Throw * Mathf.Sin(at));
            float lean = Mathf.Asin(-pin.Y / Rod);
            _rods[i].Position = crank + pin;
            _rods[i].Rotation = new(lean, 0f, 0f);
            _pistons[i].Position = crank + new Vector3(side, 0f, pin.Z - Rod * Mathf.Cos(lean));
            _valves[i].Position = new(side, slide.Y, slide.Z + ValveThrow * Mathf.Sin(at + Mathf.Pi * 0.5f));
        }
        // By belts from one to the next, so the small ones run faster and all the same way
        if (_was is { } was) _run += Mathf.AngleDifference(was, turned) / wagon.Tuning.Chain;
        _was = turned;
        _cogA.Rotation = new(_run % Mathf.Tau, 0f, 0f);
        _cogB.Rotation = new(_run * 0.2f / 0.14f % Mathf.Tau, 0f, 0f);
        _cogC.Rotation = new(_run * 0.2f / 0.09f % Mathf.Tau, 0f, 0f);

        // Springs hang from the frame and end on the axle, which goes up and down and tips with its two wheels
        for (int end = 0; end < 2; end++)
        {
            Vector3 left = _corners[end * 2].Node.Position, right = _corners[end * 2 + 1].Node.Position;
            float tips = Mathf.Atan2(right.Y - left.Y, right.X - left.X);
            _axles[end].Position = (left + right) * 0.5f;
            _axles[end].Basis = new Basis(Vector3.Back, tips) * new Basis(Vector3.Up, end == 0 ? 0f : Mathf.Pi);
            for (int i = end * 2; i < end * 2 + 2; i++)
            {
                float foot = _axles[end].Position.Y + Mathf.Tan(tips) * _springs[i].Position.X + 0.06f;
                _springs[i].Scale = new(1f, Mathf.Clamp((_springs[i].Position.Y - foot) / SpringLong, 0.3f, 1.6f), 1f);
            }
        }

        // Leaning back towards the driver
        _steering.Basis = new Basis(Vector3.Right, 0.9f) * new Basis(Vector3.Up, steer * 3.4f);
        _regulator.Rotation = new(0.35f - 0.8f * wagon.Engine.Regulator, 0f, 0f);
        _reverser.Rotation = new(-0.35f * wagon.Engine.Reverser, 0f, 0f);
        _needle.Rotation = new(0f, 0f, Mathf.DegToRad(130f - 260f * Mathf.Clamp(wagon.Boiler.Pressure / 16f, 0f, 1f)));
        float coal = wagon.Boiler.BunkerLevel;
        _coal.Visible = coal > 0.01f;
        _coal.Scale = new(1f, Mathf.Lerp(0.15f, 1f, coal), 1f);
        _flicker = Mathf.Lerp(_flicker, GD.Randf() * 0.35f, 1f - Mathf.Exp(-14f * dt));
        float glow = wagon.Boiler.Glow * (0.8f + _flicker);
        _glow.EmissionEnergyMultiplier = glow * 2.2f;
        _fire.LightEnergy = glow * 0.7f;
        Pay(jeep);
    }
    private float? _was;
    private float _run;

    // The rope from the drum to what it is hooked to
    private void Pay(Jeep jeep)
    {
        _drum.Rotation = new(jeep.RopeOut / 0.13f % Mathf.Tau, 0f, 0f);
        _rope.Visible = jeep.Hooked;
        if (!jeep.Hooked) { _hook.Transform = new(Basis.Identity, Place("hook")); return; }
        Vector3 from = Jeep.WinchAt, to = jeep.ToLocal(jeep.HookedTo), way = to - from;
        float far = Mathf.Max(way.Length(), 0.05f);
        var along = new Basis(new Quaternion(Vector3.Up, way / far));
        _rope.Transform = new(along * Basis.FromScale(new(1f, far, 1f)), from + way * 0.5f);
        _hook.Transform = new(along, to);
    }
}
