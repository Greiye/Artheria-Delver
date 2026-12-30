using System;
using Godot;

namespace ParkourMovement;

public enum LandingGrade { Clean, Sketchy, Bail }

// Jumps by hand, for a class that wants them: the player sets the power, the direction and the turn in the air, and nothing
// aims for them. How the body meets the ground decides the rest: clean, sketchy (a stumble) or a bail (limp).
public partial class ParkourMotor
{
    [ExportGroup("Manual power")]
    [Export] public bool ManualPower { get; set; }
    [Export] public bool AimedJumps { get; set; } = true;           // the jump button still aims at posts and beams by itself
    [Export] public bool StrictLandings { get; set; }               // off: turns level out by themselves and most landings are kept
    [Export] public float PowerJumpNear { get; set; } = 1.2f;       // m/s from a standstill with an empty meter, before agility
    [Export] public float PowerJumpFar { get; set; } = 2.8f;       // and with a full one
    [Export] public float PowerRunGain { get; set; } = 2f;          // m/s a full meter adds to a run
    [Export] public float PowerJumpLow { get; set; } = 0.75f;       // share of the ordinary jump's height, empty
    [Export] public float PowerJumpHigh { get; set; } = 1.1f;       // and full
    [Export] public float PowerSteer { get; set; } = 1.5f;          // m/s2 the stick can still change on the way
    [Export] public float TuckSpin { get; set; } = 2f;              // turns this much faster balled up
    [Export] public float OpenSpin { get; set; } = 0.35f;           // and slower stretched out, with the stick let go

    // 0 when the charge begins, 1 at full. What a meter shows
    public float PowerMeter => IsPlyoCharging ? PowerOf(PlyoChargeFactor) : 0f;
    public bool IsPowerJumping { get; private set; }

    public event Action<float> PowerJumped;
    public event Action<LandingGrade, float> LandingJudged;         // and how many degrees off upright

    private Vector3 _powerWay;
    private Vector2 _spin, _landedSpin;     // turning speed carried through the air, and the angle on touching down
    private float _ticPower = 0.5f;

    private float PowerOf(float charge)
    {
        float start = Mathf.Max(VaultPrimeLeadTime, PlyoChargeStartTime) / Mathf.Max(PlyoMaxChargeTime, 0.01f);
        return start >= 1f ? 1f : Mathf.Clamp((charge - start) / (1f - start), 0f, 1f);
    }

    private void PowerJump(float charge, Vector3 velocity, Vector3 wishDir, ref StepResult result)
    {
        float power = PowerOf(charge);
        Vector3 flat = Flat(velocity), wish = Flat(wishDir);
        Vector3 dir = wish.LengthSquared() > 0.01f ? wish.Normalized() : Flat(-Body.GlobalBasis.Z).Normalized();
        float standing = Mathf.Lerp(PowerJumpNear, PowerJumpFar, power) * Row.MoveSpeed;
        float running = Mathf.Max(flat.Dot(dir), 0f) + PowerRunGain * power;
        _powerWay = dir * (flat.Length() < 1.5f ? standing : Mathf.Max(standing, running));
        IsPowerJumping = true;
        result.Velocity = _powerWay;
        result.PlyoChargeScale = Mathf.Lerp(PowerJumpLow, PowerJumpHigh, power);
        result.PlyoForwardImpulse = Vector3.Zero;
        PowerJumped?.Invoke(power);
    }

    // The jump keeps the speed it left with, so the power chosen is the distance flown
    private void KeepPower(float dt, bool onFloor, Vector3 wishDir, ref StepResult result)
    {
        if (!IsPowerJumping) return;
        if (onFloor || InMove || IsDashing) { IsPowerJumping = false; return; }
        if (Body.IsOnWall()) _powerWay = Flat(result.Velocity);
        _powerWay += Flat(wishDir) * PowerSteer * dt;
        result.Velocity = new Vector3(_powerWay.X, result.Velocity.Y, _powerWay.Z);
    }

    // The stick starts a turn and the turn goes on: faster in a tuck, slower opened out, stopped only by pushing against it
    private void StepManualSpin(float dt)
    {
        if (Body.IsOnFloor() || InMove)
        {
            (_landedSpin, AirSpinRotation, _spin) = (Body.IsOnFloor() ? AirSpinRotation : Vector2.Zero, Vector2.Zero, Vector2.Zero);
            return;
        }
        bool pushing = AirSpinInput.LengthSquared() > 0.04f;
        bool tucked = TuckHeld || (InputMap.HasAction(SlideAction) && Input.IsActionPressed(SlideAction));
        if (pushing) _spin = _spin.MoveToward(AirSpinInput * AirSpinRate, AirSpinRate * 4f * dt);
        AirSpinRotation += _spin * ((tucked ? TuckSpin : pushing ? 1f : OpenSpin) * dt);
        if (StrictLandings || pushing || tucked) return;
        // Forgiving: let go, the body finds its feet
        _spin = _spin.MoveToward(Vector2.Zero, AirSpinRate * 2f * dt);
        Vector2 level = new(Mathf.Round(AirSpinRotation.X / Mathf.Pi) * Mathf.Pi, Mathf.Round(AirSpinRotation.Y / Mathf.Tau) * Mathf.Tau);
        AirSpinRotation = AirSpinRotation.MoveToward(level, 4f * dt);
    }

    // Degrees off a landing on both feet. Facing backward is as good as forward; upside down is not
    private static float OffUpright(Vector2 turned)
    {
        float over = Mathf.Abs(Mathf.Wrap(turned.Y, -Mathf.Pi, Mathf.Pi));
        float round = Mathf.Abs(turned.X - Mathf.Round(turned.X / Mathf.Pi) * Mathf.Pi);
        return Mathf.RadToDeg(Mathf.Max(over, round));
    }

    private LandingGrade GradeLanding(float off, float fall, bool rolls)
    {
        float ease = Mathf.Clamp(1f + 0.05f * (Row.Rating - AgilityTable.Normal), 0.65f, 1.6f);
        var (clean, bail) = StrictLandings ? (25f, 75f) : (60f, 150f);
        if (off > Mathf.Min(bail * ease, 175f)) return LandingGrade.Bail;
        if (StrictLandings && !rolls && fall > RollMinFallSpeed * 1.6f * ease) return LandingGrade.Bail;
        if (off > clean * ease || (StrictLandings && !rolls && fall > RollMinFallSpeed * ease)) return LandingGrade.Sketchy;
        return LandingGrade.Clean;
    }

    // True when it was a bail, and the body is out of control
    private bool JudgeLanding(bool onFloor, Vector3 wishDir, ref StepResult result)
    {
        if (!ManualPower || !onFloor || _wasOnFloor || InMove || !Body.IsOnFloor() || _lastFallSpeed < 1.5f) return false;
        float off = OffUpright(_landedSpin);
        var grade = GradeLanding(off, _lastFallSpeed, IsRollBuffered);
        LandingJudged?.Invoke(grade, off);
        if (grade == LandingGrade.Bail)
        {
            Vector3 v = Flat(result.Velocity), heading = v.Length() > 0.5f ? v.Normalized() : Flat(-Body.GlobalBasis.Z).Normalized();
            float over = Mathf.Sign(_landedSpin.Y == 0f ? 1f : _landedSpin.Y);
            _wasOnFloor = true;
            IsPowerJumping = false;
            TouchDown(_lastFallSpeed);
            ResetAirCounters();
            Topple(v, Vector3.Up.Cross(heading) * 3f * over, ref result);
            return true;
        }
        if (grade == LandingGrade.Sketchy) _stumbleOnLanding = true;
        // Landed clean with the stick at rest: the feet stay where they came down
        else if (IsPowerJumping && Flat(wishDir).LengthSquared() < 0.01f && _lastFallSpeed < RollMinFallSpeed)
        {
            _stickTimer = ScaleDuration(PrecisionStick);
            _lean = 0f;
            PrecisionLanded?.Invoke();
        }
        return false;
    }
}
