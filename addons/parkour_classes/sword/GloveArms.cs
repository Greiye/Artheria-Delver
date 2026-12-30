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
    private float _up;

    public override void _Ready() => ProcessPriority = 2;

    public override void _Process(double delta)
    {
        bool on = Classes.LimbsOut && Classes.Limb.Kind.Path is GlovePath && Classes.Limb.Able && Classes.Self is { HeldBy: null, Floored: <= 0f, IsAlive: true };
        _up = Mathf.MoveToward(_up, on ? 1f : 0f, (float)delta * 8f);
        if (_up <= 0f) return;
        Ik.Left = Hand(Classes.OffLimb);
        Ik.Right = Hand(Classes.Limb);
    }

    private HandIK.Hand Hand(Sword limb)
    {
        var body = limb.Fighter.Body;
        var pose = limb.WasPose.InterpolateWith(limb.Pose, (float)Engine.GetPhysicsInterpolationFraction());
        Basis frame = body.GlobalBasis.Orthonormalized();
        Vector3 side = new(limb.Left ? -1f : 1f, 1f, 1f), way = frame * (-pose.Basis.Z * side), thumb = frame * (pose.Basis.Y * side);
        float weight = Mathf.SmoothStep(0f, 1f, _up);
        return new HandIK.Hand
        {
            Target = body.GlobalPosition + Offset() + frame * (pose.Origin * side) - way * Wrist, Weight = weight, Aim = way, Up = thumb, AimWeight = weight, Reach = 0.2f,
            Joint = Vector3.Down + frame.X * (limb.Left ? -0.5f : 0.5f),
        };
    }
}
