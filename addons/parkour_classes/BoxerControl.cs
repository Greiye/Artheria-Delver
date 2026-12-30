using System;
using Godot;

namespace ParkourClasses;

// Boxer control revision (Michael, 2026-12-26): grounded discrete steps
// with grip, RB head control deciding head vs lower torso, exactly four
// attack zones (height x anatomical side), left-stick flick sidestep,
// R3-only target toggle, clinch that always resolves. Pure rules and
// small state classes so tests pin the numbers. Numbers are first
// guesses, tunable here.

// The only four places a boxer's punch can land.
public enum BoxZone { HeadLeft, HeadRight, LowerTorsoLeft, LowerTorsoRight }

public enum HeadHeight { High, Low }

public static class BoxerZones
{
    public static bool IsBody(BoxZone z) => z >= BoxZone.LowerTorsoLeft;
    public static bool IsLeft(BoxZone z) => z is BoxZone.HeadLeft or BoxZone.LowerTorsoLeft;

    // Height comes from head control, side from the punching hand.
    public static BoxZone ZoneFor(bool headLow, bool leftHand)
        => headLow ? (leftHand ? BoxZone.LowerTorsoLeft : BoxZone.LowerTorsoRight)
                   : (leftHand ? BoxZone.HeadLeft : BoxZone.HeadRight);

    // Wounds only ever see head or torso from a boxer: no arm/leg injury.
    public static BodyZone WoundZone(BoxZone z) => IsBody(z) ? BodyZone.Torso : BodyZone.Head;

    public static string Name(BoxZone z) => z switch
    {
        BoxZone.HeadLeft => "head L", BoxZone.HeadRight => "head R",
        BoxZone.LowerTorsoLeft => "body L", _ => "body R",
    };

    // Which anatomical side of the enemy a punch lands on, from front,
    // side or rear. The contact point sits toward the attacker, offset
    // toward the punching hand; its sign along the enemy's own right
    // axis is the side that flashes. Facing each other, a left hand
    // lands on their right; from behind, left lands on left.
    public static bool AnatomicalLeft(Vector3 enemyFacing, Vector3 toAttacker, bool leftHand)
    {
        Vector3 facing = Flat(enemyFacing), to = Flat(toAttacker);
        if (facing == Vector3.Zero || to == Vector3.Zero) return leftHand;
        float side = SideSign(enemyFacing, toAttacker, leftHand);
        return side < 0f || (side == 0f && leftHand);
    }

    // Signed contact offset along the enemy's right axis. Near zero the
    // side is ambiguous and stance lead weighting decides instead.
    public static float SideSign(Vector3 enemyFacing, Vector3 toAttacker, bool leftHand)
    {
        Vector3 facing = Flat(enemyFacing), to = Flat(toAttacker);
        if (facing == Vector3.Zero || to == Vector3.Zero) return leftHand ? -1f : 1f;
        Vector3 enemyRight = facing.Cross(Vector3.Up).Normalized();
        Vector3 attackerRight = (-to).Cross(Vector3.Up).Normalized();
        Vector3 contact = to.Normalized() * 0.30f + attackerRight * (leftHand ? -0.22f : 0.22f);
        return contact.Dot(enemyRight);
    }
    public const float AmbiguousSide = 0.08f;

    public static BoxZone LandedZone(bool headLow, Vector3 enemyFacing, Vector3 toAttacker, bool leftHand)
        => ZoneFor(headLow, AnatomicalLeft(enemyFacing, toAttacker, leftHand));

    private static Vector3 Flat(Vector3 v) => (v with { Y = 0f }).LengthSquared() > 0.0001f ? (v with { Y = 0f }).Normalized() : Vector3.Zero;
}

// RB head control. Hold RB and point the right stick on the clock:
// 10-to-2 arc (through 12) = head low, punches become body shots;
// 4-to-8 arc (through 6) = head high, punches go to the head;
// 9 / 3 = slip left / right. The setting persists on release so the
// stick is free to punch. While RB is held the stick never punches.
public sealed class HeadControl
{
    public HeadHeight Height { get; private set; } = HeadHeight.High;
    public int Slip { get; private set; }              // -1 left, 0 centre, +1 right
    public bool HeadLow => Height == HeadHeight.Low;

    // Returns true when the stick actually set something.
    public bool Apply(Vector2 stick)
    {
        if (stick.Length() < 0.45f) return false;
        float angle = Mathf.RadToDeg(Mathf.Atan2(stick.X, -stick.Y));   // clockwise from 12
        if (Mathf.Abs(angle) <= 60f) (Height, Slip) = (HeadHeight.Low, 0);
        else if (Mathf.Abs(angle) >= 120f) (Height, Slip) = (HeadHeight.High, 0);
        else Slip = angle > 0f ? 1 : -1;
        return true;
    }

    public void Reset() => (Height, Slip) = (HeadHeight.High, 0);

    // The upper body that goes with it: low ducks and leans in, high is
    // upright, a slip takes the head off line sideways. Feet stay put.
    public BodyLean Lean => new(0.55f * Slip, HeadLow ? 0.42f : -0.06f,
        0.45f * Slip, (HeadLow ? 0.34f : 0f) + 0.14f * Mathf.Abs(Slip));
}

// Discrete boxing steps: plant -> push-off -> swing -> plant. The
// planted foot stays world-locked for the whole step (no skating) and
// direction steers only slowly mid-step, which is where the grip feel
// comes from. Root velocity is CONTINUOUS (Michael playtest fix
// 2026-12-26: the old dwell+smootherstep pulse hit zero velocity every
// step and read as stutter): speed breathes between 62% and 138% of
// the step average and never stops while the stick is held.
// Small tilt = short slow shuffle, full tilt = longer faster step.
public sealed class StepCycle
{
    public const float MinLength = 0.35f, MaxLength = 0.55f;    // metres per step
    public const float MinTime = 0.22f, MaxTime = 0.32f;        // seconds, full tilt to small tilt
    public const float Pulse = 0.38f;                           // speed = average * (1 - Pulse*cos(2pi*phase))
    public const float TurnRate = 2.6f;                         // rad/s the step direction may steer mid-step
    public const float Deadzone = 0.18f;

    public bool Stepping { get; private set; }
    public float Phase { get; private set; }                    // 0..1 through the current step
    public Vector2 Direction { get; private set; }              // local: x strafe right, y forward
    public float Length { get; private set; }
    public float Duration { get; private set; }
    public bool LeftFootPlanted { get; private set; } = true;
    public Vector2 PlantedFoot { get; private set; }            // local offset, fixed while stepping
    public int StepsTaken { get; private set; }
    public bool JustPlanted { get; private set; }               // a foot landed this tick

    private float _time;

    // 8-way snap: stance facing is preserved, steps go round the clock.
    public static Vector2 Snap8(Vector2 wish)
    {
        if (wish.LengthSquared() < 0.0001f) return Vector2.Zero;
        float angle = Mathf.Atan2(wish.X, wish.Y);              // 0 = forward
        float snapped = Mathf.Round(angle / (Mathf.Pi / 4f)) * (Mathf.Pi / 4f);
        return new Vector2(Mathf.Sin(snapped), Mathf.Cos(snapped));
    }

    public static float LengthFor(float tilt) => Mathf.Lerp(MinLength, MaxLength, Mathf.Clamp(tilt, 0f, 1f));
    public static float TimeFor(float tilt) => Mathf.Lerp(MaxTime, MinTime, Mathf.Clamp(tilt, 0f, 1f));

    // Root displacement share by phase. Integral over the step is
    // exactly the length; speed never reaches zero (min 1-Pulse).
    public static float Travel(float phase)
        => phase - Pulse / Mathf.Tau * Mathf.Sin(Mathf.Tau * phase);

    public static float SpeedShare(float phase)                  // d(Travel)/d(phase)
        => 1f - Pulse * Mathf.Cos(Mathf.Tau * phase);

    // Advance one tick. wish is local stick (x right, y forward), tilt
    // its magnitude. Returns local root velocity in m/s. Attacking
    // plants the feet: no new step starts, a step in flight finishes.
    // speedScale caps the whole step (guard creep, clinch drag).
    public Vector2 Tick(float dt, Vector2 wish, bool attacking = false, float speedScale = 1f)
    {
        JustPlanted = false;
        if (!Stepping)
        {
            if (attacking || wish.Length() < Deadzone) return Vector2.Zero;
            float tilt = Mathf.Clamp(wish.Length(), 0f, 1f);
            Direction = Snap8(wish);
            Length = LengthFor(tilt);
            Duration = TimeFor(tilt);
            LeftFootPlanted = !LeftFootPlanted;
            PlantedFoot = new Vector2(LeftFootPlanted ? -0.14f : 0.14f, 0f);
            (_time, Phase, Stepping) = (0f, 0f, true);
        }
        else if (wish.Length() >= Deadzone)
        {
            // Grip, not rails: the step steers toward the stick at a
            // limited rate instead of locking direction for 0.3 s.
            float now = Mathf.Atan2(Direction.X, Direction.Y);
            float want = Mathf.Atan2(wish.X, wish.Y);
            float steered = now + Mathf.Clamp(Mathf.AngleDifference(now, want), -TurnRate * dt, TurnRate * dt);
            Direction = new Vector2(Mathf.Sin(steered), Mathf.Cos(steered));
        }
        // Carry leftover tick time across the plant into the next step:
        // capping at the boundary would dip velocity once per step.
        Vector2 displacement = Vector2.Zero;
        float left = dt;
        while (left > 0f && Stepping)
        {
            float slice = Mathf.Min(left, Duration - _time);
            float before = Travel(Phase);
            _time += slice;
            Phase = Mathf.Min(1f, _time / Duration);
            displacement += Direction * ((Travel(Phase) - before) * Length * speedScale);
            left -= slice;
            if (Phase >= 1f)
            {
                Stepping = false; JustPlanted = true; StepsTaken++;
                if (left > 0f && !attacking && wish.Length() >= Deadzone)
                {
                    float tilt = Mathf.Clamp(wish.Length(), 0f, 1f);
                    Direction = Snap8(wish);
                    Length = LengthFor(tilt);
                    Duration = TimeFor(tilt);
                    LeftFootPlanted = !LeftFootPlanted;
                    PlantedFoot = new Vector2(LeftFootPlanted ? -0.14f : 0.14f, 0f);
                    (_time, Phase, Stepping) = (0f, 0f, true);
                }
            }
        }
        return dt > 0f ? displacement / dt : Vector2.Zero;
    }

    public void Plant() => (Stepping, Phase) = (false, 0f);
}

// Input ownership for the boxer (Michael, 2026-12-26 playtest):
// RB is head movement only and never moves the body; the right stick
// is punch/head/guard input in combat and never the camera; sidesteps
// exist only while locked on; guarding creeps, never roots or bursts;
// LT is the one block, no face button blocks.
public static class BoxerInput
{
    public const float GuardMoveScale = 0.18f;    // guard creep, share of step speed
    public const float ClinchMoveScale = 0.45f;
    public static bool SidestepAllowed(bool lockedOn, bool guarding, bool attacking)
        => lockedOn && !guarding && !attacking;
    public static bool RightStickIsCamera(bool boxerInCombat) => !boxerInCombat;
    public static bool RbMovesBody => false;
    public static bool FaceButtonBlocks => false;
    public static float MoveScale(bool guarding, bool clinched)
        => guarding ? GuardMoveScale : clinched ? ClinchMoveScale : 1f;
}

// Left-stick lateral flick = sidestep (off RB), locked on only.
// Centre-ish to hard sideways, mostly horizontal; must return near
// centre to re-arm, so holding a strafe steps normally.
public sealed class FlickSidestep
{
    public const float ArmBelow = 0.35f, FireAt = 0.85f;
    private bool _armed = true;

    // Returns -1 / +1 for a sidestep this tick, else 0.
    public int Tick(Vector2 stick)
    {
        if (Mathf.Abs(stick.X) < ArmBelow) { _armed = true; return 0; }
        if (!_armed || Mathf.Abs(stick.X) < FireAt || Mathf.Abs(stick.X) < Mathf.Abs(stick.Y) * 1.5f) return 0;
        _armed = false;
        return stick.X > 0f ? 1 : -1;
    }
}

// Clinch always resolves: bodies keep a minimum separation, a clinch
// held too long breaks itself, push-away makes real space at once.
public static class ClinchRules
{
    public const float MinSeparation = 0.80f;     // metres centre to centre
    public const float ClinchRange = 1.05f;
    public const float MaxClinchSeconds = 0.9f;
    public const float PushAwaySpeed = 3.4f;
    public const float BreakSpeed = 2.2f;

    // Velocity to add to each body to restore separation (0 if clear).
    public static float SeparationSpeed(float distance)
        => distance >= MinSeparation ? 0f : (MinSeparation - distance) * 6f;

    public static bool ShouldBreak(float clinchSeconds, float distance)
        => distance <= ClinchRange && clinchSeconds >= MaxClinchSeconds;
}

// R3 is the only target control for the boxer: click deselects (stay in
// stance), click again acquires. Stick flicks never retarget and a dead
// or lost target is never replaced automatically.
public static class BoxerLock
{
    public enum Press { Deselect, Acquire, DrawAndAcquire, StandDown }

    public static Press OnR3(bool inCombat, bool hasTarget) => (inCombat, hasTarget) switch
    {
        (true, true) => Press.Deselect,
        (true, false) => Press.Acquire,
        _ => Press.DrawAndAcquire,
    };

    // Keep the current target only while it is valid, alive and in
    // range; otherwise clear it. Never substitute another enemy.
    public static bool Keep(bool valid, bool alive, float distance, float range)
        => valid && alive && distance < range * 1.3f;
}

// Punch grammar (Michael, 2026-12-26): quick flicks are jab/cross,
// rolled paths are hooks/uppercuts. Jab flicks to 11 o'clock orthodox
// / 1 southpaw, cross opposite. Left hook rolls 9-10-11-12, right hook
// mirrored; left uppercut rolls 9-8-7-6-7-8-9, right mirrored. Hooks
// and uppercuts are keyed by hand in both stances. A roll never fires
// a flick punch mid-path: flicks only count as the first rim crossing
// near 11/1, rolls start at 9/3.
public sealed class PunchGesture
{
    public const float Centre = 0.35f;          // stick magnitude: at rest
    public const float Rim = 0.72f;             // flick must reach here
    public const float RollMag = 0.55f;         // roll checkpoints need this
    public const float FlickSeconds = 0.22f;    // centre to rim, quick
    public const float RollSeconds = 0.75f;     // whole roll path budget
    public const float FlickAngle = 30f;        // 11 / 1 o'clock, degrees from 12
    public const float FlickTolerance = 24f;
    public const float CheckpointTolerance = 20f;

    private static readonly float[][] Patterns =
    [
        [-90f, -60f, -30f, 0f],                    // left hook
        [90f, 60f, 30f, 0f],                       // right hook
        [-90f, -120f, -150f, -180f, -150f, -120f, -90f],   // left uppercut
        [90f, 120f, 150f, 180f, 150f, 120f, 90f],           // right uppercut
    ];
    private static readonly (PunchKind Kind, bool Left)[] PatternPunch =
        [(PunchKind.Hook, true), (PunchKind.Hook, false), (PunchKind.Uppercut, true), (PunchKind.Uppercut, false)];

    private bool _tracking, _spent;
    private float _time, _lastAngle, _unwrapped;
    private readonly System.Collections.Generic.List<(int Pattern, int Checkpoint)> _candidates = [];

    // The tell: while a hook/uppercut roll is being drawn, how far the
    // punching arm has coiled (0..1) and which punch it is building.
    // Progress 0 = no roll in progress.
    public (PunchKind Kind, bool Left, float Progress) Coil { get; private set; }
    public float Took { get; private set; }     // seconds the latest punch took to draw

    // RB/LT held: the stick belongs to head/guard. Suppressing (rather
    // than feeding centre) means releasing the modifier with the stick
    // already at the rim cannot fire an instant punch: the stick must
    // return near centre first, like every other gesture.
    public void Suppress() { _tracking = false; _spent = true; _candidates.Clear(); Coil = default; }

    public static float ClockAngle(Vector2 stick) => Mathf.RadToDeg(Mathf.Atan2(stick.X, -stick.Y));

    // Feed every physics tick. Returns the punch the tick it completes.
    public (PunchKind Kind, bool Left) Tick(float dt, Vector2 stick, bool southpaw)
    {
        float mag = stick.Length();
        if (mag < Centre) { _tracking = _spent = false; _candidates.Clear(); Coil = default; return (PunchKind.None, true); }
        float angle = ClockAngle(stick);
        if (!_tracking)
        {
            if (_spent || mag < RollMag) return (PunchKind.None, true);
            (_tracking, _time, _lastAngle, _unwrapped) = (true, 0f, angle, angle);
            _candidates.Clear();
            // Hook and uppercut share the 9/3 start: track both until
            // the path diverges.
            for (int i = 0; i < Patterns.Length; i++)
                if (Mathf.Abs(Mathf.AngleDifference(Mathf.DegToRad(angle), Mathf.DegToRad(Patterns[i][0]))) < Mathf.DegToRad(CheckpointTolerance))
                    _candidates.Add((i, 1));
        }
        _time += dt;
        float delta = Mathf.RadToDeg(Mathf.AngleDifference(Mathf.DegToRad(_lastAngle), Mathf.DegToRad(angle)));
        _unwrapped += delta;
        _lastAngle = angle;
        if (_time > RollSeconds) { _tracking = false; _spent = true; Coil = default; return (PunchKind.None, true); }

        // Roll in progress: advance candidates, drop diverged paths,
        // fire only at a pattern's end.
        if (_candidates.Count > 0)
        {
            for (int i = _candidates.Count - 1; i >= 0; i--)
            {
                var (pattern, checkpoint) = _candidates[i];
                float[] path = Patterns[pattern];
                if (mag >= RollMag && checkpoint < path.Length
                    && Mathf.Abs(_unwrapped - path[checkpoint]) <= CheckpointTolerance)
                {
                    checkpoint++;
                    if (checkpoint >= path.Length)
                    {
                        Took = _time;
                        var punch = PatternPunch[pattern];
                        (_tracking, _spent) = (false, true);
                        _candidates.Clear();
                        Coil = default;
                        return punch;
                    }
                    _candidates[i] = (pattern, checkpoint);
                }
                else if (Mathf.Abs(_unwrapped - path[checkpoint - 1]) > 50f) _candidates.RemoveAt(i);
            }
            if (_candidates.Count > 0)
            {
                // Coil tell: furthest surviving path sets the build-up.
                // Hook and uppercut share the 9/3 start, so until the
                // path diverges the arm coils the same either way.
                var (best, at) = _candidates[0];
                foreach (var c in _candidates)
                    if ((float)c.Checkpoint / Patterns[c.Pattern].Length > (float)at / Patterns[best].Length) (best, at) = c;
                var (kind, leftHand) = PatternPunch[best];
                Coil = (kind, leftHand, Mathf.Clamp((float)at / Patterns[best].Length, 0.15f, 1f));
                return (PunchKind.None, true);
            }
            _tracking = false; _spent = true; Coil = default;
            return (PunchKind.None, true);
        }

        // Quick flick to 11 / 1: jab or cross by stance.
        if (mag >= Rim && _time <= FlickSeconds && Mathf.Abs(Mathf.Abs(angle) - FlickAngle) <= FlickTolerance)
        {
            Took = _time;
            bool leftHand = angle < 0f;
            bool jab = leftHand != southpaw;    // lead hand jabs
            (_tracking, _spent) = (false, true);
            return (jab ? PunchKind.Jab : PunchKind.Cross, leftHand);
        }
        if (_time > FlickSeconds && mag >= Rim) { _tracking = false; _spent = true; }
        return (PunchKind.None, true);
    }
}

// LT guard heights: hold LT + right-stick clock. 10-to-2 high, neutral
// or side medium, 4-to-8 low. Low is a timed dodge against leg
// attacks, not a passive block: brief active window on selecting it,
// then vulnerable until re-selected. LT wins over RB head control.
public enum GuardHeight { High, Medium, Low }

public sealed class GuardControl
{
    public const float LowWindowSeconds = 0.25f;
    public GuardHeight Height { get; private set; } = GuardHeight.Medium;
    public float LowWindowLeft { get; private set; }
    public bool LowDodging => Height == GuardHeight.Low && LowWindowLeft > 0f;

    public static GuardHeight HeightFor(Vector2 stick)
    {
        if (stick.Length() < 0.45f) return GuardHeight.Medium;
        float angle = Mathf.Abs(PunchGesture.ClockAngle(stick));
        return angle <= 60f ? GuardHeight.High : angle >= 120f ? GuardHeight.Low : GuardHeight.Medium;
    }

    // held = LT down. Returns height while held, null when released.
    public GuardHeight? Tick(float dt, bool held, Vector2 stick)
    {
        if (!held) { LowWindowLeft = 0f; Height = GuardHeight.Medium; return null; }
        var next = HeightFor(stick);
        if (next == GuardHeight.Low && Height != GuardHeight.Low) LowWindowLeft = LowWindowSeconds;
        Height = next;
        LowWindowLeft = Mathf.Max(0f, LowWindowLeft - dt);
        return Height;
    }

    // Held high/medium blocks cover their height; low only dodges legs
    // inside its window.
    public bool Covers(StrikeHeight incoming) => Height switch
    {
        GuardHeight.High => incoming == StrikeHeight.High,
        GuardHeight.Medium => incoming == StrikeHeight.Middle,
        _ => false,
    };
    public bool DodgesLegs => LowDodging;
}

// Stance: lead side takes the ambiguous hits more often.
public static class StanceRules
{
    public const float LeadShare = 0.65f;       // lead vs rear, ambiguous side
    public const float HoldSeconds = 0.25f;     // LB hold toggles stance; tap clinches
    public const float BladeYaw = 0.42f;        // rad the model blades, lead shoulder forward
    public static bool LeadLeft(bool southpaw) => !southpaw;
    // roll in [0,1): true when the lead side is the one injured.
    public static bool LeadInjured(float roll) => roll < LeadShare;
    // Visible stance: orthodox blades one way, southpaw mirrors it.
    // The switch animates through square; feet swap with the yaw.
    public static float Blade(bool southpaw) => southpaw ? BladeYaw : -BladeYaw;
}

// Hook/uppercut tell (Michael, 2026-12-26): during the gesture roll
// the punching arm dynamically coils — pulls back and out for a hook,
// drops low for an uppercut — proportional to roll progress, torso
// turning with it, then releases into the punch. Metres at full coil,
// arm-length shares so the rig scales.
public static class CoilRules
{
    // (back, down, out, torsoTurnRad) at this progress; out is toward
    // the punching side, turn winds the shoulders that way.
    public static (float Back, float Down, float Out, float Turn) Offset(PunchKind kind, float progress)
    {
        float p = Mathf.Clamp(progress, 0f, 1f);
        float eased = p * p * (3f - 2f * p);
        return kind switch
        {
            PunchKind.Hook => (0.34f * eased, 0.06f * eased, 0.30f * eased, 0.38f * eased),
            PunchKind.Uppercut => (0.22f * eased, 0.42f * eased, 0.16f * eased, 0.30f * eased),
            _ => (0f, 0f, 0f, 0f),
        };
    }
}
