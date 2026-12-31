using Godot;

namespace ParkourMovement;

// Dodges a fighting character can always do, whatever their agility. The host decides when, and what they cost.
public partial class ParkourMotor
{
    private float _dashPace;    // speed of the dash under way
    private bool _easedStep;    // and that it is a dodge which slows to a stop

    public Vector3 DashDirection => _dashDir;       // of the last dash or dodge step, world space

    // On their own two feet, or simply in the air: no move here has hold of the body. Crouching upright counts as free.
    public bool FreeToAct => !(IsMantling || IsOnLedge || IsVaulting || IsSteppingUp || IsHolding || IsLimbClimbing || IsRolling || IsDashing || IsLunging
        || IsFlipping || IsHandstanding || IsSliding || IsWallRunning || IsWallClimbing || IsWallJumping || IsCatLeaping || IsTicTac || IsCornerSwinging
        || IsSqueezing || IsPrecisionJumping || IsPrecisionLanding || IsBalancing || IsCrawling || IsRising || IsStumbling || IsFallen || IsRagdolling);

    // Gets up from a crouch if there is headroom. True when standing; from lying down that takes a moment.
    public bool TryStand()
    {
        if (!IsCrouching) return !IsRising;
        if (!Fits(Body.GlobalPosition)) return false;
        if (IsProne) { Rise(); return false; }
        EndCrouch();
        return true;
    }

    // Crouches from standing, for a host with its own button for it. True when crouching.
    public bool TryCrouch()
    {
        if (IsCrouching) return true;
        if (!Body.IsOnFloor() || !FreeToAct) return false;
        var step = new StepResult { Velocity = Body.Velocity };
        StartCrouch(false, ref step);
        return true;
    }

    // A host's say on where a step, roll or charge may not go, by its way and distance. Null: anywhere
    public System.Func<Vector3, float, bool> Refuses { get; set; }

    private bool CanDodge(Vector3 dir, float distance) => Body.IsOnFloor() && FreeToAct && Flat(dir).LengthSquared() > 0.01f && Refuses?.Invoke(Flat(dir).Normalized(), distance) != true && TryStand();

    // A roll covering this distance in this time, whatever the agility. Refused when a wall is in the way.
    public bool TryDodgeRoll(Vector3 dir, float distance, float seconds = 0.75f)
    {
        if (!CanDodge(dir, distance)) return false;
        dir = Flat(dir).Normalized();
        StartRoll(dir, FaceView ? Flat(-Body.GlobalBasis.Z).Normalized() : dir, distance / seconds, Row, seconds);
        return IsRolling;
    }

    // The same, cutting short a dodge step under way
    public bool TryRollOutOfStep(Vector3 dir, float distance, float seconds)
    {
        if (IsDashing && _easedStep) _dashTimer = 0f;
        return TryDodgeRoll(dir, distance, seconds);
    }

    public float StepDuration => _dashLength;       // of that dodge step

    // A quick step on the feet, or a charge. Eased, it is quickest at first and has all but stopped by the end
    public bool CanStep(Vector3 dir, float distance) => CanDodge(dir, distance);
    public bool TryDodgeStep(Vector3 dir, float distance, float duration, bool eased = false)
    {
        if (!CanDodge(dir, distance)) return false;
        _dashDir = Flat(dir).Normalized();
        _dashTimer = _dashLength = duration;
        _dashKeep = Flat(Body.Velocity).Length();
        _dashPace = _dashEnd = distance / duration;
        _easedStep = eased;
        _magicDash = false;
        Dashed?.Invoke();
        return true;
    }
}
