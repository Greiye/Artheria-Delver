using System;
using Godot;

namespace SpellOrbs;

// A burst of rays in a cone, a dot where each one lands. The rays are spread over a few physics frames.
public partial class LidarCast : MultiMeshInstance3D
{
    public const int PerBurst = 1500, PerFrame = 250, Most = PerBurst * 4;
    public const float HalfAngle = 30f, Range = 30f, Life = 10f;

    private readonly ShaderMaterial _mat = new();
    private readonly float[] _born = new float[Most];
    private Vector3 _from;
    private Basis _aim;
    private int _left, _next;
    private float _now;

    public uint Mask { get; set; } = 1;
    public Rid[] Exclude { get; set; } = [];
    public Func<GodotObject, bool> IsFoe { get; set; } = _ => false;
    public bool Casting => _left > 0;

    public int Alive
    {
        get
        {
            int alive = 0;
            for (int i = 0; i < Multimesh.VisibleInstanceCount; i++) if (_now - _born[i] < Life) alive++;
            return alive;
        }
    }

    public override void _Ready()
    {
        TopLevel = true;
        _mat.Shader = GD.Load<Shader>("res://addons/spell_orbs/lidar_dot.gdshader");
        _mat.RenderPriority = 127;
        _mat.SetShaderParameter("life", Life);
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true,
            Mesh = new SphereMesh { Radius = 0.035f, Height = 0.07f, RadialSegments = 4, Rings = 2 },
            InstanceCount = Most, VisibleInstanceCount = 0,
        };
        MaterialOverride = _mat;
        ExtraCullMargin = 16384f;
    }

    public void Burst(Transform3D aim) => (_from, _aim, _left) = (aim.Origin, aim.Basis.Orthonormalized(), PerBurst);

    public void Clear()
    {
        (_left, _next) = (0, 0);
        Multimesh.VisibleInstanceCount = 0;
    }

    // A direction inside the cone about -Z, u and v from 0 to 1, evenly over its cap
    public static Vector3 InCone(float u, float v)
    {
        float cos = Mathf.Lerp(1f, Mathf.Cos(Mathf.DegToRad(HalfAngle)), u), sin = Mathf.Sqrt(Mathf.Max(0f, 1f - cos * cos)), turn = v * Mathf.Tau;
        return new Vector3(Mathf.Cos(turn) * sin, Mathf.Sin(turn) * sin, -cos);
    }

    public void Tick(float dt)
    {
        _now += dt;
        _mat.SetShaderParameter("now", _now);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_left <= 0) return;
        var space = GetWorld3D().DirectSpaceState;
        using var ray = new PhysicsRayQueryParameters3D { CollisionMask = Mask, Exclude = [.. Exclude] };
        for (int i = 0; i < PerFrame && _left > 0; i++, _left--)
        {
            ray.From = _from;
            ray.To = _from + _aim * InCone(GD.Randf(), GD.Randf()) * Range;
            using var hit = space.IntersectRay(ray);
            if (hit.Count == 0) continue;
            Multimesh.SetInstanceTransform(_next, new Transform3D(Basis.Identity, hit["position"].AsVector3()));
            Multimesh.SetInstanceColor(_next, IsFoe(hit["collider"].AsGodotObject()) ? new Color(1f, 0.1f, 0.1f) : new Color(0.3f, 1f, 0.5f));
            Multimesh.SetInstanceCustomData(_next, new Color(_now, 0f, 0f));
            _born[_next] = _now;
            _next = (_next + 1) % Most;
            Multimesh.VisibleInstanceCount = Mathf.Max(Multimesh.VisibleInstanceCount, _next == 0 ? Most : _next);
        }
    }
}
