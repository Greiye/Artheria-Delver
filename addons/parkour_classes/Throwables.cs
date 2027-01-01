using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

public enum Throwable { Net, Smoke }

// What is carried to throw: how many of each are left, which one is next, and what happens where it lands. ClassController.Items is a player's, and throws them.
public sealed class Throwables
{
    public sealed record Kind(Throwable Id, string Name, string Plural, float Radius, Color Color, Func<Node3D> Model, string Does);

    public const float NetHolds = 3f, NetStuns = 1.2f;              // seconds on the spot, and of those the first without a blow
    public const float SmokeLasts = 8f, SeesInSmoke = 1.8f;         // metres
    public const int Most = 3;

    public static readonly Kind[] All =
    [
        new(Throwable.Net, "Net", "nets", 1.3f, new(0.85f, 0.72f, 0.45f), () => NetModel(0.16f), $"Holds whoever it falls on for {NetHolds:0} s"),
        new(Throwable.Smoke, "Smoke grenade", "smoke grenades", 3.2f, new(0.72f, 0.76f, 0.82f), Canister, $"{SmokeLasts:0} s of smoke nobody sees through"),
    ];

    public int Index { get; set; }
    public Kind Now => All[Index];
    public int[] Left { get; } = [Most, Most];
    public bool Infinite { get; set; }
    public bool HasAny => Infinite || Left[Index] > 0;
    public string Count(int i) => Infinite ? "∞" : $"{Left[i]}/{Most}";
    public void Next() => Index = (Index + 1) % All.Length;
    public void Refill() => Array.Fill(Left, Most);

    // Thrown from there at that speed. It does its work on the first person or thing it meets
    public void Throw(Combatant by, Vector3 from, Vector3 speed, Action<string, Vector3> sound)
    {
        var kind = Now;
        if (!Infinite) Left[Index]--;
        bool done = false;
        void Open(Vector3 at)
        {
            if (done) return;
            done = true;
            if (kind.Id == Throwable.Net) Cast(by, at, kind.Radius); else SmokeCloud.Rise(by.Body.GetParent(), Area.Floor(by, at), kind.Radius);
            sound?.Invoke(kind.Id == Throwable.Net ? "bind" : "trap_flame", at);
        }
        var look = kind.Model();
        Projectile.Fire(new Projectile
        {
            Source = by, Velocity = speed, Gravity = Fall, Life = 4f, Thickness = kind.Id == Throwable.Net ? 0.35f : 0.05f, Hit = new HitInfo { Poise = 1f, Unblockable = true },
            Struck = (shot, foe, _) => Open(foe.Body.GlobalPosition), Landed = (shot, at, normal, _) => Open(at + normal * 0.1f),
        }, from, look);
        look.CreateTween().SetLoops().TweenProperty(look, "rotation:x", -Mathf.Tau, 0.5f).AsRelative();
    }

    public const float Fall = 16f;      // m/s²
    // The speed that takes it from there to there, in an easy arc
    public static Vector3 SpeedTo(Vector3 from, Vector3 to)
    {
        Vector3 flat = (to - from) with { Y = 0f };
        float time = Mathf.Clamp(flat.Length() / 11f, 0.3f, 1f);
        return flat / time + Vector3.Up * ((to.Y - from.Y) / time + 0.5f * Fall * time);
    }

    private static void Cast(Combatant by, Vector3 at, float radius)
    {
        foreach (var foe in Area.Within(by, at, radius))
        {
            foe.Take(new HitInfo { Source = by, Root = NetHolds, Poise = 1f, Unblockable = true, Ranged = true, Direction = Vector3.Down });
            foe.Stunned = Mathf.Max(foe.Stunned, NetStuns);
            foe.Exposed = Mathf.Max(foe.Exposed, NetHolds);
            var net = NetModel(0.62f, foe.Height + 0.08f);
            foe.Body.AddChild(net);
            var off = net.CreateTween();
            off.TweenProperty(net, "scale", new Vector3(1f, 1f, 1f), 0.15f).From(new Vector3(1.9f, 1.15f, 1.9f)).SetEase(Tween.EaseType.Out);
            off.TweenInterval(NetHolds - 0.45f);
            off.TweenProperty(net, "scale", new Vector3(1.3f, 0.05f, 1.3f), 0.3f);
            off.TweenCallback(Callable.From(net.QueueFree));
        }
    }

    // Ropes round and down a bell. A flat one is the bundle in the hand
    private static Node3D NetModel(float wide, float high = 0.14f)
    {
        var net = new Node3D { Name = "Net" };
        var lines = new SurfaceTool();
        lines.Begin(Mesh.PrimitiveType.Triangles);
        const int round = 12, down = 7;
        Vector3 On(int i, int j)
        {
            float t = j / (float)down, out_ = wide * Mathf.Lerp(0.14f, 1f, Mathf.Pow(t, 0.6f)) * (1f + 0.06f * ((i + j) % 2));
            return new Vector3(Mathf.Cos(i * Mathf.Tau / round) * out_, high * (1f - t), Mathf.Sin(i * Mathf.Tau / round) * out_);
        }
        void Rope(Vector3 a, Vector3 b)
        {
            const float thick = 0.006f;
            Vector3 way = (b - a).Normalized(), side = way.Cross(Mathf.Abs(way.Y) > 0.9f ? Vector3.Right : Vector3.Up).Normalized(), up = side.Cross(way);
            foreach (var s in new[] { side, up })
            {
                Vector3 w = s * thick;
                foreach (var v in new[] { a - w, a + w, b + w, a - w, b + w, b - w }) { lines.SetNormal(up); lines.AddVertex(v); }
            }
        }
        for (int i = 0; i < round; i++)
            for (int j = 0; j < down; j++) { Rope(On(i, j), On(i + 1, j + 1)); Rope(On(i + 1, j), On(i, j + 1)); }
        for (int i = 0; i < round; i++) Rope(On(i, down), On(i + 1, down));
        var paint = new StandardMaterial3D { AlbedoColor = new(0.8f, 0.68f, 0.42f), Roughness = 0.9f, CullMode = BaseMaterial3D.CullModeEnum.Disabled };
        net.AddChild(new MeshInstance3D { Mesh = lines.Commit(), MaterialOverride = paint });
        for (int i = 0; i < round; i += 2) net.AddChild(CombatFx.Shape(new SphereMesh { Radius = 0.018f, Height = 0.036f, RadialSegments = 8, Rings = 4 }, CombatFx.Matt(new(0.35f, 0.35f, 0.38f), 0.6f), On(i, down)));
        return net;
    }

    private static Node3D Canister()
    {
        var can = new Node3D { Name = "Smoke grenade" };
        can.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.032f, BottomRadius = 0.032f, Height = 0.12f, RadialSegments = 12 }, CombatFx.Matt(new(0.36f, 0.4f, 0.34f), 0.3f)));
        can.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.033f, BottomRadius = 0.033f, Height = 0.02f, RadialSegments = 12 }, CombatFx.Matt(new(0.85f, 0.85f, 0.88f)), new(0f, 0.02f, 0f)));
        can.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.014f, BottomRadius = 0.02f, Height = 0.03f, RadialSegments = 8 }, CombatFx.Matt(new(0.6f, 0.6f, 0.62f), 0.8f), new(0f, 0.075f, 0f)));
        return can;
    }
}

// Smoke that nobody sees further into than SeesInSmoke: enemies lose whoever is behind or inside it, and LT finds nobody to face through it either
public partial class SmokeCloud : Node3D
{
    private static readonly List<SmokeCloud> Clouds = new();
    private float _most, _age;
    private CpuParticles3D _puffs;

    public float Radius => _most * Mathf.Clamp(_age / 0.6f, 0f, 1f) * Mathf.Clamp((Throwables.SmokeLasts - _age) / 1.5f, 0f, 1f);

    public static SmokeCloud Rise(Node parent, Vector3 at, float radius)
    {
        var cloud = new SmokeCloud { _most = radius };
        parent.AddChild(cloud);
        cloud.GlobalPosition = at + Vector3.Up * 0.9f;
        return cloud;
    }

    // Whether there is more of it on the way from there to there than can be seen through
    public static bool Between(Vector3 from, Vector3 to)
    {
        float thick = 0f, far = from.DistanceTo(to);
        if (Clouds.Count == 0 || far < 0.01f) return false;
        Vector3 way = (to - from) / far;
        foreach (var cloud in Clouds)
        {
            float middle = (cloud.GlobalPosition - from).Dot(way), off = (from + way * middle).DistanceTo(cloud.GlobalPosition), r = cloud.Radius;
            if (off >= r) continue;
            float half = Mathf.Sqrt(r * r - off * off);
            thick += Mathf.Max(0f, Mathf.Min(far, middle + half) - Mathf.Max(0f, middle - half));
        }
        return thick > Throwables.SeesInSmoke;
    }

    public override void _EnterTree() => Clouds.Add(this);
    public override void _ExitTree() => Clouds.Remove(this);

    public override void _Ready()
    {
        var paint = new StandardMaterial3D
        {
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, BillboardKeepScale = true,
            AlbedoTexture = new GradientTexture2D { Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new(0.5f, 0.5f), FillTo = new(0.5f, 0f), Width = 64, Height = 64, Gradient = new Gradient { Offsets = [0f, 0.45f, 1f], Colors = [Colors.White, new(1f, 1f, 1f, 0.55f), new(1f, 1f, 1f, 0f)] } },
            ProximityFadeEnabled = true, ProximityFadeDistance = 0.5f,
        };
        AddChild(_puffs = new CpuParticles3D
        {
            Amount = 70, Lifetime = 2.6f, Explosiveness = 0.25f, LocalCoords = true, Gravity = new(0f, 0.15f, 0f), Spread = 180f, InitialVelocityMin = 0.1f, InitialVelocityMax = 0.5f,
            EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = _most * 0.72f, AngleMin = 0f, AngleMax = 360f, ScaleAmountMin = 0.8f, ScaleAmountMax = 1.5f,
            Mesh = new QuadMesh { Size = Vector2.One * 2f, Material = paint },
            ColorRamp = new Gradient { Offsets = [0f, 0.15f, 0.7f, 1f], Colors = [new(0.8f, 0.83f, 0.87f, 0f), new(0.78f, 0.81f, 0.85f, 0.75f), new(0.7f, 0.73f, 0.78f, 0.6f), new(0.66f, 0.7f, 0.75f, 0f)] },
        });
        _puffs.Scale = Vector3.One * 0.25f;
        _puffs.CreateTween().TweenProperty(_puffs, "scale", Vector3.One, 0.6f).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
    }

    public override void _PhysicsProcess(double delta)
    {
        if ((_age += (float)delta) > Throwables.SmokeLasts - 1.8f) _puffs.Emitting = false;
        if (_age > Throwables.SmokeLasts + 1f) QueueFree();
    }
}
