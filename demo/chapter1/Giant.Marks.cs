using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// What a blow leaves on the stone: a chipped hollow with cracks round it, or the groove of a blade. It doesn't feel any of them.
public partial class Giant : IBystander
{
    public const int MostMarks = 24;                // the oldest makes way for the next
    public int Marked { get; private set; }         // how many blows have landed
    public Vector3 Feet => GlobalPosition;
    public float Wide => 1.8f;
    public bool Hard => true;

    private ShaderMaterial _stone;
    private List<Skin> _surface;
    private readonly Vector4[] _chipped = new Vector4[MostMarks], _grooves = new Vector4[MostMarks];      // where at rest and how wide; along what, 0 for none, and a turn of its own

    public override void _EnterTree() => Bystanders.Add(this);

    public bool Met(Vector3 from, Vector3 to, float thick, out Vector3 at)
    {
        at = to;
        if (_through) return false;         // whoever climbs it has other things to do
        float least = float.MaxValue;
        foreach (var solid in _solids)
        {
            var shape = solid.Shape.GlobalTransform;
            Vector3 up = shape.Basis.Y * solid.Half;
            float round = solid.Radius + thick;
            // From outside the line goes in, so the first place on it that is near enough
            for (int i = 0; i <= 12; i++)
            {
                Vector3 p = from.Lerp(to, i / 12f);
                if (p.DistanceTo(Geometry3D.GetClosestPointToSegment(p, shape.Origin - up, shape.Origin + up)) > round) continue;
                if (from.DistanceSquaredTo(p) < least) (least, at) = (from.DistanceSquaredTo(p), p);
                break;
            }
        }
        return least < float.MaxValue;
    }

    public void Mark(HitInfo hit)
    {
        if (!WoundMarks.Enabled || hit.At is not { } at) return;
        CombatFx.Burst(GetParent(), at, new Color(0.62f, 0.6f, 0.54f), 8 + (int)Mathf.Min(hit.Damage, 30f), 3.2f, 0.09f);
        // To where that bone has it at rest, and on to the surface there
        int bone = -1;
        float least = float.MaxValue;
        foreach (var (b, body) in _bones)
            foreach (var child in body.GetChildren())
                if (child is CollisionShape3D shape && _solids.Find(s => s.Shape == shape) is { } solid && Gap(solid, at, at + Vector3.Up * 0.01f, out _) is var far && far < least) (bone, least) = (b, far);
        if (bone < 0) return;
        var back = Rest(bone) * _bones[bone].GlobalTransform.AffineInverse();
        Vector3 rest = back * at, on = rest, face = Vector3.Up;
        least = float.MaxValue;
        foreach (var s in _surface)
        {
            Vector3 p = Nearest(rest, s);
            if (p.DistanceSquaredTo(rest) is var far && far < least) (least, on, face) = (far, p, s.Normal);
        }
        int n = Marked++ % MostMarks;
        _chipped[n] = new(on.X, on.Y, on.Z, Mathf.Clamp(0.14f + hit.Damage * 0.006f, 0.16f, 0.4f) * (hit.Cuts ? 1.3f : 1f));
        Vector3 along = hit.Cuts && hit.Along is { } way ? (back.Basis * way).Slide(face).Normalized() : Vector3.Zero;       // over the surface, not into it
        _grooves[n] = new(along.X, along.Y, along.Z, Marked * 2.4f % Mathf.Tau);
        _stone.SetShaderParameter("chipped", _chipped);
        _stone.SetShaderParameter("grooves", _grooves);
        _stone.SetShaderParameter("marks", Mathf.Min(Marked, MostMarks));
    }

    private static Vector3 Nearest(Vector3 p, Skin s)
    {
        Vector3 up = (s.B - s.A).Cross(s.C - s.A);
        if (up.LengthSquared() > 1e-9f)
        {
            up = up.Normalized();
            Vector3 flat = p - up * up.Dot(p - s.A);
            if ((s.B - s.A).Cross(flat - s.A).Dot(up) >= 0f && (s.C - s.B).Cross(flat - s.B).Dot(up) >= 0f && (s.A - s.C).Cross(flat - s.C).Dot(up) >= 0f) return flat;
        }
        Vector3 a = Geometry3D.GetClosestPointToSegment(p, s.A, s.B), b = Geometry3D.GetClosestPointToSegment(p, s.B, s.C), c = Geometry3D.GetClosestPointToSegment(p, s.C, s.A);
        return p.DistanceSquaredTo(a) <= p.DistanceSquaredTo(b) ? p.DistanceSquaredTo(a) <= p.DistanceSquaredTo(c) ? a : c : p.DistanceSquaredTo(b) <= p.DistanceSquaredTo(c) ? b : c;
    }

    // What a bullet or a thrown knife finds
    private sealed partial class Limb : AnimatableBody3D, IDamageable
    {
        public Giant Who { get; init; }
        public float TakeHit(float damage, Vector3 point, Vector3 direction) { Who.Mark(new HitInfo { Damage = damage * 0.5f, At = point }); return 0f; }
        public float TakeBlow(float damage, Vector3 point, Vector3 direction) { Who.Mark(new HitInfo { Damage = damage, At = point }); return 0f; }
        public float TakeCut(float damage, Vector3 point, Vector3 direction, Vector3 along) { Who.Mark(new HitInfo { Damage = damage, At = point, Cuts = true, Along = along }); return 0f; }
    }
}
