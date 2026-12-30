using Godot;
using ParkourClasses;
using ParkourMovement;

// The Grapple Line as it is seen: thrown out from the right hand, taut while it holds, whipped back when it lets go, and a ring
// where a pull would land.
public partial class RopeLine : Node3D
{
    [Export] public DemoPlayer Player { get; set; }

    private const float ThrowTime = 0.08f, BackTime = 0.16f;
    private static readonly Color Line = new(0.45f, 0.85f, 1f, 0.95f), Mark = new(1f, 0.85f, 0.35f, 0.9f);

    private MeshInstance3D _line, _ring;
    private Vector3 _end;
    private float _back = 1f;
    private int _hand = -1;

    public override void _Ready()
    {
        TopLevel = true;
        ProcessPriority = 50;       // after the body is posed
        AddChild(_line = CombatFx.Shape(new CylinderMesh { TopRadius = 0.014f, BottomRadius = 0.014f, Height = 1f, RadialSegments = 5, Rings = 1 }, CombatFx.Glow(Line)));
        var mark = CombatFx.Glow(Mark);
        mark.NoDepthTest = true;        // the top of something is mostly seen from below
        AddChild(_ring = CombatFx.Shape(new TorusMesh { InnerRadius = 0.2f, OuterRadius = 0.26f, Rings = 24, RingSegments = 6 }, mark));
        _line.Visible = _ring.Visible = false;
    }

    private Vector3 Hand()
    {
        var skeleton = Player.Animator.Sounds?.Skeleton;
        if (skeleton == null) return Player.GlobalPosition + Vector3.Up * 1.6f;
        if (_hand < 0)
            for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith("RightHand")) _hand = i;
        return _hand < 0 ? Player.GlobalPosition + Vector3.Up * 1.6f : skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(_hand).Origin;
    }

    public override void _Process(double delta)
    {
        var motor = Player.Motor;
        _ring.Visible = motor.PullTarget is { } && !motor.IsRoping;
        if (motor.PullTarget is { } at)
        {
            // Turned to the viewer, and as big in the view wherever it is
            Vector3 there = at + Vector3.Up * 0.25f, seen = Player.Camera.Camera.GlobalPosition - there;
            if (seen.LengthSquared() > 0.01f) _ring.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, seen.Normalized())).Scaled(Vector3.One * Mathf.Clamp(seen.Length() / 10f, 0.7f, 2f)), there);
        }
        if (motor.IsRoping) (_end, _back) = (motor.RopeAnchor, 0f);
        else _back += (float)delta / BackTime;
        _line.Visible = _back < 1f;
        if (!_line.Visible) return;
        Vector3 hand = Hand(), way = _end - hand;
        float share = motor.IsRoping ? Mathf.Clamp(motor.RopeAge / ThrowTime, 0.1f, 1f) : 1f - _back;
        if ((way *= share).LengthSquared() < 0.001f) return;
        _line.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, way.Normalized())) * Basis.FromScale(new Vector3(1f, way.Length(), 1f)), hand + way * 0.5f);
    }
}
