using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Both arms where the steered fists are (ClassController.Limb), over whatever the body is doing. Add it after StrikeArms: they write to the same HandIK.
public partial class GloveArms : Node
{
    public ClassController Classes { get; init; }
    public HandIK Ik { get; init; }
    public Func<Vector3> Offset { get; init; } = () => Vector3.Zero;    // of the model from the body

    private const float Wrist = 0.08f;      // metres from the wrist to the middle of the fist
    // At rest the arms are drawn no further out than this share of their length, so that the elbows stay bent on a body that leans back from its
    // gloves. It is only for show: what stops a punch stays where it was. A guard put
    // somewhere is drawn where it is
    public float Tuck { get; init; }        // metres at most. 0 always draws the hands where the gloves are, as the player's must be
    private const float Bent = 0.68f;
    private float _up;
    private readonly float[] _tuck = new float[2];

    public override void _Ready()
    {
        ProcessPriority = 2;
        Ik.GetSkeleton()?.AddChild(new Fists { Closed = () => Mathf.SmoothStep(0f, 1f, _up) });
    }

    public override void _Process(double delta)
    {
        bool on = Classes.LimbsOut && Classes.Limb.Kind.Path is GlovePath && Classes.Limb.Able && Classes.Self is { HeldBy: null, Floored: <= 0f, IsAlive: true };
        _up = Mathf.MoveToward(_up, on ? 1f : 0f, (float)delta * 8f);
        if (_up <= 0f) return;
        Ik.Left = Hand(Classes.OffLimb, (float)delta);
        Ik.Right = Hand(Classes.Limb, (float)delta);
    }

    private HandIK.Hand Hand(Sword limb, float dt)
    {
        var body = limb.Fighter.Body;
        var pose = limb.WasPose.InterpolateWith(limb.Pose, (float)Engine.GetPhysicsInterpolationFraction());
        Basis frame = body.GlobalBasis.Orthonormalized();
        Vector3 side = new(limb.Left ? -1f : 1f, 1f, 1f), way = frame * (-pose.Basis.Z * side), thumb = frame * (pose.Basis.Y * side);
        float weight = Mathf.SmoothStep(0f, 1f, _up);
        Vector3 wrist = body.GlobalPosition + Offset() + frame * (pose.Origin * side) - way * Wrist, shoulder = limb.Left ? Ik.LeftRoot : Ik.RightRoot;
        ref float tuck = ref _tuck[limb.Left ? 0 : 1];
        float far = shoulder.DistanceTo(wrist);
        float wanted = limb.IsBusy || limb.Spot.Length() > 0.05f || Ik.Length <= 0f ? 0f : Mathf.Clamp(far - Ik.Length * Bent, 0f, Tuck);
        tuck = Mathf.Lerp(tuck, wanted, 1f - Mathf.Exp(-(limb.IsBusy ? 40f : 10f) * dt));
        if (far > 0.01f) wrist = wrist.MoveToward(shoulder, tuck);
        return new HandIK.Hand
        {
            Target = wrist, Weight = weight, Aim = way, Up = thumb, AimWeight = weight, Reach = 0.2f,
            Joint = Vector3.Down + frame.X * (limb.Left ? -0.5f : 0.5f),
        };
    }
}
