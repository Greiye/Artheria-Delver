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
    // At rest an arm is drawn no longer than Bent of its length: the shoulder comes forward to a glove that the body
    // leans back from, so that the elbow stays bent and the hand is still where the glove is
    public bool Hunch { get; init; }
    private const float Bent = 0.68f;

    // TRIAL. The arms follow the motion-captured punch that the body plays, and are only brought to the glove as it goes out: all the way
    // by the time it lands. The other arm stays with the capture meanwhile. Off, both hands are held on the gloves all the time
    public static bool Captured { get; set; }
    private const float WindingUp = 0.1f, ComingBack = 0.35f, OtherArm = 0.15f;
    private readonly float[] _held = { 1f, 1f };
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
        ref float held = ref _held[limb.Left ? 0 : 1];
        float hold = !Captured ? 1f : limb.State switch
        {
            SwordState.WindUp => WindingUp, SwordState.Recover when limb.Kind.Path is GlovePath => ComingBack, SwordState.Ready => limb.Pair.State is SwordState.WindUp or SwordState.Swing ? OtherArm : 1f, _ => 1f,
        };
        held = Mathf.Lerp(held, hold, 1f - Mathf.Exp(-(hold > held ? 30f : 14f) * dt));
        weight *= held;
        ref float tuck = ref _tuck[limb.Left ? 0 : 1];
        tuck = Mathf.Lerp(tuck, limb.IsBusy || !Hunch ? 0f : 1f, 1f - Mathf.Exp(-(limb.IsBusy ? 40f : 10f) * dt));
        return new HandIK.Hand
        {
            Target = body.GlobalPosition + Offset() + frame * (pose.Origin * side) - way * Wrist, Weight = weight, Aim = way, Up = thumb, AimWeight = weight, Reach = 0.2f, Bent = Mathf.Lerp(0.98f, Bent, tuck),
            Joint = Vector3.Down + frame.X * (limb.Left ? -0.5f : 0.5f),
        };
    }
}
