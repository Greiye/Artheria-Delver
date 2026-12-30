using Godot;

namespace ParkourMovement;

// Climbing any plain wall, hand over hand, without stopping. It comes with something worn, like the rope, and uses the limb climbing:
// the bare wall counts as a good hold, two limbs go at a time, and the hands don't tire.
public partial class ParkourMotor
{
    [ExportGroup("Climbing gloves")]
    [Export] public bool GripsAnyWall { get; set; }
    [Export] public float GloveMoveTime { get; set; } = 0.15f;      // seconds a limb takes, before agility

    private bool _overTop;      // climbed up to an edge and still pushing: over it without a stop
    private static readonly (float Ahead, float Aside)[] GloveTries = { (0.4f, 0f), (0.28f, 0f), (0.15f, 0f), (0.25f, 0.25f), (0.25f, -0.25f) };     // longer strides
    private float LimbTime => GripsAnyWall ? GloveMoveTime : LimbMoveTime;

    // In the air, pushing into a wall is enough. Something to climb onto within reach comes first
    private bool GloveCatches(Vector3 wishDir)
        => GripsAnyWall && !Body.IsOnFloor() && !IsWallJumping && Body.Velocity.Y < 3f && Flat(wishDir).LengthSquared() > 0.25f && !TryFindLedge(Row, out _);

    // The wall itself, near a point. Round an inside corner that is the other wall, round an outside one the side of it
    private bool BareWall(Vector3 near, ClimbLimb limb, Vector3 joint, out Vector3 point, out Vector3 normal)
    {
        float reach = (limb.IsHand ? ArmReach : LegReach) + 0.08f;
        Vector3 out0 = near + ClimbNormal * 0.35f, aside = ClimbRight * Mathf.Sign((near - joint).Dot(ClimbRight));
        bool found = Cast(joint, out0, out point, out normal) || Cast(out0, near - ClimbNormal * 0.5f, out point, out normal)
            || Cast(near - ClimbNormal * 0.3f, near - ClimbNormal * 0.3f - aside * 0.7f, out point, out normal);
        return found && Mathf.Abs(normal.Y) < 0.5f && point.DistanceTo(joint) <= reach && !Taken(point, limb);
    }

    // Going on round a corner takes the view along, or pushing the same way would soon mean climbing down
    private void TurnToWall(Vector3 normal)
    {
        if (GripsAnyWall) ViewTurn = Flat(ClimbNormal).SignedAngleTo(Flat(normal), Vector3.Up);
        ClimbNormal = normal;
    }

    // The other half of a stride: the foot goes with the opposite hand
    private void StepWithIt(ClimbLimb limb, Vector3 dir, Vector3 feet)
    {
        if (!GripsAnyWall) return;
        foreach (var other in _limbs)
            if (other.IsHand != limb.IsHand && other.Side != limb.Side && other.Moved >= 1f) { StepLimb(other, dir, feet); return; }
    }

    // Straight onto a wall, as from a pull
    private void StartClimbAt(Vector3 feet, Vector3 normal)
    {
        ClimbNormal = normal;
        Body.GlobalPosition = feet;
        _climbCooldown = 0f;
        StepResult none = default;
        FindHolds();
        if (!HoldOn(feet, normal, ref none)) { IsRopeFlying = true; _ropeWay = Vector3.Zero; }
    }
}
