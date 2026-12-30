using System;
using Godot;

namespace ParkourMovement;

// Swinging on a line thrown at real walls and ledges, whipping round a building's corner on it, and being pulled up to a ledge by it.
// It belongs to something worn (RopeWorn), so nobody has it by nature.
//
// The swing follows "Manhattan" by Blendi, and the graded release, corner and pull follow "swingverse" by Thompson Labs (both MIT, see
// THIRD_PARTY.md). Their city is brought down to this body's size by keeping the shape of the arc: lengths x0.3 and ordinary gravity
// instead of 25 m/s2, so times come to x0.87, speeds to x0.34 and accelerations to x0.39.
public partial class ParkourMotor
{
    [ExportGroup("Rope")]
    [Export] public bool RopeWorn { get; set; }
    [Export] public string RopeAction { get; set; } = "rope_swing";
    [Export] public string PullAction { get; set; } = "rope_pull";
    [Export] public float RopeReach { get; set; } = 22f;            // metres
    [Export] public float RopeCruise { get; set; } = 12.7f;         // m/s a plain swing builds up to
    [Export] public float RopeBoost { get; set; } = 16.8f;          // and one after another well timed
    [Export] public float RopeSteer { get; set; } = 2.3f;           // radians a second
    [Export] public float RopeCornerReach { get; set; } = 8f;
    [Export] public float PullReach { get; set; } = 24f;
    [Export] public float PullLaunchOut { get; set; } = 10f;        // m/s of a jump timed with the arrival
    [Export] public float PullLaunchUp { get; set; } = 6.5f;

    public bool RopeAllowed { get; set; } = true;                   // the host's say: hands free, no fight on
    public Vector3 RopeEye { get; set; }                            // where the player looks from, and which way. Zero = as the body faces
    public Vector3 RopeAim { get; set; }

    public bool IsRopeSwinging { get; private set; }
    public bool IsRopeCorner { get; private set; }
    public bool IsRopePulling { get; private set; }
    public bool IsRoping => IsRopeSwinging || IsRopeCorner || IsRopePulling;
    public bool IsRopeFlying { get; private set; }                  // let go, and keeping the speed
    public Vector3 RopeAnchor { get; private set; }                 // where the line is fast
    public float RopeAge { get; private set; }                      // seconds since it caught
    public float RopeLoad { get; private set; }                     // how hard it pulls, in body weights
    public float RopeFlow { get; private set; }                     // 0..1, built by good releases, gone on the ground
    public float RopeLean { get; private set; }                     // -1..1, the way a turn goes
    public float ViewTurn { get; private set; }                     // radians a corner turned the body this step, for a view that goes round with it
    public Vector3? PullTarget { get; private set; }                // where a pull would land now
    public bool RopeReady => RopeWorn && RopeAllowed && !WeakArms && Allows(MoveSet.Climbing);

    public event Action RopeCaught;                                 // any of the three
    public event Action<float> RopeReleased;                        // 0..1, how well timed
    public event Action RopeLaunched;                               // the jump off a pull

    private const float RopeChest = 1.2f, FloorRoom = 2f, WallRoom = 1.3f, RopeShortest = 2.2f, NoCatchTime = 0.12f, PerchTime = 0.2f, EarlyLaunch = 0.3f;

    private Vector3 _pivot, _ropeWay, _pullFrom, _pullBend, _pullTo, _pullIn;
    private float _ropeRadius, _ropeShort, _ropeSearch, _ropeWait, _bendSide, _bendRadius, _bendSpeed, _bendLeft, _pullDone, _pullLength, _pullSpeed, _perch, _pullLook;
    private bool _ropeSpent, _pullLaunch, _pullToWall;

    private Vector3 Chest => Body.GlobalPosition + Vector3.Up * RopeChest;
    private Vector3 View => RopeAim.LengthSquared() > 0.01f ? RopeAim.Normalized() : -Body.GlobalBasis.Z.Normalized();
    private static float? _ropeGravity;
    private static float RopeGravity => _ropeGravity ??= ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private bool RopeHeld => InputMap.HasAction(RopeAction) && Input.IsActionPressed(RopeAction);

    // Being high up is no emergency while the line can still catch the fall. Close to the ground it is
    private bool RopeCanSave => RopeReady && !Hit(Body.GlobalPosition, Vector3.Down, 5f, out _);

    // True when the line has the body, or the player is reaching for the next hold with it
    private bool StepRope(float dt, Vector3 wishDir, ref StepResult result)
    {
        bool onFloor = Body.IsOnFloor();
        if (!RopeReady || IsRagdolling || IsFallen) { if (IsRoping || IsRopeFlying) EndRope(); PullTarget = null; return false; }
        if (!RopeHeld) _ropeSpent = false;
        if (_ropeWait > 0f) _ropeWait -= dt;
        if (onFloor && !IsRoping) RopeFlow = Mathf.MoveToward(RopeFlow, 0f, dt * 1.5f);
        LookForPull(dt);

        if (IsRopePulling) return StepPull(dt, wishDir, ref result);
        if (_perch > 0f)
        {
            _perch -= dt;
            if (JumpPressed) { LaunchOff(wishDir, ref result); return true; }
        }
        if (PullTarget != null && InputMap.HasAction(PullAction) && Input.IsActionJustPressed(PullAction)) { StartPull(); return StepPull(dt, wishDir, ref result); }

        if (IsRopeSwinging || IsRopeCorner)
        {
            RopeAge += dt;
            bool drop = Input.IsActionJustPressed(SlideAction), jump = Input.IsActionJustPressed(JumpAction);
            if (onFloor && RopeAge > 0.15f) { EndRope(); return false; }
            if (!RopeHeld || jump || drop)
            {
                _ropeSpent = RopeHeld;
                ReleaseRope(ref result, byHand: !drop);
                return true;
            }
            if (IsRopeSwinging && RopeAge > 0.1f && TryStartCorner(wishDir)) RopeAge = 0f;
            return IsRopeCorner ? StepCorner(dt, ref result) : StepSwing(dt, wishDir, ref result);
        }

        if (IsRopeFlying && (onFloor || InMove || IsDashing)) IsRopeFlying = false;
        if (onFloor || IsPlyoCharging) return false;
        if (RopeHeld && !_ropeSpent && _ropeWait <= 0f && (_ropeSearch -= dt) <= 0f)
        {
            _ropeSearch = 0.065f;
            if (TryStartCorner(wishDir)) { Catch(); return StepCorner(dt, ref result); }
            if (FindAnchor(wishDir, out Vector3 at, out Vector3 pivot, out float length))
            {
                (RopeAnchor, _pivot, _ropeRadius, _ropeShort) = (at, pivot, length, Mathf.Max(length * 0.93f, RopeShortest));
                IsRopeSwinging = true;
                Catch();
                return StepSwing(dt, wishDir, ref result);
            }
        }
        if (!IsRopeFlying) return false;
        // Free flight: the speed stays, the stick bends it
        if (Body.IsOnWall()) _ropeWay = Flat(result.Velocity);
        _ropeWay = Turned(_ropeWay, wishDir, RopeSteer * 0.5f * dt);
        result.Velocity = new Vector3(_ropeWay.X, result.Velocity.Y, _ropeWay.Z);
        if (!RopeHeld || _ropeSpent) return false;
        _wasOnFloor = false;
        _lastFallSpeed = Mathf.Max(0f, -result.Velocity.Y);
        return true;
    }

    private void Catch()
    {
        EndWallRun();
        EndWallClimb();
        EndFlip();
        EndRoll();
        ResetAirCounters();
        IsRopeFlying = IsPowerJumping = false;
        AirSpinRotation = Vector2.Zero;
        RopeAge = RopeLoad = 0f;
        SwingAngle = 0f;
        RopeCaught?.Invoke();
    }

    private void EndRope()
    {
        IsRopeSwinging = IsRopeCorner = IsRopePulling = IsRopeFlying = false;
        RopeLoad = RopeLean = _perch = 0f;
    }

    private static Vector3 Turned(Vector3 way, Vector3 wish, float most)
    {
        wish = Flat(wish);
        if (way.LengthSquared() < 0.04f || wish.LengthSquared() < 0.04f) return way;
        float off = way.SignedAngleTo(wish, Vector3.Up);
        return way.Rotated(Vector3.Up, Mathf.Clamp(off, -most, most));
    }

    // ---- the swing

    private Vector3 RopeHeading(Vector3 velocity, Vector3 wishDir)
    {
        Vector3 flat = Flat(velocity);
        if (flat.Length() > 1.5f) return flat.Normalized();
        return Flat(wishDir).LengthSquared() > 0.04f ? Flat(wishDir).Normalized() : Flat(View).Normalized();
    }

    private bool StepSwing(float dt, Vector3 wishDir, ref StepResult result)
    {
        Vector3 v = Body.Velocity, chest = Chest;
        v.Y -= RopeGravity * dt;
        Vector3 heading = RopeHeading(v, wishDir), to = _pivot - chest;
        float ahead = -to.Dot(heading), under = to.Y;

        // The stick bends the way it goes, and pushing builds speed on the way down, as kicking the legs out does
        Vector3 flat = Flat(v), bent = Turned(flat, wishDir, RopeSteer * dt);
        float turn = flat.LengthSquared() > 0.04f ? flat.SignedAngleTo(bent, Vector3.Up) / dt : 0f;
        RopeLean = Mathf.Lerp(RopeLean, Mathf.Clamp(-turn / RopeSteer, -1f, 1f), 1f - Mathf.Exp(-6f * dt));
        (v.X, v.Z) = (bent.X, bent.Z);
        float cruise = Mathf.Lerp(RopeCruise, RopeBoost, RopeFlow);
        if (ahead < 0.5f && under > 0f && Flat(wishDir).Dot(heading) > 0.3f)
            v += heading * Mathf.Min(Mathf.Max(cruise - v.Length(), 0f) * 0.89f, Mathf.Lerp(3.9f, 7.8f, RopeFlow)) * dt;

        // The line only pulls. It takes itself in so that the bottom of the arc clears the ground
        float d = Mathf.Max(to.Length(), 0.01f);
        Vector3 dir = to / d;
        _ropeRadius = Mathf.Max(Mathf.Min(_ropeRadius, d), _ropeShort);       // most of the slack is taken up, so it never jerks
        float length = _ropeRadius;
        if (Cast(chest, chest + Vector3.Down * _ropeRadius, out Vector3 floor, out _)) length = Mathf.Clamp(_pivot.Y - floor.Y - FloorRoom - RopeChest + 0.5f, RopeShortest, _ropeRadius);
        float inward = v.Dot(dir), along = (v - dir * inward).Length();
        float needed = Mathf.Clamp((d - length) * 2.1f, -8f, 6.5f) - inward + along * along * dt / (2f * d);
        float pull = d > length - 0.3f ? Mathf.Clamp(needed, 0f, 55f * Mathf.Clamp(RopeAge * 11f + 0.2f, 0.2f, 1f) * dt) : 0f;
        float speed = v.Length();
        v += dir * pull;
        if (pull > 0f && v.LengthSquared() > 1f) v *= Mathf.Lerp(1f, Mathf.Max(speed / v.Length(), 1f), 0.85f);     // it turns the fall into speed, not into a jolt
        RopeLoad = Mathf.Lerp(RopeLoad, pull / dt / RopeGravity, 1f - Mathf.Exp(-14f * dt));

        SwingForward = heading;
        SwingAngle = Mathf.Atan2(ahead, Mathf.Max(under, 0.1f));
        Carry(v, ref result);

        // Straight into a wall the line can't help: let the hands have it
        if (Body.IsOnWall() && RopeAge > 0.1f && Flat(wishDir).Dot(Body.GetWallNormal()) < -0.5f) { _ropeWait = 0.35f; EndRope(); return false; }
        float angle = Mathf.RadToDeg(SwingAngle);
        bool past = RopeAge > 0.19f && ahead > 1.8f && (angle > 32f || (angle > 18f && RopeLoad > 0.3f && v.Y is > -0.5f and < 1.5f));
        if (RopeAge > 0.19f && (under < 0.6f || (under < 3f && ahead > 0f))) ReleaseRope(ref result, byHand: false);
        else if (past && (_ropeSearch -= dt) <= 0f)
        {
            // Held on, it goes from line to line. With nothing further on it hangs here and swings back
            _ropeSearch = 0.065f;
            if (FindAnchor(wishDir, out _, out _, out _)) ReleaseRope(ref result, byHand: false);
        }
        return true;
    }

    private float HighUp => Cast(Chest, Chest + Vector3.Down * 20f, out Vector3 floor, out _) ? Body.GlobalPosition.Y - floor.Y : 20f;

    private void Carry(Vector3 velocity, ref StepResult result)
    {
        result.Velocity = velocity;
        result.JumpConsumed = true;
        _wasOnFloor = false;
        _lastFallSpeed = 0f;
        _airAge = 1f;
    }

    // Early on the upswing it throws the body forward, late it throws it up. How near the middle of the two decides how much is gained
    private void ReleaseRope(ref StepResult result, bool byHand)
    {
        Vector3 v = result.Velocity = Body.Velocity, heading = RopeHeading(v, Vector3.Zero);
        float quality = 0f;
        if (IsRopeSwinging)
        {
            float angle = Mathf.RadToDeg(SwingAngle), late = Mathf.Clamp((angle - 10f) / 35f, 0f, 1f);
            quality = angle <= 0f || v.Y < 0f ? 0f : Mathf.Clamp(1f - Mathf.Abs(angle - 28f) / 28f, 0f, 1f);
            float pump = Mathf.Clamp((RopeAge - 0.2f) * 4.5f, 0f, 1f) * Mathf.Clamp((v.Y + 2f) / 4.5f, 0f, 1f) * (byHand ? 1f : 0.6f);
            if (!byHand) late *= Mathf.Clamp(1.8f - HighUp / 8f, 0f, 1f);      // by itself it keeps between the walls, not above them
            v += heading * 2.2f * (1f - late) * pump + Vector3.Up * 3.2f * late * pump;
            float most = byHand ? 1f : Mathf.Max(0.35f, RopeFlow);      // left to itself it never gets the whole speed
            RopeFlow = Mathf.Clamp(RopeFlow + (quality - 0.42f) * 0.46f, 0f, most);
        }
        else if (IsRopeCorner)
        {
            quality = Mathf.Clamp(1f - _bendLeft / 0.8f, 0f, 1f);
            v += Vector3.Up * 2f * quality;
            RopeFlow = Mathf.Min(1f, RopeFlow + 0.2f * quality);
        }
        EndRope();
        IsRopeFlying = true;
        _ropeWay = Flat(v);
        _ropeWait = NoCatchTime;
        AirFacing = heading;
        Carry(v, ref result);
        RopeReleased?.Invoke(quality);
    }

    private static readonly float[] RopeYaws = { 0f, 14f, -14f, 28f, -28f, 46f, -46f, 66f, -66f }, RopePitches = { 24f, 36f, 48f, 62f };

    // The best place ahead and above for the line to hold: walls to either side, the undersides of things, ledges. Only what stands still
    private bool FindAnchor(Vector3 wishDir, out Vector3 anchor, out Vector3 pivot, out float length)
    {
        (anchor, pivot, length) = (default, default, 0f);
        Vector3 chest = Chest, v = Flat(Body.Velocity);
        Vector3 aim = Flat(View).Normalized() * 0.6f + Flat(wishDir) * 0.52f + v / RopeCruise;
        if (aim.LengthSquared() < 0.01f) return false;
        aim = aim.Normalized();
        Vector3 across = aim.Cross(Vector3.Up);
        float best = float.MaxValue, floor = Cast(chest, chest + Vector3.Down * RopeReach, out Vector3 ground, out _) ? ground.Y : chest.Y - RopeReach;
        foreach (float pitch in RopePitches)
            foreach (float yaw in RopeYaws)
            {
                Vector3 dir = aim.Rotated(Vector3.Up, Mathf.DegToRad(yaw)).Rotated(across.Rotated(Vector3.Up, Mathf.DegToRad(yaw)), Mathf.DegToRad(pitch));
                if (!CastCollider(chest, chest + dir * RopeReach, out Vector3 at, out Vector3 normal, out var what) || !Holds(what)) continue;
                Vector3 off = at - chest;
                float rise = off.Y, lead = off.Dot(aim), side = Mathf.Abs(off.Dot(across));
                if (rise < 3f || lead < 1.5f) continue;
                // It turns about a point clear of the wall, or every swing would end in it
                Vector3 about = at + Flat(normal).Normalized() * WallRoom, bottom;
                float reach = Mathf.Min(chest.DistanceTo(about), about.Y - floor - FloorRoom - RopeChest + 0.5f);
                if (reach < RopeShortest) continue;
                float score = Mathf.Abs(rise - 9f) / 9f + Mathf.Abs(lead - 7.5f) / 7.5f * 0.8f + Mathf.Abs(side - 2.5f) / 6f * 0.5f + (normal.Dot(aim) < -0.7f ? 0.6f : 0f);
                if (score >= best) continue;
                bottom = about + Vector3.Down * reach;
                if (Cast(chest, bottom, out _, out _)) score += 1.5f;
                else if (Cast(bottom, about + (aim - Vector3.Up) * reach * 0.7f, out _, out _)) score += 1f;
                if (score >= best || score > 3.2f) continue;
                (best, anchor, pivot, length) = (score, at, about, chest.DistanceTo(about));
            }
        return best < float.MaxValue;
    }

    private static bool Holds(GodotObject what) => what is StaticBody3D and not AnimatableBody3D or CsgShape3D or GridMap;

    // ---- round a corner

    // Pushed hard to one side by a wall that ends: the line takes hold of its edge
    private bool TryStartCorner(Vector3 wishDir)
    {
        Vector3 v = Flat(Body.Velocity), wish = Flat(wishDir);
        if (v.Length() < 5f || wish.LengthSquared() < 0.25f) return false;
        Vector3 heading = v.Normalized();
        float turn = heading.SignedAngleTo(wish, Vector3.Up);
        if (Mathf.Abs(turn) < 0.6f) return false;
        Vector3 side = heading.Rotated(Vector3.Up, Mathf.Sign(turn) * Mathf.Pi * 0.5f), chest = Chest;
        if (!Cast(chest, chest + side * RopeCornerReach, out Vector3 face, out Vector3 normal) || Mathf.Abs(normal.Y) > 0.3f || normal.Dot(side) > -0.6f) return false;
        float deep = (face - chest).Dot(side) + 0.6f, on = 0f, off = -1f;
        for (float s = 0.6f; s <= RopeCornerReach; s += 0.6f)
        {
            Vector3 from = chest + heading * s;
            if (Hit(chest, heading, s, out _)) return false;
            if (Hit(from, side, deep, out _)) { on = s; continue; }
            off = s;
            break;
        }
        if (off < 0f) return false;
        for (int i = 0; i < 5; i++)
        {
            float middle = (on + off) * 0.5f;
            if (Hit(chest + heading * middle, side, deep, out _)) on = middle; else off = middle;
        }
        Vector3 edge = chest + heading * on + side * (deep - 0.6f);
        // There has to be a street round there
        if (Hit(chest + heading * (on + 1.6f), side, deep + 3f, out _)) return false;
        (IsRopeSwinging, IsRopeCorner) = (false, true);
        (_bendSide, _bendSpeed, _bendRadius, _bendLeft) = (Mathf.Sign(turn), Mathf.Max(v.Length(), 8f), 0f, Mathf.Clamp(Mathf.Abs(heading.SignedAngleTo(-Flat(normal), Vector3.Up)), 0.8f, 2f));      // along the wall round there
        RopeAnchor = edge + Vector3.Up * 1.4f;
        if (!Cast(RopeAnchor - heading * 0.3f - side, RopeAnchor - heading * 0.3f + side, out _, out _)) RopeAnchor = edge;     // the wall is no taller
        _pivot = edge;
        return true;
    }

    private bool StepCorner(float dt, ref StepResult result)
    {
        Vector3 v = Body.Velocity, heading = Flat(v).LengthSquared() > 1f ? Flat(v).Normalized() : SwingForward, to = Flat(_pivot - Chest);
        SwingForward = heading;
        float pull = 0f;
        if (_bendRadius <= 0f && to.Dot(heading) <= 0.05f) _bendRadius = Mathf.Max(to.Length(), 1.7f);
        if (_bendRadius > 0f)
        {
            // Round it at a fixed distance, as fast as it came
            float step = Mathf.Min(_bendSpeed / _bendRadius * dt, _bendLeft);
            Vector3 inward = to.Normalized(), tangent = inward.Rotated(Vector3.Up, -_bendSide * Mathf.Pi * 0.5f);
            heading = tangent.Rotated(Vector3.Up, _bendSide * step * 0.5f);
            v = heading * _bendSpeed + inward * (to.Length() - _bendRadius) * 6f + Vector3.Up * v.Y;
            _bendLeft -= step;
            ViewTurn = _bendSide * step;
            pull = _bendSpeed * _bendSpeed / _bendRadius / RopeGravity;
        }
        else v = heading * _bendSpeed + Vector3.Up * v.Y;
        v.Y = Mathf.Lerp(v.Y, 0.8f, 1f - Mathf.Exp(-5f * dt));      // the line carries the weight
        RopeLean = Mathf.Lerp(RopeLean, _bendRadius > 0f ? -_bendSide : 0f, 1f - Mathf.Exp(-8f * dt));
        RopeLoad = Mathf.Lerp(RopeLoad, pull, 1f - Mathf.Exp(-10f * dt));
        SwingAngle = 0f;
        Carry(v, ref result);
        if (_bendLeft <= 0.01f || RopeAge > 2.5f || (Body.IsOnWall() && RopeAge > 0.1f && Flat(Body.Velocity).Length() < _bendSpeed * 0.5f))
        {
            Body.Velocity = v;
            ReleaseRope(ref result, byHand: true);
        }
        return true;
    }

    // ---- pulled to a ledge

    // Where the player looks: the top of something, or the lip above the wall there. The bare wall too, for hands that hold on it
    private void LookForPull(float dt)
    {
        if (IsRopePulling || InMove && !IsRopeSwinging && !IsRopeCorner) { PullTarget = null; return; }
        if ((_pullLook -= dt) > 0f) return;
        _pullLook = 0.05f;
        PullTarget = null;
        Vector3 view = View, eye = RopeEye == Vector3.Zero ? Chest : RopeEye;
        if (!CastCollider(eye, eye + view * (PullReach + eye.DistanceTo(Chest)), out Vector3 at, out Vector3 normal, out var what) || !Holds(what)) return;
        Vector3 goal, clear;
        _pullToWall = false;
        if (normal.Y > 0.7f) (goal, clear) = (at, at + Vector3.Up * 0.4f);
        else
        {
            Vector3 outward = Flat(normal).Normalized();
            if (outward == Vector3.Zero || !FindLipAbove(at, outward, out goal))
            {
                if (!GripsAnyWall || Mathf.Abs(normal.Y) > 0.3f) return;
                _pullToWall = true;
                goal = at + outward * ClimbDistance + Vector3.Down * 1.2f;
            }
            (_pullIn, clear) = (-outward, _pullToWall ? at + outward * 0.3f : (goal + outward * 0.8f) with { Y = goal.Y + 0.3f });
        }
        float far = goal.DistanceTo(Body.GlobalPosition);
        if (far < 2.5f || far > PullReach || (normal.Y > 0.7f && goal.Y < Body.GlobalPosition.Y + 1f)) return;
        if (!Fits(goal + Vector3.Up * 0.03f) || Cast(Chest, clear, out _, out _)) return;
        if (normal.Y > 0.7f) _pullIn = Flat(goal - Body.GlobalPosition).Normalized();
        PullTarget = goal;
    }

    private bool FindLipAbove(Vector3 at, Vector3 outward, out Vector3 top)
    {
        top = default;
        for (float up = 0.3f; up <= 4.5f; up += 0.6f)
        {
            Vector3 beside = at + outward * 0.3f + Vector3.Up * up;
            if (Hit(at + outward * 0.3f, Vector3.Up, up, out _)) return false;
            if (Hit(beside, -outward, 0.75f, out _)) continue;
            Vector3 over = beside - outward * 0.75f;
            return Cast(over, over + Vector3.Down * 0.9f, out top, out Vector3 flat) && flat.Y > 0.7f;
        }
        return false;
    }

    private void StartPull()
    {
        Vector3 from = Body.GlobalPosition, to = PullTarget.Value;
        bool wall = _pullToWall;
        Vector3 inward = _pullIn;
        EndRope();
        Catch();
        IsRopePulling = true;
        EndCrouch();
        EndSlide();
        (_pullFrom, _pullTo, _pullIn, _pullToWall, _pullLaunch, _pullDone) = (from, to, inward, wall, false, 0f);
        // Up the outside and over the lip, never through it
        _pullBend = wall ? (from + to) * 0.5f + Vector3.Up * 0.5f : to - inward * 1.2f + Vector3.Up * 0.8f;
        _pullLength = Mathf.Max(from.DistanceTo(_pullBend) * 0.5f + _pullBend.DistanceTo(to) * 0.5f + from.DistanceTo(to) * 0.5f, 0.1f);
        _pullSpeed = Mathf.Max(9f, Body.Velocity.Dot((to - from).Normalized()));
        RopeAnchor = wall ? to - _pullIn * -ClimbDistance + Vector3.Up * 1.2f : to - inward * 0.25f;
        SwingForward = Flat(to - from).LengthSquared() > 0.1f ? Flat(to - from).Normalized() : inward;
        PullTarget = null;
    }

    private bool StepPull(float dt, Vector3 wishDir, ref StepResult result)
    {
        result.JumpConsumed = result.TookOver = true;
        result.Velocity = Vector3.Zero;
        _wasOnFloor = false;
        _lastFallSpeed = 0f;
        RopeAge += dt;
        _pullSpeed = Mathf.Min(_pullSpeed + 42f * dt, 21f);
        float before = _pullDone;
        // At that speed along the curve, whatever its shape
        float bend = ((_pullBend - _pullFrom) * 2f * (1f - before) + (_pullTo - _pullBend) * 2f * before).Length();
        _pullDone = Mathf.Min(1f, _pullDone + _pullSpeed * dt / Mathf.Max(bend, _pullLength * 0.3f));
        if ((1f - before) * _pullLength / _pullSpeed <= EarlyLaunch && Input.IsActionJustPressed(JumpAction)) _pullLaunch = true;
        float t = _pullDone, u = 1f - t;
        Vector3 at = _pullFrom * (u * u) + _pullBend * (2f * u * t) + _pullTo * (t * t), move = at - Body.GlobalPosition;
        RopeLoad = Mathf.Lerp(RopeLoad, 2f, 1f - Mathf.Exp(-10f * dt));
        SwingAngle = 0f;
        Body.Velocity = move / dt;
        if (Body.MoveAndCollide(move) is { } hit) Body.MoveAndCollide(hit.GetRemainder().Slide(hit.GetNormal()));
        Vector3 speed = Body.Velocity;
        bool drop = Input.IsActionJustPressed(SlideAction), stuck = Body.GlobalPosition.DistanceTo(at) > 1.2f;
        if (drop || stuck)
        {
            EndRope();
            IsRopeFlying = true;
            _ropeWay = Flat(speed) * (stuck ? 0.2f : 0.6f);
            Body.Velocity = _ropeWay + Vector3.Up * Mathf.Clamp(speed.Y, -3f, 4f);
            return true;
        }
        if (_pullDone < 1f) return true;
        EndRope();
        Body.Velocity = Vector3.Zero;
        AirFacing = _pullIn;
        if (_pullToWall) { StartClimbAt(_pullTo, -_pullIn); return true; }
        if (_pullLaunch) { result.TookOver = false; LaunchOff(wishDir, ref result); return true; }
        _perch = PerchTime;
        _wasOnFloor = true;
        return true;
    }

    // Jumped as the feet arrive, the whole pull goes into the leap
    private void LaunchOff(Vector3 wishDir, ref StepResult result)
    {
        _perch = 0f;
        Vector3 way = Flat(wishDir).LengthSquared() > 0.04f ? Flat(wishDir).Normalized() : _pullIn;
        IsRopeFlying = true;
        _ropeWay = way * PullLaunchOut;
        AirFacing = way;
        RopeFlow = Mathf.Min(1f, RopeFlow + 0.25f);
        Body.GlobalPosition += Vector3.Up * 0.05f;
        Carry(_ropeWay + Vector3.Up * PullLaunchUp, ref result);
        RopeLaunched?.Invoke();
    }
}
