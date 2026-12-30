using System;
using Godot;

namespace Swimming;

// A school of small fish in one draw call. They follow a point going round Path, keep their places in the school and dart away from Scare.
public partial class FishSchool : MultiMeshInstance3D
{
    public int Count { get; init; } = 30;
    public Curve3D Path { get; init; }                      // closed, in this node's space
    public Color Paint { get; init; } = new(0.95f, 0.62f, 0.2f);
    public float Pace { get; init; } = 1.3f;                // m/s
    public float Long { get; init; } = 0.28f;               // a fish, m
    public Vector3 Spread { get; init; } = new(1.6f, 0.9f, 1.6f);
    public Func<Vector3> Scare { get; set; }                // world
    private const float Shy = 2.6f, Flight = 4.5f;

    public Vector3 Middle { get; private set; }             // world
    private Vector3[] _at, _going, _place;
    private float _way;

    private static ArrayMesh _fish;

    public override void _Ready()
    {
        var rng = new RandomNumberGenerator { Seed = (ulong)(Count * 7919 + Path.GetBakedLength() * 100f) };
        Multimesh = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, UseCustomData = true, Mesh = _fish ??= Fish(), InstanceCount = Count };
        MaterialOverride = new ShaderMaterial { Shader = GD.Load<Shader>("res://addons/swimming/fish.gdshader") };
        CastShadow = ShadowCastingSetting.Off;
        (_at, _going, _place) = (new Vector3[Count], new Vector3[Count], new Vector3[Count]);
        for (int i = 0; i < Count; i++)
        {
            _place[i] = new Vector3(rng.RandfRange(-1f, 1f), rng.RandfRange(-1f, 1f), rng.RandfRange(-1f, 1f)) * Spread;
            _at[i] = Path.SampleBaked(0f) + _place[i];
            Multimesh.SetInstanceColor(i, Paint.Lerp(Colors.White, rng.RandfRange(0f, 0.25f)));
            Multimesh.SetInstanceCustomData(i, new(rng.Randf(), rng.Randf(), 0f));
        }
    }

    public override void _Process(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.1f);
        _way = (_way + Pace * dt) % Path.GetBakedLength();
        Vector3 lead = Path.SampleBaked(_way), scare = Scare == null ? Vector3.Inf : ToLocal(Scare());
        Middle = Vector3.Zero;
        for (int i = 0; i < Count; i++)
        {
            Vector3 want = (lead + _place[i] - _at[i]).LimitLength(1f) * Pace * 1.6f, off = _at[i] - scare;
            float near = off.Length();
            if (near < Shy) want = off / Mathf.Max(near, 0.01f) * Flight;
            _going[i] = _going[i].MoveToward(want, (near < Shy ? 14f : 2.5f) * dt);
            _at[i] += _going[i] * dt;
            Middle += _at[i];
            Vector3 way = _going[i] with { Y = _going[i].Y * 0.5f };
            var basis = way.LengthSquared() < 0.0004f ? Basis.Identity : Basis.LookingAt(way, Vector3.Up, true);
            Multimesh.SetInstanceTransform(i, new(basis.Scaled(Vector3.One * Long), _at[i]));
        }
        Middle = ToGlobal(Middle / Count);
    }

    // A body of three rings, a tail and two fins, one metre long and facing +Z
    private static ArrayMesh Fish()
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);
        st.SetColor(Colors.White);
        (float Z, float High, float Wide)[] rings = [(0.32f, 0.12f, 0.06f), (0.08f, 0.19f, 0.085f), (-0.22f, 0.07f, 0.03f)];
        Vector3 On(int ring, int k) { var (z, high, wide) = rings[ring]; float a = k * Mathf.Tau / 6f; return new(Mathf.Sin(a) * wide, Mathf.Cos(a) * high, z); }
        void Tri(Vector3 a, Vector3 b, Vector3 c) { st.AddVertex(a); st.AddVertex(b); st.AddVertex(c); }
        for (int k = 0; k < 6; k++)
        {
            Tri(new(0f, 0f, 0.5f), On(0, k + 1), On(0, k));
            for (int r = 0; r < 2; r++) { Tri(On(r, k), On(r, k + 1), On(r + 1, k)); Tri(On(r, k + 1), On(r + 1, k + 1), On(r + 1, k)); }
        }
        Vector3 root = new(0f, 0f, -0.2f);
        Tri(root, new(0f, 0.2f, -0.5f), new(0f, 0f, -0.38f));
        Tri(root, new(0f, 0f, -0.38f), new(0f, -0.2f, -0.5f));
        Tri(new(0f, 0.17f, 0.12f), new(0f, 0.29f, -0.1f), new(0f, 0.1f, -0.12f));
        Tri(new(0f, -0.17f, 0.05f), new(0f, -0.1f, -0.14f), new(0f, -0.25f, -0.1f));
        st.GenerateNormals();
        return st.Commit();
    }
}
